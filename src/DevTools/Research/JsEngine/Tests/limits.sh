#!/bin/bash
# What a host has to be able to stop: endless loops of every kind within a time, and memory. No try of the script may catch it.
#   limits.sh PROGRAM...
cd "$(dirname "$0")" && file=$(mktemp) && bad=0
stops() { # what must be in the message, milliseconds, bytes, script
  printf '%s\n' "$4" > "$file"
  local start=$EPOCHREALTIME text; text=$( (ulimit -v unlimited; timeout 20 "${program[@]}" run "$file" "$2" "$3") 2>&1 | tail -1 | cut -c1-2000)
  local ms=$(( (${EPOCHREALTIME/./} - ${start/./}) / 1000 ))
  if [[ $text =~ $1 && $ms -lt 3000 ]]; then echo "ok $ms ms: ${4:0:90}"; else echo "WRONG $ms ms: $4 -> ${text:0:200}"; bad=1; [ -z "${FIRST:-}" ] || exit 1; fi # FIRST=1: stop there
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
stops "$T" 200 $all 'while (true) { using a = null; }'
stops "$T" 200 $all 'let a = 1; while (true) eval("a")'
stops "$T" 200 $all 'with ({ a: 1 }) while (true) a;'
stops "$T" 200 $all 'const e = { next: () => ({ value: 1 }), __proto__: Iterator.prototype }, i = () => ({ __proto__: e, [Symbol.iterator]() { return this; } }); i().includes(2);'
stops "$T" 200 $all 'const e = { next: () => ({ value: 1 }), __proto__: Iterator.prototype }, i = () => ({ __proto__: e, [Symbol.iterator]() { return this; } }); Math.sumPrecise(i());'
stops "$T" 200 $all 'const e = { next: () => ({ value: 1 }), __proto__: Iterator.prototype }, i = () => ({ __proto__: e, [Symbol.iterator]() { return this; } }); for (const x of Iterator.zip([i(), i()])) { }'
stops "$T" 200 $all 'const e = { next: () => ({ value: 1 }), __proto__: Iterator.prototype }, i = () => ({ __proto__: e, [Symbol.iterator]() { return this; } }); for (const x of i().windows(3)) { }'
stops "$T" 200 $all 'const e = { next: () => ({ value: 1 }), __proto__: Iterator.prototype }, i = () => ({ __proto__: e, [Symbol.iterator]() { return this; } }); for (const x of Iterator.concat(i())) { }'
stops "$T" 200 $all 'const none = () => ({ [Symbol.iterator]: () => ({ next: () => ({ done: true }), __proto__: Iterator.prototype }) }); while (true) Iterator.concat(none(), none()).next();'
stops "$M" 20000 $all 'const e = { next: () => ({ value: 1 }), __proto__: Iterator.prototype }, i = () => ({ __proto__: e, [Symbol.iterator]() { return this; } }); i().chunks(4294967295).next();'
stops "$M" 20000 $all 'const e = { next: () => ({ value: 1 }), __proto__: Iterator.prototype }, i = () => ({ __proto__: e, [Symbol.iterator]() { return this; } }); i().join("0123456789".repeat(100));'
stops "$M" 20000 $all 'const e = { next: () => ({ value: 1 }), __proto__: Iterator.prototype }, i = () => ({ __proto__: e, [Symbol.iterator]() { return this; } }); Iterator.zip({ [Symbol.iterator]: () => ({ next: () => ({ value: [] }) }) });'
stops "$T" 200 $all 'const s = "Zg==".repeat(0) + "Zm9v".repeat(1000000); while (true) Uint8Array.fromBase64(s);'
stops "$T" 200 $all 'const a = new Uint8Array(4000000); while (true) a.toHex();'
stops "$M" 20000 $all 'const s = "[" + "1,".repeat(3000000) + "1]"; JSON.parse(s, (k, v) => v);'
stops "$T" 200 $all 'const s = "[" + "1,".repeat(1000) + "1]"; while (true) JSON.parse(s, (k, v) => v);'
# The console and the stack: what they print has an end, and a getter or a circle does not matter.
stops "$T" 200 $all 'const a = []; for (let i = 0; i < 100; i++) a.push([1, 2, 3, { a: a }]); while (true) console.log(a);'
stops "$T" 200 $all 'const o = {}; for (let i = 0; i < 20000; i++) o["k" + i] = i; while (true) console.log("%o", o, o);'
stops "$T" 200 $all 'while (true) new Error("x").stack;'
stops "$T" 200 $all 'let a = []; for (let i = 0; i < 5000; i++) a = [a]; while (true) console.dir(a, { depth: Infinity });'
stops "$T" 200 $all 'function f(n) { if (n > 0) return f(n - 1); while (true) try { null.x; } catch (e) { e.stack; } } f(3000);'
stops "$T" 200 $all 'while (true) console.group();'
stops "$M" 20000 20000000 'const a = []; while (true) a.push(new Error("a text"));'
stops "$M" 20000 20000000 'const a = []; function f(n) { return n > 0 ? f(n - 1) : new Error("deep"); } while (true) a.push(f(100));'
stops "$T" 200 $all 'const a = []; for (let i = 0; i < 3000; i++) a.push([i]); while (true) JSON.stringify(a);'
stops "$T" 200 $all 'let s = "1"; for (let i = 0; i < 12; i++) s = s + "," + s; while (true) JSON.parse("[" + s + "]");'
stops "$T" 200 $all 'let s = "["; for (let i = 0; i < 18; i++) s = s + s; while (true) try { JSON.parse(s); } catch (e) { }'
stops "$T|$M" 200 $all 'JSON.parse("[1,2]", function (k, v) { return k === "1" ? [1, 2] : (this[1] = [1, 2], v); });'
stops "$T" 200 $all 'let s = "1"; for (let i = 0; i < 20; i++) s = s + s; while (true) parseFloat(s);'
stops "$T" 200 $all 'while (true) (1e-300).toFixed(100);'
stops "$T" 200 $all 'const d = new Date(0); while (true) d.toString();'
stops "$T" 200 $all 'let s = "("; for (let i = 0; i < 22; i++) s = s + s; while (true) Date.parse(s);'
stops "$M" 9000 10000000 'const a = []; while (true) a.push(new Date(a.length));'
stops "$T" 200 $all 'const r = { flags: "", constructor: undefined }; r.constructor = function () { this.exec = () => null; }; r.constructor[Symbol.species] = r.constructor; while (true) RegExp.prototype[Symbol.split].call(r, "a text of some length");'
stops "$M" 20000 20000000 'const r = { flags: "" }; r.constructor = function () { this.exec = () => ({ length: 1e9 }); this.lastIndex = 0; Object.defineProperty(this, "lastIndex", { get() { return 1; }, set() { } }); }; r.constructor[Symbol.species] = r.constructor; RegExp.prototype[Symbol.split].call(r, "abc");'
# Much memory: walking over it to count must not hold up the time limit.
stops "$T" 300 1000000000 'let a = null; while (true) a = { next: a, t: "x" + 1 };'
stops "$T" 300 1000000000 'const m = new Map(); let i = 0; while (true) { m.set("k" + i, [i]); i++; }'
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
stops "$M" 9000 10000000 'let s = "["; for (let i = 0; i < 18; i++) s = s + s; JSON.parse(s);'
stops "$M" 9000 10000000 'let s = "[0"; for (let i = 0; i < 1e6; i++) s = s + ",0"; JSON.parse(s + "]");'
stops "$M" 9000 10000000 'let a = "abcdefgh"; for (let i = 0; i < 25; i++) a = [a, a]; JSON.stringify(a);'
stops "$M" 9000 10000000 'const a = []; JSON.stringify({ toJSON() { while (true) a.push(JSON.stringify([a.length, "abcdefgh"])); } });'
stops "$M" 9000 10000000 'let a = []; for (let i = 0; i < 2000; i++) a = [a]; JSON.stringify(a, null, "          ");'
stops "$M" 9000 10000000 'let n = 0; const o = { toJSON() { return { next: { toJSON: o.toJSON, n: n++ } }; } }; JSON.stringify(o);'
stops "$M" 9000 10000000 'const a = []; while (true) a.push((a.length + 0.5).toFixed(100));'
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
stops "$T" 1500 1000000000 'const a = Array(5000000).fill(1); while (true) a.reverse();'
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
stops "$M" 9000 10000000 'new Array(60000000).fill(1);'
stops "$M" 9000 10000000 'const a = []; for (let k = 0; ; k++) a[2000000 + 3 * k] = k;'
stops "$M" 9000 10000000 'const a = [1]; a[50000000] = 2; a.with(0, 1);'
stops "$M" 9000 10000000 'const a = [1]; a[60000000] = 2; [...a];'
stops "$M" 9000 10000000 'Array.from({ length: 60000000 });'
stops "$M" 9000 10000000 'const a = [1, 2, 3], b = []; while (true) b.push(a.map(x => x), a.filter(x => x), a.splice(0, 0), Array.of(1, 2));'
stops "$M" 9000 10000000 'const a = Array(100000).fill(1); a.map(x => new Array(1000));'
stops "Maximum call stack" 9000 $all 'const a = [1]; a.push(a); a.flat(Infinity);'
stops "Maximum call stack" 9000 $all 'function f() { return [1].map(f); } f();'
stops "$T" 200 $all 'const o = {}; for (let i = 0; i < 3000; i++) o["k" + i] = i; while (true) Object.entries(o);'
stops "$T" 200 $all 'const o = {}; for (let i = 0; i < 3000; i++) o["k" + i] = i; while (true) Object.freeze(Object.assign({}, o));'
stops "$T" 200 $all 'const o = { length: 3000000 }; while (true) (function () { }).apply(null, o);'
stops "$T" 200 $all 'const a = []; a.length = 900000; while (true) Object.isFrozen(Object.seal(a));'
stops "$M" 9000 10000000 'let f = function () { }; while (true) f = f.bind(f, 1, 2, 3);'
stops "$M" 9000 10000000 'function next(f) { let held = f; const g = () => held; held = [f]; return g; } let f = null; while (true) f = next(f);'
stops "$M" 9000 10000000 'const a = []; while (true) a.push(Object.getOwnPropertyDescriptors({ x: 1, y: 2 }));'
stops "$M" 9000 10000000 'const a = []; let i = 0; while (true) Object.defineProperty(a, i++, { value: 1 });'
stops "$M" 9000 10000000 'const s = new DisposableStack(); while (true) s.defer(() => 1);'
stops "$M" 9000 10000000 'const a = []; while (true) a.push(Object("abcdefghijkl"));'
stops "$M" 9000 10000000 'const a = []; while (true) a.push(new Function("return 1"));'
stops "$T" 200 $all 'const p = new Proxy({}, { get: (o, k, r) => r }); while (true) p.a;'
stops "$T" 200 $all 'const p = new Proxy({}, { ownKeys: () => ({ length: 1e15, get 0() { return "a"; } }) }); while (true) try { Object.keys(p); } catch (e) { }'
stops "$M" 9000 10000000 'let p = {}; while (true) p = new Proxy(p, {});'
stops "call stack" 9000 $all 'const o = {}; Object.setPrototypeOf(o, new Proxy(o, {})); o.a;'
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
stops "$M" 9000 10000000 'new Uint8Array(20000000);'
stops "$M" 9000 10000000 'try { new ArrayBuffer(2000000000); } catch (e) { "caught"; }'
stops "$M" 9000 10000000 'const a = []; while (true) a.push(new Float64Array(1000));'
stops "$M" 9000 10000000 'const a = []; while (true) a.push(new Uint8Array(1));'
stops "$M" 9000 10000000 'const b = new ArrayBuffer(1, { maxByteLength: 1000000000 }); let n = 1; while (true) b.resize(n = 2 * n);'
stops "$M" 9000 10000000 'const a = new Uint8Array(3000000); a.toSorted();'
stops "$M" 9000 10000000 'const a = [], b = new Uint8Array(1000000); while (true) a.push(b.slice());'
stops "$T" 200 $all 'const a = new Uint8Array(1000000); while (true) a.fill(1);'
stops "$T" 200 $all 'const a = new Uint8Array(1000000); while (true) a.indexOf(5);'
stops "$T" 200 $all 'const a = new Uint8Array(1000000), b = new Uint16Array(1000000); while (true) b.set(a);'
stops "$T" 200 $all 'const a = new Uint8Array(1000000); while (true) a.reverse().copyWithin(1, 0);'
stops "$T" 200 $all 'const a = new Float64Array(1000000); while (true) a.sort();'
stops "$T" 200 $all 'const a = new Uint8Array(1000000); while (true) a.subarray().slice();'
stops "$T" 200 $all 'const a = new Float64Array(1000); while (true) a.sort((x, y) => 1);'
stops "$T" 200 $all 'const a = new Uint8Array(1000000); while (true) a.join();'
stops "$T" 200 $all 'while (true) new Uint8Array(1000000);'
stops "$T" 200 $all 'new Uint8Array({ length: 90000000 });'
# Iterator helpers, sets, weak references, URIs, and what is only like an array.
E='function* e() { while (true) yield 1; }'
stops "$T" 200 $all "$E e().filter(x => false).next();"
stops "$T" 200 $all "$E e().drop(Infinity).next();"
stops "$T" 200 $all "$E e().flatMap(x => []).next();"
stops "$T" 200 $all "$E e().every(x => x);"
stops "$T" 200 $all "$E e().reduce((a, b) => a);"
stops "$M" 9000 10000000 "$E e().toArray();"
stops "$M" 9000 10000000 "$E let i = e(); const a = []; while (true) a.push(e().map(x => x));"
stops "call stack" 9000 $all "$E let i = e(); for (let k = 0; k < 1000; k++) i = i.map(x => x); i.next();"
stops "$T" 200 $all "$E new Set([1]).isSupersetOf({ size: 1, has() { }, keys: () => e() });"
stops "$M" 9000 10000000 'let n = 0; function* c() { while (true) yield n++; } new Set().union({ size: 1, has() { }, keys: c });'
stops "$T" 200 $all 'const s = new Set(Array(1000).keys()); while (true) s.intersection(s);'
stops "$M" 9000 10000000 'let n = 0; function* c() { while (true) yield n++; } Map.groupBy(c(), x => x);'
stops "$M" 9000 10000000 'while (true) new WeakRef({});'
stops "$M" 9000 10000000 'const r = new FinalizationRegistry(() => { }); while (true) r.register({}, "x");'
stops "$T" 200 $all 'const s = "\u00e4".repeat(1000000); while (true) encodeURI(s);'
stops "$T" 200 $all 'const s = "%C3%A4".repeat(100000); while (true) decodeURI(s);'
stops "$M" 9000 10000000 'let s = " "; while (true) s = encodeURIComponent(s + s);'
stops "$T" 200 $all '[].indexOf.call({ length: 1e15 }, 1);'
stops "$T" 200 $all '[].reverse.call({ length: 1e15 });'
stops "$T" 200 $all '[].fill.call({ length: 1e15, set 0(v) { } }, 1, -1e14, -1e14 + 1); [].shift.call({ length: 1e15 });'
# One instruction or one call with a long text or many items is much work.
L='const s = "x".repeat(4000000), t = "x".repeat(3999999) + "y";'
stops "$T" 200 $all "$L while (true) s === t;"
stops "$T" 200 $all "$L while (true) s == t;"
stops "$T" 200 $all "$L while (true) s < t;"
stops "$T" 200 $all "$L while (true) switch (s) { case t: break; }"
stops "$T" 200 $all "$L while (true) Object.is(s, t);"
stops "$T" 200 $all "$L const o = {}; while (true) o[s];"
stops "$T" 200 $all "$L const m = new Map([[t, 1]]); while (true) m.get(s);"
stops "$T" 200 $all "$L while (true) Symbol.for(s);"
stops "$T" 200 $all "$L Array(1000000).fill(s).indexOf(t);"
stops "$T" 200 $all "$L const a = [t, s, t, s]; while (true) a.reverse().sort();"
stops "$T" 200 $all 'const s = "1".repeat(4000000); while (true) +s;'
stops "$T" 200 $all 'const a = Array(1000000).fill(0); function f() { } while (true) f(...a);'
stops "$T" 200 $all 'const a = Array(1000000).fill(0); function f() { } function g(...r) { while (true) f(...r); } g(...a);'
stops "$T" 200 $all 'const a = []; while (true) { a.length = 0; a.length = 1000000; }'
stops "$T" 200 $all 'const a = []; a[999999] = 1; while (true) { a.length = 0; a[999999] = 1; }'
stops "$T" 200 $all 'const d = new Float64Array(1), u = new Uint32Array(d.buffer), m = new Map(); for (let i = 1; ; i++) { u[0] = i; u[1] = i ^ 0x40000000; m.set(d[0], 1); }'
# What only C# holds for a while, and what no property shows.
B='{ toString() { return "x".repeat(1000000); } }'
stops "$M" 9000 10000000 "Array(5000).fill($B).join();"
stops "$M" 9000 10000000 "Array(5000).fill($B).sort();"
stops "$M" 9000 10000000 "Function.apply(null, Array(5000).fill($B));"
stops "$M" 9000 10000000 'const big = { get: (o, k) => k === "length" ? 5000 : k === "index" ? 0 : k === "groups" ? undefined : "x".repeat(1000000) }; RegExp.prototype[Symbol.replace].call({ flags: "", exec: () => new Proxy({}, big) }, "abc", "d");'
stops "$M" 9000 10000000 'Object.keys(new Proxy({}, { ownKeys: () => new Proxy({}, { get: (t, k) => k === "length" ? 1e5 : "x".repeat(100000) + k }) }));'
stops "$M" 9000 10000000 'const o = {}; for (let i = 0; i < 3000; i++) Object.defineProperty(o, "k" + i, { enumerable: true, get() { return { value: "x".repeat(1000000) }; } }); Object.defineProperties({}, o);'
stops "$M" 9000 10000000 'const a = []; while (true) a.push(Symbol("x".repeat(100000) + a.length));'
stops "$M" 9000 10000000 'let i = 0; while (true) Symbol.for("x".repeat(100000) + i++);'
stops "$M" 9000 10000000 'let i = 0; while (true) console.count("x".repeat(100000) + i++);'
stops "$M" 9000 10000000 'const a = []; while (true) a.push(new Function("return " + "1;".repeat(10000) + a.length));'
# A pattern can ask for much work before it runs, and a long one between two steps.
R='function f(p, flags) { while (true) try { new RegExp(p, flags).test("aaaa"); } catch (e) { if (!(e instanceof SyntaxError)) throw e; } }'
stops "$T" 200 $all "$R"' let p = "["; for (let k = 55000; k > 300; k -= 2) p += String.fromCharCode(k); f((p + "]").repeat(8));'
stops "$T" 200 $all "$R"' let p = ""; for (let k = 0; k < 40000; k++) p += "[" + String.fromCharCode(256 + k, 45, 258 + k) + "]"; f(p);'
stops "$T" 200 $all "$R"' let p = ""; for (let k = 0; k < 20000; k++) p += "(?<a" + k + ">x)"; f(p + "\\k<a19999>".repeat(20000));'
stops "$T" 200 $all "$R"' f("\\p{RGI_Emoji}".repeat(3000), "v");'
stops "$T" 200 $all "$R"' f("\\p{L}".repeat(20000) + "[^\\P{Ll}]".repeat(5000), "iu");'
stops "$T" 200 $all 'new RegExp("[a-c]".repeat(240000) + "d").test("a".repeat(1000000));'
# Thousands of instructions between two jumps back or calls count too, and so does a class with many names.
stops "$T" 200 $all 'const f = new Function("o", "while (true) { " + "o.b=o.a**2.5%7;".repeat(4000) + " }"); f({ a: 1.1 });'
stops "$T" 200 $all 'const f = new Function("o", "return " + "o.a*2+".repeat(8000) + "1"), o = { a: 1 }; while (true) f(o);'
stops "$T" 200 $all 'const f = new Function("o", "for (const x of o) { " + "o.b=o.a**2.5%7;".repeat(4000) + " }"); const a = Array(1000).fill(1); a.a = 1.1; while (true) f(a);'
stops "$T" 200 $all 'let s = "class A {"; for (let k = 0; k < 30000; k++) s += "#k" + k + ";"; s += " m() {"; for (let k = 0; k < 30000; k++) s += "this.#k" + k + ";"; while (true) try { new Function(s + "} }"); } catch (e) { if (!(e instanceof SyntaxError)) throw e; }'
# What the console shows has an end, with long names too.
stops "undefined" 9000 $all 'const o = {}; for (let k = 0; k < 90; k++) o["x".repeat(100000) + k] = 1; console.table(Array(900).fill(o));'
stops "undefined" 9000 $all 'const e = new Error("x\n".repeat(500000)); let o = e; for (let k = 0; k < 40; k++) o = [o, o, o]; console.dir(o, { depth: 50 });'
# To make a text takes time, also for a host that sets no limit for memory.
L='const s = "x".repeat(1000000);'
for one in 's.concat(s)' 's.anchor(s)' 's.big()' 'String(Symbol(s))' 'String(new Error(s))' 'Error.captureStackTrace({ __proto__: new Error(s) })' 'new AggregateError(Array(100000))' 'JSON.parse("9".repeat(100000))'; do stops "$T" 200 100000000000 "$L while (true) { $one; }"; done
# Each of many prototypes is a step.
P='let p = Object.create(null); for (let k = 0; k < 200000; k++) p = Object.create(p);'
for one in '"x" in p' 'Reflect.get(p, "x")' 'Reflect.set(p, "x", 1); delete p.x' 'p[5]' 'p[5] = 1; delete p[5]' 'Iterator.from({ __proto__: p, next() { } })' 'JSON.stringify({ a: p })' 'try { String(p); } catch (e) { }' 'try { p.x(); } catch (e) { }' 'new Error("x", p)' \
  'console.log(p)' 'const a = [, 1]; Object.setPrototypeOf(a, p); Array.prototype.indexOf.call(a, 1)' 'Object.setPrototypeOf({}, p)' 'Object.prototype.__lookupGetter__.call(p, "x")'; do stops "$T" 500 $all "$P while (true) { $one; }"; done
stops "$T" 500 $all 'let p = {}; while (true) p = { __proto__: p };'
stops "$T" 500 $all 'let p = {}; for (let k = 0; k < 200000; k++) p = new Proxy(p, {}); while (true) Array.isArray(p);'
stops "$T" 500 $all 'const s = " ".repeat(4000000); while (true) parseInt(s, 1);'
stops "$M" 9000 10000000 'Number.prototype.toLocaleString = () => "x".repeat(1000000) + Math.random(); new Uint8Array(100000).toLocaleString();'
# A long literal is one instruction.
L="$(python3 -c 'print("[" + "1,[2,{a:3}]," * 5000 + "]")')"
stops "$T" 200 $all "while (true) $L;"
stops "$M" 9000 10000000 "const a = []; while (true) a.push($L);"
stops "$M" 9000 10000000 'const a = []; while (true) a.push(new Function("return [" + "1,".repeat(20000) + a.length + "]"));'
# Garbage is not memory: 200 MB go by under a limit of 10.
stops "5000000" 9000 10000000 'let o, n = 0; for (let i = 0; i < 5000000; i++) { o = { x: i }; n++; } n;'
stops "300000" 9000 10000000 'let n = 0; for (let i = 0; i < 300000; i++) { n += JSON.parse(JSON.stringify([{ a: 1 }]))[0].a; } n;'
# Names that nobody has any more are not memory either, and those that an object has stay.
stops "200000" 9000 10000000 'let n = 0; for (let t = 0; t < 200000; t++) { const o = {}; o["name" + t] = 1; n += o["name" + t]; } n;'
stops "20000" 9000 9000000 'const all = {}; for (let t = 0; t < 20000; t++) all["k" + t] = t; for (let t = 0; t < 100000; t++) ({})["x" + t] = 1; let n = 0; for (let t = 0; t < 20000; t++) n += all["k" + t] === t; n;'
stops "$M" 9000 10000000 'const all = {}; for (let t = 0; ; t++) all["k" + t] = t;'
# The collector tells a registry what is gone.
printf '%s' 'let n = 0; const r = new FinalizationRegistry(x => n += x); function f() { for (let i = 0; i < 1000; i++) r.register({ i }, 1); } f();
let p = Promise.resolve(); for (let i = 0; i < 300; i++) p = p.then(() => { let a = []; for (let k = 0; k < 20000; k++) a.push({ k }); }); () => n > 900 && n <= 1000;' > "$file"
got=$("${program[@]}" run "$file" 2>&1); [ "$got" = true ] && echo "ok: finalizers ran" || { echo "WRONG finalizers: $got"; bad=1; }
# Big integers: the size of a result is asked for before it is made, and long arithmetic, texts and comparisons count for the time.
stops "$M" 9000 10000000 '2n ** 100000000n;'
stops "$M" 9000 10000000 '3n ** 60000000n;'
stops "$T" 700 1000000000 'const a = []; for (let k = 0; k < 100000; k++) a[5000000 + k * 7] = k; while (true) { a.length = 9e8; a[9e8] = 1; a.length = 8e8; }'
stops "$M" 9000 10000000 '1n << 1000000000n;'
stops "$M" 9000 10000000 'BigInt.asUintN(1000000000, -1n);'
stops "$M" 9000 10000000 'let a = 1n, n = 1n; while (true) { n = n + n; a = a << n; }'
stops "$M" 9000 10000000 'let a = (1n << 3000000n) - 1n; while (true) a = a << 3000000n | a;'
stops "$M" 9000 10000000 'let i = 0n; const a = []; while (true) a.push(i++);'
stops "$M" 9000 10000000 'const m = new Map(); let i = 0n; while (true) m.set(i++, i);'
stops "$M" 9000 10000000 'const a = [], b = 7n ** 5000n; while (true) a.push(b.toString());'
stops "$M" 9000 10000000 'const b = 1n << 20000000n; `${b}${b}`; b.toString(2);'
stops "$M" 9000 10000000 'const b = 1n << 1000000n; let s = `x${b.toString(2)}`; while (true) s = `${s}${b.toString(2)}`;'
stops "Maximum BigInt size" 9000 $all '2n ** 10000000000000n;'
stops "Maximum BigInt size" 9000 $all '3n ** 4294967295n;'
stops "Invalid string length" 9000 1000000000 '(1n << 1000000000n).toString(2);'
stops "$T" 200 $all '3n ** 60000000n;'
stops "$T" 200 $all 'new Array(4294967295).findIndex(() => false);'
stops "$T" 200 $all 'new Array(4294967295).includes(1, 1); new Array(4294967295).findLast(() => false);'
stops "$T" 200 $all 'const a = []; a.length = 4294967295; for (const v of a);'
stops "$T" 200 1000000000 'const a = []; a[4294967294] = 1; a.fill(0);'
stops "$T" 200 $all 'const a = new Array(4294967295); while (true) a.length = a.length - 1;'
stops "$T" 200 $all 'const a = [1, 2]; a[999999999] = 3; while (true) { a.reverse(); a.unshift(1); a.splice(1, 1); a.sort(); }'
stops "$T" 200 $all 'let a = 7n ** 2000000n; a * a;'
stops "$T" 200 $all 'let a = (1n << 8000000n) - 1n, b = (1n << 4000000n) - 1n; a / b;'
stops "$T" 200 $all 'let a = (1n << 8000000n) - 1n, b = (1n << 4000000n) - 1n; a % b;'
stops "$T" 200 $all '(1n << 3400000n).toString();'
stops "$T" 200 $all '(1n << 3400000n).toString(7);'
stops "$T" 200 $all 'const a = (1n << 3400000n) + 1n; `${a}`;'
stops "$T" 200 $all '"x" + (1n << 3400000n);'
stops "$T" 200 $all 'const o = {}; o[1n << 3400000n] = 1;'
stops "$T" 200 $all 'console.log(1n << 3400000n);'
stops "$T" 200 $all 'BigInt("7".repeat(3000000));'
stops "$T" 200 $all '1n < "7".repeat(3000000);'
stops "$T" 200 $all 'new Function("return " + "7".repeat(3000000) + "n");'
stops "$T" 200 $all 'try { (0, eval)("7".repeat(3000000) + "n"); } catch (e) { "caught"; }'
stops "$T" 200 $all 'const s = "f".repeat(3000000); while (true) BigInt("0x" + s);'
stops "$T" 200 $all 'const s = " ".repeat(3000000); while (true) try { BigInt(s + "x"); } catch (e) { }'
stops "$T" 200 $all 'const a = 1n << 80000000n; while (true) -a;'
stops "$T" 200 $all 'const a = 1n << 80000000n; while (true) a + 1n;'
stops "$T" 200 $all 'const a = 1n << 80000000n; while (true) a & a;'
stops "$T" 200 $all 'const a = 1n << 80000000n; while (true) a >> 1n;'
stops "$T" 200 $all 'const a = 1n << 80000000n; while (true) a / 3n;'
stops "$T" 200 $all 'const a = -(1n << 400000000n); while (true) a >> 399999999n;'
stops "$T" 200 $all 'const a = 1n << 80000000n; while (true) BigInt.asIntN(79999999, a);'
stops "$T" 200 $all 'const a = 1n << 80000000n; while (true) a.toString(16);'
stops "$T" 200 $all 'const a = 1n << 80000000n, b = 1n << 80000000n; while (a === b) { }'
stops "$T" 200 $all 'const a = 1n << 80000000n, b = 1n << 80000000n; while (a <= b) { }'
stops "$T" 200 $all 'const a = 1n << 80000000n, b = 1n << 80000000n; while (a == b) { }'
stops "$T" 200 $all 'const a = 1n << 80000000n, m = new Map([[a, 1]]); while (true) m.get(a);'
stops "$T" 200 $all 'const a = 1n << 80000000n; while (Object.is(a, (1n << 80000000n) + 0n)) { }'
stops "$T" 200 $all 'const a = 1n << 80000000n, l = [1n << 80000000n, 1n << 80000000n]; while (l.includes(a)) { }'
stops "300000" 9000 10000000 'let n = 0n, x = 1n; for (let i = 0; i < 300000; i++) { x = (x * 6364136223846793005n + 1442695040888963407n) & 0xffffffffffffffffn; n++; } n;'
stops "$T" 200 $all 'const a = new BigInt64Array(100000); while (true) a.fill(5n).sort();'
stops "$T" 200 $all 'const a = new BigUint64Array(1000); while (true) a.sort(() => 1);'
stops "$M" 9000 10000000 'const a = new BigInt64Array(400000); a.fill(2n ** 60n); a.join();'
stops "$M" 9000 10000000 'const a = new BigUint64Array(500000); a.fill(2n ** 60n); a.toSorted();'
stops "$M" 9000 10000000 'const a = new BigUint64Array(400000); a.fill(2n ** 60n); a.filter(x => true);'
stops "$M" 9000 10000000 'const a = new Uint8Array(1000000); a.filter(x => true);'
stops "$M" 9000 10000000 'const a = new BigInt64Array(400000); a.fill(2n ** 60n); [...a];'
stops "$T" 200 $all 'const a = new BigInt64Array(1000000); while (true) a.fill(-1n);'
stops "$T" 200 $all 'const a = new BigInt64Array(1000000), b = new BigUint64Array(1000000); while (true) { b.set(a); a.indexOf(5n); }'
stops "$T" 200 $all 'const a = new BigUint64Array(1000000); while (true) a.reverse().copyWithin(1, 0).slice();'
stops "$T" 200 $all 'const a = new BigUint64Array(1000000); while (true) a.sort();'
stops "$T" 200 $all 'const a = new BigInt64Array(1000); while (true) a.sort((x, y) => 1);'
stops "$T" 200 $all 'const a = Array.from({ length: 100000 }, (_, k) => BigInt(k)); while (true) new BigInt64Array(a);'
stops "$T" 200 $all 'const d = new DataView(new ArrayBuffer(8)); while (true) d.setBigInt64(0, d.getBigUint64(0) + 5n);'
stops "$M" 9000 10000000 'const a = new BigInt64Array(100000).fill(-1n); const l = []; while (true) l.push(a.slice());'
# TypeScript computes what it knows while it compiles, and a block of a namespace knows the names of the other ones.
script="$file"; file="$file.ts"
stops "$M" 9000 10000000 "$(python3 -c 'print("const a0 = \"xxxxxxxxxx\";" + "".join("const a%d = a%d + a%d;" % (k, k - 1, k - 1) for k in range(1, 40)))')"
stops "$M" 9000 10000000 "$(python3 -c 'print("enum E { a0 = \"xxxxxxxxxx\"" + "".join(", a%d = \x60\x24{a%d}\x24{a%d}\x60" % (k, k - 1, k - 1) for k in range(1, 40)) + "}")')"
stops "too many" 9000 $all "$(python3 -c 'print("".join("namespace N { export let a%d = 1 } " % k for k in range(3000)))')"
stops "4950" 9000 $all "$(python3 -c 'print("".join("namespace N { export let a%d = %d } " % (k, k) for k in range(100)) + "let n = 0; for (const k in N) n += N[k]; n")')"
rm -f "$file" "$script"; exit $bad
