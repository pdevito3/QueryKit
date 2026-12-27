#!/usr/bin/env bash
# check.sh [scope]   each scope of Scopes.cs, or only one
set -euo pipefail
cd "$(dirname "$0")"

# tools/Directory.Build.targets references the source tree for each side that is not v1
dotnet build StepsCheck.csproj -c Release -p:Side=working --nologo -v q '-clp:ErrorsOnly;NoSummary'
dotnet bin/working/Release/net10.0/QueryKit.StepsCheck.dll "$@"
