// Numbers in all bases, of all sizes; and for-in over arrays, functions and what a script changes on their prototypes.
(function () {
	const out = []; let h = 0, s = 12345; const r = () => (s = (s * 1103515245 + 12345) % 2147483648) / 2147483648; const add = t => { for (let k = 0; k < t.length; k++) h = (h * 31 + t.charCodeAt(k)) | 0; };
	const f = new Float64Array(1), u = new Uint32Array(f.buffer);
	for (let k = 0; k < 60000; k++) { let x; if (k % 3 === 0) { u[0] = r() * 4294967296; u[1] = r() * 4294967296; x = f[0]; } else x = k % 3 === 1 ? r() : Math.floor(r() * 2 ** (k % 60)) * (k % 2 ? 1 : -1); const t = x.toString(2 + k % 35); add(t); if (k % 6000 < 3) out.push(t.length > 60 ? t.length : t); }
	for (const x of [0, -0, 1, -1, 5e-324, -5e-324, 2.2250738585072014e-308, 2.225073858507201e-308, 1.7976931348623157e308, -1.7976931348623157e308, 2 ** 53, 2 ** 53 - 1, 4503599627370495.5, 0.99999999999999989, 1.9999999999999998, 255.99999999999997, 1 / 3, 1e21, 2 ** 1023]) for (let b = 2; b <= 36; b++) add(x.toString(b)); out.push(h);
	const names = o => { const l = []; for (const k in o) l.push(k); return l.join(); }; const a = [1, 2, , 4]; a.x = 1; function g() { } g.y = 2;
	const all = () => out.push([names(a), names(g), names([]), names(new Uint8Array(2)), names("ab"), names(Object.create([7])), names(class extends g { }), names(new (class { z = 1; })), names(new Map()), names(/a/)].join("|"));
	all(); Array.prototype.more = 1; all(); Array.prototype[5] = 1; all(); delete Array.prototype.more; Array.prototype.length = 0; Object.prototype.deep = 1; all(); delete Object.prototype.deep; Function.prototype.own = 1; all(); delete Function.prototype.own;
	Object.defineProperty(Array.prototype, "hidden", { value: 1, configurable: true, enumerable: false }); all(); delete Array.prototype.hidden; all();
	const m = new Map(), seen = []; for (let k = 0; k < 6; k++) m.set(k, k); for (const [k] of m) { seen.push(k); if (k < 5) { m.delete(k + 1); m.set(k + 10, 1); } if (k === 12) { m.clear(); m.set("new", 1); } if (seen.length > 60) break; } out.push(seen.join()); const e = new Map(), it = e.keys(); e.clear(); e.set(1, 2); out.push([...it].join(), it.next().done); const st = new Set([1]); const walk = st.values(); st.delete(1); st.add(2); st.add(3); st.delete(2); for (let k = 0; k < 20; k++) st.add(k * 5); out.push([...walk].join());
	return out.join("\n");
})()
