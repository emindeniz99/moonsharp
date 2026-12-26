// TypeScript that has code: check.sh has what it must give in types.txt, as tsc's output says it.
enum Color { Red, Green = 5, Blue, Mix = Green | 8, Text = "t", Last = Blue + 1 }
enum Color { More = 100 }
const enum K { A = 1, B }
namespace Geo { export const pi = 3; export function area(r: number): number { return pi * r * r; } export namespace Deep { export class P { constructor(public readonly x: number = 1) { } } } export enum E { X } let hidden = 1; }
namespace Geo { export const two = 2; }
interface Shape { area(): number; }
class Sq implements Shape { private side: number; constructor(side: number) { this.side = side; } area(): number { return this.side ** 2; } }
const s: Shape = new Sq(3) as Shape;
function id<T>(x: T): T { return x!; }
class Kept { static accessor made = 1; accessor size = 2; static accessor ['a' + 'b'] = 3; }
Kept.made += 4; const kept = [Kept.made, Kept['ab'], new Kept().size, 'made' in Kept.prototype, 'size' in Kept, typeof Object.getOwnPropertyDescriptor(Kept, 'made')!.get];
// Read twice, because (..) after <T> or ? can be the parameters of a function: what stands in it is there once.
const call = (a: any, b: any) => b(a), twice: any[] = [<any>(call(3, x => typeof x)), <any>(call(3, function (x) { return [x].map(y => y + 1)[0]; })), Geo ? (call(4, x => typeof x + 2)) : (y) => y,
  Geo ? (call(5, x => /[5]/.test(x))) : y => y, <any>(call(6, function (x) { { function inner() { return x + 1; } } return inner(); }))];
[...kept, ...twice, Color.Red, Color[5], Color.Blue, Color.Mix, Color.Text, Color[7], Color.Last, Color.More, K.B, Geo.area(2), Geo.two, Geo.E[0], s.area(), id<number>(4)].join();
