#!/usr/bin/env bash
# Runs the exhaustive checks of QueryKit. Each folder in tools/formal is one target, with a check.sh and its mutations.
# .agents/skills/querykit-formal-checks/SKILL.md tells what they prove and what to do when one is red.
#
#   formal.sh                    the guard, then the full check of each target
#   formal.sh guard              only the guard: did covered code change after someone last confirmed the check?
#   formal.sh check [target]     only the full checks
#   formal.sh mutate [target]    breaks the code in a temporary copy, one patch at a time. Each patch must turn the check red
#   formal.sh confirm <target>   runs the full check, then records the covered files and the commit
set -euo pipefail
root=$(cd "$(dirname "$0")/.." && pwd)
cd "$root"
records=.agents/skills/querykit-formal-checks/coverage

targets() { # [target]
    if [ -n "${1:-}" ]; then
        [ -f "tools/formal/$1/check.sh" ] || { echo "There is no target '$1' in tools/formal" >&2; exit 1; }
        echo "$1"
    else
        for script in tools/formal/*/check.sh; do basename "$(dirname "$script")"; done
    fi
}

covers() { sed -n 's/^covers //p' "$records/$1.txt"; } # <target>

existing() { # git also lists a tracked file that is deleted on disk
    while IFS= read -r file; do [ ! -e "$file" ] || echo "$file"; done
}

hashes() { # <target>: "<git blob hash> <path>" for each covered file as it is on disk
    local files
    # The patterns go to git, not to the shell
    set -f
    files=$(git ls-files --cached --others --exclude-standard --deduplicate -- $(covers "$1") | existing)
    set +f
    [ -n "$files" ] || { echo "The record of $1 covers no file" >&2; return 1; }
    paste -d ' ' <(git hash-object --stdin-paths <<< "$files") - <<< "$files"
}

guard() {
    local red=0 target now
    for target in $(targets); do
        if [ ! -f "$records/$target.txt" ]; then
            echo "GUARD RED: the target $target has no record in $records"
            red=1
            continue
        fi
        now=$(hashes "$target")
        if diff <(grep -E '^[0-9a-f]{40} ' "$records/$target.txt") <(echo "$now") > /dev/null; then
            echo "guard: $target covers $(wc -l <<< "$now" | tr -d ' ') files, unchanged since $(sed -n 's/^commit //p' "$records/$target.txt")"
        else
            red=1
            echo "GUARD RED: covered code of the check '$target' changed after commit $(sed -n 's/^commit //p' "$records/$target.txt"):"
            diff <(grep -E '^[0-9a-f]{40} ' "$records/$target.txt") <(echo "$now") | sed -n 's/^[<>] [0-9a-f]* /    /p' | sort -u
            echo "Read 'When covered code changes' in .agents/skills/querykit-formal-checks/SKILL.md. Make sure that the check still"
            echo "describes the code, commit the code, and run: tools/formal.sh confirm $target"
        fi
    done
    return $red
}

check() { # [target]
    local target red=0
    for target in $(targets "${1:-}"); do
        echo "== $target"
        "tools/formal/$target/check.sh" || red=1
    done
    return $red
}

confirm() { # <target>
    local patterns
    patterns=$(covers "$1")
    set -f
    if [ -n "$(git status --porcelain -- $patterns)" ]; then
        echo "Commit the covered files first, because the record names a commit:" >&2
        git status --short -- $patterns >&2
        exit 1
    fi
    set +f
    check "$1"
    {
        grep '^#' "$records/$1.txt"
        echo "commit $(git rev-parse HEAD)"
        sed 's/^/covers /' <<< "$patterns"
        hashes "$1"
    } > "$records/$1.new"
    mv "$records/$1.new" "$records/$1.txt"
    echo "Recorded $records/$1.txt. Commit it."
}

mutate() { # [target]
    local copy target patch expected log red=0 count=0
    # The compiler finds no .editorconfig through a symbolic link, and the temporary folder of macOS has one in its path
    copy=$(mktemp -d) || return 1
    copy=$(cd "$copy" && pwd -P) || return 1
    # shellcheck disable=SC2064 # the variable is local, so it is gone when the script exits
    trap "rm -rf '$copy'" EXIT
    git ls-files --cached --others --exclude-standard | existing | tar -cf - -T - | tar -xf - -C "$copy"
    # Without a repository of its own, git apply can find another one above the copy and skip the patch
    git -C "$copy" init -q
    for target in $(targets "${1:-}"); do
        [ -n "$(ls "tools/formal/$target/mutations/"*.patch 2> /dev/null)" ] || { echo "FAIL: $target has no mutation"; red=1; }
        for patch in "tools/formal/$target/mutations/"*.patch; do
            count=$((count + 1))
            echo "== $target, $(basename "$patch" .patch): $(sed -n 's/^Breaks: //p' "$patch")"
            expected=$(sed -n 's/^Expect: //p' "$patch")
            if [ -z "$expected" ] || ! git -C "$copy" apply "$root/$patch"; then
                echo "FAIL: the patch does not apply, or has no Expect line. Write it again for the code as it is now."
                red=1
                continue
            fi
            log="$copy/mutate.log"
            if (cd "$copy" && eval "tools/formal/$target/check.sh $(sed -n 's/^Run: //p' "$patch")") > "$log" 2>&1; then
                echo "FAIL: the check stays green"
                red=1
            elif ! grep -qF -- "$expected" "$log"; then
                echo "FAIL: the check is red, but not with '$expected':"
                tail -20 "$log"
                red=1
            else
                grep -F -A 2 -m 1 -- "$expected" "$log" | sed 's/^FAIL/red as expected:/'
            fi
            git -C "$copy" apply -R "$root/$patch"
        done
    done
    [ $red -eq 0 ] && echo "PASS, $count mutations turn the check red" || echo "FAIL"
    return $red
}

# Here and not in the loops, because an exit in $(targets ...) does not end this script
[ $# -lt 2 ] || targets "$2" > /dev/null

case ${1:-} in
    '') red=0; guard || red=1; check || red=1; exit $red ;;
    guard) guard ;;
    check) check "${2:-}" ;;
    mutate) mutate "${2:-}" ;;
    confirm) confirm "${2:?Name the target, for example: formal.sh confirm parser}" ;;
    *) sed -n '2,10s/^# \{0,1\}//p' "$0" >&2; exit 1 ;;
esac
