// Long literals: those that are only data are one instruction, the others are cut into pieces.
(function () {
	const out = [], ev = globalThis.eval, each = (n, f, by) => Array.from({ length: n }, (_, i) => f(i)).join(by || ",");
	const t = (name, text, f) => { try { out.push(name + ": " + f(ev("(" + text + ")"))); } catch (e) { out.push(name + ": threw " + e.name + " " + e.message); } };
	const sum = a => a.reduce((x, y) => x + (typeof y === "number" ? y : 1), 0), show = v => { const s = JSON.stringify(v); return s.length + s.slice(0, 40) + s.slice(-40); };
	t("numbers", "[" + each(100000, i => i % 7 ? i : -i) + "]", a => [a.length, sum(a), a[99999], Array.isArray(a)]);
	t("texts", "[" + each(50000, i => "'t" + i + "'") + "]", a => [a.length, a[49999], a.indexOf("t777")]);
	t("objects", "[" + each(30000, i => "{ id: " + i + ", name: 'n" + i + "', pos: [" + i + ", 1.5], on: " + !!(i % 2) + ", 'a b': null }") + "]", a => [a.length, show(a[29999]), Object.keys(a[5])]);
	t("one object with many names", "{" + each(40000, i => "k" + i + ": " + i) + "}", o => [Object.keys(o).length, o.k39999, o.none]);
	t("holes", "[" + each(100, i => i % 3 ? i : "") + ",,]", a => [a.length, 0 in a, 1 in a, a.length - Object.keys(a).length, a[99], 99 in a]);
	t("holes after a spread", "[...'ab',,," + each(33, () => "3") + "]", a => [2 in a, 3 in a, a.length, a.lastIndexOf(3)]);
	t("a spread list with holes", "[...[1,,2]," + each(33, () => "3") + "]", a => [1 in a, a[1], a.length]);
	t("a long list that something is done with", "[[" + each(40000, i => i) + "].map(x => x + 1), 5]", a => [a.length, a[0][39999]]);
	t("a function in between", "[" + each(60000, i => i === 30000 ? "() => 5" : i === 50000 ? "...[7, 8]" : i) + "]", a => [a.length, a[30000](), a[50000], a[50001], a[60000]]);
	t("many functions", "[" + each(300, i => i % 40 ? i : "() => " + i) + "]", a => [a.length, a[280](), a[299], a[0]()]);
	t("an object with functions", "{" + each(5000, i => "k" + i + ": " + (i % 100 ? "[" + i + ", { x: " + i + " }]" : "() => " + i)) + "}", o => [Object.keys(o).length, o.k4900(), show(o.k4999), o.k300.name]);
	t("each time a new one", "() => ({ list: [" + each(40, i => "[" + i + "]") + "], o: { a: { b: 1 } } })", f => { const a = f(), b = f(); a.list[0].push(9); a.o.a.b = 2; a.z = 1; a.list.push(1); return [show(b), "z" in b, b.list.length]; });
	t("many names, each time a new one", "() => ({" + each(100, i => "n" + i + ": " + i) + "})", f => { const a = f(), b = f(), c = f(); a.z = 1; delete b.n5; c.n7 = "x"; const d = f(); return [Object.keys(a).length, Object.keys(b).length, "z" in b, "n5" in a, d.n5, d.n7, "z" in d, Object.keys(d).length]; });
	t("special names", "{" + each(40, i => "k" + i + ": 0") + ", __proto__: { up: 1 }, 5: 'five', k3: 'again', 'constructor': 2 }", o => [o.up, o[5], o.k3, o.constructor, Object.keys(o)[0], Object.keys(o).length]);
	t("special values", "[" + each(40, () => "0") + ", -0, 1e400, .1, 'a', `t`, null, true, undefined, -5, 0x10]", a => [1 / a[40], a[41], a[42], a[43], a[44], a[45], a[46], a[47], a[48], a[49], a.length]);
	t("they are like others", "[" + each(40, i => "{ a: " + i + " }") + "]", a => { a[3].b = 1; a[4].a = "x"; let s = ""; for (const x of a.slice(2, 6)) s += JSON.stringify(x); return [s, a.map(x => x.a).join("").length, a.concat([1]).length, Object.getPrototypeOf(a[0]) === Object.prototype]; });
	t("the iterator of a script is not asked", "(() => { const old = Array.prototype[Symbol.iterator]; Array.prototype[Symbol.iterator] = () => { throw new Error('asked'); }; try { return [" + each(100, i => i === 50 ? "(() => 1)()" : i) + "]; } finally { Array.prototype[Symbol.iterator] = old; } })()", a => a.length);
	return out.join("\n");
})()
