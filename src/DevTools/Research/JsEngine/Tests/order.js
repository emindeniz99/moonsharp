// What test262 found: the order in which things are asked for, names of functions, variables without a value, super on the left.
(function () {
	const out = [];
	function t(name, f) {
		try { out.push(name + ": " + f()); }
		catch (e) { out.push(name + ": threw " + e.name + " " + (e.message || "")); }
	}
	t("names in patterns", () => { const [a = (function () { }), b = (0, function () { })] = []; let c; (c) = function () { }; return [a.name, b.name, c.name]; });
	t("a parameter that means itself", () => { const x = 1; return ((x = x) => x)(); });
	t("a later parameter", () => ((a = b, b) => a)());
	t("a later one through a function", () => ((a = (() => b)(), b = 2) => a)());
	t("an earlier one", () => ((a, b = a, { c = b } = {}) => [a, b, c])(4));
	t("a function in a default", () => ((a = 1, f = () => a++) => { f(); return a; })());
	t("the loop variable on the right", () => { let x = [1]; for (let x of x) { } });
	t("the loop variable in a function", () => { const f = []; for (const x of [1, 2]) f.push(() => x); return f.map(g => g()); });
	t("elements after their targets", () => {
		const log = [], o = {}, at = k => (log.push("at " + k), o);
		const it = { [Symbol.iterator]() { let n = 0; return { next() { log.push("next"); return { value: n++, done: false }; }, return() { log.push("return"); return {}; } }; } };
		[at(1).a, at(2)["b"] = (log.push("no default"), 5)] = it;
		({ [(log.push("key"), "q")]: at(3)[(log.push("place"), "c")] = (log.push("default"), 7) } = {});
		return log + " " + JSON.stringify(o);
	});
	t("a return at a yield in a pattern", () => {
		let closed = 0;
		const it = { [Symbol.iterator]() { return { next() { return { value: 1, done: false }; }, return() { closed++; return {}; } }; } };
		const g = (function* () { const [a = 1, b = yield] = it; let c; [c, {}[yield]] = it; })();
		g.next();
		g.next();
		return [JSON.stringify(g.return(8)), closed];
	});
	t("super.x = v", () => {
		class A { set x(v) { this.seen = v; } get y() { return 1; } }
		class B extends A { f() { super.x = 5; super.z = 6; super["w" + 1] = 7; super.z += 2; super.z++; return JSON.stringify(this); } g() { super.y = 1; } }
		return new B().f();
	});
	t("super.y = v without a setter", () => { class A { get y() { return 1; } } class B extends A { g() { super.y = 1; } } try { new B().g(); } catch (e) { return e.name; } });
	t("delete super.x", () => { class A { } class B extends A { g() { delete super.y; } } new B().g(); });
	t("super of null", () => { class A extends null { static g() { return this.prototype.f.call(1); } f() { return super.x; } } return A.g(); });
	t("a constructor that gives 0", () => { class A { } class B extends A { constructor() { super(); return 0; } } new B(); });
	t("a constructor that gives an object", () => { class A { } class B extends A { constructor() { super(); return { a: 1 }; } } return JSON.stringify(new B()); });
	t("the last method counts", () => { class A { ["a"]() { return 1; } a() { return 2; } static b() { return 1; } static ["b"]() { return 3; } } return [new A().a(), A.b()]; });
	t("static prototype", () => { const p = "prototype"; class A { static [p]() { } } });
	t("a static field prototype", () => { const p = "prototype"; class A { static [p] = 1; } });
	t("the key of a field", () => { const log = []; class A { [{ toString() { log.push("k"); return "q"; } }] = 1; } new A(); new A(); return log + JSON.stringify(new A()); });
	t("null comes before the key", () => { const b = null; b[{ toString() { throw new RangeError("asked"); } }] += 1; });
	t("numbers in order", () => { const s = []; const v = (n, x) => ({ valueOf() { s.push(n); return x; } }); try { v(1, Symbol()) * v(2, 1); } catch (e) { s.push(e.name); } v(3, 1) & v(4, 1); return s; });
	t("an accessor in a loop", () => { const a = [1, 2, 3], s = []; Object.defineProperty(a, 1, { get() { return "got"; } }); for (const x of a) s.push(x); return [s, ...a]; });
	t("a call on the left", () => { const f = Function("g", "g() = 1"); f(() => 1); });
	t("two functions in one pattern", () => { const { a, b: { c } = { c: 3 }, ...d } = { a: 1, e: 5, f: 6 }; return [a, c, JSON.stringify(d)]; });
	t("a key is asked once", () => { let n = 0; const k = { toString() { n++; return "a"; } }; const { [k]: v, ...r } = { a: 1, b: 2 }; return [n, v, JSON.stringify(r)]; });
	return out.join("\n");
})();
