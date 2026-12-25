// What one of each takes in memory, in bytes: makes many, keeps them, and asks how much more is in use after a collection. `program LIST` with this file in LIST, as in README.md.
(function () {
	const n = 40000, all = new Array(n).fill(null), out = [];
	const size = (what, make, each = 1) => {
		for (let k = 0; k < n; k++) all[k] = null;
		make(0); make(1);
		const before = used();
		for (let k = 0; k < n; k++) all[k] = make(k);
		const after = used();
		out.push([what, ((after - before) / n / each).toFixed(1)].join("\t"));
	};
	class Point { constructor(x, y) { this.x = x; this.y = y; } }
	class Six { constructor(x) { this.a = x; this.b = x; this.c = x; this.d = x; this.e = x; this.f = x; } }
	size("nothing", k => k);
	size("{}", k => ({}));
	size("{ a }", k => ({ a: k }));
	size("{ a, b, c, d }", k => ({ a: k, b: k, c: k, d: k }));
	size("{ a .. e }", k => ({ a: k, b: k, c: k, d: k, e: k }));
	size("{ a .. h }", k => ({ a: k, b: k, c: k, d: k, e: k, f: k, g: k, h: k }));
	size("new Point(x, y)", k => new Point(k, k));
	size("new of a class with 6 fields", k => new Six(k));
	size("an object that gets 8 names one by one", k => { const o = {}; o.a = k; o.b = k; o.c = k; o.d = k; o.e = k; o.f = k; o.g = k; o.h = k; return o; });
	size("[]", k => []);
	size("[1, 2]", k => [k, k]);
	size("[] with 1 push", k => { const a = []; a.push(k); return a; });
	size("[] with 10 pushes", k => { const a = []; for (let i = 0; i < 10; i++) a.push(i); return a; });
	size("an item of an array of 1,000 numbers", k => k % 100 ? 0 : Array.from({ length: 1000 }, (_, i) => i), 10);
	size("the same with fractions", k => k % 100 ? 0 : Array.from({ length: 1000 }, (_, i) => i + .5), 10);
	size("an item of an array of 1,000 with { x, y }", k => k % 100 ? 0 : Array.from({ length: 1000 }, (_, i) => ({ x: i, y: i })), 10);
	size("a function that sees no variable", k => () => 1);
	size("a function that sees a constant", k => () => k);
	size("a function that sees a variable of its own", k => { let x = k; return () => x++; });
	size("a function() with a prototype not asked for", k => function () { });
	size("a text of 10 characters", k => "abcd" + (100000 + k));
	size("a text of 100 characters", k => "abcd".repeat(23) + (10000000 + k));
	size("a joined text, 300 characters, not read", k => "abcd".repeat(50) + ("abcd".repeat(24) + k));
	size("a piece of 5 characters of a long text", (t => k => t.substr(k % 1000, 5))("0123456789".repeat(1000)));
	size("a piece of 1,000 characters of a long text", (t => k => t.substr(k % 1000, 1000))("0123456789".repeat(1000)));
	size("new Map()", k => new Map());
	size("an entry of a Map of 1,000", k => k % 100 ? 0 : new Map(Array.from({ length: 1000 }, (_, i) => [i, i])), 10);
	size("an entry of a Set of 1,000", k => k % 100 ? 0 : new Set(Array.from({ length: 1000 }, (_, i) => i)), 10);
	size("an entry of an object as a map, 1,000", k => { if (k % 100) return 0; const o = {}; for (let i = 0; i < 1000; i++) o["k" + i] = i; return o; }, 10);
	size("a Promise that is done", k => Promise.resolve(k));
	size("a Promise that waits, with a then", k => { const p = new Promise(() => { }); p.then(() => 1); return p; });
	size("a generator that was begun", k => { const g = (function* () { yield k; })(); g.next(); return g; });
	size("a call of an async function that waits", (never => k => (async () => { await never; return k; })())(new Promise(() => { })));
	size("a Date", k => new Date(k));
	size("/a/", k => /a/);
	size("a result of exec", k => /(a)(b)?/.exec("xa"));
	size("an Error", k => new Error("x"));
	size("a big integer", k => 12345678901234567890n + BigInt(k));
	size("a Uint8Array of 16", k => new Uint8Array(16));
	print(out.join("\n"));
})();
