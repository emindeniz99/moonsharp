// What has code: enum, namespace, parameter properties.
declare function print(x: unknown): void;
function show(x: any): string {
	if (typeof x === 'string') return '"' + x + '"';
	if (x === null || typeof x !== 'object') return String(x);
	if (Array.isArray(x)) return '[' + x.map((y: any): string => show(y)).join(',') + ']';
	return '{' + Object.keys(x).map((k: string): string => k + ':' + show(x[k])).join(',') + '}';
}
enum Dir { Up = 1, Down, Left, Right } enum Mask { None, A = 1 << 0, B = 1 << 1, AB = A | B, All = ~0, Neg = -5, Next } enum Txt { X = 'x', Y = 'y', Z = X, W = `w${1}` } enum Mixed { A, B = 'b', C = 5, D }
print(show([Dir, Mask, Txt, Mixed])); print(Dir[2]); print(Mask.AB); print(Txt.Z); print(Dir['Up']);
const enum Ce { A = 10, B, C = A * 2, D = 'd', 'odd name' = 3 } print(Ce.A + Ce.B + Ce.C); print(Ce.D); print(Ce['odd name']); print(Ce['B']);
const max = (a: number, b: number): number => a > b ? a : b;
const start = 7; enum Comp { A = start, B = start * 2, C = Dir.Down, D = Dir['Left'], E = Txt.X, F = max(1, 9), G = Mask.AB | Mask.All } print(show(Comp)); print(Comp[7]);
enum Merge { A } enum Merge { B = 1, C = A + 5 } print(show(Merge)); enum Same { A = 1, B = 1, C } print(Same[1]); print(Same.C);
enum Empty { } print(show(Empty)); print(typeof Dir); enum Quoted { 'a b' = 1, 'c', d = 1.5, e, f = 0x10, g = NaN, h = Infinity } print(show(Quoted)); print(Quoted[1.5]); print(Quoted['NaN' as any]);
function inner(): string { enum Local { A = 3, B } const enum L2 { Q = 9 } return Local[Local.B] + Local.A + L2.Q; } print(inner());
{ enum Dir { Up = 'block' } print(Dir.Up); } print(Dir.Up); print(Object.keys(Dir).length); { let k = 0; for (const v of [Dir.Up, Dir.Down, "Up"]) if (typeof v === 'number') k += v; print(k); }

namespace Game {
	export const version = '1.' + 2; export let score = 0; export var lives: number = 3; let secret = 5;
	export function add(n: number): number { score += n; return score + secret; }
	export class Player { static made = 0; constructor(public name: string, readonly level = lives) { Player.made++; } }
	export enum State { Menu, Play } export interface OnlyType { x: number } export type T = number;
	export namespace Audio { export const volume = 0.5; export function play(s: string): string { return s + volume + version; } }
	export const { a, b: { c = 4, ...others }, ...rest } = { a: 1, b: { x: 2, y: 3 }, q: 9 } as any; export const [first, , third = 'dflt', ...tail] = [1, 2, undefined, 4, 5] as any[];
	export abstract class Shape { abstract area(): number; } export async function later(): Promise<number> { return 1; } export function* gen(): Generator<number> { yield 1; }
	secret++; score = 10; score++; ({ score } = { score: score + 1 }); [lives] = [lives + 1]; export let undef: string; export declare const nothing: number;
	export const usesLater = () => afterwards; export let afterwards = 'after'; for (score of [20, 21]); for (lives = 0; lives < 2; lives++); { let score = 99; score++; } export const shorthand = { score, lives, afterwards };
}
print(Object.keys(Game).join()); print(Game.score); print(Game.add(5)); print(Game.score); Game.score = 100; print(Game.add(1)); print(Game.lives); print(new Game.Player('p').level); print(Game.State[1]); print(Game.Audio.play('s'));
print([Game.a, Game.c, show(Game.others), show(Game.rest), Game.first, Game.third, Game.tail].join('|')); print(Game.usesLater()); print(Game.undef); print('undef' in Game); print(show(Game.shorthand));
namespace Game { export const more = version + score; export function again() { return add(1) + ':' + Player.name + Audio.volume; } } print(Game.more); print(Game.again());
namespace X.Y.Z { export const deep = 1; } namespace X.Y { export const mid = Z.deep + 1; } print(X.Y.Z.deep + X.Y.mid);
namespace Types { export interface A { } type B = 1; } namespace Types2 { } print(typeof Types2 === 'undefined'); namespace OnlyDeclares { declare const x: number; }
function Fun(x: number): number { return x * Fun.factor; } namespace Fun { export let factor = 3; } print(Fun(2)); class Cls { v = Cls.def; } namespace Cls { export const def = 'def'; export class Inner { } } print(new Cls().v); print(typeof Cls.Inner);
enum En { A } namespace En { export function parse(s: string): En { return En[s as keyof typeof En] as any; } } print(En.parse('A')); print(Object.keys(En).join());
namespace Alias { export namespace Long { export namespace Name { export const v = 5; export type T = number; } } } import Short = Alias.Long.Name; print(Short.v); import OnlyT = Alias.Long.Name.T; const useT: OnlyT = 1;
namespace Uses { import S = Alias.Long; export import N = Alias.Long.Name; export const w = S.Name.v + N.v; } print(Uses.w); print(Object.keys(Uses).join()); module Old { export const m = 'module'; } print(Old.m);
namespace Arr { export const arrow = () => typeof this_; const this_ = 1; export function up() { return Up; } export const Up = 'u'; export class K extends Object { static self = K; } } print(Arr.arrow()); print(Arr.up()); print(Arr.K.self === Arr.K);

class P1 { order: string[] = ['field']; constructor(public a: number, private b = a + 1, protected readonly c?: string, readonly d: number[] = [a, b]) { this.order.push('body' + this.a + this.b); a = 50; } get sum() { return this.a + this.b; } }
print(show(new P1(1))); print(new P1(1, 5).sum); print(P1.length);
class P2 extends P1 { extra = 'e'; constructor(readonly z: string, public override a = 9) { print('before'); super(a); this.order.push('p2' + z); } } print(show(new P2('zz')));
class P3 { f = 'f'; constructor(public x: number) { } } print(new P3(4).f); class P4 { g = () => this.y; constructor(private y: number, z = () => y) { y++; this.y += z(); } } print(new P4(2).g());
class P5 extends P3 { constructor(public q: number, r?: number) { super(q); if (r) this.q = r; } } print(show(new P5(1, 2))); print(Object.keys(new P5(3)).join()); print(new (class { constructor(public anon = 'an') { } })().anon);
class P6 { constructor(public constructor2: number, public $: number, readonly readonly: number, public type = 1) { } } print(show(new P6(1, 2, 3)));
'end'
