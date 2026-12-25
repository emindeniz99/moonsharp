// Math.floor(x) and the like, which the engine calls by one instruction: the same as through apply, also when a script changes Math.
const values = [0, -0, 1, -1, 0.5, -0.5, 1.5, 2.5, -2.5, 7, 1e-320, 1e300, -1e300, 4294967297, 0.49999999999999994, NaN, Infinity, -Infinity, "3", "x", null, undefined, true, { valueOf() { return 9.5; } }, [4]];
const one = {
  floor: x => Math.floor(x), ceil: x => Math.ceil(x), round: x => Math.round(x), trunc: x => Math.trunc(x), abs: x => Math.abs(x), sign: x => Math.sign(x), sqrt: x => Math.sqrt(x),
  sin: x => Math.sin(x), cos: x => Math.cos(x), tan: x => Math.tan(x), atan: x => Math.atan(x), exp: x => Math.exp(x), log: x => Math.log(x),
};
const two = { min: (x, y) => Math.min(x, y), max: (x, y) => Math.max(x, y), pow: (x, y) => Math.pow(x, y), atan2: (x, y) => Math.atan2(x, y), imul: (x, y) => Math.imul(x, y), hypot: (x, y) => Math.hypot(x, y) };
let wrong = 0, count = 0;
for (let round = 0; round < 2; round++) {
  for (const name in one) for (const x of values) { count++; if (!Object.is(one[name](x), Math[name].apply(null, [x]))) { wrong++; console.log("wrong", name, x); } }
  for (const name in two) for (const x of values) for (const y of values) { count++; if (!Object.is(two[name](x, y), Math[name].apply(null, [x, y]))) { wrong++; console.log("wrong", name, x, y); } }
}
console.log(count, wrong);
for (const v of [5n, Symbol("s"), { valueOf() { throw new Error("mine"); } }]) try { console.log(Math.floor(v)); } catch (e) { console.log(e.name + ": " + e.message); }
const r = Math.random(); console.log(r >= 0 && r < 1, Math.floor(Math.random() * 3) < 3, Math.max(1, Math.min(7, Math.abs(-3 * 2))));
let x = 5, y = 2; x = Math.max(x, y * 4); y = Math.min(y - 5, x); console.log(x, y, Math.floor(-x / 3) + Math.ceil(y / 2));
console.log(Math.max(), Math.min(1), Math.max(1, 2, 3), Math.floor(), Math.max(...[4, 9]));
{ const f = x => Math.max(x, x = 2) * 10 + x, g = x => Math.min(x, (x = 9, 7)); console.log(f(5), f(1), g(3)); }
const at = { x: 3, y: 4, half() { return Math.floor(this.x / 2) + Math.hypot(this.x, this.y); } }; console.log(at.half());
// A Math of its own, in a function and in a block.
function shadow(Math) { return Math.floor(2.5); } console.log(shadow({ floor: v => "mine " + v }));
{ const Math = { abs: () => "block" }; console.log(Math.abs(-1)); }
// The script changes it.
const floor = Math.floor, tile = v => Math.floor(v / 10), noise = () => Math.random();
console.log(tile(57)); Math.floor = v => "other " + v; console.log(tile(57)); Math.floor = floor; console.log(tile(57));
let seed = 1; Math.random = () => seed++; console.log(noise(), noise());
Math.clamp = (v, a, b) => Math.min(Math.max(v, a), b); console.log(Math.clamp(12, 0, 9), tile(41));
Math.floor = Math.ceil; console.log(tile(41)); delete Math.floor; try { tile(41); } catch (e) { console.log(e.name + ": " + e.message); }
Math.floor = floor; console.log(tile(41));
const real = Math; globalThis.Math = { floor: real.sqrt, __proto__: real }; console.log(tile(90), Math.abs(-2)); globalThis.Math = real; console.log(tile(90));
Object.defineProperty(Math, "abs", { get() { return v => "getter " + v; }, configurable: true }); const dist = v => Math.abs(v); console.log(dist(-1), dist(-1));
