#!/usr/bin/env bash
# check.sh [PROGRAM...]: the parts of the web against the Web Platform Tests and against Node. PROGRAM: a finished web-tests, such as ../../../Tests/il2cpp.sh makes one; default: built here.
# WPT: a checkout of github.com/web-platform-tests/wpt at the commit in wpt-commit.txt. Without it one is made in $JS_WPT_CACHE (default ~/.cache/js-wpt): 5 MB of 100,000 files.
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"; work="$(mktemp -d)"; trap 'rm -rf "$work"' EXIT; bad=0
wpt="${WPT:-${JS_WPT_CACHE:-$HOME/.cache/js-wpt}}"; commit="$(cat "$here/wpt-commit.txt")"
if [ -z "${WPT:-}" ] && [ ! -d "$wpt/.git" ]; then
  git init -q "$wpt"; git -C "$wpt" remote add origin https://github.com/web-platform-tests/wpt
  git -C "$wpt" sparse-checkout set --no-cone $(grep -v '^#' "$here/wpt-folders.txt")
  git -C "$wpt" fetch -q --depth 1 --filter=blob:none origin "$commit"; git -C "$wpt" checkout -q FETCH_HEAD
fi
[ "$(git -C "$wpt" rev-parse HEAD)" = "$commit" ] || echo "the tests are not those of $commit"
if [ $# = 0 ]; then
  dotnet build "$here/Tests.csproj" -c Release -nologo -v q -clp:"ErrorsOnly;NoSummary" -o "$work/out"
  set -- dotnet "$work/out/web-tests.dll"
  timeout 600 "$@" host || bad=1
  timeout 600 "$@" network || bad=1
else
  export JOBS="${JOBS:-1}" # in IL2CPP one engine waits for the collector of all, longer than the limits of the hostile scripts
fi
export WEB_PARTS="$work/parts"; mkdir "$work/parts"; cp "$here"/../*.js "$here/harness.js" "$here/hostile.js" "$work/parts/"
timeout 600 "$@" hostile "${FROM:-1}" "${SCRIPTS:-500}" || bad=1 # SCRIPTS=0 in an emulator, which is too slow for the limits
against_node() { # SCRIPT
  timeout 600 "${program[@]}" run "$here/$1.js" > "$work/here.txt" || true
  node -e "Promise.resolve(require('vm').runInThisContext(require('fs').readFileSync('$here/$1.js', 'utf8'))).then(v => { require('fs').writeFileSync('$work/node.txt', v + '\n'); process.exit(); })"
  if cmp -s "$work/here.txt" "$work/node.txt"; then echo "$1.js: $(wc -l < "$work/node.txt") lines as in Node"; else diff "$work/here.txt" "$work/node.txt" | head -6; bad=1; fi
}
program=("$@")
timeout 2000 "$@" wpt "$wpt" "$here/tests.txt" || bad=1
for script in parts encoding urls clone; do against_node $script; done
echo "The same in JavaScript, without the C# of the encoding and DOMException:"
export WEB_IN_JAVASCRIPT=1
for part in encoding/ es-exceptions/; do timeout 600 "$@" wpt "$wpt" "$here/tests.txt" --only $part || bad=1; done
against_node encoding
[ $bad = 0 ] && echo WEB_TESTS_PASS || { echo WEB_TESTS_FAIL; exit 1; }
