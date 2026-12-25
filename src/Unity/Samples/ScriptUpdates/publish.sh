#!/usr/bin/env bash
# Makes the files of a new version, for any web server or CDN. Needs openssl, on Windows in the shell of Git.
#   bash publish.sh APP API VERSION KEY.pem FOLDER_WITH_LUA_FILES OUT
# For a key file with a password in a build step, put the password into the environment variable KEY_PASSWORD.
# Upload what is new in OUT/API, and manifest.txt last. ScriptUpdates.cs reads the format.
set -euo pipefail
lua=${LUA:-5.5} # the Lua of your app: 5.2 when it chose that
app=$1 api=$2 version=$3 key=$4 scripts=$5 out=$6/$2 body=$6/$2/body.tmp
stop() { echo "publish.sh: $1" >&2; exit 1; }

[[ -n $app && $app != my-game ]] || stop "give your game a name of its own, here and in appName, not '$app'"
last=$(sed -n 's/^version //p' "$out/manifest.txt" 2> /dev/null || true)
[[ $version =~ ^[1-9][0-9]{0,8}$ && $version -gt ${last:-0} ]] || stop "version $version is no number above ${last:-0}, the last one in $out"
# As in the app, a script is known by the name of its file, in whichever folder it is.
twice=$(find "$scripts" -type f -name '*.lua' | sed 's|.*/||' | sort | uniq -d)
[ -z "$twice" ] || stop "two files have the name $twice"
find "$scripts" -type f ! -name '*.lua' ! -name '*.meta' | sed 's/^/Not published, no .lua file: /'

# Each script has its SHA-256 as its name, so a new version never replaces a file of an old one.
mkdir -p "$out"
trap 'rm -f "$body" "$out/manifest.tmp"' EXIT
printf 'format 1\napp %s\nlua %s\napi %s\nversion %s\n' "$app" "$lua" "$api" "$version" > "$body"
find "$scripts" -type f -name '*.lua' | sort | while read -r file; do
  hash=$(openssl dgst -sha256 -r < "$file" | cut -c 1-64)
  cp "$file" "$out/$hash"
  echo "$hash ${file##*/}" >> "$body"
done

# The second line is the signature of all others.
signature=$(openssl dgst -sha256 -sign "$key" ${KEY_PASSWORD+-passin env:KEY_PASSWORD} "$body" | openssl base64 -A)
{ head -n 1 "$body"; echo "$signature"; tail -n +2 "$body"; } > "$out/manifest.tmp"
mv "$out/manifest.tmp" "$out/manifest.txt"
