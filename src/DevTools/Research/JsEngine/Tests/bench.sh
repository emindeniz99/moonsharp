#!/usr/bin/env bash
# bench.sh ROUNDS NAME=PROGRAM...: the nine games and more.js, a process of each program in a new order each round, on core ${CPU:-1}. Prints the best of the
# processes, 12 repetitions each, and the ratio to the first name. Name one program twice to see the noise. FILES="games.js" for fewer.
# The best and not the median: a shared machine can be a tenth slower for seconds at a time. So many short rounds: 30 or more.
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"; rounds=$1; shift; tmp="$(mktemp -d)"; trap 'rm -rf "$tmp"' EXIT
export DOTNET_TieredCompilation=0 DOTNET_gcConcurrent=0
for file in ${FILES:-games.js more.js}; do
  path="$here/$file"; [ "$file" = games.js ] && path="$here/../../VmLoops/games.js"
  for round in $(seq "$rounds"); do shuf -e "$@" | while read -r one; do
    # shellcheck disable=SC2086 # a program with its arguments
    taskset -c "${CPU:-1}" ${one#*=} games "$path" 12 0.3 > "$tmp/$file.${one%%=*}.$round" < /dev/null
  done; done
  python3 - "$tmp/$file" "${@%%=*}" <<'P'
import glob, math, sys
names, R = sys.argv[2:], {}
for c in names:
    R[c] = {}
    for f in glob.glob('%s.%s.*' % (sys.argv[1], c)):
        for l in open(f):
            n, best = l.split('\t')[:2]; R[c].setdefault(n, []).append(float(best))
first = R[names[0]]; m = min
print('%-16s' % '' + ''.join('%18s' % c for c in names))
for n in first: print('%-16s' % n + ''.join('%11.1f (%.2f)' % (m(R[c][n]), m(R[c][n]) / m(first[n])) for c in names))
print('%-16s' % 'mean' + ''.join('%18.3f' % math.exp(sum(math.log(m(R[c][n]) / m(first[n])) for n in first) / len(first)) for c in names))
P
done
