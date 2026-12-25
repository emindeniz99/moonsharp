// Tables of data: objects with the same names, with one name more, fewer, other or twice, in another order, and more than 16 of them.
(function () {
	const out = [], show = t => { const v = (0, eval)("(" + t + ")"); out.push(JSON.stringify(v), Object.keys(v).length); return v; };
	const row = (k, more = "") => `{ "name": "n${k % 3}", 'type': "Airport", at: [${k}, -${k}], id: ${k}${more} }`;
	const rows = n => Array.from({ length: n }, (_, k) => row(k, k % 7 === 3 ? ", more: null" : k % 7 === 5 ? ", name: 5" : k % 11 === 6 ? ", inside: " + row(k + 100) : ""));
	show("[" + rows(60).join() + "]"); show("{" + rows(60).map((r, k) => "k" + k + ": " + r).join() + "}");
	const wide = (n, f) => "{" + Array.from({ length: n }, (_, k) => f(k) + ": " + k).join() + "}";
	for (const n of [15, 16, 17, 18, 40]) show("[" + [wide(n, k => "a" + k), wide(n, k => "a" + k), wide(n, k => "a" + (k === n - 1 ? 0 : k)), wide(n, k => "a" + (k === n - 1 ? "x" : k)), wide(n, k => "a" + (n - k)), wide(n, k => k === 3 ? "a2" : "a" + k)].join() + "]");
	const two = show("[" + [row(1), row(1), row(1)].join() + ",1,2,3,4,5,6,7,8,9,10,11,12,13,14,15,16,17,18,19,20,21,22,23,24,25,26,27,28,29,30]"); two[0].name = "changed"; two[1].fresh = 1; delete two[2].type; out.push(JSON.stringify(two.slice(0, 3)));
	out.push(['a', 'ab', "ab", 'ba', "aXb", "aYb", '', "0123456789012345678901234", "01234567890123456789012345", "\u0000a", "\x00a"].map(t => t.length + t).join());
	show("[{ __proto__: null, a: 1 }," + rows(20) + "]"); show("[{ 1: 1, a: 1 }," + rows(20) + "]"); show("[{ get a() { return 1; } }," + rows(20) + "]");
	return out.join("\n");
})()
