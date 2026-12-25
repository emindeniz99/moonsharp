#!/bin/bash
# What a host has to be able to stop: endless loops of every kind within a time, and memory. No try of the script may catch it.
#   limits.sh PROGRAM...
cd "$(dirname "$0")" && file=$(mktemp) && bad=0
stops() { # what must be in the message, milliseconds, bytes, script
  printf '%s\n' "$4" > "$file"
  local start=$EPOCHREALTIME text; text=$( (ulimit -v unlimited; timeout 20 "${program[@]}" run "$file" "$2" "$3") 2>&1 | tail -1 | cut -c1-2000)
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
stops "$T" 200 $all 'let s = "a"; for (let i = 0; i < 20; i++) s = s + s; /a*a*b/.exec(s);'
stops "$T" 200 $all 'let a = []; for (let i = 0; i < 3000; i++) a.push(a.length); while (true) a.indexOf(-1);'
stops "$T" 200 $all 'const o = { get x() { return 1; } }; while (true) o.x;'
# The console and the stack: what they print has an end, and a getter or a circle does not matter.
stops "$T" 200 $all 'const a = []; for (let i = 0; i < 100; i++) a.push([1, 2, 3, { a: a }]); while (true) console.log(a);'
stops "$T" 200 $all 'const o = {}; for (let i = 0; i < 20000; i++) o["k" + i] = i; while (true) console.log("%o", o, o);'
stops "$T" 200 $all 'while (true) new Error("x").stack;'
stops "$T" 200 $all 'let a = []; for (let i = 0; i < 5000; i++) a = [a]; while (true) console.dir(a, { depth: Infinity });'
stops "$T" 200 $all 'function f(n) { if (n > 0) return f(n - 1); while (true) try { null.x; } catch (e) { e.stack; } } f(3000);'
stops "$T" 200 $all 'while (true) console.group();'
stops "$M" 20000 20000000 'const a = []; while (true) a.push(new Error("a text"));'
stops "$M" 20000 20000000 'const a = []; function f(n) { return n > 0 ? f(n - 1) : new Error("deep"); } while (true) a.push(f(100));'
# Texts and patterns.
A='let s = "a"; for (let i = 0; i < 20; i++) s = s + s;'
stops "$T" 200 $all "$A s.indexOf(s.substring(1000, 600000) + 'b');"
stops "$T" 200 $all "$A s.lastIndexOf('b' + s.substring(1000, 600000)); s.lastIndexOf(s.substring(0, 500000) + 'b');"
stops "$T" 200 $all "$A while (true) s.replaceAll('b', 'c');"
stops "$T" 200 $all "$A while (true) s.toUpperCase();"
stops "$T" 200 $all "$A s.split(/(a*)*b/);"
stops "$T" 200 $all "$A s.replace(/a*?b|a*c/g, 'x');"
stops "$T" 200 $all "$A while (true) /b/.test(s);"
stops "$T" 200 $all '"aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa".match(/(a|aa)+c/);'
stops "$T" 200 $all 'while (true) try { new RegExp("(".repeat(10000)); } catch (e) { }'
stops "$T" 200 $all '"a".replace(/a/, function () { while (true) { } });'
stops "$T" 200 $all 'const r = /a/g; r.exec = function () { return [""]; }; "a".replace(r, "b");'
stops "$M" 9000 10000000 'let s = "ab".repeat(20000); s.replace(/a/g, "$`$'"'"'");'
stops "$M" 9000 10000000 'let s = "ab".repeat(20000); s.replaceAll("a", s);'
stops "$M" 9000 10000000 '"a".repeat(100000000);'
stops "$M" 9000 10000000 '"a".padStart(100000000);'
stops "$M" 9000 10000000 'let s = "ab".repeat(400000); s.split("");'
stops "$M" 9000 10000000 'let s = "ab".repeat(400000); s.match(/a|b/g);'
stops "$M" 9000 10000000 'let s = "ab".repeat(400000); [...s.matchAll(/(a)/g)];'
stops "$M" 9000 10000000 'const a = []; let i = 0; while (true) a.push(new RegExp("[ab]" + i++));'
stops "$M" 9000 10000000 'let s = "a".repeat(1000000); /(?:a|a)*b/.exec(s);'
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
