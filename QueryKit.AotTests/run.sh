#!/usr/bin/env bash
# run.sh [framework]  Publishes this app with Native AOT. It fails on a trim or AOT warning, on a wrong operator, and when the native
# app prints other results than the same app on the JIT, or has the code that only a JIT can use.
set -euo pipefail
cd "$(dirname "$0")"
framework=${1:-net10.0}
out=$(mktemp -d)
trap 'rm -rf "$out"' EXIT

dotnet run -c Release -f "$framework" > "$out/jit.txt" || { grep FAIL "$out/jit.txt" || cat "$out/jit.txt"; exit 1; }
# The native compiler gives its warnings only when it runs, so no earlier output may be left.
rm -rf "obj/Release/$framework"/*/native
# -m:1 because a parallel publish failed with CS0006
dotnet publish -c Release -f "$framework" -p:Aot=true -p:IlcGenerateMapFile=true -m:1 --use-current-runtime --nologo -o "$out/app" > "$out/publish.log" 2>&1 \
    || { grep -E '(error|warning) [A-Z]+[0-9]+' "$out/publish.log" | sort -u | head -40; exit 1; }
if grep -E 'warning [A-Z]+[0-9]+' "$out/publish.log" | sort -u; then exit 1; fi

"$out/app/QueryKit.AotTests" > "$out/aot.txt" || { grep FAIL "$out/aot.txt" || tail -20 "$out/aot.txt"; exit 1; }
diff "$out/jit.txt" "$out/aot.txt"
map=$(find "obj/Release/$framework" -path '*/native/*' -name '*.map.xml')
grep -q StepBuilder "$map" || { echo "$map does not name the code of the app"; exit 1; }
if grep -m1 CompiledBuilder "$map"; then echo "The native app has the code that compiles a filter"; exit 1; fi
echo "$framework: 0 warnings, $(wc -l < "$out/aot.txt" | tr -d ' ') lines are the same on the JIT and in the native app"
tail -1 "$out/aot.txt"
