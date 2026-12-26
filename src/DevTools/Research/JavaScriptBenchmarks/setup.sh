#!/usr/bin/env bash
# setup.sh: Octane and JetStream 3 by commit into the folder JS_BENCHMARKS (default ~/.cache/javascript-benchmarks), never into the repository, and what the engines need of them there.
# No build script of theirs runs. Needs git, node and about 250 MB.
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"; work="${JS_BENCHMARKS:-$HOME/.cache/javascript-benchmarks}"; mkdir -p "$work"; cd "$work"
get() { # folder, repository, commit, paths
  local name=$1 url=https://github.com/$2.git commit=$3; shift 3
  [ "$(git -C "$name" rev-parse -q --verify HEAD 2> /dev/null)" = "$commit" ] && return
  [ -e "$name/.git" ] || git init -q "$name"
  git -C "$name" config remote.origin.url "$url"; git -C "$name" config remote.origin.promisor true; git -C "$name" config remote.origin.partialclonefilter blob:none
  if [ $# -gt 0 ]; then git -C "$name" sparse-checkout set --no-cone "$@"; fi
  git -C "$name" fetch -q --depth 1 --filter=blob:none origin "$commit"; git -C "$name" checkout -q --detach "$commit"
}
get octane chromium/octane 570ad1ccfe86e3eecba0636c8f932ac08edec517
get jetstream WebKit/JetStream 3ed0cccc7602113e29229b7aba5a8c238522c03a /JetStreamDriver.js /utils/ /workloads/ '!/workloads/*wasm*/' '!/workloads/transformersjs/' '!/workloads/Dart/' '!/workloads/dotnet/' '!*.wasm'
get quickjs-ng quickjs-ng/quickjs 1be9d97be830a174ac53ff64fa3d819d264c62df # v0.19.0
node "$here/prepare.cjs" "$work" "$here"
