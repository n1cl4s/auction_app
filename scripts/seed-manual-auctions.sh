#!/usr/bin/env bash
set -euo pipefail

auto_confirm=false
if [[ ${1:-} == --yes ]]; then
  auto_confirm=true
  shift
fi

if [[ $# -ne 1 || ! $1 =~ ^[1-9][0-9]*$ ]]; then
  echo "Usage: bash scripts/seed-manual-auctions.sh [--yes] SELLER_ID" >&2
  echo "SELLER_ID must be a positive integer belonging to an existing test user." >&2
  exit 1
fi

root=$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")/.." && pwd)
if [[ ! -f $root/.env.manual ]]; then
  echo "Create .env.manual as described in postman/README.md first." >&2
  exit 1
fi

echo "This adds 11 auctions and their sample images to the auction-manual database. Repeating it creates duplicates."
if [[ $auto_confirm != true ]]; then
  read -r -p "Add sample auctions for seller $1? [y/N] " confirm
  if [[ $confirm != y && $confirm != Y ]]; then
    echo "Sample data not added."
    exit 0
  fi
fi

{
  printf 'START TRANSACTION;\nSET @sample_seller_id = %s;\n' "$1"
  cat "$root/Database/car-test-data.sql"
  printf '\nSET @sample_first_auction_id = LAST_INSERT_ID();\n'
  image_files=(
    mercedes-benz-w128.png desoto-firesweep.jpg buick-special.jpg
    pontiac-streamliner.jpg cadillac-series-62.jpg dodge.jpg
    plymouth-fury.jpg chevrolet-impala-sport.jpg ford-thunderbird.jpg
    morris-minor.jpg ferrari-812-superfast.png
  )
  auction_names=(
    'Mercedes-Benz W128 - 220 SE Cabriolet' 'DeSoto Firesweep Cabriolet' 'Buick Special Cabriolet'
    'Pontiac Streamliner coupe' 'Cadillac Series 62' 'Dodge'
    'Plymouth Fury' 'Chevrolet Impala Sport' 'Ford Thunderbird'
    'Morris Minor' 'Ferrari 812 Superfast'
  )
  for i in "${!image_files[@]}"; do
    file=${image_files[$i]}
    content_type=image/jpeg
    [[ $file == *.png ]] && content_type=image/png
    printf "INSERT INTO auction_images (auction_id, image_data, content_type, display_order) VALUES ((SELECT id FROM auctions WHERE id = @sample_first_auction_id + %s * @@auto_increment_increment AND name = '%s' AND seller_id = @sample_seller_id), X'" "$i" "${auction_names[$i]}"
    od -An -v -tx1 "$root/Database/sample-images/$file" | tr -d ' \n'
    printf "', '%s', 0);\n" "$content_type"
  done
  printf 'COMMIT;\n'
} | docker compose --env-file "$root/.env.manual" -f "$root/compose.manual.yaml" \
  -p auction-manual exec -T mysql sh -c \
  'MYSQL_PWD="$MYSQL_PASSWORD" exec mysql -u "$MYSQL_USER" "$MYSQL_DATABASE"'

echo "Sample auctions and images added."
