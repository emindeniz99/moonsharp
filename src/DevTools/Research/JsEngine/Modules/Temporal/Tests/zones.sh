#!/usr/bin/env bash
# zones.sh NODE: the time zones with a name, from zones.txt of ../../Zones/Tool/zones.sh. 1. The offsets at 1,000 random times from 1840 to 2248 in each zone are those that Python
# reads from the files that zones.txt is made of. 2. TimeZoneInfo with these files says the same from 1972 to 2037, but for Monrovia, whose offset had seconds until January 1972. 3. NODE has the
# same changes from 1800 to 2400, but for the zones that its version of the database has otherwise. Build Tests.csproj first.
set -uo pipefail
here="$(cd "$(dirname "$0")" && pwd)"; node="$1"; file="$("$here/../../Zones/Tool/zones.sh")"; folder="$(dirname "$file")/compiled"; tmp="$(mktemp -d)"; trap 'rm -rf "$tmp"' EXIT; bad=0
"$node" -e "Temporal.Now" || { echo "$node has no Temporal"; exit 2; }
script() { python3 -I "$here/zones.py" names "$folder"; echo "const FROM = '$1', TO = $2, COUNT = $3;"; cat "$here/zones.js"; }
ours() { dotnet "$here/bin/Release/net10.0/temporal-tests.dll" run "$@"; }
names() { diff "$1" "$2" | grep '^[<>]' | cut -d' ' -f2 | sort -u | tr '\n' ' '; }
script 1800 1801 1000 > "$tmp/offsets.js"; script 1972 2037 0 > "$tmp/new.js"; script 1800 2400 0 > "$tmp/all.js"
python3 -I "$here/zones.py" offsets "$folder" 1000 > "$tmp/offsets.python" & ours "$tmp/offsets.js" "$file" > "$tmp/offsets.ours" &
ours "$tmp/new.js" "$file" > "$tmp/new.file" & TZDIR="$folder" ours "$tmp/new.js" > "$tmp/new.system" &
wait
"$node" -e "console.log((0, eval)(require('fs').readFileSync('$tmp/all.js', 'utf8')))" > "$tmp/all.node" & ours "$tmp/all.js" "$file" > "$tmp/all.ours" &
wait
echo "offsets: $(wc -l < "$tmp/offsets.python") times, $(diff "$tmp/offsets.python" "$tmp/offsets.ours" | grep -c '^<') are not as in Python"; cmp -s "$tmp/offsets.python" "$tmp/offsets.ours" || bad=1
other="$(names "$tmp/new.file" "$tmp/new.system")"; echo "TimeZoneInfo, 1972 to 2037: $(wc -l < "$tmp/new.file") zones, other: ${other:-none}"; [ "$other" = "Africa/Monrovia " ] || bad=1
grep -h "the other way" "$tmp/new.file" "$tmp/new.system" "$tmp/all.ours" | cut -c1-200 && bad=1
other="$(names "$tmp/all.node" "$tmp/all.ours")"; tz="$("$node" -p process.versions.tz)"; echo "Node ($tz), 1800 to 2400: $(wc -l < "$tmp/all.node") zones, $(wc -w <<< "$other") other: $(cut -c1-300 <<< "$other")"
# 2026f changed Cuba from 2026 on and Brazil in 1965 and 1966, in 23 zones with their other names.
[ "$tz" != 2026e ] || [ "$(wc -w <<< "$other")" = 23 ] || bad=1
exit $bad
