#!/usr/bin/env bash
# Makes the files of a new version, for any web server or CDN. Needs openssl, on Windows in the shell of Git.
#   bash publish.sh API VERSION KEY.pem FOLDER_WITH_LUA_FILES OUT
# Upload what is new in OUT/API, and manifest.txt last. ScriptUpdates.cs reads the format.
set -euo pipefail
api=$1 version=$2 key=$3 scripts=$4 out=$5/$1
mkdir -p "$out"

# Each script has its SHA-256 as its name, so a new version never replaces a file of an old one.
{ echo "api $api"; echo "version $version"; (cd "$scripts" && openssl dgst -sha256 -r ./*.lua | sed 's|\*\./||'); } > "$out/body.tmp"
tail -n +3 "$out/body.tmp" | while read -r hash file; do cp "$scripts/$file" "$out/$hash"; done

# The first line is the signature of all that follows.
{ openssl dgst -sha256 -sign "$key" "$out/body.tmp" | openssl base64 -A; echo; cat "$out/body.tmp"; } > "$out/manifest.tmp"
mv "$out/manifest.tmp" "$out/manifest.txt"
rm "$out/body.tmp"
