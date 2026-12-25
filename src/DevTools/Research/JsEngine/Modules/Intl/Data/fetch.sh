#!/usr/bin/env bash
# fetch.sh: downloads the packages of CLDR that make.mjs reads, and files of unicode.org, into a cache, never into the repository, and prints the folder. Nothing of them is installed or run.
# Another version: change it here with the hashes ("npm view NAME@VERSION dist.integrity"), run make.mjs, and compare with a Node that has the same version.
set -euo pipefail
version=48.2.0; work="${JS_INTL_CLDR:-$HOME/.cache/cldr}/$version"; mkdir -p "$work"
while read -r name hash; do
  [ -e "$work/x/$name/package.json" ] && continue
  file="$work/$name-$version.tgz"
  [ -e "$file" ] || curl -sSfL --retry 3 -o "$file" "https://registry.npmjs.org/$name/-/$name-$version.tgz"
  got="$(openssl dgst -sha512 -binary "$file" | base64 -w0)"; [ "$got" = "$hash" ] || { echo "$file has another hash: $got" >&2; exit 1; }
  mkdir -p "$work/x/$name"; tar -xzf "$file" -C "$work/x/$name" --strip-components=1
done <<'HASHES'
cldr-core zfmLothncSwfv2jlevoSrgI2VGgH8SDGHXst6jUEotHA8nq9Igeg9jzdJDFtBso9pgJuG89DK16TzrmZDdo2Bg==
cldr-numbers-full 0EQ+UkVDsyXOlxnWnL1RIENVZFqCnb04D1Yrku0obnOyttbuZz8tHmUd5c5AEvhGS/Gg2zI4fTaCm51LSGITog==
cldr-dates-full zMrKvjMO414HDftLr6vKH1fNQHakFNe+F1h4S0eg+zmL4WRi9pI41fxB3UrTJDY42MEM87jCuAw/qlqCgYKcAQ==
cldr-misc-full dSc2Tr53dQcUGwsTinamEeoP2YXOhQrIZ+SyeuUrv4MzJOSjT/Q0qkSmX11ZwfcTbYSkIqbrgALQLhAm1yf5fA==
cldr-localenames-full 4o0paYDz0UXhfhChAVFkmVl2CP0YTSEqE6WrC0fNafaSC5u5DAXphxH3SZ1Ujczarikr8DToKZfiok6EqWLdNQ==
cldr-units-full BjDC7V46eeXzgalnIumrJ1XQDk8wJaOxNLME4hmkBT9Q0hnzxn3XgtavigPUwnljk7FxlNQW9Wx+hbFrARPrQg==
cldr-bcp47 ks3zN+Wbg1zMqvJNeDai1zA0JBGHbAnxv2Ko4rjVohvXscDGmTa7VNy1T+QRlQw3QVPzQcCm2EOiEtAfOU4d+g==
cldr-cal-buddhist-full bdc08W3e/uGGypQYUCNIrM2TldixnIQpW0Ybr2ynxQkojmqgkPk9f6FpOR370eblCMTO57SEgSx59ZXYaBE/og==
cldr-cal-japanese-full 9qmtZGuiulBpFO7TZsujRZcgswEmeaxLuzEZwH5G2mlc7AOga6ra0TkjLrYBH4TWxaPKlymT9FJsTOYxAz99Zg==
cldr-cal-roc-full olySft80D0auJfNSn+qVYqh3Oq4FVO2Fe+1uRQkcz2TXEzfRyqIPf9M1paGsQARkrB6t2pclRoOHtXHFBZFgtg==
HASHES
# The order of letters, which no package has: allkeys_CLDR.txt and the rules of the languages.
file="$work/core-$version.zip"; hash=3oZg9TceD8/QOkLjtPxMaG7GzWArQC8ePSJ4RABaVOt5Uoc4lEQ1I4N9WCjEKHShomehn5He0gei0WYUR5H6Yg==
if [ ! -e "$work/x/core/common/uca/allkeys_CLDR.txt" ]; then
  [ -e "$file" ] || curl -sSfL --retry 3 -o "$file" "https://www.unicode.org/Public/cldr/${version%.0}/core.zip"
  got="$(openssl dgst -sha512 -binary "$file" | base64 -w0)"; [ "$got" = "$hash" ] || { echo "$file has another hash: $got" >&2; exit 1; }
  mkdir -p "$work/x/core"; unzip -q -o "$file" 'common/uca/*' 'common/collation/*' -d "$work/x/core"
fi
# Where a text can be divided, by the Unicode of the same ICU.
mkdir -p "$work/x/ucd"
while read -r name hash; do
  file="$work/x/ucd/$(basename "$name")"
  [ -e "$file" ] || curl -sSfL --retry 3 -o "$file" "https://www.unicode.org/Public/17.0.0/ucd/$name"
  got="$(openssl dgst -sha512 -binary "$file" | base64 -w0)"; [ "$got" = "$hash" ] || { echo "$file has another hash: $got" >&2; exit 1; }
done <<'HASHES'
auxiliary/GraphemeBreakProperty.txt n/YXOJFNJjx/NyVIjCzcWXLn6Tcs+mJUyzqsESNnmllntY6SDkAcuEmLWdR5LXJWLRdgaQUvkGLrcrEhG03wMg==
auxiliary/WordBreakProperty.txt TJPx72nceQiw5ALLoXCQPMY/c8Od7Tt7u2E36Gb8xjl8GeIv2+mqvSb0fLpCoGdMV/yO12mzMheAkrSOXRsxAA==
emoji/emoji-data.txt s9Og7lKVLK9v/EVfKVj8+srfdeP1CnT6hXtRJ4u41DzyPYroWPuxkH6f9NroxBt39i6sThrAGwsP8FzkLB05FA==
DerivedCoreProperties.txt 50lW/jGlExoLY2zCHoTEZPoF4aeeBmQP07fO+HomHHoJ4OETcBnaZ7UJWlGFI8bWoKogYpJM/5plzKuyIzCcSg==
HASHES
echo "$work/x"
