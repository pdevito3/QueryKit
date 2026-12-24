#!/usr/bin/env bash
# bench.sh cpu [rounds]        CPU time per thread and bytes, for a loaded machine. The rounds alternate between the sides.
# bench.sh full [BDN options]  BenchmarkDotNet, for example: bench.sh full --short --filter '*StringToExpression*'
set -euo pipefail
cd "$(dirname "$0")"
out=${QK_RESULTS:-$PWD/results}
mkdir -p "$out"

case ${1:-} in
    cpu)
        for side in v1 working; do
            dotnet build Benchmarks -c Release -p:Side=$side --nologo -v q -clp:ErrorsOnly
        done
        : > "$out/cpu.tsv"
        for ((round = 1; round <= ${2:-5}; round++)); do
            for side in v1 working; do
                dotnet "Benchmarks/bin/$side/Release/net10.0/Benchmarks.dll" cpu $side >> "$out/cpu.tsv"
            done
        done
        dotnet Benchmarks/bin/working/Release/net10.0/Benchmarks.dll report "$out/cpu.tsv"
        ;;
    full)
        shift
        [[ "$*" == *--filter* ]] || set -- "$@" --filter '*'
        dotnet run --project Benchmarks -c Release -- --artifacts "$out/BenchmarkDotNet" "$@"
        ;;
    *)
        sed -n '2,3p' "$0"
        exit 2
        ;;
esac
