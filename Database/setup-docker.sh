#!/usr/bin/env bash
set -euo pipefail

if [[ $# -lt 1 || $# -gt 2 ]]; then
  echo "Usage: bash Database/setup-docker.sh CONTAINER [SELLER_ID]" >&2
  exit 1
fi

container=$1
seller_id=${2:-}
if [[ -n $seller_id && ! $seller_id =~ ^[1-9][0-9]*$ ]]; then
  echo "SELLER_ID must be a positive integer." >&2
  exit 1
fi

script_dir=$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)

if ! docker inspect --format '{{.State.Running}}' "$container" | grep -qx true; then
  echo "Container '$container' is not running or could not be inspected." >&2
  exit 1
fi

read -r -s -p "MySQL root password for $container: " MYSQL_PWD
echo
export MYSQL_PWD
trap 'unset MYSQL_PWD' EXIT

docker exec -i -e MYSQL_PWD "$container" mysql --user=root < "$script_dir/car-auctions.sql"
echo "Schema script completed for simple_car_auctions."

if [[ -n $seller_id ]]; then
  seller_count=$(docker exec -e MYSQL_PWD "$container" mysql --user=root \
    --database=simple_car_auctions --batch --skip-column-names \
    --execute="SELECT COUNT(*) FROM users WHERE id = $seller_id;")
  if [[ $seller_count != 1 ]]; then
    echo "Seller ID $seller_id does not exist in simple_car_auctions.users." >&2
    exit 1
  fi

  echo "This will add 11 sample auctions; running it again adds duplicates."
  read -r -p "Add sample auctions for seller $seller_id? [y/N] " confirm
  if [[ $confirm != y && $confirm != Y ]]; then
    echo "Sample data not added."
    exit 0
  fi

  {
    printf 'SET @sample_seller_id = %s;\n' "$seller_id"
    cat "$script_dir/car-test-data.sql"
  } | docker exec -i -e MYSQL_PWD "$container" mysql --user=root \
    --database=simple_car_auctions
  echo "Sample auctions added."
fi
