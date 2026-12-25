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
stops "$T" 200 $all 'const a = [1, 2, 3]; while (true) a.sort((x, y) => y - x);'
stops "$T" 200 $all 'const a = Array(5000000).fill(1); while (true) a.reverse();'
stops "$T" 200 $all 'const a = Array(3000000).fill(1); while (true) a.shift();'
stops "$T" 200 $all 'const a = Array(3000000).fill(1); while (true) a.includes(2);'
stops "$T" 200 $all 'const a = Array(1000000); while (true) a.forEach(x => x);'
stops "$T" 200 $all 'const a = Array(300000).fill("ab"); while (true) { a[0] = "b"; a.sort(); }'
stops "$T" 200 $all 'Array.prototype.forEach.call({ length: 1e15 }, x => x);'
stops "$T" 200 $all 'const m = new Map([[1, 1]]); m.forEach((v, k) => { m.delete(k); m.set(k + 1, v); });'
stops "$T" 200 $all 'const m = new Map(); while (true) { m.set(1, 1); m.delete(1); }'
stops "$T" 200 $all 'const a = [1, 2]; while (true) try { a.map(x => { while (true) { } }); } catch (e) { }'
stops "$M" 9000 10000000 'const m = new Map(); let i = 0; while (true) m.set(i++, i);'
stops "$M" 9000 10000000 'const s = new Set(); let i = 0; while (true) s.add("k" + i++);'
stops "$M" 9000 10000000 'const m = new WeakMap(), a = []; while (true) { const k = {}; a.push(k); m.set(k, [1, 2, 3]); }'
stops "$M" 9000 10000000 'let a = [1]; while (true) a = a.concat(a);'
stops "$M" 9000 10000000 'let a = [[1, 2]]; while (true) a = a.flatMap(x => [x, x]);'
stops "$M" 9000 10000000 'let a = [1]; while (true) { a = [a, a, a]; a.flat(Infinity); }'
stops "$M" 9000 10000000 'const a = [1]; while (true) a.unshift(...a, 1);'
stops "$M" 9000 10000000 'new Array(60000000);'
stops "$M" 9000 10000000 'Array.from({ length: 60000000 });'
stops "$M" 9000 10000000 'const a = [1, 2, 3], b = []; while (true) b.push(a.map(x => x), a.filter(x => x), a.splice(0, 0), Array.of(1, 2));'
stops "$M" 9000 10000000 'const a = Array(100000).fill(1); a.map(x => new Array(1000));'
stops "Maximum call stack" 9000 $all 'const a = [1]; a.push(a); a.flat(Infinity);'
stops "Maximum call stack" 9000 $all 'function f() { return [1].map(f); } f();'
# Garbage is not memory: 200 MB go by under a limit of 10.
stops "5000000" 9000 10000000 'let o, n = 0; for (let i = 0; i < 5000000; i++) { o = { x: i }; n++; } n;'
rm -f "$file"; exit $bad
