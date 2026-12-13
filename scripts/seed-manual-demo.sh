#!/usr/bin/env bash
set -euo pipefail

ROOT=$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")/.." && pwd)
API_URL=${AUCTION_API_URL:-http://localhost:5001}
API_URL=${API_URL%/}
COMPOSE=(docker compose --env-file "$ROOT/.env.manual" -f "$ROOT/compose.manual.yaml" -p auction-manual)

if [[ ! -f "$ROOT/.env.manual" ]]; then
  echo "Create .env.manual from .env.manual.example and set local passwords first." >&2
  exit 1
fi

read -r -p "Create a test seller and add 11 sample auctions with images? [y/N] " confirm
if [[ $confirm != y && $confirm != Y ]]; then
  echo "No changes made."
  exit 0
fi

"${COMPOSE[@]}" up -d --wait

if ! curl --fail --silent --show-error "$API_URL/health" >/dev/null; then
  echo "The API is not responding at $API_URL. Start it with the manual database connection settings, then rerun this script." >&2
  exit 1
fi

cookie_jar=$(mktemp)
trap 'rm -f "$cookie_jar"' EXIT

if ! csrf_response=$(curl --fail --silent --show-error -c "$cookie_jar" "$API_URL/api/auth/csrf"); then
  echo "Could not get a CSRF token from $API_URL." >&2
  exit 1
fi
csrf_token=$(printf '%s' "$csrf_response" | sed -n 's/.*"token":"\([^"]*\)".*/\1/p')
if [[ -z $csrf_token ]]; then
  echo "The API response did not contain a CSRF token." >&2
  exit 1
fi

seller_email="manual-seller-$(date +%s)-${RANDOM}@example.test"
seller_password="ManualTest$(date +%s)${RANDOM}"
if ! seller_response=$(curl --fail --silent --show-error -b "$cookie_jar" \
  -H "X-CSRF-TOKEN: $csrf_token" \
  -H "Content-Type: application/json" \
  -d "{\"email\":\"$seller_email\",\"password\":\"$seller_password\"}" \
  "$API_URL/api/users"); then
  echo "Could not register the test seller. Check the API output and try again." >&2
  exit 1
fi
seller_id=$(printf '%s' "$seller_response" | sed -n 's/.*"id":\([0-9][0-9]*\).*/\1/p')
if [[ ! $seller_id =~ ^[1-9][0-9]*$ ]]; then
  echo "Could not read the seller ID from the API response: $seller_response" >&2
  exit 1
fi

if ! bash "$ROOT/scripts/seed-manual-auctions.sh" --yes "$seller_id"; then
  echo "Seller $seller_email (ID $seller_id) was created, but seeding failed." >&2
  echo "To retry seeding without creating another seller, run: bash scripts/seed-manual-auctions.sh $seller_id" >&2
  exit 1
fi

printf '\nDemo data is ready.\nSeller email: %s\nSeller password: %s\nSeller ID: %s\n' \
  "$seller_email" "$seller_password" "$seller_id"
