// A colon behind ? ( ): the other half of the condition, or the result of an arrow function.
const b = 1, t = true as boolean;
const f = t ? (b) : (c: number) => 2;
const g = t ? (b) : c => 2;
const h = t ? (x: number) => x : (y: number) => y + 1;
const i = t ? (x: number): number => x : (y: number): number => y + 1;
const j = t ? (b, 5) : null;
console.log(f, g, h(1), i(2), j);
const x = 3, k = (n: number) => n > 2 ? (y: number) => ({ y }) : (z: number) => ({ z });
const m = t ? ((b)) : async (c: number): Promise<number> => { return t ? (c) : c; };
const q = (t ? (b) : c => { const r = t ? (x) : z => z; return r; });
console.log(k(3)(4), k(1)(5), m, q);
// What the compiler of TypeScript makes of enums, namespaces and imports that are types.
var early = typeof Late; enum Late { A = 1 << 26, B = 1 << 29 } namespace Types { export interface I { x: number } export type T = I } import I = Types.I;
class Shape { static n = 1 } namespace Shape.Utils { export const u = 1; } class Path extends Shape { } namespace Path.Utils { export const v = 2; }
function over(a: string): void; function over(a: number): void; function over(a: any) { return a; } declare class Twice { } declare function Twice(): Twice;
class Box { accessor size = 1; static accessor made = 0; accessor ['k' + 1] = 5; constructor(public label = 'box') { Box.made++; } wait = async (): Promise<number> => { await 1; return this.size; } }
const box = new Box(); box.size += 4; box.k1++; let one: I = { x: 1 };
console.log(early, Late, Object.keys(Path), Path.Utils, over(1), box.size, Box.made, box.k1, Object.getOwnPropertyNames(Box.prototype), one);
box.wait().then((n) => console.log('waited', n));
