// The forms of TypeScript, one after the other.
declare function print(...x: unknown[]): void;
function show(x: any): string {
	if (typeof x === 'string') return '"' + x + '"';
	if (x === null || typeof x !== 'object') return String(x);
	if (Array.isArray(x)) return '[' + x.map((y: any): string => show(y)).join(',') + ']';
	return '{' + Object.keys(x).map((k: string): string => k + ':' + show(x[k])).join(',') + '}';
}
declare const missing: number | undefined;
declare let a1: string, b1: number;
declare class Foreign { constructor(x: number); m(): void; static s: string }
declare enum Outside { A, B }
declare namespace Far { const x: number; function f(): void }
declare global { interface Window { game: string } }
declare module 'thing' { export const x: number; }
interface A<T, U extends T = T> { (x: T): U; new (x: T): A<T>; m?(): void; readonly [k: string]: any; get p(): T; set p(v: T) }
type Fn = (a: number, b?: string, ...rest: boolean[]) => asserts a is 5;
type Ctor<T = {}> = new (...args: any[]) => T; type AbstractCtor = abstract new () => object;
type Mapped<T> = { readonly [K in keyof T as `get${Capitalize<string & K>}`]-?: () => T[K] };
type Cond<T> = T extends (infer U extends string)[] ? U : T extends { a: infer V } ? V : never;
type Tup = [first: string, second?: number, ...rest: Array<boolean>]; type RO = readonly string[]; type Lit = -1 | 1n | `a${number}b` | null | undefined;
type G = Array<Array<Array<number>>>; type Q = typeof import('fs'); type I = import('fs').Stats; type KK = (keyof typeof print)[]; type U = | 'a' | 'b';
type Long =
	| { kind: 'a'; run(): void }
	| { kind: 'b', stop: () => void };
function isText(x: unknown): x is string { return typeof x === 'string'; }
function check(x: unknown): asserts x { if (!x) throw new Error('no'); }
function over(x: string): string; function over(x: number): number;
function over(x: any): any { return isText(x) ? x + '!' : x + 1; }
print(over('a')); print(over(1));
const id = <T,>(x: T): T => x, pair = <A, B extends A>(a: A, b: B): [A, B] => [a, b], wait = async <T>(x: T): Promise<T> => x;
print(id<number>(3)); print(pair<number, 4>(3, 4).join()); print(id<Array<Array<number>>>([[1]]).length); class Two<A, B> { constructor(public a?: A, public b?: B) { } } print(show(new Two<string, Two<string, number>>('a', new Two<string, number>())));
const f = id<string>; print(f('inst')); print(typeof wait);
let n = 5 as number; let m = <number>n + 1; let o = { a: 1, b: 'x' } satisfies Record<string, unknown>; print(m + o.a);
let u: number | undefined = 3; print(u!.toString()); print(u! + 1); print((u as any)!['toString']()); u! += 2; print(u); (u as number) = 9; print(u); (<any>u)++; print(u); [u as any] = [11]; print(u);
let definite!: string; definite = 'yes'; print(definite);
const as = 1, type = 2, of = 3, readonly = 4, declare = 5, abstract = 6, namespace = 7, module = 8, is = 9, keyof = 10, satisfies = 11, infer = 12, global = 13, asserts = 14, override = 15, get = 16, set = 17, unique = 18, out = 19, any = 20, number = 21;
print(as + type + of + readonly + declare + abstract + namespace + module + is + keyof + satisfies + infer + global + asserts + override + get + set + unique + out + any + number);
print(as < type); print(as < type && of > readonly); print((as as number) < 2); { const x = as < (type) ; print(x); } print(type
	, of);
var type2: typeof type; type; declare; abstract
print('lines');
const cond = (x: boolean) => x ? (y: number): number => y + 1 : (z: number) => z * 2; print(cond(true)(3)); print(cond(false)(3));
const t1 = n ? (n) : (m), t2 = n ? (a: any) => a : null, t3 = n ? n > 3 ? (n) : m : 0; print(t1); print(typeof t2); print(t3);
class Box<in out T extends object = {}> {
	static readonly made: number = 0; private static hidden?: string; static #p: number = 4; declare readonly ghost: string; protected abstract?: 1; readonly = 'field named readonly'; static = 2; declare = 3; get = 4; set = 5; async = 6; type?: string;
	[key: string]: any; static [key: number]: string;
	'quoted'?: number; 5!: string; ['computed']?: number = 7;
	constructor(); constructor(x?: T); constructor(public x?: T, protected readonly y = 3, ...rest: unknown[]) { this.sum = this.y + rest.length; }
	sum: number;
	public static async make<T extends object>(this: void, x: T): Promise<Box<T>> { return new Box<T>(x); }
	private get value(): number { return Box.#p; } private set value(v: number) { Box.#p = v; }
	public opt?(): void; *gen<T>(this: Box<{}>, a?: T): Generator<T | undefined> { yield a; } async *agen(): AsyncGenerator<number> { yield 1; }
	bump(this: this) { this.value++; return this.value; }
}
const box = new Box({ z: 1 }); print(Object.keys(box).join()); print(box.bump()); print(box.y); print(show(box)); print(Box.length); print([...box.gen<number>(5)].join());
abstract class Base { abstract x: number; abstract m(): void; protected constructor(readonly k: string) { } static of(): Base { return new (class extends Base { x = 1; m() { } })('k'); } } print(Base.of().k); print(Object.keys(Base.of()).join());
class Generic<T> extends (Object as new <T>() => Record<string, any>)<string> { } print(new Generic<number>() instanceof Object);
const obj = { m<T>(this: any, x: T): T { return x; }, get g(): number { return 1; }, set g(v: number) { }, async am(): Promise<void> { }, f: function <T>(x: T): T { return x; }, ['c' + 1]: 5 as const, as, type, k: <const T,>(x: T) => x };
print(obj.m<number>(4)); print(obj.f(5)); print(obj.k(6)); print(Object.keys(obj).join());
function dflt({ a = 1, b: [c, d] = [2, 3] }: { a?: number; b?: number[] } = {}, [e]: number[] = [4], ...r: number[]): number { return a + c + d + e + r.length; } print(dflt()); print(dflt({ a: 5 }, [6], 7, 8));
for (const x of [1, 2] as const) print(x); for (const k in { q: 1 } as object) print(k); for (let i: number = 0, j = 2 as number; i < j; i++) print(i);
try { check(0); } catch (e: unknown) { print((e as Error).message); } try { throw 1 } catch (e: any) { print(e!); }
label: for (; ;) { break label; } if (n < m) print('less'); const raw = <T>(s: TemplateStringsArray, ...v: T[]): string => s.raw[0] + v[0] + s.raw[1]; const tpl = raw<number>`a\n${n as number}b`; print(tpl);
const chain = ({ a: { b: (x?: number): number => x ?? 1 } } as { a?: { b?: (x?: number) => number } }); print(chain?.a?.b?.(2)); print(chain!.a!.b!()); print(chain.a?.b!(3)); print((chain?.a!).b!(4));
let assertedFn = (function (this: unknown, x: number): number { return x; } as (x: number) => number)(7); print(assertedFn);
const big = [1, 2, 3].map<number>((x): number => x * 2).map((x): x is 5 => (x > 2 ? x : 0) as any).map<string>((a, b) => `${a + b}`); print(big.join());
print(((x: number, y?: number): number => x + (y ?? 0))(1)); print((async (x: number): Promise<number> => x)(1) instanceof Promise); print(new Two<number, number>(1, 2).b); print(new (class<T> { constructor(public v: T) { } })<number>(8).v);
var x1 = 1 as any as string as unknown as number, x2 = !(x1 as any as boolean), x3 = - <number>x1; print(x1 + ' ' + x2 + ' ' + x3); print(typeof (x1 as any)); print(x1 as number === 1 ? 'eq' : 'ne'); print(n as number + 1);
enum E1 { A, B = A + 2, C, 'D-E', F = 'x'.length, G = F as number, H = `t`, I = -1, J, K = ~1, L = 1 << 3, M = (1 + 2) * 3, N = 'a' + 'b' } print(show(E1)); print(E1['D-E']); print(E1[E1.C]);
'end'
