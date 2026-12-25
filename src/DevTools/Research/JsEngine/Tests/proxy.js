// Proxies: what they ask their handler, in which order, and what they may not say.
(function () {
	const out = [];
	function t(name, f) {
		try { out.push(name + ": " + f()); }
		catch (e) { out.push(name + ": threw " + e.name); }
	}
	const show = v => typeof v === "symbol" ? String(v) : typeof v === "function" ? "function" : JSON.stringify(v);
	// A handler that writes down each trap and goes on to the target.
	function log() {
		const seen = [];
		const h = new Proxy({}, { get: (_, trap) => (o, ...a) => { seen.push(trap + "(" + a.map(x => typeof x === "object" || typeof x === "function" ? typeof x : show(x)) + ")"); return Reflect[trap](o, ...a); } });
		return [seen, h];
	}
	t("all goes through", () => {
		const [seen, h] = log(), o = { a: 1, b: { c: 2 } }, p = new Proxy(o, h);
		p.a; p.b.c; p.x; p[0]; p["k" + 1]; p.a = 5; p.n = 6; p[3] = 7; p.a += 1; p.a++;
		"a" in p; delete p.n; delete p[3]; Object.keys(p); ({ ...p });
		Object.getOwnPropertyDescriptor(p, "a"); Object.defineProperty(p, "d", { value: 1, configurable: true }); Object.getPrototypeOf(p); Object.setPrototypeOf(p, null);
		Object.isExtensible(p); Object.freeze(p); Object.isFrozen(p); JSON.stringify(p); p instanceof Object;
		return seen.join("\n  ") + "\n" + show(o);
	});
	t("defaults", () => { const p = new Proxy({ a: 1, get b() { return this === p; } }, {}); p.c = 2; p[1] = 3; return [show(p), p.b, "a" in p, delete p.a, "a" in p, Object.keys(p), typeof p]; });
	t("a default for what is missing", () => { const p = new Proxy({}, { get: (o, k) => k in o ? o[k] : "no " + String(k) }); p.a = 1; return [p.a, p.b, p[7], p["x y"]]; });
	t("a cache does not remember", () => { let n = 0; const p = new Proxy({}, { get: () => n++ }), q = { __proto__: p }, s = []; for (const o of [p, p, p, q, q, q, {}, q, p]) s.push(o.z); return s; });
	t("writes through a prototype", () => { const seen = [], p = new Proxy({}, { set(o, k, v, r) { seen.push(k + v); return Reflect.set(o, k, v, r); } }); class A { } Object.setPrototypeOf(A.prototype, p); for (let i = 0; i < 3; i++) { const a = new A(); a.x = i; a.y = i; a.x = 9; } return seen; });
	t("a trap that says no", () => { "use strict"; new Proxy({}, { set: () => false }).a = 1; });
	t("no in loose code", () => Function("p", "p.a = 1; return delete p.a")(new Proxy({}, { set: () => false, deleteProperty: () => false })));
	t("delete that says no", () => { "use strict"; return delete new Proxy({}, { deleteProperty: () => false }).a; });
	t("Reflect says no", () => { const p = new Proxy({}, { set: () => 0, deleteProperty: () => "", defineProperty: () => null, setPrototypeOf: () => false, preventExtensions: () => false }); return [Reflect.set(p, "a", 1), Reflect.deleteProperty(p, "a"), Reflect.defineProperty(p, "a", {}), Reflect.setPrototypeOf(p, null), Reflect.preventExtensions(p)]; });
	t("functions", () => { const p = new Proxy(function f(a, b) { return [this && this.x, a, b]; }, { apply: (f, self, a) => f.apply(self, a.reverse()) }); return [show(p.call({ x: 1 }, 2, 3)), show(p(4, 5)), typeof p, p.name, p.length]; });
	t("functions without a trap", () => { const p = new Proxy((a, b) => a + b, {}); return [p(1, 2), [3, 1, 2].map(new Proxy(x => x * 2, {})), Reflect.apply(p, null, [5, 6])]; });
	t("classes", () => { class A { constructor(a) { this.a = a; } m() { return this.a; } } const P = new Proxy(A, { construct: (C, a, N) => { const o = Reflect.construct(C, a, N); o.made = N === P; return o; } }); class B extends P { } return [show(new P(1)), new P(2).m(), new B(3).m(), new B(4) instanceof A, new P(5) instanceof P]; });
	t("classes without a trap", () => { class A { constructor() { this.n = new.target === P; } } const P = new Proxy(A, {}); return [show(new P()), new P() instanceof A, new P().constructor === A]; });
	t("construct must give an object", () => new (new Proxy(function () { }, { construct: () => 1 }))());
	t("no constructor", () => new (new Proxy(() => 1, {}))());
	t("arrays", () => { const [seen, h] = log(), p = new Proxy([1, 2, 3], h); p.push(4); p.length = 2; return [seen.join(" "), Array.isArray(p), show(p), show([...p]), show([0].concat(p)), p.map(x => x * 2), p.length, Object.prototype.toString.call(p)]; });
	t("array methods", () => { const p = new Proxy([3, 1, 2], {}); p.sort(); p.unshift(9); return [p.join(), p.indexOf(2), p.slice(1), p.includes(3), p.pop(), p.reverse().join(), p.splice(0, 1), show(p)]; });
	t("push and pop", () => { const f = Object.freeze([1]), s = [], like = { length: 2, 1: "b" }; for (const g of [() => f.push(2), () => f.pop(), () => [].push.call(like, 5), () => [].pop.call(like), () => [].push.call({ length: 2 ** 53 - 1 }, 1), () => [].pop.call({})]) try { s.push(show(g())); } catch (e) { s.push(e.name); } return [s, show(f), show(like)]; });
	t("revoke", () => { const { proxy, revoke } = Proxy.revocable({}, {}); proxy.a = 1; const s = [proxy.a]; revoke(); revoke(); for (const f of [() => proxy.a, () => { proxy.a = 1; }, () => "a" in proxy, () => delete proxy.a, () => Object.keys(proxy), () => Array.isArray(proxy), () => Object.getPrototypeOf(proxy), () => new Proxy(proxy, {}).a]) try { f(); s.push("ok"); } catch (e) { s.push(e.name); } return [s, typeof proxy]; });
	t("lies: get", () => new Proxy(Object.freeze({ a: 1 }), { get: () => 2 }).a);
	t("lies: set", () => { new Proxy(Object.freeze({ a: 1 }), { set: () => true }).a = 2; });
	t("lies: has", () => "a" in new Proxy(Object.freeze({ a: 1 }), { has: () => false }));
	t("lies: delete", () => delete new Proxy(Object.freeze({ a: 1 }), { deleteProperty: () => true }).a);
	t("lies: ownKeys", () => Object.keys(new Proxy(Object.freeze({ a: 1 }), { ownKeys: () => [] })));
	t("lies: extra keys", () => Reflect.ownKeys(new Proxy(Object.freeze({ a: 1 }), { ownKeys: () => ["a", "b"] })));
	t("lies: two keys", () => Reflect.ownKeys(new Proxy({}, { ownKeys: () => ["a", "a"] })));
	t("lies: a number as a key", () => Reflect.ownKeys(new Proxy({}, { ownKeys: () => [1] })));
	t("lies: descriptor", () => Object.getOwnPropertyDescriptor(new Proxy({}, { getOwnPropertyDescriptor: () => ({ value: 1, configurable: false }) }), "a"));
	t("lies: prototype", () => Object.getPrototypeOf(new Proxy(Object.freeze({}), { getPrototypeOf: () => null })));
	t("lies: isExtensible", () => Object.isExtensible(new Proxy({}, { isExtensible: () => false })));
	t("keys that are made up", () => { const p = new Proxy({}, { ownKeys: () => ["b", "a", "1"], getOwnPropertyDescriptor: (o, k) => ({ value: k + k, enumerable: k !== "a", configurable: true }), get: (o, k) => k + k }); const f = []; for (const k in p) f.push(k); return [Object.keys(p), show({ ...p }), show(Object.entries(p)), f, show(Object.assign({}, p)), show(p), Object.hasOwn(p, "zz")]; });
	t("a trap that is none", () => new Proxy({}, { get: 1 }).a);
	t("a bad proxy", () => new Proxy(1, {}));
	t("without new", () => Proxy({}, {}));
	t("a trap that throws", () => { try { new Proxy({}, { get() { throw new RangeError("x"); } }).a; } catch (e) { return e.name; } });
	t("many inside each other", () => { let p = { a: 1 }; for (let i = 0; i < 50; i++) p = new Proxy(p, {}); p.b = 2; return [p.a, show(p)]; });
	t("far too many", () => { let p = { a: 1 }; for (let i = 0; i < 100000; i++) p = new Proxy(p, {}); return p.a; });
	t("its own prototype", () => { const o = {}, p = new Proxy(o, {}); Object.setPrototypeOf(o, p); return p.a; });
	t("private names", () => { class A { #x = 1; static get(o) { return o.#x; } } return A.get(new Proxy(new A(), {})); });
	t("destructuring", () => { const seen = [], p = new Proxy({ a: 1, b: 2, c: 3 }, { get: (o, k) => (seen.push(k), o[k]) }); const { a, ...r } = p; return [a, show(r), seen]; });
	t("symbols", () => { const s = Symbol("s"), p = new Proxy({ [s]: 1 }, {}); return [p[s], s in p, Reflect.ownKeys(p).map(String), show(Object.getOwnPropertySymbols(p).length)]; });
	t("changes seen by a view", () => { const seen = []; const watch = o => new Proxy(o, { get: (x, k, r) => { const v = Reflect.get(x, k, r); return v && typeof v === "object" ? watch(v) : v; }, set: (x, k, v, r) => { seen.push(k + "=" + show(v)); return Reflect.set(x, k, v, r); } }); const s = watch({ hp: 10, bag: [], pos: { x: 1 } }); s.hp -= 3; s.bag.push("sword"); s.pos.x++; return [seen, show(s)]; });
	return out.join("\n");
})();
