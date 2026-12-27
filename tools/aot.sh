#!/usr/bin/env bash
# aot.sh [working|v1]  Runs the smoke app on the JIT, to prove its expected results, and then as a Native AOT binary.
# The exit code is the exit code of the native binary.
set -euo pipefail
cd "$(dirname "$0")"
side=${1:-working}
out=${QK_RESULTS:-$PWD/results}
mkdir -p "$out"

echo "JIT, $side"
dotnet run --project AotSmoke -c Release -p:Side="$side"

echo "Native AOT, $side"
# -m:1 because a parallel publish failed with CS0006
dotnet publish AotSmoke -c Release -p:Side="$side" -p:Aot=true -m:1 --use-current-runtime --nologo > "$out/aot-$side.log" 2>&1 \
    || { grep -E 'error' "$out/aot-$side.log" | sort -u | head -20; exit 1; }
echo "trim and AOT warnings: $({ grep -E 'warning IL[0-9]+' "$out/aot-$side.log" || true; } | sort -u | wc -l | tr -d ' ')"
binary=$(find "AotSmoke/bin/$side/Release/net10.0" -path '*/publish/AotSmoke' -type f)
"$binary"
