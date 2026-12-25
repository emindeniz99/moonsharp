// What a made-up game keeps, and one frame of it: for `pauses` of the host (../JsEngine/Host/Pauses.cs). grow(n) adds n things of 8 objects and a text each, about 1.8 KB;
// frame(writes, garbage) moves so many of them and makes so many small objects that are dead at once; kinds has one thing of each kind.
(function () {
	class Vector { constructor(x, y, z) { this.x = x; this.y = y; this.z = z; } }
	class Thing {
		constructor(id) {
			this.id = id; this.name = "thing " + id; this.position = new Vector(id, 0, 0); this.speed = new Vector(1, 0, 0); this.health = 100; this.target = null;
			this.items = [{ kind: "sword", count: 1 }, { kind: "potion", count: id % 5 }]; this.tags = new Map([["team", id % 4], ["level", 1]]); this.onHit = by => { this.health -= by; };
		}
		update(seconds) { const p = this.position, s = this.speed; p.x += s.x * seconds; if (p.x > 100) p.x = 0; this.target = things[(this.id * 7 + 1) % things.length]; }
	}
	const things = [], shuffle = a => { let s = 1; for (let k = a.length - 1; k > 0; k--) { s = (s * 16807) % 2147483647; const o = s % (k + 1), t = a[k]; a[k] = a[o]; a[o] = t; } return a; };
	let at = 0;
	const kinds = {
		"a number, only its place in the list": k => k, "{}": () => ({}), "{ x, y }": k => ({ x: k, y: 2 }), "{ a .. d } with 4 texts": () => ({ a: "a", b: "b", c: "c", d: "d" }), "{ a .. h }": k => ({ a: k, b: 2, c: 3, d: 4, e: 5, f: 6, g: 7, h: 8 }),
		"[1, 2, 3, 4]": k => [k, 2, 3, 4], "an array of 100 numbers": () => new Array(100).fill(1), "a Float64Array of 100": () => new Float64Array(100), "a text of 20 characters": k => "abcdefghijklmn" + (100000 + k),
		"a function that sees one variable": k => () => k, "a Map with 2 entries": k => new Map([["a", k], ["b", 2]]), "a thing of the game: 8 objects and a text": k => new Thing(k),
	};
	return {
		grow(n) { for (let k = 0; k < n; k++) things.push(new Thing(things.length)); shuffle(things); return things.length; },
		frame(writes, garbage) { for (let k = 0; k < writes; k++) { at = (at + 1) % things.length; things[at].update(.016); } let sum = 0; for (let k = 0; k < garbage; k++) sum += new Vector(k, 1, 2).x; return sum; },
		make(name, n, mixed) { const f = kinds[name], all = new Array(n); for (let k = 0; k < n; k++) all[k] = f(k); return mixed ? shuffle(all) : all; },
	};
})()
