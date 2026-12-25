#!/bin/bash
# setup.sh [--test262] [folder]: downloads the pinned commits of test262, QuickJS-ng and Jint into the folder (default ~/.cache/javascript-conformance),
# never into the repository, and compiles QuickJS-ng with bench.c. No build script of theirs runs. Needs git, cc and about 650 MB.
only=; [ "${1:-}" = --test262 ] && { only=1; shift; } # test262 alone, for our engine
set -euo pipefail
here=$(cd "$(dirname "$0")" && pwd); work=${1:-${JS_CONFORMANCE:-$HOME/.cache/javascript-conformance}}; mkdir -p "$work"; cd "$work"

get() { # folder, repository, commit
	[ "$(git -C "$1" rev-parse HEAD 2> /dev/null)" = "$3" ] && return
	[ -e "$1/.git" ] || git init -q "$1"
	GIT_LFS_SKIP_SMUDGE=1 git -C "$1" fetch -q --depth 1 "https://github.com/$2.git" "$3"
	git -C "$1" checkout -q --detach "$3"
}

get test262 tc39/test262 e4fbf57745c6aae3d1f12f181ecef78b1665d812            # what QuickJS-ng 0.19.0 is tested with
[ -z "$only" ] || exit 0
get test262-jint tc39/test262 3655e7464de3d52643ecddd4b5f9f4f3e7f62398       # what Jint 4.18.2 is tested with
get quickjs-ng quickjs-ng/quickjs 1be9d97be830a174ac53ff64fa3d819d264c62df   # v0.19.0
get jint sebastienros/jint 3670c1bdad156f150bee7f1b397c6e02a1927e70          # v4.18.2: its list, and two providers for Intl and Temporal

if [ ! -e libquickjs-bench.so ] || [ "$here/quickjs/bench.c" -nt libquickjs-bench.so ]; then
	(cd quickjs-ng && "${CC:-cc}" -O2 -std=gnu11 -D_GNU_SOURCE -DQUICKJS_NG_BUILD -w -fPIC -shared -I. -o ../libquickjs-bench.so "$here/quickjs/bench.c" \
		quickjs.c libregexp.c libunicode.c dtoa.c quickjs-libc.c -lm -lpthread -ldl)
fi
echo "$work"
