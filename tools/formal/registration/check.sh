#!/usr/bin/env bash
# check.sh             checks the model with TLC in each scope, which is one .cfg file
# check.sh <scope>     only one scope. bin/ then holds Registration.tla with its translation, and the output of TLC
set -euo pipefail
cd "$(dirname "$0")"

# The pinned tools. Without Docker, any Java from version 11 does, because the number of states does not depend on it.
version=1.7.4
checksum=936a262061c914694dfd669a543be24573c45d5aa0ff20a8b96b23d01e050e88
image=eclipse-temurin:21-jre@sha256:29a28010cbba870b62ada5c495c258393aef8476c9ba886059de4901024bbd6b
cache=${XDG_CACHE_HOME:-$HOME/.cache}/querykit-formal
jar=$cache/tla2tools-$version.jar

is_pinned() { [ -f "$1" ] && [ "$( (sha256sum "$1" 2> /dev/null || shasum -a 256 "$1") | cut -d ' ' -f 1)" = "$checksum" ]; }

if ! is_pinned "$jar"; then
    mkdir -p "$cache"
    download=$(mktemp "$cache/download.XXXXXX")
    curl -fsSL --retry 3 -o "$download" "https://github.com/tlaplus/tlaplus/releases/download/v$version/tla2tools.jar"
    is_pinned "$download" || { rm "$download"; echo "FAIL: the download of tla2tools.jar $version does not have the pinned checksum" >&2; exit 1; }
    mv "$download" "$jar"
fi

rm -rf bin
mkdir bin
cp ./*.cfg Registration.tla bin/

if docker info > /dev/null 2>&1; then
    java="Java from $image"
    tla() { # <class of tla2tools.jar> [arguments], in the folder bin
        docker run --rm --user "$(id -u):$(id -g)" -v "$PWD/bin:/bin-of-check" -v "$jar:/tla2tools.jar:ro" -w /bin-of-check "$image" \
            java -Xmx3g -XX:+UseParallelGC -cp /tla2tools.jar "$@"
    }
elif java -version > /dev/null 2>&1; then
    java=$(java -version 2>&1 | head -1)
    tla() { (cd bin && java -Xmx3g -XX:+UseParallelGC -cp "$jar" "$@"); }
else
    echo "FAIL: this check needs Docker or Java" >&2
    exit 1
fi

check() { # <scope>
    local expected states depth
    expected=$(sed -n 's/^\\\* Expect: //p' "$1.cfg")
    echo "scope $1: $(sed -n '1s/^\\\* //p' "$1.cfg")"
    if ! tla tlc2.TLC -workers 4 -fp 0 -metadir states -config "$1.cfg" Registration.tla > "bin/$1.out" 2>&1; then
        # The property, and then each step with the place of each thread after it. An error of the model itself has no steps.
        sed -nE 's/^Error: Invariant (.*) is violated.*/FAIL \1/p; s/^Error: (Temporal|Deadlock)(.*)/FAIL EveryOperationEnds: \1\2/p' "bin/$1.out"
        grep -q '^State 1:' "bin/$1.out" || tail -30 "bin/$1.out"
        sed -nE 's/^State ([0-9]+): <?([A-Za-z_]+).*/\1 \2/p; s/^(Back to state.*)/\1/p; s/^.. pc = <<(.*)>>/\1/p' "bin/$1.out" \
            | awk '/^[0-9]+ /{ step = $1 " " $2; if ($2 == "Stuttering") print "  " step; next } /^Back/{ print "  " $0; next } { gsub(/"/, ""); printf "  %-34s then the threads are at %s\n", step, $0 }'
        return 1
    fi
    states=$(sed -nE 's/.* ([0-9]+) distinct states found, 0 states left on queue\./\1/p' "bin/$1.out")
    depth=$(sed -n 's/^The depth of the complete state graph search is \(.*\)\.$/\1/p' "bin/$1.out")
    echo "    ${states:-no} distinct states, depth ${depth:-unknown}"
    [ "$states" = "$expected" ] || { echo "FAIL: scope $1 expects $expected states"; return 1; }
}

echo "TLC $version, $java"
tla pcal.trans -nocfg Registration.tla > bin/translation.out || { cat bin/translation.out; exit 1; }
red=0
for scope in ${1:-$(basename -s .cfg ./*.cfg)}; do
    check "$scope" || red=1
done
[ $red -eq 0 ] && echo PASS || echo FAIL
exit $red
