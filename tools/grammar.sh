#!/usr/bin/env bash
# Runs each text of the corpus through the v2 reader and compares it with the v1 results that diff.sh recorded.
# Exits non-zero when the two disagree about what is a filter or a sort, and when a case is missing.
# Usage: ./grammar.sh [folder with v1.jsonl and v1-harvest.jsonl]
set -euo pipefail
cd "$(dirname "$0")"
v1=$(cd "${1:-results}" && pwd)
out=${QK_RESULTS:-$PWD/results}
mkdir -p "$out"
./harvest.sh

dotnet build GrammarCheck --nologo -v q -clp:ErrorsOnly
# A harvested test can fail its own assertion, for example on EF Core SQL. The count below shows a lost case.
QK_OUT="$out/grammar.tsv" QK_V1="$v1/v1.jsonl" QK_HARVESTED="$v1/v1-harvest.jsonl" \
    dotnet test GrammarCheck --no-build --nologo > "$out/grammar.log" 2>&1 || true
tail -1 "$out/grammar.log"

cut -f1-3 "$out/grammar.tsv" | sort | uniq -c
# One harvested test parses inside a parse. diff.sh runs v1 two times for each case, so it recorded that inner text one more time.
expected=$(($(wc -l < "$v1/v1.jsonl") - 1)) actual=$(wc -l < "$out/grammar.tsv") disagree=$(grep -c "DISAGREES" "$out/grammar.tsv" || true)
echo "$((actual)) of $expected cases, $disagree disagree"
[ "$actual" -eq "$expected" ] && [ "$disagree" -eq 0 ]
