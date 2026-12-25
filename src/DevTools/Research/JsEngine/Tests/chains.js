// a.b.c, list[i].x and m[i][j]: reads that the engine does at once, with everything that is not the usual case.
const show = (...l) => console.log(l.map(x => x === undefined ? "undefined" : typeof x === "string" ? x : JSON.stringify(x)).join(" "));
const attempt = f => { try { return f(); } catch (e) { return e.name + ": " + e.message; } };
class Vec { constructor(x, y) { this.x = x; this.y = y; } get sum() { return this.x + this.y; } }
class Unit { constructor(x) { this.pos = new Vec(x, 1); this.target = null; this.list = [1, 2, x]; } get other() { return this.target; } }
const a = new Unit(3), b = new Unit(5); a.target = b; b.target = a;
const units = [a, b, , a], grid = [[1, 2, 3], [4, 5, 6], [7, , 9]];
const reads = {
  two: u => u.pos.x, three: u => u.target.pos.y, four: u => u.target.target.pos.x, getter: u => u.target.pos.sum, middle: u => u.other.pos.x, none: u => u.pos.z, deeper: u => u.pos.z.w,
  item: (u, i) => u.list[i], length: u => u.list.length, second: u => u.target.list.length, far: (u, i) => u.target.list[i], text: u => u.name.length, proto: u => u.pos.constructor.name,
};
for (let round = 0; round < 3; round++)
  for (const name in reads) show(name, ...[0, 2, 7, -1, 1.5, "1", "length"].map(i => attempt(() => reads[name](a, i))));
const at = (l, i) => l[i].pos.x, cell = (g, i, j) => g[i][j], last = (g, i) => g[i].length, part = (g, i, j) => g[i + 1][j - 1];
for (let round = 0; round < 3; round++) {
  show([0, 1, 2, 3, 4].map(i => attempt(() => at(units, i))));
  show([[0, 0], [2, 1], [2, 2], [3, 0], [1, 9], [1, "0"], [0.5, 0]].map(([i, j]) => attempt(() => cell(grid, i, j) === undefined ? "none" : cell(grid, i, j))));
  show([0, 1, 2, 3].map(i => attempt(() => last(grid, i))), attempt(() => part(grid, 0, 2)), attempt(() => part(grid, 5, 2)));
}
// Other shapes at the same place, and what was usual changes.
show([a, { pos: { y: 1, x: "own" } }, { pos: new Vec(8, 8) }, { __proto__: b }, { pos: null }, { pos: "text" }, { pos: [1] }, 5].map(u => attempt(() => reads.two(u) === undefined ? "none" : reads.two(u))));
a.pos.x = 30; show(reads.two(a), at(units, 0)); a.pos = { x: 31 }; show(reads.two(a), at(units, 0)); delete a.pos; show(attempt(() => reads.two(a)));
Object.defineProperty(a, "pos", { get() { show("asked"); return { x: 32 }; }, configurable: true }); show(reads.two(a), at(units, 0));
Unit.prototype.pos = { x: "proto" }; delete a.pos; show(reads.two(a)); delete Unit.prototype.pos;
Array.prototype[2] = a; show(units[2] === a, attempt(() => units[2].target.pos.x)); delete Array.prototype[2];
grid[1] = "text"; show(cell(grid, 1, 0), last(grid, 1)); grid[1] = { 0: "o", length: "l" }; show(cell(grid, 1, 0), last(grid, 1)); grid[1] = new Uint8Array([7, 8]); show(cell(grid, 1, 1), last(grid, 1));
// The variable in the middle is still one, and the target can be in the chain.
{ let u = b; const p = u.target; const q = p.list; show(q[0], p.list.length, q.length); u = u.target.list; show(u); let v = b; v = v.target.target.pos.x; show(v); }
{ let i = 0; const l = [[0, 1], [1, 0]]; i = l[i][i + 1]; i = l[i][i]; show(i, l[l[0][1]][l[1][0]]); }
show(attempt(() => { let u = a; while (true) u = u.list.missing.x; }));
