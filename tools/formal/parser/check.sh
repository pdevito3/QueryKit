#!/usr/bin/env bash
# check.sh                      each scope of Scopes.cs: first in the counted build, which can stop a reading that does not end, then in the real build
# check.sh <build> [scope]      only the build "counted" or "real", and only one scope
set -euo pipefail
cd "$(dirname "$0")"

run() { # <counted|real> [arguments of the program]
    # tools/Directory.Build.targets references the source tree for each side that is not v1
    dotnet build ParserCheck.csproj -c Release -p:Side="$1" --nologo -v q '-clp:ErrorsOnly;NoSummary'
    dotnet "bin/$1/Release/net10.0/QueryKit.ParserCheck.dll" "${@:2}"
}

case ${1:-} in
    '') run counted; run real ;;
    *) run "$@" ;;
esac
