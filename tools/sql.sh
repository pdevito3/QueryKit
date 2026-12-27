#!/usr/bin/env bash
# Runs the corpus on PostgreSQL through v1 and through the working tree, then compares the SQL, its parameters, and the rows.
# It also compares how many queries EF Core compiles for two filters that differ only in values.
# Usage: ./sql.sh [folder with v1-harvest.jsonl]
set -euo pipefail
cd "$(dirname "$0")"
export TZ=UTC # v1 reads a date with no offset in the time zone of the machine
v1=$(cd "${1:-results}" && pwd)
out=${QK_RESULTS:-$PWD/results}
mkdir -p "$out"
./harvest.sh

db=querykit-sql-check-$$
docker run --detach --rm --name "$db" --env POSTGRES_PASSWORD=postgres --publish 127.0.0.1::5432 postgres:15.1 > /dev/null
trap 'docker stop "$db" > /dev/null' EXIT
# The image starts the server one time to set it up, without TCP, so ask over TCP
until docker exec "$db" pg_isready --quiet --host 127.0.0.1; do sleep 1; done
port=$(docker port "$db" 5432/tcp)
export QK_DB="Host=127.0.0.1;Port=${port##*:};Database=querykit;Username=postgres;Password=postgres"

for side in v1 working; do
    dotnet build SqlCheck -p:Side=$side --nologo -v q -clp:ErrorsOnly
    # A harvested test can fail its own assertion, because it does not see the rows of the database
    QK_OUT="$out/sql-$side.jsonl" QK_HARVESTED="$v1/v1-harvest.jsonl" \
        dotnet test SqlCheck -p:Side=$side --no-build --nologo > "$out/sql-$side.log" 2>&1 || grep -q '^Failed! .*Total:' "$out/sql-$side.log"
    tail -1 "$out/sql-$side.log"
done

dotnet run --project Compare -- "$out/sql-v1.jsonl" "$out/sql-working.jsonl" Differential/obj/corpus \
    SqlCheck/expected-counts.json SqlCheck/allowed-differences.json "$out/sql-differences.txt"
