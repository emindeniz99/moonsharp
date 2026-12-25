#!/usr/bin/env bash
# chains.sh PROGRAM...: texts that go on and on without nesting, 100,000 links each, on a stack of 1 MB, and recursions through C# on 512 KB. Any result or error of the script is right;
# the end of the process or a .NET exception is not. PROGRAM: the host, such as "dotnet out/app.dll".
set -uo pipefail
args=(); for a in "$@"; do [ -e "$a" ] && a="$(realpath "$a")"; args+=("$a"); done; set -- "${args[@]}"
tmp="$(mktemp -d)"; trap 'rm -rf "$tmp"' EXIT; bad=0; cd "$tmp" || exit 1
echo '6 * 7' > probe.js; [ "$("$@" run probe.js 2> /dev/null)" = 42 ] || { echo "the program does not run"; exit 1; }; rm probe.js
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
# C# that calls a script that calls C#, without an end, and a text that nests as deep as it may at the bottom of it.
nested = 'const D = "return " + "(".repeat(190) + "1" + ")".repeat(190); '
deep = {
    'eval': 'const f = () => eval("f()"); f()', 'field': 'class A { x = eval("new A()"); } new A()', 'eval-nested': nested + 'const f = () => { try { eval("f()"); } catch (e) { new Function(D); } }; f()',
    'sort-nested': nested + 'const f = () => { [1, 2].sort(() => { try { f(); } catch (e) { new Function(D); } }); }; f()',
    'pattern': 'const D = "(?:".repeat(240) + "a" + ")*".repeat(240), f = () => { "a".replace(/a/, () => { try { f(); } catch (e) { new RegExp(D).test("aaa"); } }); }; f()',
    'generator': 'const f = function* () { yield* f(); }; [...f()]', 'using': 'const f = () => { { using x = { [Symbol.dispose]: f }; } }; f()', 'text': 'const o = { toString() { return "" + o; } }; "" + o',
    'json': 'const o = { toJSON() { return JSON.stringify(o); } }; JSON.stringify(o)', 'getter': 'const o = { get a() { return Object.assign({}, o); } }; ({ ...o })',
    'proxy': 'const p = new Proxy({}, { ownKeys() { return Object.keys(p); } }); Object.keys(p)', 'with': 'const p = new Proxy({}, { has(t, k) { return k in p; } }); with (p) x',
}
chains.update(('deep-' + name, text) for name, text in deep.items())
for name, text in chains.items():
    open(name if '.' in name else name + '.js', 'w').write(text)
PY
for f in *; do
  stack=1024; [[ $f = deep-* ]] && stack=512
  ( ulimit -s $stack; timeout 60 "$@" run "$f" 20000 500000000 > "../$(basename "$tmp").out" 2>&1 ); code=$?; first="$(tr '\n' ' ' < "../$(basename "$tmp").out" | head -c 110)"
  if [ $code -le 1 ] && ! grep -q "Unhandled exception" "../$(basename "$tmp").out"; then echo "ok $f"; else echo "WRONG $f, exit $code: $first"; bad=1; fi
done
rm -f "../$(basename "$tmp").out"; exit $bad
