#!/usr/bin/env bash
set -euo pipefail

if [[ $# -ne 1 || ! $1 =~ ^[1-9][0-9]*$ ]]; then
  echo "Usage: bash scripts/seed-manual-auctions.sh SELLER_ID" >&2
  echo "SELLER_ID must be a positive integer belonging to an existing test user." >&2
  exit 1
fi

root=$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")/.." && pwd)
if [[ ! -f $root/.env.manual ]]; then
  echo "Create .env.manual as described in postman/README.md first." >&2
  exit 1
fi

echo "This adds 11 auctions and their sample images to the auction-manual database. Repeating it creates duplicates."
read -r -p "Add sample auctions for seller $1? [y/N] " confirm
if [[ $confirm != y && $confirm != Y ]]; then
  echo "Sample data not added."
  exit 0
fi

bash "$root/scripts/sample-auction-sql.sh" "$1" | docker compose --env-file "$root/.env.manual" -f "$root/compose.manual.yaml" \
  -p auction-manual exec -T mysql sh -c \
  'MYSQL_PWD="$MYSQL_PASSWORD" exec mysql -u "$MYSQL_USER" "$MYSQL_DATABASE"'

echo "Sample auctions and images added."
