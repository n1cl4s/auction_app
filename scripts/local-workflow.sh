#!/usr/bin/env bash
set -euo pipefail

root=$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")/.." && pwd)
cd "$root"

base=${LOCAL_WORKFLOW_BASE:-origin/dev}
if [[ ${1:-} == "--help" ]]; then
  echo "Usage: bash scripts/local-workflow.sh [BASE_REF]"
  echo "BASE_REF defaults to origin/dev or LOCAL_WORKFLOW_BASE."
  exit 0
fi
if [[ $# -gt 1 ]]; then
  echo "Usage: bash scripts/local-workflow.sh [BASE_REF]" >&2
  exit 2
fi
base=${1:-$base}

for tool in git dotnet docker node npx openssl curl python; do
  if ! command -v "$tool" >/dev/null 2>&1; then
    echo "Missing required command: $tool" >&2
    exit 1
  fi
done
if ! git rev-parse --verify "${base}^{commit}" >/dev/null 2>&1; then
  echo "Base ref '$base' does not exist. Fetch it or provide another base ref." >&2
  exit 1
fi
if ! docker info >/dev/null 2>&1; then
  echo "Docker is not running or is not accessible." >&2
  exit 1
fi
if ! npx --no-install newman --version >/dev/null 2>&1; then
  echo "Newman is unavailable. Install it first with: npm install -g newman" >&2
  exit 1
fi

results="$root/TestResults/local-$(date +%Y%m%d-%H%M%S)-$$"
mkdir -p "$results"
mysql_id=
api_pid=
ui_pid=
cookie_file=
newman_env=

cleanup() {
  local status=$?
  trap - EXIT INT TERM
  if [[ -n $ui_pid ]] && kill -0 "$ui_pid" 2>/dev/null; then
    if ! kill "$ui_pid"; then
      echo "Could not stop Python prototype process $ui_pid." >&2
      status=1
    fi
    wait "$ui_pid" 2>/dev/null || true
  fi
  if [[ -n $api_pid ]] && kill -0 "$api_pid" 2>/dev/null; then
    if ! kill "$api_pid"; then
      echo "Could not stop local API process $api_pid." >&2
      status=1
    fi
    wait "$api_pid" 2>/dev/null || true
  fi
  if [[ -n $mysql_id ]]; then
    if docker inspect "$mysql_id" >/dev/null 2>&1; then
      if ! docker rm -f "$mysql_id" >/dev/null; then
        echo "Could not remove temporary MySQL container $mysql_id." >&2
        status=1
      fi
    else
      echo "Could not inspect temporary MySQL container $mysql_id; check that it was removed." >&2
      status=1
    fi
  fi
  for temp_file in "$cookie_file" "$newman_env"; do
    if [[ -n $temp_file && -f $temp_file ]]; then
      if ! rm -- "$temp_file"; then
        echo "Could not remove temporary file $temp_file." >&2
        status=1
      fi
    fi
  done
  echo "Results: $results"
  exit "$status"
}
trap cleanup EXIT
trap 'exit 130' INT
trap 'exit 143' TERM

echo "== Whitespace and C# formatting =="
git diff --check "$base...HEAD"
git diff --check HEAD
if [[ ${LOCAL_WORKFLOW_NO_RESTORE:-0} != 1 ]]; then
  dotnet restore SimpleAuctions.slnx
else
  echo "Skipping restore; using existing dependencies."
fi
cs_files=()
while IFS= read -r -d '' file; do
  [[ -f $file ]] && cs_files+=("$file")
done < <(
  git diff --name-only --diff-filter=ACMRT -z "$base...HEAD" -- '*.cs'
  git diff --name-only --diff-filter=ACMRT -z HEAD -- '*.cs'
  git ls-files --others --exclude-standard -z -- '*.cs'
)
if (( ${#cs_files[@]} )); then
  dotnet format whitespace SimpleAuctions.slnx --verify-no-changes --no-restore --include "${cs_files[@]}"
else
  echo "No changed C# files to format-check."
fi

echo "== Build and dependency gate =="
dotnet build SimpleAuctions.slnx --no-restore --configuration Release
dotnet list SimpleAuctions.slnx package --vulnerable --include-transitive --format json > "$results/vulnerable.json"
node -e '
const fs = require("fs");
const report = JSON.parse(fs.readFileSync(process.argv[1], "utf8"));
if (!Array.isArray(report.projects)) throw new Error("Invalid dependency report: missing projects");
const found = report.projects.flatMap(p => p.frameworks || [])
  .flatMap(f => [...(f.topLevelPackages || []), ...(f.transitivePackages || [])])
  .flatMap(p => p.vulnerabilities || [])
  .filter(v => v.severity === "High" || v.severity === "Critical");
console.log(`High/Critical vulnerabilities: ${found.length}`);
if (found.length) process.exit(1);
' "$results/vulnerable.json"

echo "== xUnit unit, integration and API tests =="
dotnet test SimpleAuctions.slnx --no-build --configuration Release \
  --collect:"XPlat Code Coverage" \
  --logger "trx;LogFileName=test-results.trx" \
  --results-directory "$results/xunit"
if command -v reportgenerator >/dev/null 2>&1; then
  relative_results=${results#"$root"/}
  reportgenerator "-reports:$relative_results/xunit/*/coverage.cobertura.xml" \
    "-targetdir:$relative_results/coverage-report" "-reporttypes:Html;MarkdownSummaryGithub"
else
  echo "ReportGenerator is not installed; raw Cobertura XML is available in $results/xunit."
fi

echo "== Local deployment and Postman tests =="
db_password=$(openssl rand -hex 16)
admin_password=$(openssl rand -hex 16)
mysql_id=$(docker run --detach --rm \
  --publish 127.0.0.1::3306 \
  --env "MYSQL_ROOT_PASSWORD=$db_password" \
  --env "MYSQL_ROOT_HOST=%" mysql:8.4)

mysql_ready=false
for ((i = 0; i < 60; i++)); do
  if docker exec --env "MYSQL_PWD=$db_password" "$mysql_id" \
    mysql --protocol=TCP --host=127.0.0.1 --user=root --execute='SELECT 1' >/dev/null 2>&1; then
    mysql_ready=true
    break
  fi
  sleep 2
done
if [[ $mysql_ready != true ]]; then
  echo "Temporary MySQL failed to become ready." >&2
  docker logs "$mysql_id" >&2
  exit 1
fi
docker exec -i --env "MYSQL_PWD=$db_password" "$mysql_id" \
  mysql --user=root < Database/car-auctions.sql
db_address=$(docker port "$mysql_id" 3306/tcp)
db_port=${db_address##*:}
if [[ ! $db_port =~ ^[0-9]+$ ]]; then
  echo "Could not determine the temporary MySQL port: $db_address" >&2
  exit 1
fi

dotnet publish SimpleAuctions.csproj --configuration Release --no-restore --output "$results/publish"
(
  cd "$results/publish"
  export ASPNETCORE_ENVIRONMENT=Development
  export ASPNETCORE_URLS=http://127.0.0.1:0
  export ConnectionStrings__AuctionDatabase="Server=127.0.0.1;Port=$db_port;Database=simple_car_auctions;User ID=root;Password=$db_password;"
  exec dotnet SimpleAuctions.dll
) > "$results/api.log" 2>&1 &
api_pid=$!

base_url=
for ((i = 0; i < 60; i++)); do
  if ! kill -0 "$api_pid" 2>/dev/null; then
    echo "The local API stopped during startup. See $results/api.log." >&2
    exit 1
  fi
  base_url=$(sed -n 's/.*Now listening on: \(http:\/\/127\.0\.0\.1:[0-9]*\).*/\1/p' "$results/api.log" | head -n 1)
  if [[ -n $base_url ]] && curl --fail --silent --show-error --max-time 5 "$base_url/health" >/dev/null; then
    break
  fi
  base_url=
  sleep 2
done
if [[ -z $base_url ]]; then
  echo "The local API failed its health check. See $results/api.log." >&2
  exit 1
fi
echo "Local API is healthy at $base_url."

npx --no-install newman run postman/auction-api.postman_collection.json \
  --env-var "baseUrl=$base_url" --timeout-script 90000 --reporters cli,junit \
  --reporter-junit-export "$results/postman-results.xml"

echo "== Python prototype tests =="
AUCTION_API_URL="$base_url" AUCTION_UI_PORT=0 \
  python -u prototypes/auction-ui/server.py > "$results/python-ui.log" 2>&1 &
ui_pid=$!
ui_url=
for ((i = 0; i < 60; i++)); do
  if ! kill -0 "$ui_pid" 2>/dev/null; then
    echo "The Python prototype stopped during startup. See $results/python-ui.log." >&2
    exit 1
  fi
  ui_url=$(sed -n 's/^\(http:\/\/127\.0\.0\.1:[0-9]*\)$/\1/p' "$results/python-ui.log" | head -n 1)
  if [[ -n $ui_url ]] && curl --fail --silent --show-error --max-time 5 "$ui_url/account" >/dev/null; then
    break
  fi
  ui_url=
  sleep 2
done
if [[ -z $ui_url ]]; then
  echo "The Python prototype failed its startup check. See $results/python-ui.log." >&2
  exit 1
fi
echo "Python prototype is ready at $ui_url."
AUCTION_UI_URL="$ui_url" python -m unittest discover \
  -s prototypes/auction-ui/tests -p "test_*.py" -v

cookie_file=$(mktemp "$results/cookies.XXXXXX")
token=$(curl --fail --silent --show-error -c "$cookie_file" -b "$cookie_file" "$base_url/api/auth/csrf" |
  node -e 'let s=""; process.stdin.on("data", c => s+=c); process.stdin.on("end", () => { const t=JSON.parse(s).token; if (!t) throw new Error("Missing CSRF token"); process.stdout.write(t); });')
ADMIN_PASSWORD="$admin_password" node -e 'process.stdout.write(JSON.stringify({email:"admin-ci@example.test",password:process.env.ADMIN_PASSWORD}));' |
  curl --fail --silent --show-error -c "$cookie_file" -b "$cookie_file" \
  -X POST "$base_url/api/users" -H "Content-Type: application/json" \
  -H "X-CSRF-TOKEN: $token" --data-binary @- >/dev/null
docker exec --env "MYSQL_PWD=$db_password" "$mysql_id" mysql --user=root \
  simple_car_auctions --execute="UPDATE users SET is_admin = TRUE WHERE email = 'admin-ci@example.test';"

newman_env=$(mktemp "$results/newman-env.XXXXXX")
BASE_URL="$base_url" ADMIN_PASSWORD="$admin_password" node -e '
const values = [
  { key: "baseUrl", value: process.env.BASE_URL },
  { key: "adminEmail", value: "admin-ci@example.test" },
  { key: "adminPassword", value: process.env.ADMIN_PASSWORD }
];
process.stdout.write(JSON.stringify({ values }));
' > "$newman_env"

for folder in "CSRF protection" "Rate limiting and account lockout" "Admin management and session revocation"; do
  echo "Waiting 61 seconds for the login rate limit before: $folder"
  sleep 61
  case "$folder" in
    "CSRF protection") report=security-csrf ;;
    "Rate limiting and account lockout") report=security-ratelimit ;;
    *) report=security-admin ;;
  esac
  npx --no-install newman run postman/auction-security.postman_collection.json \
    --folder "$folder" --environment "$newman_env" \
    --timeout-script 90000 --reporters cli,junit --reporter-junit-export "$results/$report.xml"
done

echo "Local workflow passed. GitHub-hosted CodeQL and Render deployment were not run."
