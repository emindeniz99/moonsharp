// What an independent reading found, each once: where the work of two parts of the engine meets.
(function () {
	const out = [];
	const t = (name, f) => { let v; try { v = f(); } catch (e) { v = "throws " + (e && e.name) + " " + (e && e.message); } out.push(name + ": " + (typeof v === "object" ? JSON.stringify(v) : String(v))); };
	const names = n => Array.from({ length: n }, (_, k) => "k" + k);

	// A literal with more than 64 names: each object is one of its own.
	const large = new Function("return {" + names(70).map((k, n) => k + ":" + n).join() + "};");
	t("large literal", () => { const x = large(), y = large(); x.z = 1; x.w = 2; delete x.k3; return ["z" in y, y.k3, y.z, Object.keys(x).length, Object.keys(y).length, JSON.stringify(y).length]; });
	t("large literal frozen", () => { const x = Object.freeze(large()), y = large(); y.k0 = 5; return [Object.isFrozen(x), Object.isFrozen(y), x.k0, y.k0]; });

	// The first name of a pattern is the variable that holds the object.
	t("var from itself", () => { function f(o) { var { o, p } = o; return [o, p]; } return f({ o: 1, p: 2 }); });
	t("var from itself, assigned", () => { var a, { a, b } = (a = { a: 1, b: 2 }); return [a, b]; });
	t("var list from itself", () => { var a = [1, 2]; var [a, b] = a; return [a, b]; });

	// A function that is made before the first round does not see the variables of the rounds.
	t("closure in the init", () => { const r = []; for (let i = 0, f = () => i; i < 30; i++) { i += 10; r.push(f()); } return r; });
	t("closure in init and body", () => { const fs = []; for (let i = 0, f = () => i++; i < 3; i++) { fs.push(() => i); f(); if (i === 1) i++; fs.push(f); } return fs.map(f => f()); });
	t("closure in a class of the init", () => { const r = []; for (let i = 0, c = class { static at() { return i; } }; i < 3; i++) { i += 1; r.push(c.at()); } return r; });

	// More names before ...rest than an operand of an instruction can say.
	for (const n of [126, 127, 128, 129, 300])
		t("rest after " + n, () => { const o = {}; for (const k of names(n + 3)) o[k] = 1; return Object.keys(new Function("o", "const {" + names(n).join() + ", ...rest} = o; return rest;")(o)); });

	// super[..]: elements, getters, a proxy above, and a prototype that is null.
	t("super elements", () => { const o = { __proto__: { 0: "zero", get 1() { return "one" + this.n; } }, n: 5, m(k) { return super[k]; } }; return [o.m(0), o.m("0"), o.m(1), String(o.m(2))]; });
	t("super of a class", () => { class B { } B.prototype[0] = "b0"; class A extends B { m() { return super[0]; } } return new A().m(); });
	t("super through a proxy", () => { const o = { __proto__: new Proxy({}, { get: (x, k) => "got " + String(k) }), m(k) { return super[k]; } }; return [o.m("never" + "seen"), o.m(3)]; });
	t("super above null", () => { class A { m(k) { return super[k]; } } Object.setPrototypeOf(A.prototype, null); return new A().m("un" + "known"); });
	t("super above null, set", () => { class A { m(k) { super[k] = 1; } } Object.setPrototypeOf(A.prototype, null); return new A().m(7); });

	// The class of the result changes the array.
	t("splice of an array that shrinks", () => { const a = [1, 2, 3, 4, 5]; a.constructor = { [Symbol.species]: function () { a.length = 0; return []; } }; return [a.splice(1, 2).length, a.length, String(a)]; });
	t("splice of an array that grows", () => { const a = [1, 2, 3]; a.constructor = { [Symbol.species]: function () { a.push(8, 9); return []; } }; return [a.splice(1, 1).length, a.length]; });

	// The length of a typed array is remembered, but not when somebody gives it another getter.
	t("another getter for length", () => { const T = Object.getPrototypeOf(Uint8Array.prototype), old = Object.getOwnPropertyDescriptor(T, "length"), a = new Uint8Array(3), f = x => x.length;
		const before = [f(a), f(a)]; Object.defineProperty(T, "length", { get() { return 42; } }); const after = [f(a), f(a)]; Object.defineProperty(T, "length", old); return [before, after, f(a)]; });

	// Texts of all lengths compare alike.
	t("long texts", () => { const a = "x".repeat(5000), b = a + "y", c = "x".repeat(5001), d = a + "y"; return [b === c, b === d, b == d, b < c, b > c, b <= d, Object.is(b, d), [c, b].indexOf(d), [c, b].lastIndexOf(d), [b].includes(c), new Set([b, c, d]).size, +"1".repeat(1500), { [b]: 1 }[d]]; });

	// A text for Function is one function, whatever it tries.
	t("texts that end the function", () => [["}).call(function () {"], ["}); (function () {"], ["}), (function () {"], ["/*", "*/ ) {"], ["*/ ) {"], ["a", "}"], ["return this }"]].map(a => { try { return typeof Function(...a); } catch (e) { return e.name; } }));

	// A name of a property that is only a number or the last sign of the table
	t("properties of characters", () => ["7", "0", "g", "sc=5", "gc=g", "=", "|"].map(p => { try { return new RegExp("\\p{" + p + "}", "u").source; } catch (e) { return e.name; } }));
	t("classes in any order", () => [[..."zmaäßſKk日一丁七".matchAll(/[丁一zßa-cK]/g)].join(""), [..."zmaäßſKk日一丁七".matchAll(/[丁一zßa-cK]/gi)].join(""), [..."zmaäßſKk日一丁七".matchAll(/[丁一zßa-cK]/giv)].join(""),
		[..."zmaäßſKk日一丁七".matchAll(/[^丁一zßa-c\p{Lu}]/giu)].join(""), [..."b-a_c".matchAll(/[c\w-a]/g)].join("")]);

	// A number with a letter behind it, where the parser looked ahead.
	t("typos", () => ["let 1s = ''", "let 11s; a = 1", "async function f() { await 3s(); }", "async 5x) => 1", "({ set 4x) { } })", "for (let 3x of a) { }", "let 1_; 5", "`${3x}`"].map(s => { try { return typeof new Function(s); } catch (e) { return e.name; } }));
	t("private names in classes in classes", () => ["class A { #x; #x }", "class A { get #x() { } static set #x(v) { } }", "class A { get #x() { } set #x(v) { } }", "class A { #x; m() { class B { #x } this.#x } #x }", "class A { #x; m() { class B { #x } this.#x } #y; n() { this.#y } }",
		"class A { #x; m() { class B { #y; n() { this.#x; this.#z } } } }", "class A { m() { class B { n() { this.#x } } } #x }"].map(s => { try { return typeof new Function(s); } catch (e) { return e.name; } }));
	t("a stack whose promises cannot be awaited", () => { if (typeof AsyncDisposableStack === "undefined") return true; const bad = Promise.resolve(); Object.defineProperty(bad, "constructor", { get() { throw 1; } }); const s = new AsyncDisposableStack(); for (let k = 0; k < 50000; k++) s.defer(() => bad); s.disposeAsync().catch(() => { }); return s.disposed; });

	// Three rules that only a strange script sees.
	t("a private field twice", () => { class A { constructor(x) { return x; } } class B extends A { p = 1; #q = 2; static q(o) { return o.#q; } } const o = {}; new B(o); try { new B(o); } catch (e) { return [e.name, B.q(o)]; } });
	t("holes where the prototype has an element", () => { const a = [1, , 3], f = (...x) => x.join(); Array.prototype[1] = "p"; try { return [[...a].join(), f(...a), f.apply(null, a), Reflect.construct(Array, a).join(), [0, ...a].join(), Array.from(a).join(), (([x, y]) => y)(a), a.concat().join()]; } finally { delete Array.prototype[1]; } });
	t("nobody asks for a key of undefined", () => { const seen = [], k = { toString() { seen.push("asked"); return "a"; } }, u = undefined; [() => u[k], () => u[k] = seen.push("value"), () => u[k](), () => delete u[k], () => { u[k]++; }, () => k in u].forEach(f => { try { f(); } catch (e) { seen.push(e.name); } }); return seen; });
	t("delete with ?.", () => { const o = { a: { b: 1, c: 2 }, f() { return this.a; } }, n = null; return [delete n?.a, delete n?.a.b.c, delete o?.a.b, delete o.x?.y, delete o.f?.().c, delete n?.[missing()], o]; });
	t("the value of a try", () => ["try { 8 } finally { 9 }", "do { try { 2 } finally { 3; break } } while (0)", "try { throw 1 } catch { 5 } finally { 6 }", "for (const x of [1, 2]) try { x } finally { x * 10 }"].map(s => (0, eval)(s)));
	t("-1 beside ~", () => [x => { ~1; return x ^ -1; }, x => { const y = x ^ -1; return [y, ~x]; }].map(f => { try { return f(3n); } catch (e) { return e.name; } }));

	// A large object is a map: names go and come, their order and their flags stay.
	t("delete in a large object", () => {
		const o = {}, model = new Map(), seen = []; let seed = 7, n = 0; const next = m => (seed = seed * 16807 % 2147483647) % m, at = k => o[k], put = (o, k, v) => { o[k] = v; };
		for (let k = 0; k < 40000; k++) {
			const key = (next(5) ? "k" : "longer") + next(k < 25000 ? 900 : 150);
			if (next(k < 20000 ? 5 : 2)) { o[key] = k; model.set(key, k); } else { if (delete o[key] !== true) n++; model.delete(key); }
			if (at("k7") !== model.get("k7") || o.k100 !== model.get("k100") || (key in o) !== model.has(key)) n++;
			if (k % 1000 === 0) { if (Object.keys(o).join() !== [...model.keys()].join() || Object.values(o).join() !== [...model.values()].join()) n++; seen.push(model.size); }
		}
		Object.defineProperty(o, "fixed", { value: 1 }); let count = 0;
		for (const k in o) { if (count++ % 2) delete o[k]; else if (count % 5 === 0) delete o["k" + count]; }
		const cached = []; for (const k of ["a1", "a2", "a3"]) { put(o, "last", k); cached.push(o.last); delete o.last; cached.push(o.last); }
		return [n, seen.join(), Object.keys(o).length, o.fixed, (() => { "use strict"; try { delete o.fixed; } catch (e) { return e.name; } })(), cached, JSON.stringify({ ...o }).length];
	});
	t("delete the names of a class or a function", () => { function f() { } class A { } const r = []; for (const o of [f, A, [], Object.create({ inherited: 1 })]) { for (let k = 0; k < 200; k++) o["n" + k] = k; for (let k = 0; k < 200; k += 3) delete o["n" + k]; r.push(o.n1, o.n3, o.n199, Object.keys(o).length); } return r; });

	// Math.floor(x) is one instruction. What the argument does to Math comes too late for this call and counts for the next one.
	t("Math changed in its own argument", () => { const o = Math.floor, r = []; for (let k = 0; k < 3; k++) { r.push(Math.floor((Math.floor = () => 7, 1.5)), Math.floor(1.5)); Math.floor = o; r.push(Math.floor(2.5)); } return r; });
	t("Math put back in its own argument", () => { const o = Math.max, r = []; Math.max = () => "mine"; r.push(Math.max((Math.max = o, 1), 2), Math.max(1, 2)); return r; });
	t("Math as a whole changed in an argument", () => { const M = Math, back = () => { globalThis.Math = M; return 2.5; }; globalThis.Math = { floor: () => "mine" }; return [Math.floor(back()), Math.floor(2.5)]; });
	t("a pattern reads and writes in turns", () => { const a = [1, 2]; [a[1], a[0]] = a; const b = [1]; const [p, q = b.push(9), r] = b; return [a, p, q, r]; });
	t("push meets a setter", () => { const r = []; Object.defineProperty(Array.prototype, "1", { set(v) { r.push("set " + v); }, configurable: true }); const a = [0]; a.push("x"); delete Array.prototype[1]; return [r, a.length, a.hasOwnProperty(1)]; });
	t("a length takes a hundred such places away", () => { const a = []; for (let k = 0; k < 100; k++) a[1000000000 + k] = k; a.length = 1000000007; const r = [a.length, Object.keys(a).length]; a.length = 5; a.x = 1; return [r, a.length, Object.keys(a)]; });
	t("for in, and far places that are gone", () => [l => { l.length = 1; l[6e6] = 3; }, l => { l.length = 5e6; l.length = 6000001; }, l => { l[1500000000] = 1; l.length = 1; l[1600000000] = 3; }].map(f => { const l = [1], r = []; l[5e6] = 1; l[6e6] = 2; for (const k in l) { r.push(k); if (k === "0") f(l); } return r; }));
	t("a place of an array that is no int", () => [s => { s[4294967294] = 1; }, s => { Object.defineProperty(s, "1000000000", { value: 1 }); }, s => { Object.defineProperty(s, 2147483645, { value: 1 }); }, s => { s["1500000000"] = 1; s[4294967295] = 2; }].map(f => { const s = []; f(s); return [s.length, Object.getOwnPropertyNames(s)]; }));
	return out.join("\n");
})()
