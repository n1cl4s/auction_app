#!/usr/bin/env bash
set -euo pipefail

root=$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")/.." && pwd)
cd "$root"

for command in docker dotnet node curl od tr sed grep; do
  if ! command -v "$command" >/dev/null 2>&1; then
    echo "Missing required command: $command" >&2
    exit 1
  fi
done
docker info >/dev/null
docker compose version >/dev/null
if ! node -e 'process.exit(Number(process.versions.node.split(".")[0]) >= 20 ? 0 : 1)'; then
  echo "Node.js 20 or later is required." >&2
  exit 1
fi
if ! dotnet --list-sdks | grep -q '^10\.'; then
  echo "The .NET 10 SDK is required." >&2
  exit 1
fi

env_file="$root/.env.auction-local"
if [[ ! -e $env_file ]]; then
  if docker volume inspect auction-local-mysql-data >/dev/null 2>&1; then
    echo "The local database volume exists but .env.auction-local is missing. Restore the original credentials before starting." >&2
    exit 1
  fi
  umask 077
  node -e '
    const crypto = require("node:crypto");
    const random = (bytes) => crypto.randomBytes(bytes).toString("hex");
    console.log(`AUCTION_LOCAL_ROOT_PASSWORD=${random(24)}`);
    console.log(`AUCTION_LOCAL_DB_PASSWORD=${random(24)}`);
    console.log(`AUCTION_LOCAL_SAMPLE_ID=${random(12)}`);
  ' > "$env_file"
  echo "Created local credentials in .env.auction-local. Keep this file to reuse the database."
fi

read_setting() {
  sed -n "s/^$1=//p" "$env_file"
}
AUCTION_LOCAL_ROOT_PASSWORD=$(read_setting AUCTION_LOCAL_ROOT_PASSWORD)
AUCTION_LOCAL_DB_PASSWORD=$(read_setting AUCTION_LOCAL_DB_PASSWORD)
sample_id=$(read_setting AUCTION_LOCAL_SAMPLE_ID)
if [[ ! $AUCTION_LOCAL_ROOT_PASSWORD =~ ^[0-9a-f]{48}$ ||
      ! $AUCTION_LOCAL_DB_PASSWORD =~ ^[0-9a-f]{48}$ ||
      ! $sample_id =~ ^[0-9a-f]{24}$ ]]; then
  echo "Invalid .env.auction-local. Restore the credentials created for this database." >&2
  exit 1
fi
export AUCTION_LOCAL_ROOT_PASSWORD AUCTION_LOCAL_DB_PASSWORD
export AUCTION_DB_PORT=${AUCTION_DB_PORT:-3309}
api_port=${AUCTION_API_PORT:-5000}
web_port=${AUCTION_WEB_PORT:-5173}
api_url="http://127.0.0.1:$api_port"
web_url="http://127.0.0.1:$web_port"
compose=(docker compose --env-file "$env_file" -f "$root/compose.local.yaml" -p auction-local)

if [[ -n $("${compose[@]}" ps --status running -q mysql) ]]; then
  echo "The auction-local database is already running. Stop the other local run before starting another." >&2
  exit 1
fi

node -e '
  const net = require("node:net");
  const ports = process.argv.slice(1).map(Number);
  if (ports.some(p => !Number.isInteger(p) || p < 1 || p > 65535) || new Set(ports).size !== ports.length) {
    console.error("Database, API and web ports must be different numbers between 1 and 65535.");
    process.exit(1);
  }
  function check(index) {
    if (index === ports.length) return;
    const server = net.createServer();
    server.on("error", err => { console.error(`Port ${ports[index]} is unavailable: ${err.message}`); process.exit(1); });
    server.listen(ports[index], "127.0.0.1", () => server.close(() => check(index + 1)));
  }
  check(0);
' "$AUCTION_DB_PORT" "$api_port" "$web_port"

api_pid=
web_pid=
db_started=0
temp_dir=
cleanup() {
  trap - EXIT INT TERM
  if [[ -n $web_pid ]]; then kill "$web_pid" 2>/dev/null || true; wait "$web_pid" 2>/dev/null || true; fi
  if [[ -n $api_pid ]]; then kill "$api_pid" 2>/dev/null || true; wait "$api_pid" 2>/dev/null || true; fi
  if [[ $db_started == 1 ]]; then
    echo "Stopping the local database; its data will be preserved."
    "${compose[@]}" stop mysql || echo "Could not stop the local database container." >&2
  fi
  if [[ -n $temp_dir ]]; then
    rm -f "$temp_dir/cookies" "$temp_dir/response"
    rmdir "$temp_dir" 2>/dev/null || true
  fi
}
trap cleanup EXIT
trap 'exit 130' INT
trap 'exit 143' TERM

echo "Building the API..."
dotnet build "$root/SimpleAuctions.csproj" --nologo

echo "Starting the local database..."
db_started=1
"${compose[@]}" up -d mysql
ready=0
for ((i = 0; i < 80; i++)); do
  if [[ $("${compose[@]}" ps --status running -q mysql) == "" ]]; then
    echo "The database container stopped during startup." >&2
    "${compose[@]}" logs --tail 30 mysql >&2
    exit 1
  fi
  if "${compose[@]}" exec -T mysql sh -c \
    'MYSQL_PWD="$MYSQL_PASSWORD" mysql --protocol=TCP -h 127.0.0.1 -u "$MYSQL_USER" "$MYSQL_DATABASE" -e "SELECT 1" >/dev/null 2>&1'; then
    ready=1
    break
  fi
  sleep 2
done
if [[ $ready != 1 ]]; then
  echo "The database did not become ready. Check the credentials and Docker logs." >&2
  "${compose[@]}" logs --tail 30 mysql >&2
  exit 1
fi

echo "Starting the API..."
ASPNETCORE_ENVIRONMENT=Development \
ConnectionStrings__AuctionDatabase="Server=127.0.0.1;Port=$AUCTION_DB_PORT;Database=simple_car_auctions;User ID=auctionuser;Password=$AUCTION_LOCAL_DB_PASSWORD;" \
  dotnet "$root/bin/Debug/net10.0/SimpleAuctions.dll" --urls "$api_url" &
api_pid=$!
ready=0
for ((i = 0; i < 60; i++)); do
  if ! kill -0 "$api_pid" 2>/dev/null; then
    echo "The API stopped during startup." >&2
    exit 1
  fi
  if curl --silent --fail "$api_url/" >/dev/null; then ready=1; break; fi
  sleep 1
done
if [[ $ready != 1 ]]; then
  echo "The API did not become ready at $api_url." >&2
  exit 1
fi

mysql_query() {
  "${compose[@]}" exec -T mysql sh -c \
    'MYSQL_PWD="$MYSQL_PASSWORD" exec mysql --user="$MYSQL_USER" "$MYSQL_DATABASE" --batch --skip-column-names'
}
sample_email="sample-seller-$sample_id@example.test"
seller_id=$(printf "SELECT id FROM users WHERE email = '%s';\n" "$sample_email" | mysql_query)
if [[ -z $seller_id ]]; then
  echo "Creating a dedicated sample seller..."
  temp_dir=$(mktemp -d)
  token=$(curl --silent --show-error --fail --cookie-jar "$temp_dir/cookies" "$api_url/api/auth/csrf" |
    node -e 'let s=""; process.stdin.on("data", c => s += c); process.stdin.on("end", () => { const t = JSON.parse(s).token; if (!t) process.exit(1); process.stdout.write(t); });')
  sample_password=$(node -e 'process.stdout.write(require("node:crypto").randomBytes(24).toString("hex"))')
  SAMPLE_EMAIL="$sample_email" SAMPLE_PASSWORD="$sample_password" node -e \
    'process.stdout.write(JSON.stringify({email: process.env.SAMPLE_EMAIL, password: process.env.SAMPLE_PASSWORD}));' |
    curl --silent --show-error --fail --cookie "$temp_dir/cookies" -H "X-CSRF-TOKEN: $token" \
      -H "Content-Type: application/json" --data-binary @- "$api_url/api/users" > "$temp_dir/response"
  unset sample_password token
  seller_id=$(node -e 'const fs=require("node:fs"); process.stdout.write(String(JSON.parse(fs.readFileSync(process.argv[1], "utf8")).id));' "$temp_dir/response")
fi
if [[ ! $seller_id =~ ^[1-9][0-9]*$ ]]; then
  echo "Could not determine the sample seller ID." >&2
  exit 1
fi
sample_count=$(printf 'SELECT COUNT(*) FROM auctions WHERE seller_id = %s;\n' "$seller_id" | mysql_query)
if [[ ! $sample_count =~ ^[0-9]+$ ]]; then
  echo "Could not determine whether sample auctions already exist." >&2
  exit 1
fi
if [[ $sample_count == 0 ]]; then
  echo "Adding sample auctions and images..."
  bash "$root/scripts/sample-auction-sql.sh" "$seller_id" | mysql_query
else
  echo "Sample auctions already exist; keeping the saved data."
fi

echo "Starting the web frontend..."
PORT="$web_port" API_URL="$api_url" node "$root/web/server.js" &
web_pid=$!
ready=0
for ((i = 0; i < 30; i++)); do
  if ! kill -0 "$web_pid" 2>/dev/null; then
    echo "The web server stopped during startup." >&2
    exit 1
  fi
  if curl --silent --fail "$web_url/" >/dev/null; then ready=1; break; fi
  sleep 1
done
if [[ $ready != 1 ]]; then
  echo "The web server did not become ready at $web_url." >&2
  exit 1
fi

echo "Open $web_url. Press Ctrl+C to stop the API, web server and database."
while kill -0 "$api_pid" 2>/dev/null && kill -0 "$web_pid" 2>/dev/null; do
  sleep 2
done
echo "A service stopped unexpectedly; shutting down the local stack." >&2
exit 1
