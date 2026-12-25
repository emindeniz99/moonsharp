#!/usr/bin/env bash
# npm.sh OUT: the libraries of the tests, from npm by version and hash, each as one short text as a game would ship it: OUT/temporal.js (temporal-polyfill) and OUT/intl.js (FormatJS with
# English and Turkish). They are kept in ~/.cache/javascript-packages and never committed: all have the MIT licence, whose notice a game that ships one has to show.
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"; mkdir -p "$1"; out="$(cd "$1" && pwd)"; cache="${JS_PACKAGES:-$HOME/.cache/javascript-packages}"
get() { # NAME VERSION SHA512
  local to="$cache/$1@$2"; [ ! -d "$to" ] || return 0
  mkdir -p "$to.new"; curl -fsSL -m 120 -o "$to.tgz" "https://registry.npmjs.org/$1/-/${1##*/}-$2.tgz"
  [ "$(openssl dgst -sha512 -binary "$to.tgz" | base64 -w0)" = "$3" ] || { echo "$1 $2 has another hash" >&2; exit 1; }
  tar -xzf "$to.tgz" -C "$to.new" --strip-components=1; mv "$to.new" "$to"
}
get temporal-polyfill 1.0.9 'DPZZyb4Q8fwVUtWCN0Ugj4ZEHC0BfNHJxqRkNKpCSC9A0m7KowVRBz6mq8SjVvafMG+f7y8uioOICCNmj+j84Q=='
get @formatjs/intl-getcanonicallocales 4.0.2 'LtxSgwU52/3DyHke3OUQXFKuHrdtdnOzX6FDZagrLX7WQkUAKO+sSx9/Ovz/jxTX30a0XoVnl5yeSzinSOrQvw=='
get @formatjs/intl-locale 5.6.1 '9s48B/zCJ67t/kKJeoHbnfSyYgxorg92qGpIlCVx/aQUQuprN/tCP0439sLBFglZJqbg7NczWl//ID7msjy8nw=='
get @formatjs/intl-pluralrules 8.0.0 'RlFkoGCjgD3QNb9KaTAH2hkmUYBTUUBnqG3bgFrJwqocS4Pcu9RQoeQ+Yho2ZLIJZ+VI2YHz+GCalO9VYUZuYw=='
get @formatjs/intl-numberformat 11.0.0 'UP6X1Vjfb5XFLxzFr3pFxb6P2X3y2gVM8U0FRuqMZduRQpPKGGFmxPOWJGxH3PChzYbn6wTwkvVKma8KCkNshQ=='
get @esbuild/linux-x64 0.28.2 '4xTZr1FUmSoQW4XIWmit3tzQrUTZM+N3P0XV8xROKYF50XfI7xeO90+1bZvNwxIufQ9hDQVRJH5YhgPVF8A/HQ=='
f="$cache/@formatjs/intl"
one() { local name="$1"; shift; for file in "$@"; do cat "$file"; echo; done > "$out/$name.long.js"; "$cache/@esbuild/linux-x64@0.28.2/bin/esbuild" "$out/$name.long.js" --minify --target=es2022 --log-level=error --outfile="$out/$name.js" --allow-overwrite; echo "$name.js $(wc -c < "$out/$name.js") bytes, $(gzip -9c "$out/$name.js" | wc -c) with gzip"; }
one temporal "$here/before-temporal.js" "$cache/temporal-polyfill@1.0.9/global.js"
one intl "$f-getcanonicallocales@4.0.2/polyfill.iife.js" "$f-locale@5.6.1/polyfill.iife.js" "$f-pluralrules@8.0.0/polyfill.iife.js" "$f-pluralrules@8.0.0"/locale-data/{en,tr}.js "$f-numberformat@11.0.0/polyfill.iife.js" "$f-numberformat@11.0.0"/locale-data/{en,tr}.js
