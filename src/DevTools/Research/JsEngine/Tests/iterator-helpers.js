// Each line with Node. What Node 22 does differently from the standard of today is not here: whether an argument that is wrong closes the iterator.
(function () {
	const out = [];
	function show(v) {
		if (v === null || v === undefined || typeof v === 'number' || typeof v === 'boolean') return Object.is(v, -0) ? '-0' : String(v);
		if (typeof v === 'string') return "'" + v + "'";
		if (typeof v === 'symbol') return v.toString();
		if (typeof v === 'function') return 'function ' + v.name;
		if (Array.isArray(v)) return '[' + v.map(show).join() + ']';
		if (v instanceof Map) return 'Map{' + [...v].map(([k, x]) => show(k) + '=>' + show(x)).join() + '}';
		if (v instanceof Set) return v.constructor.name + '{' + [...v].map(show).join() + '}';
		return '{' + Object.keys(v).map(k => k + ':' + show(v[k])).join() + '}';
	}
	function t(name, f) {
		let r;
		try { r = show(f()); } catch (e) { r = 'threw ' + (e && e.name ? e.name + ': ' + e.message : show(e)); }
		out.push(name + ': ' + r);
	}
	function kind(f) { try { f(); return 'fine'; } catch (e) { return e.name; } }
	function* count(log, to = 5) { try { for (let i = 1; i <= to; i++) { log && log.push('give ' + i); yield i; } return 'ret'; } finally { log && log.push('closed'); } }
	// An iterator by hand that says what is asked of it.
	function hand(log, items) {
		let i = 0;
		return { __proto__: Iterator.prototype, get next() { log.push('get next'); return function () { log.push('next'); return i < items.length ? { value: items[i++], done: false } : { value: 'end', done: true }; }; },
			get return() { log.push('get return'); return function (...a) { log.push('return ' + a.length); return {}; }; } };
	}

	t('map', () => [...count().map((x, i) => [x * 2, i])]);
	t('map, by hand', () => { const i = count(null, 2).map(x => -x); return [i.next(), i.next(), i.next(), i.next()]; });
	t('filter', () => [...count().filter((x, i) => x % 2 || i === 3)]);
	t('take', () => [0, 1, 3, 9, Infinity, 2.9, -0.5, '2'].map(n => [...count().take(n)]));
	t('drop', () => [0, 1, 3, 9, Infinity, 2.9, -0.5, '2'].map(n => [...count().drop(n)]));
	t('take and drop, wrong', () => ['take', 'drop'].map(m => [undefined, NaN, -1, 'x', {}, Symbol()].map(n => kind(() => count()[m](n)))));
	t('take, wrong, text', () => count().take(-1));
	t('flatMap', () => [...count().flatMap((x, i) => [x, [i]])]);
	t('flatMap of all kinds', () => [...count().flatMap(x => x === 1 ? [] : x === 2 ? new Set([7, 8]) : x === 3 ? count(null, 2) : x === 4 ? { next() { return { done: true }; } } : new Map([[1, 2]]))]);
	t('flatMap of a text', () => [...count().flatMap(x => 'ab')]);
	t('flatMap of a text object', () => [...count(null, 1).flatMap(x => new String('ab'))]);
	t('flatMap of a number', () => [...count().flatMap(x => x)]);
	t('a chain', () => count(null, 100).filter(x => x % 3 === 0).map(x => x * x).drop(2).take(4).flatMap(x => [x, -x]).toArray());
	t('reduce', () => [count().reduce((a, b, i) => a + b * i, 10), count().reduce((a, b, i) => a + '(' + b + ',' + i + ')'), [undefined].values().reduce(() => 1), [].values().reduce(() => 1, undefined)]);
	t('reduce of nothing', () => [].values().reduce((a, b) => a));
	t('toArray', () => [count().toArray(), [].values().toArray(), new Set([1, 1, 2]).values().toArray(), 'aé😀'[Symbol.iterator]().toArray()]);
	t('forEach', () => { const log = []; return [count(null, 3).forEach((x, i) => log.push(x, i)), log]; });
	t('some', () => [count().some(x => x > 3), count().some(x => x > 9), [].values().some(() => true)]);
	t('every', () => [count().every(x => x > 3), count().every(x => x < 9), [].values().every(() => false)]);
	t('find', () => [count().find(x => x > 3), count().find(x => x > 9), count().find((x, i) => i === 2)]);
	t('some closes', () => { const log = []; count(log).some(x => x === 2); return log; });
	t('every closes', () => { const log = []; count(log).every(x => x !== 2); return log; });
	t('find closes', () => { const log = []; count(log).find(x => x === 2); return log; });
	t('take closes', () => { const log = []; return [[...count(log).take(2)], log]; });
	t('take(0) closes', () => { const log = [], i = hand(log, [1]).take(0); return [i.next(), i.next(), log]; });
	t('nothing before the first next', () => { const log = []; const i = hand(log, [1]).map(x => x); log.push('made'); i.next(); return log; });
	t('order of all', () => { const log = []; return [hand(log, [1, 2, 3]).filter(x => x > 1).map(x => x + 1).toArray(), log]; });
	t('drop asks', () => { const log = []; return [[...hand(log, [1, 2, 3]).drop(2)], log]; });
	t('return of a helper', () => { const log = [], i = hand(log, [1, 2]).map(x => x); i.next(); return [i.return(), i.return(), i.next(), log]; });
	t('return before the first', () => { const log = [], i = hand(log, [1, 2]).map(x => x); return [i.return(5), i.next(), log]; });
	t('return in flatMap', () => { const log = [], i = hand(log, [1, 2]).flatMap(() => count(log)); i.next(); return [i.return(), i.next(), log]; });
	t('for-of leaves a helper', () => { const log = []; for (const x of count(log).map(x => x).filter(x => x)) break; return log; });
	t('spread of a helper in a call', () => Math.max(...count().map(x => x * 3)));
	t('a pattern', () => { const log = []; const [a, b] = count(log).map(x => x * 2); return [a, b, log]; });
	for (const m of ['map', 'filter', 'flatMap'])
		t(m + ' throws', () => { const log = [], i = count(log)[m](() => { throw new RangeError('no'); }); let e; try { i.next(); } catch (x) { e = x.message; } return [e, i.next(), log]; });
	for (const m of ['forEach', 'some', 'every', 'find', 'reduce'])
		t(m + ' throws', () => { const log = []; try { count(log)[m](() => { throw new RangeError('no'); }); } catch (x) { log.push(x.message); } return log; });
	t('next throws', () => { const log = []; const i = { __proto__: Iterator.prototype, next() { throw new RangeError('next'); }, return() { log.push('return'); } }; return [kind(() => i.toArray()), kind(() => i.map(x => x).next()), log]; });
	t('done throws', () => { const log = []; const i = { __proto__: Iterator.prototype, next() { return { get done() { throw new RangeError('done'); } }; }, return() { log.push('return'); } }; return [kind(() => i.some(x => x)), log]; });
	t('return throws', () => { const i = { __proto__: Iterator.prototype, next() { return { value: 1, done: false }; }, return() { throw new RangeError('return'); } }; i.some(x => x); });
	t('both throw', () => { const i = { __proto__: Iterator.prototype, next() { return { value: 1, done: false }; }, return() { throw new RangeError('return'); } }; i.some(x => { throw new RangeError('call'); }); });
	t('no object from next', () => ({ __proto__: Iterator.prototype, next() { return 1; } }).toArray());
	t('next is no function', () => [{}, { next: 5 }, { next: 'a' }].map(o => kind(() => Iterator.prototype.map.call(o, x => x).next())));
	t('next is a number in for-of', () => [[...'ab'], kind(() => { for (const x of { [Symbol.iterator]() { return { next: 1 }; } }); }), kind(() => { const [a] = { [Symbol.iterator]() { return { next: 0 }; } }; })]);
	t('in itself', () => { const i = count().map(() => i.next()); return i.next(); });
	t('return in itself', () => { const i = count().map(() => i.return()); return i.next(); });
	t('no function', () => ['map', 'filter', 'flatMap', 'forEach', 'some', 'every', 'find', 'reduce'].map(m => [undefined, {}, 'a'].map(f => kind(() => count()[m](f)))));
	t('no iterator', () => ['map', 'filter', 'flatMap', 'forEach', 'some', 'every', 'find', 'reduce', 'toArray', 'take', 'drop'].map(m => [undefined, 1, 'a'].map(o => kind(() => Iterator.prototype[m].call(o, x => x)))));
	t('called on something, text', () => Iterator.prototype.map.call(1, x => x));
	t('next of a helper on something else', () => kind(() => count().map(x => x).next.call({})) + kind(() => count().map(x => x).return.call({})));
	t('an endless one', () => { function* all() { let i = 0; while (true) yield i++; } return all().filter(x => x % 2).map(x => x * x).take(4).toArray(); });

	t('from', () => [Iterator.from([1, 2]).toArray(), Iterator.from('añ😀').toArray(), Iterator.from(new Map([[1, 2]])).toArray(), Iterator.from({ i: 0, next() { return { value: this.i, done: this.i++ > 2 }; } }).toArray()]);
	t('from gives the same', () => { const i = [1].values(), g = count(); return [Iterator.from(i) === i, Iterator.from(g) === g, Iterator.from({ [Symbol.iterator]() { return g; } }) === g]; });
	t('from wraps', () => { const log = [], o = { next(...a) { log.push('next ' + a.length); return { value: 1, done: false }; }, return(...a) { log.push('return ' + a.length); return { x: 1 }; } }, i = Iterator.from(o); return [i === o, i instanceof Iterator, i.next(5), i.return(6), log, Iterator.from({ next() { } }).return()]; });
	t('from wraps, next as it is', () => Iterator.from({ next() { return 5; } }).next());
	t('from something else', () => [undefined, null, 1, true, Symbol()].map(o => kind(() => Iterator.from(o))));
	t('from, not iterable', () => [{ [Symbol.iterator]: 1 }, { [Symbol.iterator]() { return 1; } }].map(o => kind(() => Iterator.from(o))));

	t('the constructor', () => [kind(() => Iterator()), kind(() => new Iterator), new (class A extends Iterator { x = 1; }) instanceof Iterator, typeof Iterator, Iterator.name, Iterator.length, Iterator.prototype === Object.getPrototypeOf(Object.getPrototypeOf([].values()))]);
	t('a class of its own', () => { class Up extends Iterator { i = 0; next() { return { value: this.i, done: this.i++ >= 3 }; } } return [new Up().map(x => x + 1).toArray(), [...new Up()], new Up().take(1) instanceof Up]; });
	t('tags', () => [{}.toString.call(count().map(x => x)), Iterator.prototype[Symbol.toStringTag], {}.toString.call(Iterator.from({ next() { } })), Iterator.prototype.constructor === Iterator]);
	t('the tag of the prototype', () => { 'use strict'; const o = Object.create(Iterator.prototype); o[Symbol.toStringTag] = 'mine'; return [o[Symbol.toStringTag], kind(() => { Iterator.prototype[Symbol.toStringTag] = 'x'; }), Iterator.prototype[Symbol.toStringTag]]; });
	t('names and lengths', () => ['map', 'filter', 'take', 'drop', 'flatMap', 'reduce', 'toArray', 'forEach', 'some', 'every', 'find'].map(m => Iterator.prototype[m].name + Iterator.prototype[m].length));

	// ---- sets ----
	const A = new Set([1, 2, 3]), B = new Set([4, 3, 2]), all = ['union', 'intersection', 'difference', 'symmetricDifference', 'isSubsetOf', 'isSupersetOf', 'isDisjointFrom'];
	for (const m of all) t(m, () => [A[m](B), B[m](A), A[m](A), A[m](new Set), new Set()[m](A), A[m](new Set([2])), new Set([2])[m](A), A[m](new Map([[3, 1], [0, 0]])), A[m](new Set([7, 8, 9, 10]))]);
	t('order of an intersection', () => [new Set([1, 2, 3, 4, 5]).intersection(new Set([5, 4, 2])), new Set([5, 4, 2]).intersection(new Set([1, 2, 3, 4, 5]))]);
	t('set-like', () => {
		const log = [];
		function like(size, has) { return { get size() { log.push('size'); return { valueOf() { log.push('valueOf'); return size; } }; }, get has() { log.push('get has'); return x => { log.push('has ' + x); return has.includes(x); }; },
			get keys() { log.push('get keys'); return () => { log.push('keys'); let i = 0; return { get next() { log.push('get next'); return () => { log.push('next'); return { value: has[i], done: i++ >= has.length }; }; }, return() { log.push('return'); return {}; } }; }; } }; }
		return all.map(m => { log.length = 0; const x = [A[m](like(1, [2, 9])), log.join()]; log.length = 0; return [m, x, A[m](like(9, [2, 9])), log.join()]; });
	});
	t('wrong ones', () => all.map(m => [undefined, 1, 'a', [], {}, { size: NaN }, { size: -1 }, { size: 1 }, { size: 1, has: 1 }, { size: 1, has() { } }, { size: 5, has() { }, keys() { return 1; } }, { size: 0, has() { }, keys() { return 1; } }, { size: 0, has() { }, keys() { return {}; } }].map(o => kind(() => A[m](o)))));
	t('wrong ones, text', () => A.union({ size: -1 }));
	t('wrong this', () => all.map(m => kind(() => A[m].call(new Map, A))));
	t('sizes', () => [2.9, Infinity, '3'].map(size => A.isSubsetOf({ size, has: () => true, keys() { } })));
	t('has changes the set', () => { const s = new Set([1, 2, 3]); return [s.difference({ size: 9, has(x) { if (x === 1) { s.delete(2); s.add(7); } return x === 7; }, keys() { } }), s]; });
	t('has empties the set', () => { const s = new Set([1, 2, 3]); return [s.isSubsetOf({ size: 9, has(x) { s.clear(); return true; }, keys() { } }), s]; });
	t('next changes the set', () => { const s = new Set([1, 2, 3]); return [s.symmetricDifference({ size: 1, has() { }, *keys() { yield 5; s.add(6); yield 6; s.delete(1); yield 1; } }), s]; });
	t('-0', () => [...new Set([1]).union({ size: 1, has() { }, keys() { return [-0].values(); } })].map(x => 1 / x));
	t('no species', () => { class S extends Set { } return [new S([1]).union(new S([2])).constructor === Set, new S([1]).union(new S([2])) instanceof S]; });
	t('has throws', () => A.intersection({ size: 9, has() { throw new RangeError('has'); }, keys() { } }));
	t('names of the set methods', () => all.map(m => A[m].name + A[m].length));

	t('groupBy', () => [Map.groupBy([1, 2, 3, 4], x => x % 2 ? 'odd' : 'even'), Map.groupBy('abca', (x, i) => i > 1), Map.groupBy([], x => x), Map.groupBy([1, 2, 3], x => ({ valueOf() { } })).size]);
	t('groupBy, keys', () => { const m = Map.groupBy([1, 2, 3, 4], x => [-0, 0, NaN, NaN][x - 1]); return [m, 1 / [...m.keys()][0]]; });
	t('groupBy closes', () => { const log = []; try { Map.groupBy(count(log), x => { throw new RangeError('no'); }); } catch (e) { log.push(e.message); } return log; });
	t('groupBy, wrong', () => [[], [[1]], [5, x => x], [null, x => x], [{}, x => x]].map(a => kind(() => Map.groupBy(...a))));

	// ---- URIs ----
	const chars = Array.from({ length: 300 }, (_, i) => String.fromCharCode(i)).join('') + '\u07ff\u0800\uffff\ud7ff\ue000😀𐀀\udbff\udfff';
	for (const f of [encodeURI, encodeURIComponent, escape]) t(f.name, () => [f(chars), f(), f(null), f(''), f('abc'), f({ toString: () => 'a b' }), f.length]);
	t('and back', () => [decodeURI(encodeURI(chars)) === chars, decodeURIComponent(encodeURIComponent(chars)) === chars, unescape(escape(chars)) === chars]);
	t('decodeURI leaves', () => [decodeURI('%3B%2f%3F%3A%40%26%3D%2B%24%2C%23%41%25%20'), decodeURIComponent('%3B%2f%3F%3A%40%26%3D%2B%24%2C%23%41%25%20')]);
	t('unescape', () => ['%', '%4', '%41', '%u0041', '%u004', '%uXXXX', '%%41', '%E9%u2603%zz', 'a%u12%41', '%U0041'].map(unescape));
	t('halves', () => ['\ud800', '\udc00', '\ud800a', 'a\udc00\ud800', '\ud800\ud800\udc00'].map(s => kind(() => encodeURI(s)) + kind(() => encodeURIComponent(s))));
	t('bad ones', () => ['%', '%1', '%G1', '%80', '%C0%80', '%C1%BF', '%C2', '%C2%', '%C2%20', '%C2a%80', '%E0%80%80', '%E0%9F%BF', '%E0%A0%80', '%ED%A0%80', '%ED%9F%BF', '%EF%BF%BF', '%F0%80%80%80', '%F0%90%80%80', '%F4%8F%BF%BF', '%F4%90%80%80', '%F5%80%80%80', '%FF', 'a%C3%A4b%C3'].map(s => kind(() => decodeURIComponent(s))));
	t('the error', () => decodeURI('%E4'));
	t('all bytes', () => { let s = ''; for (let i = 0; i < 256; i++) { const h = '%' + (i < 16 ? '0' : '') + i.toString(16); s += kind(() => decodeURI(h))[0]; } return s; });

	// ---- weak references ----
	t('WeakRef', () => { const o = {}, s = Symbol('s'), w = new WeakRef(o); return [w.deref() === o, new WeakRef(s).deref() === s, new WeakRef(Symbol.iterator).deref() === Symbol.iterator, w instanceof WeakRef, {}.toString.call(w), new (class extends WeakRef { })(o).deref() === o, new WeakRef(t).deref() === t]; });
	t('WeakRef, wrong', () => [undefined, null, 1, 'a', true, Symbol.for('x')].map(v => kind(() => new WeakRef(v))).concat(kind(() => WeakRef({})), kind(() => WeakRef.prototype.deref.call({}))));
	t('it stays for the whole job', () => { const all = []; for (let i = 0; i < 20000; i++) all.push(new WeakRef({ i })); let n = 0; for (const w of all) n += w.deref().i >= 0; return n; });
	t('FinalizationRegistry', () => { const r = new FinalizationRegistry(() => { }), a = {}, b = {}, k = {}; return [r.register(a, 1), r.register(b, 2, k), r.register(b, 3, k), r.unregister(k), r.unregister(k), r.unregister(a), {}.toString.call(r), r.register(Symbol('a'), 1)]; });
	t('FinalizationRegistry, wrong', () => { const r = new FinalizationRegistry(() => { }), o = {}; return [() => new FinalizationRegistry, () => FinalizationRegistry(() => { }), () => r.register(1), () => r.register(), () => r.register(Symbol.for('x')), () => r.register(o, o), () => r.register(o, 1, 1), () => r.register(o, 1, o), () => r.unregister(), () => r.unregister(1), () => r.register.call({}, o), () => r.unregister.call(new WeakRef(o), o)].map(kind); });
	return out.join('\n');
})()
