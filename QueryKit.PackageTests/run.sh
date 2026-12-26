#!/usr/bin/env bash
# run.sh [sdk version ...]  Packs QueryKit, and builds and runs each consumer app with each SDK. The exit code is 1 when a check fails.
set -euo pipefail
here=$(cd "$(dirname "$0")" && pwd)
repo=$(dirname "$here")
[ $# -gt 0 ] || set -- 10.0.405 11.0.101
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
failed=0

# NuGet and MSBuild do not agree on a path with a symbolic link in it, and the temporary folder of macOS has one.
work=$(mktemp -d)
work=$(cd "$work" && pwd -P)
trap 'rm -rf "$work"' EXIT
version=0.0.0-packagetest
dotnet pack "$repo/QueryKit/QueryKit.csproj" -c Release -o "$work/feed" -p:MinVerVersionOverride=$version > "$work/pack.log" || { cat "$work/pack.log"; exit 1; }

# check <name> <expected> <actual>
check() {
    if [ "$2" == "$3" ]; then echo "ok    $1"; else
        failed=1
        printf 'FAIL  %s\n--- expected\n%s\n--- actual\n%s\n' "$1" "$2" "$3"
    fi
}

build() {
    if ! dotnet build "$1" -c Release -m:1 -nr:false -p:QueryKitVersion=$version "${@:2}" > build.log 2>&1; then
        grep -E ': error ' build.log | sed 's/ \[.*//' | sort -u
        return 1
    fi
}

# run <project> [build option ...]  Prints what the app prints, or the errors of its build. The app gets the arguments in $args.
run() {
    # shellcheck disable=SC2086
    build "$@" && dotnet run --project "$1" -c Release --no-build -- ${args:-} 2>&1 || true
}

for sdk in "$@"; do
    echo "SDK $sdk"
    apps="$work/$sdk"
    mkdir -p "$apps"
    cp -R "$here/." "$apps"
    cp "$repo/QueryKit.Generator.Tests/Probe.cs" "$repo/QueryKit.Generator.Tests/AssemblyInfo.cs" "$apps/Probe"
    cp -R "$work/feed" "$apps/feed"
    cd "$apps"
    printf '{ "sdk": { "version": "%s", "rollForward": "disable" } }\n' "$sdk" > global.json
    check "the SDK is $sdk" "$sdk" "$(dotnet --version)"
    build Probe

    orders=$'1\nTotal > 5 -> 1'
    check "an app that references the package" "$orders" "$(run Direct)"
    check "an app that references a project" "$orders" "$(run ThroughProject)"
    check "an app that calls the internal code of a project" $'1\n1\nTotal > 5 -> 1\nTotal > 5 -> 1' "$(run Friend)"
    dotnet pack Library -c Release -m:1 -nr:false -o feed -p:QueryKitVersion=$version > pack.log || { cat pack.log; exit 1; }
    check "an app that references a package" "$orders" "$(run ThroughPackage)"

    build Razor/App > /dev/null || true
    check "the reports of a Razor app" \
        $'Grid.razor(1): error QK007 App.Order\nGrid_razor.g.cs(67): warning QK008 App.Line\nProgram.cs(38): warning QK009 App.Ticket' \
        "$(grep -oE '[A-Za-z_.]+\.(razor|cs)\([0-9,]+\): (error|warning) QK[0-9]+: .*' build.log \
            | sed -E "s/^([^(]+\([0-9]+)[^)]*(\): [a-z]+ QK[0-9]+): [^']*'([^']*Weight' of ')?([^']+)'.*/\1\2 \4/" | LC_ALL=C sort -u)"
    check "a Razor app after the repair" \
        $'<p>orders 1</p>\n<p>invoices 1</p>\n<p>lines 1</p>\ntickets 1\nSize == 3 -> 1\nId == 1 -> 1\nId == 1 -> 1\nId == 1 -> 1' \
        "$(run Razor/App -p:Repaired=true)"

    shop=$'Total > 5 -> 1\nVersion == 3 -> 1\nStatus == Paid -> 1\nSite.HostNameType == Dns -> 1\nEmail == "a@shop.example" -> 1\nlevel == High -> 1'
    check "an app whose types and filters are in several projects" "$shop" "$(run Shop/Web)"
    check "a type that only a method body of a project names" "QueryKitMetadataException Shop.internal.Models.Order" \
        "$(run Shop/Web -p:HiddenUse=true | sed -nE "s/^Unhandled exception\..*\.(QueryKitMetadataException): .*'([A-Za-z.]+)'\. .*/\1 \2/p")"
    check "the same app after the repair" "$shop" "$(run Shop/Web -p:HiddenUse=true -p:Repaired=true)"
    build Shop/Web -p:HideKernel=compile -p:TreatWarningsAsErrors=false || true
    check "the reports of an app that lacks a reference" \
        $'warning QK002 Add a reference to \'Kernel\'.\nwarning QK011 Add a reference to \'Kernel\'.' \
        "$(sed -nE 's/.*((warning|error) [A-Z]+[0-9]+):.* (Add a reference[^[]*\.).*/\1 \3/p' build.log | sort -u)"

    check "an F# app that loads the C# project" $'1\nTotal > 5 -> 1\nSize == Large -> 1' "$(run FSharp/App)"
    check "an F# app that does not" "QueryKitMetadataException Domain.Invoice" \
        "$(args=no run FSharp/App | sed -nE "s/^Unhandled exception\..*\.(QueryKitMetadataException): .*'(Domain\.Invoice)'.*/\1 \2/p")"
done
exit $failed
