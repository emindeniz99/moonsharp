#!/usr/bin/env bash
# chains.sh PROGRAM...: texts that go on and on without nesting, 100,000 links each, on a stack of 1 MB. Any result or error of the script is right;
# the end of the process or a .NET exception is not. PROGRAM: the host with a full path, such as dotnet "$PWD/out/app.dll".
set -uo pipefail
tmp="$(mktemp -d)"; trap 'rm -rf "$tmp"' EXIT; bad=0; cd "$tmp" || exit 1
python3 -I - <<'PY'
n = 100000
chains = {
    'plus': '1' + '+1' * n, 'text': "''" + "+'a'" * n, 'and': '1' + '&&1' * n, 'or': '0' + '||0' * n, 'nullish': 'null' + '??null' * n, 'comma': '0' + ',1' * n,
    'member': 'var a={};a.b=a;a' + '.b' * n, 'optional': 'var a={};a.b=a;a' + '?.b' * n, 'index': 'var a=[];a[0]=a;a' + '[0]' * n, 'call': 'var f=()=>f;f' + '()' * n,
    'tagged': 'var t=()=>t;t' + '``' * n, 'elseif': 'if(0);' + 'else if(0);' * n, 'conditional': '0?1:' * n + '1', 'template': '`' + '${1}' * n + '`',
    'array': '[' + '1,' * n + ']', 'statements': '1;' * n, 'variables': 'var ' + ','.join('v%d' % i for i in range(n)), 'arguments': 'Math.max(' + ','.join(['1'] * 60000) + ')',
    'functions': ''.join('function f%d(){}' % i for i in range(20000)), 'regexp': '/' + '(?:a|' * 2000 + 'b' + ')' * 2000 + '/', 'regexp-sequence': '/' + 'a?' * 50000 + '/',
    'json': "JSON.parse('" + '[' * n + ']' * n + "')", 'as.ts': '(1' + ' as any' * n + ')', 'nonnull.ts': 'let a: any = 1; a' + '!' * n,
}
for name, text in chains.items():
    open(name if '.' in name else name + '.js', 'w').write(text)
PY
for f in *; do
  ( ulimit -s 1024; timeout 60 "$@" run "$f" 20000 500000000 > "../$(basename "$tmp").out" 2>&1 ); code=$?; first="$(tr '\n' ' ' < "../$(basename "$tmp").out" | head -c 110)"
  if [ $code -le 1 ] && ! grep -q "Unhandled exception" "../$(basename "$tmp").out"; then echo "ok $f"; else echo "WRONG $f, exit $code: $first"; bad=1; fi
done
rm -f "../$(basename "$tmp").out"; exit $bad
