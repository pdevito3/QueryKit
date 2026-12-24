#!/usr/bin/env bash
# Runs the corpus through v1 and through the working tree, then compares. Exits non-zero on an unlisted difference,
# on an allowed difference that is unused, and on a corpus that lost cases.
set -euo pipefail
cd "$(dirname "$0")"
out=${QK_RESULTS:-$PWD/results}
mkdir -p "$out"
./harvest.sh

record() { # <side> <file> <test filter>
    # A harvested test can fail its own assertion, for example on EF Core SQL. The comparison reads only the recorded cases.
    QK_OUT="$out/$2" dotnet test Differential -p:Side="$1" --no-build --nologo --filter "$3" > "$out/$2.log" 2>&1 \
        || grep -q '^Failed! .*Total:' "$out/$2.log" || { tail -20 "$out/$2.log"; exit 1; }
    tail -1 "$out/$2.log"
}

for side in v1 working; do
    dotnet build Differential -p:Side=$side --nologo -v q -clp:ErrorsOnly
    record $side $side-harvest.jsonl 'FullyQualifiedName!~MatrixTests'
    QK_HARVESTED="$out/v1-harvest.jsonl" record $side $side-matrix.jsonl 'FullyQualifiedName~MatrixTests'
    grep -q "^Passed!" "$out/$side-matrix.jsonl.log" || { echo "The $side matrix lost cases"; tail -30 "$out/$side-matrix.jsonl.log"; exit 1; }
    cat "$out/$side-harvest.jsonl" "$out/$side-matrix.jsonl" > "$out/$side.jsonl"
done

dotnet run --project Compare -- "$out/v1.jsonl" "$out/working.jsonl" Differential/obj/corpus \
    Differential/expected-counts.json Differential/allowed-differences.json "$out/differences.txt"
