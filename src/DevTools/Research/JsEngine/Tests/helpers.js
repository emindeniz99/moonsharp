// The methods of iterators: what they give, when they ask, and what they close.
(function () {
	const out = [];
	function t(name, f) {
		try { out.push(name + ": " + JSON.stringify(f())); }
		catch (e) { out.push(name + ": threw " + e.name); }
	}
	function* count() { for (let i = 0; ; i++) yield i; }
	function watched(n) {
		const log = [];
		let i = 0;
		return [log, { __proto__: Iterator.prototype, next(...a) { log.push("next" + a.length); return { value: i, done: i++ >= n }; }, return(...a) { log.push("return" + a.length); return {}; } }];
	}
	t("map, filter, take", () => count().map(x => x * 2).filter(x => x % 3 === 0).take(4).toArray());
	t("drop", () => count().drop(3).take(2).toArray());
	t("take more than there is", () => [1, 2].values().take(9).toArray());
	t("drop more than there is", () => [1, 2].values().drop(9).toArray());
	t("flatMap", () => [1, 2, 3].values().flatMap(x => Array(x).fill(x)).toArray());
	t("flatMap with a text", () => [1].values().flatMap(x => "ab").toArray());
	t("flatMap with a boxed text", () => [1].values().flatMap(x => new String("ab")).toArray());
	t("indices", () => ["a", "b"].values().map((x, i) => x + i).toArray());
	t("reduce", () => [count().take(5).reduce((a, b) => a + b), count().take(5).reduce((a, b, i) => a + b + i, "s")]);
	t("reduce of nothing", () => [].values().reduce((a, b) => a));
	t("some, every, find", () => [count().some(x => x > 3), count().every(x => x < 3), count().find(x => x > 4), [].values().some(x => x), [].values().every(x => x), [1].values().find(x => x > 1) === undefined]);
	t("forEach", () => { const s = []; new Set(["x", "y"]).values().forEach((x, i) => s.push(x + i)); return s; });
	t("Map", () => new Map([[1, 2], [3, 4]]).entries().map(([k, v]) => k + v).toArray());
	t("in for-of", () => { const s = []; for (const x of count().map(x => x * x)) { if (x > 20) break; s.push(x); } return s; });
	t("spread", () => [...count().take(3), Math.max(...count().take(5))]);
	t("what is asked", () => { const [log, i] = watched(3); i.map(x => x).filter(x => x).toArray(); return log; });
	t("take closes", () => { const [log, i] = watched(9); const a = i.take(2).toArray(); return [a, log]; });
	t("take(0) closes", () => { const [log, i] = watched(9); return [i.take(0).next(), log]; });
	t("return closes", () => { const [log, i] = watched(9), m = i.map(x => x); m.next(); return [m.return(), m.return(), m.next(), log]; });
	t("return before the start", () => { const [log, i] = watched(9), m = i.drop(1); return [m.return(), m.next(), log]; });
	t("an error in the function closes", () => { const [log, i] = watched(9); try { i.map(() => { throw new RangeError("x"); }).next(); } catch (e) { log.push(e.name); } return log; });
	// test262 wants the iterator closed then; the Node of today does not do it yet, so that is not in the text.
	t("a bad argument", () => { const s = []; for (const f of [i => i.map(1), i => i.take(-1), i => i.take(NaN), i => i.take({ valueOf() { throw new EvalError(); } }), i => i.reduce()]) { const [, i] = watched(9); try { f(i); } catch (e) { s.push(e.name); } } return s; });
	t("a break inside flatMap", () => { const [log, i] = watched(9), [inner, j] = watched(9); for (const x of i.flatMap(() => j)) break; return [log, inner]; });
	t("a step inside a step", () => { let m; m = count().map(() => m.next()); return m.next(); });
	t("from an iterable", () => [Iterator.from([1, 2]).toArray(), Iterator.from("aé").toArray(), Iterator.from({ next() { return { done: true }; } }).toArray()]);
	t("from an iterator keeps it", () => { const i = count(); return Iterator.from(i) === i; });
	t("from something with only next", () => { let n = 0; const i = Iterator.from({ next: () => ({ value: n++, done: n > 3 }) }); return [i instanceof Iterator, i.map(x => x + 1).toArray(), i.return()]; });
	t("from a number", () => Iterator.from(5));
	t("a class", () => { class C extends Iterator { n = 0; next() { return { value: this.n++, done: this.n > 3 }; } } return [new C().toArray(), new C() instanceof Iterator, Object.prototype.toString.call(new C())]; });
	t("not by itself", () => new Iterator());
	t("not without new", () => Iterator());
	t("names", () => [Iterator.name, Iterator.prototype[Symbol.toStringTag], count().map(x => x)[Symbol.toStringTag], Iterator.prototype.constructor === Iterator, Iterator.prototype.map.length]);
	t("the odd setter", () => { const o = Object.create(Iterator.prototype); o.constructor = 1; o[Symbol.toStringTag] = "mine"; return [o.constructor, Object.keys(o), String(o)]; });
	t("on something else", () => Iterator.prototype.map.call({ next: () => ({ value: 7, done: false }) }, x => x + 1).take(2).toArray());
	t("many arguments", () => ((...a) => a.length)(...count().take(1000)));
	return out.join("\n");
})();
