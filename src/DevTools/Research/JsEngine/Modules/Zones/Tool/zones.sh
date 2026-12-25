#!/usr/bin/env bash
# zones.sh [FROM]: writes zones.txt with all time zones of a pinned release of IANA's database, which is in the public domain, and says where: in ~/.cache/javascript-zones, with the
# compiled files of the zones beside it in compiled/, which the tests compare with. FROM: only the changes since that year. Needs zic, which is in tzdata or libc-bin of a Linux.
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"; version=2026f; sha=01b4a91cec5167ed48c11e8ab78f2048cead78ce94b0cafcad0ae8c5a3044d3d; from="${1:-0}"
to="${JS_ZONES:-$HOME/.cache/javascript-zones}/$version"; mkdir -p "$to/source"
if [ ! -d "$to/compiled" ]; then
  curl -fsSL -m 120 -o "$to/tzdata.tar.gz" "https://data.iana.org/time-zones/releases/tzdata$version.tar.gz"
  echo "$sha  $to/tzdata.tar.gz" | sha256sum -c --quiet
  tar -xzf "$to/tzdata.tar.gz" -C "$to/source"; mkdir -p "$to/compiling"
  # The main form, which ICU and so Node have too: zones that agree since 1970 are one. Without `factory`, a zone for machines that nobody has set up.
  # "fat" files have each change until 2037. With the short ones a zic of 2024 loses that Ojinaga went to winter time a month before its new rule began, in 2022.
  (cd "$to/source" && zic -b fat -d "$to/compiling" africa antarctica asia australasia europe northamerica southamerica etcetera backward)
  mv "$to/compiling" "$to/compiled"
fi
out="$to/zones$([ "$from" = 0 ] || echo "-$from").txt"
python3 -I "$here/zones.py" "$to/source" "$to/compiled" "$version" "$from" > "$out"; echo "$out"
