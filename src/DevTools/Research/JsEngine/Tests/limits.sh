#!/bin/bash
# What a host has to be able to stop: endless loops of every kind within a time, and memory. No try of the script may catch it.
#   limits.sh PROGRAM...
cd "$(dirname "$0")" && file=$(mktemp) && bad=0
stops() { # what must be in the message, milliseconds, bytes, script
  printf '%s\n' "$4" > "$file"
  local start=$EPOCHREALTIME text; text=$( (ulimit -v unlimited; timeout 20 "${program[@]}" run "$file" "$2" "$3") 2>&1 | tail -1)
  local ms=$(( (${EPOCHREALTIME/./} - ${start/./}) / 1000 ))
  if [[ $text == *"$1"* && $ms -lt 3000 ]]; then echo "ok $ms ms: ${4:0:90}"; else echo "WRONG $ms ms: $4 -> ${text:0:200}"; bad=1; fi
}
program=("$@"); all=100000000
T="time limit"; M="out of memory"
stops "$T" 200 $all 'while (true) { }'
stops "$T" 200 $all 'for (;;) { }'
stops "$T" 200 $all 'let i = 0; while (i < 1) { i = i * 1; }'
stops "$T" 200 $all 'for (let i = 0; i < 1; i++) { i = -5; }'
stops "$T" 200 $all 'let a = 0; while (a === 0) { try { a = 0; } catch (e) { } }'
stops "$T" 200 $all 'function f() { try { while (true) { } } catch (e) { return "caught"; } finally { return "kept"; } } f();'
stops "$T" 200 $all 'while (true) { try { while (true) { } } finally { continue; } }'
stops "$T" 200 $all 'function f(n) { if (n === 0) return 0; f(n - 1); f(n - 1); } f(60);'
stops "$T" 200 $all 'const a = [1, 2]; while (true) for (const x of a) { }'
stops "$T" 200 $all 'let s = "a"; for (let i = 0; i < 22; i++) s = s + s; const r = /(a*)*b/g; r.exec(s);'
stops "$T" 200 $all 'let s = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa"; /(a|aa)+$b/.exec(s);'
stops "$T" 200 $all 'let s = "a"; for (let i = 0; i < 20; i++) s = s + s; /a*b/.exec(s);'
stops "$T" 200 $all 'let a = []; for (let i = 0; i < 3000; i++) a.push(a.length); while (true) a.indexOf(-1);'
stops "$T" 200 $all 'const o = { get x() { return 1; } }; while (true) o.x;'
stops "$M" 9000 10000000 'const a = []; while (true) a.push({ x: 1 });'
stops "$M" 9000 10000000 'const a = []; try { while (true) a.push(1); } catch (e) { "caught"; }'
stops "$M" 9000 10000000 'let s = "a"; while (true) s = s + s;'
stops "$M" 9000 10000000 'let s = "abcdefghij", a = []; while (true) { s = s + s.substring(0, 5); a.push(s.toUpperCase()); }'
stops "$M" 9000 10000000 'const a = [1]; for (const x of a) a.push(x);'
stops "$M" 9000 10000000 'const a = [1]; while (true) a.length = a.length + 1000;'
stops "$M" 9000 10000000 'const a = []; let i = 0; while (true) { i++; const o = {}; o["k" + i] = i; o.x = 1; a.push(o); }'
stops "$M" 9000 10000000 'let f; while (true) { const g = f; f = function () { return g; }; }'
stops "$M" 9000 10000000 'const o = {}; let i = 0; while (true) { i++; o["k" + i] = i; }'
stops "$M" 9000 10000000 'let a = ["abcdefgh"]; while (true) { a = [a, a]; a.join(); }'
stops "$M" 9000 10000000 'let a = []; for (let i = 0; i < 1000; i++) a.push(i); const b = []; while (true) b.push(a.slice());'
stops "$M" 9000 10000000 'function f(a) { a.push(1); return f(a.slice()); } f([1]);'
stops "$T" 200 $all 'const o = {}; for (let i = 0; i < 3000; i++) o["k" + i] = i; while (true) Object.entries(o);'
stops "$T" 200 $all 'const o = {}; for (let i = 0; i < 3000; i++) o["k" + i] = i; while (true) Object.freeze(Object.assign({}, o));'
stops "$T" 200 $all 'const o = { length: 3000000 }; while (true) (function () { }).apply(null, o);'
stops "$T" 200 $all 'const a = []; a.length = 900000; while (true) Object.isFrozen(Object.seal(a));'
stops "$M" 9000 10000000 'let f = function () { }; while (true) f = f.bind(f, 1, 2, 3);'
stops "$M" 9000 10000000 'const a = []; while (true) a.push(Object.getOwnPropertyDescriptors({ x: 1, y: 2 }));'
stops "$M" 9000 10000000 'const a = []; let i = 0; while (true) Object.defineProperty(a, i++, { value: 1 });'
stops "$M" 9000 10000000 'const a = []; while (true) a.push(Object("abcdefghijkl"));'
stops "$M" 9000 10000000 'const a = []; while (true) a.push(new Function("return 1"));'
stops "call stack" 9000 $all 'let f = function () { }; for (let i = 0; i < 1000; i++) f = f.bind(); f();'
stops "call stack" 9000 $all 'function f() { Reflect.construct(f, []); } f();'
stops "$T" 200 $all 'function* g() { while (true) yield 1; } for (const x of g()) { }'
stops "$T" 200 $all 'function* g() { try { while (true) yield 1; } finally { while (true) { } } } for (const x of g()) break;'
stops "$T" 200 $all 'const f = () => Promise.resolve().then(f); f();'
stops "$T" 200 $all '(async () => { while (true) { try { await 1; } catch (e) { } } })();'
stops "$T" 200 $all '(async () => { await 1; while (true) { } })();'
stops "$T" 200 $all 'const [a] = { [Symbol.iterator]() { return { next() { while (true) { } } }; } };'
stops "$M" 9000 10000000 'function* g() { while (true) yield 1; } [...g()];'
stops "$M" 9000 10000000 'function* g() { yield 1; } const a = []; while (true) { const i = g(); i.next(); a.push(i); }'
stops "$M" 9000 10000000 'const p = new Promise(() => { }); while (true) p.then(() => 1);'
stops "$M" 9000 10000000 'while (true) queueMicrotask(() => 1);'
stops "RangeError" 9000 $all 'function* g(n) { yield* g(n + 1); } for (const x of g(0));'
# Garbage is not memory: 200 MB go by under a limit of 10.
stops "5000000" 9000 10000000 'let o, n = 0; for (let i = 0; i < 5000000; i++) { o = { x: i }; n++; } n;'
rm -f "$file"; exit $bad
