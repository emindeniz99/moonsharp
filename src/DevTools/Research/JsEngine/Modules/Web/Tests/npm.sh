#!/usr/bin/env bash
# npm.sh: do packages of npm that ask for the web work with the parts? Ten of them, by version and hash, in one bundle with npm.js, against the server of web-tests. They are kept in
# ~/.cache/javascript-packages and never committed. PACKAGES_ONLY=1 makes the bundle, whose path is the last line.
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"; cache="${JS_PACKAGES:-$HOME/.cache/javascript-packages}"; work="$(mktemp -d)"; trap 'rm -rf "$work"' EXIT
get() { # NAME VERSION SHA512
  local to="$cache/$1@$2"
  if [ ! -d "$to" ]; then
    mkdir -p "$to.new"; curl -fsSL -m 120 -o "$to.tgz" "https://registry.npmjs.org/$1/-/${1##*/}-$2.tgz"
    [ "$(openssl dgst -sha512 -binary "$to.tgz" | base64 -w0)" = "$3" ] || { echo "$1 $2 has another hash" >&2; exit 1; }
    tar -xzf "$to.tgz" -C "$to.new" --strip-components=1; mv "$to.new" "$to"
  fi
  mkdir -p "$(dirname "$work/node_modules/$1")"; ln -s "$to" "$work/node_modules/$1"
}
get ky 2.3.0 'xHHet508jUmMN2J7v50YZLirF6+exNSm9EfBWZ3mDyO3bEhV6c77AWKws51SX7VIElm8UHU5TvDZCQ3mTnScIw=='
get axios 1.23.0 'S/cGPf+AbgUwF3JU0/oGMEcYCKIcO7srHhHN+Y72g1cP/3pk/S0a7jF8plEXjc+d4QxmTshmK3m7tvSYnEYuCQ=='
get uuid 14.0.3 'Sc5u1VVln93y1Xnz4R+CunOZc7R9LUcTmhj7Rc7Eg3HVcf7rVn2FOoa812fe0W8p3jD7xeoGSYbfqCGGH2B6xw=='
get nanoid 6.0.2 'hIvVOb9Qr1p/9CNNLOe0OlWvgx/ziTsVwKN/GDSsuArN2K0wDiafP3s0SWmsm7o2BdnyS8Z9Z64NFBUbn6ziBg=='
get jwt-decode 4.0.0 '+KJGIyHgkGuIq3IEBNftfhW/LfWhXUIY6OmyVWjliu5KH1y0fw7VQ8YndE2O4qZdMSd9SqbnC8GOcZEy0Om7sA=='
get openapi-fetch 0.17.0 'PsbZR1wAPcG91eEthKhN+Zn92FMHxv+/faECIwjXdxfTODGSGegYv0sc1Olz+HYPvKOuoXfp+0pA2XVt2cI0Ig=='
get wretch 3.1.3 'LrTsFZzqnQnhwMwMS0kgGAXidB/qCngDvYgRjSfqe3WluudDKrTDxtC3DDgpu/c/w3GSscrMAHfOCvGmz7emvg=='
get reconnecting-websocket 4.4.0 'D2E33ceRPga0NvTDhJmphEgJ7FUYF0v4lr1ki0csq06OdlxKfugGzN0dSkxM/NfqCxYELK4KcaTOUOjTV6Dcng=='
get partysocket 1.3.0 '1zToNyolZFK/7nuAw/K2bZrNzFqaZyRoCEkS+9vG6WSC5ikrN6qWRe96q6ImU51uptz2r+dAwSkwhJVdQi4LiA=='
get js-base64 3.9.11 '5reCJYPiIOJl+K3uUO/++s/Rylw+aoMSHur11GZ2vN85gJ0/gYyNxUU6Zi6oKABmrmvJTwpme3Z8pCGLcOVu9A=='
get @esbuild/linux-x64 0.28.2 '4xTZr1FUmSoQW4XIWmit3tzQrUTZM+N3P0XV8xROKYF50XfI7xeO90+1bZvNwxIufQ9hDQVRJH5YhgPVF8A/HQ=='
cp "$here/npm.js" "$work/"; bundle="$cache/web-bundle.js"
"$work/node_modules/@esbuild/linux-x64/bin/esbuild" "$work/npm.js" --bundle --platform=browser --format=iife --global-name=bundle --footer:js="bundle.default" --target=es2022 --log-level=error --outfile="$bundle" --allow-overwrite --preserve-symlinks
[ -z "${PACKAGES_ONLY:-}" ] || { echo "$bundle"; exit; }
dotnet build "$here/Tests.csproj" -c Release -nologo -v q -clp:"ErrorsOnly;NoSummary" -o "$work/out"
timeout 100 dotnet "$work/out/web-tests.dll" network "$bundle"
