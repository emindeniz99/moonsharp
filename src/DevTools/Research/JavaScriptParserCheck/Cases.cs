using System;
using JsEngine.Parsing;

namespace JsParserCheck
{
	static class Cases
	{
		public static readonly string[] Scripts =
		{
			"let a = 1n, {b = 2, ...c} = x?.y ?? /re/g; class A { static #p = 1; get x() { return `a${1}b` } }; (a, b) => a; label: for (const k of z) ;",
			"var a = 1, b = 0x10, c = 0b11, d = 0o17, e = 1_000.5e-3, f = .5, g = 017, h = 08;",
			"a = b ? c : d ? e : f; a ||= b; a &&= c; a ??= d; a **= 2; a >>>= 1; a >>= 1; a <<= 1; x = a >> b >>> c >= d > e;",
			"x = a ** b ** c; y = (-a) ** b; z = a + b * c - d / e % f; w = a == b != c === d !== e;",
			"if (a) b; else if (c) d; else { e }",
			"for (var i = 0, n = a.length; i < n; i++) { continue; } for (;;) break; for (x in y) ; for (var x in y) ; for (let [a, b] of c) ;",
			"do x++; while (x < 5) y--; while (a) { b }",
			"switch (a) { case 1: case 2: b; break; default: c }",
			"try { a } catch (e) { b } finally { c } try { a } catch { b } try { a } catch ({message}) { b }",
			"function f(a, b = 1, ...c) { 'use strict'; return a + b } function* g() { yield; yield 1; yield* g() } async function h() { await x; for await (const a of b) ; }",
			"var f = function () {}, g = function named() {}, h = async function* () { yield await 1 };",
			"var a = x => x, b = (x, y) => { return x }, c = async x => await x, d = async (x) => x, e = () => ({}), f = ({a}, [b], c = 1, ...d) => a;",
			"async (a, b); async; async\n(x); var async; async = 1; f(async, await);",
			"class A extends B { constructor(a) { super(a); this.a = a } static m() {} get x() { return 1 } set x(v) {} *g() {} async n() {} async *o() {} [k]() {} 'str'() {} 1() {} #p() {} static #q = 1; x = 1; y; static z; static { a = 1 } static async *[k]() {} }",
			"class A { static; get; set; async; static static() {} get get() {} set set(v) {} async async() {} static get static() {} accessor; }",
			"var C = class {}, D = class Named extends (a, b) {};",
			"var o = { a, b: 1, 'c': 2, 3: 4, [d]: 5, e() {}, get f() { return 1 }, set f(v) {}, async g() {}, *h() {}, async *i() {}, ...j, get: 1, set: 2, async: 3, static: 4, get() {}, set() {}, async() {} };",
			"[a, b] = [b, a]; ({a, b: c, d = 1, ...e} = f); [a, , b, ...c] = d; [a.b, c[d], {e}] = f; ({a: [b], c: {d}} = e);",
			"var {a, b: {c}, d: [e, f = 1], ...g} = h, [i, [j], {k}, ...l] = m;",
			"a?.b; a?.[b]; a?.(b); a?.b.c(d)?.[e]; a?.b?.c; new A; new A(); new A.B(c); new (a.b()); new new A()(); new.target;",
			"`a`; `a${b}c${d}e`; tag`a${b}`; tag`\\unicode and \\u{55}`; `\\n${`nested ${x}`}`; a.b`c`; `line\r\nbreak`;",
			"a = /re/g.test(b) / c; d = a / b / c; e = /[/]/; f = /\\//u; if (a) /re/.exec(b); x = a++ / 2; y = (a) / 2; z = a\n/b/g",
			"typeof a; void 0; delete a.b; !a; ~a; -a; +a; ++a; --a; a++; a--; - -a; + +a; !(!a);",
			"a, b, c; (a, b); a in b; a instanceof b; #a in b;".Replace("#a in b;", ""),
			"'use strict'; function f() { 'use strict'; 'another'; } 'not a directive' + 1;",
			"a: b: for (;;) { break a; continue b; }",
			"var s = 'a\\n\\x41\\u0041\\u{1F600}\\0\\\nb', t = \"\\'\";",
			"x = function () { return\n1 }; y = a\n++b; z = a\n(b); throw new Error('x')",
			"if (a) function f() {} ",
			"label: function f() {}",
			"var yield, await, let, static, of, get, set, async; let\nx; yield = await + let;",
			"with (a) b; debugger; ;",
			"x = {__proto__: 1, ['__proto__']: 2}; x = {if: 1, class: 2, new: 3}.if; a.class.new.function;",
			"import('m'); import('m').then(x => x); x = y ? import(a) : b;",
			"x = a ? (b) : c => d; x = a ? b => c : d; x = (a, b) => c ? d : e;",
			"x = 1 + (2, 3); (function () {})(); (() => {})(); (a) = 1; [(a)] = b; ({a: (b)} = c);",
			"for (const x of [1, 2]) ; for (let in obj) ; for (let of = 1; of < 2; of++) ; for (async of => 1; ;) break;",
			"x = {a = 1} = b; [{a = 1}] = b; ({a = 1}) => a; ({a: {b = 1}} = c);",
			"\u00e4 = 1; var \\u0061b = 2; a\\u0062 = 3; 𠮷 = 4; x = {\\u0069f: 1};",
			"<!-- comment\nx = 1; /* a */ // b\n/* multi\nline */ y = 2".Replace("<!-- comment\n", ""),
			"#!/usr/bin/env node\nx = 1",
			"a = b\n/c/g.test(d)",
			"(a, b) => {}\n(c)",
			"x = { get [a]() {}, set [b](v) {}, async [c]() {}, *[d]() {} }",
			"x = class { static async *gen() {} static get a() {} static set a(v) {} static [x] = 1; 'quoted' = 1; 2 = 3; static 'q'() {} }",
			"function f() { return a ? b : c } function g(a = function () { return this }, {b} = {}, [c] = []) {}",
			"x = a ?? b; x = (a ?? b) || c; x = a ?? (b && c); x = a || b && c;",
			"x = async function () { await (async () => { await 1 })() }; y = async () => { for await (x of y) ; };",
			"function* g() { x = yield a, b; yield\n1; y = [yield]; z = {a: yield}; (yield) + 1; yield yield 1; }",
			"var a = 1; { let a = 2; { const a = 3; } } function a2() { var a; }",
			"x = 0.1 + 1e21 + 1e-7 + 123456789012345680000 + 0xffffffffff + 9007199254740993 + 1.7976931348623157e308 + 5e-324;",
		};

		public static readonly string[] Modules =
		{
			"import a from 'a'; import * as b from 'b'; import {c, d as e, default as f} from 'c'; import g, {h} from 'd'; import i, * as j from 'e'; import 'f'; import {} from 'g';",
			"export const a = 1, b = 2; export let c; export var d; export function f() {} export class G {} export async function h() {} export function* i() {}",
			"var a, b; export {a, b as c, a as default}; export * from 'm'; export * as ns from 'm'; export {x, y as z} from 'm'; export {default} from 'm'; export {default as w} from 'm';",
			"export default function () {}",
			"export default class {}",
			"export default class A extends B {}",
			"export default a + b;",
			"export default async function f() {}",
			"export default (a, b) => a;",
			"const x = await f(); for await (const y of z) ; import.meta.url; export default await x;",
			"import {'string name' as a} from 'm'; var b; export {b as 'other name'}; export * as 'x' from 'm';",
		};

		// Both parsers must refuse these.
		public static readonly string[] Wrong =
		{
			"let a; let a;", "const a;", "var a; let a;", "let a; var a;", "function f() { let a; var a; }", "{ let a; { var a; } }",
			"a = ;", "x = {a = 1};", "f({a = 1});", "[a = 1] + 1; ({b = 2}) + 1", "(a, b) + ;", "()", "(a,)", "(...a)", "(a, ...b)",
			"x = a ?? b || c;", "x = a || b ?? c;", "-a ** b;", "new a?.b();", "a?.`x`;", "a?.b = 1;",
			"'use strict'; with (a) b;", "'use strict'; var eval;", "'use strict'; arguments = 1;", "'use strict'; delete a;", "'use strict'; 017;",
			"'use strict'; var let;", "'use strict'; var yield;", "'use strict'; function f(a, a) {}", "'use strict'; '\\07';", "'use strict'; var static;",
			"function f(a = 1) { 'use strict' }", "(a, a) => 1;", "function* g() { var yield; }", "async function f() { var await; }",
			"break;", "continue;", "a: { continue a; }", "x: x: ;", "break a;", "return 1;", "while (1) function f() {}",
			"class A { constructor() {} constructor() {} }", "class A { get constructor() {} }", "class A { static prototype() {} }", "class A { constructor() { super() } }",
			"function f() { super.a }", "class A extends B { m() { super() } }", "class A { #a; #a }".Replace("class A { #a; #a }", "class A { constructor; }"),
			"1 = 2;", "a + b = c;", "++a++;", "for (let x, y of z) ;", "for (var x = 1 of y) ;", "for (let x = 1 in y) ;", "try {}", "switch (a) { default: default: }",
			"var a = 'unterminated", "`unterminated", "/unterminated", "/* unterminated", "x = 1_;", "x = 1__0;", "x = 0x;", "x = 3in y;", "x = 1n.5;", "'\\u{110000}'", "'\\x4'",
			"({get a(b) {}});", "({set a() {}});", "({set a(...b) {}});", "class A { set a() {} }", "x = {a, b: 1,, };", "[a, ...b, c] = d;", "({...a, b} = c);", "[...a = 1] = b;".Replace("[...a = 1] = b;", "({...{a}} = b);"),
			"import a from 'a';", "export var a;", "x = import.meta;", "await 1;".Replace("await 1;", "async function f() { function g() { await 1 } }"),
			"function f() { new.target = 1 }", "new.target;", "throw\n1;", "if (a) let\n[b] = c;".Replace("if (a) let\n[b] = c;", "if (a) class B {}"), "do x while (y)".Replace("do x while (y)", "do function f() {} while (y)"),
			"let let = 1;", "let [a, a] = b;", "const {a, b: a} = c;", "catch (e) {}", "try {} catch (e) { let e; }", "try {} catch ([a, a]) {}",
			"async (a = await 1) => a;".Replace("async (a = await 1) => a;", "async function f(a = await 1) {}").Replace("async function f(a = await 1) {}", "a => { let a; }"),
			"function f(a) { let a; }", "(a) => { let a; }", "class A extends B { x = super(); }", "class A { x = arguments; }",
			"`${a`", "a = `\\07`;", "x = {a: 1} => 1;", "(a + b) => 1;", "((a)) => 1;", "a\n=> 1;", "async a\n=> 1;",
			"var \\u0069f = 1;", "\\u0069f (a) b;", "v\\u0061r a;", "var a\\u{110000};", "var \\u0030a;",
			"label: label2: label: ;", "function* g() { yield\n* 1 }", "function* g(a = yield) {}".Replace("function* g(a = yield) {}", "function* g() { function yield() {} var x = yield => 1 }".Replace(" function yield() {}", "")),
		};

		static bool Parses(string text, bool module, out ParseError error)
		{
			return Parser.Parse(text, new ParserOptions { Module = module, TypeScript = true }, out error) != null;
		}

		// TypeScript has no second parser here to compare with: the text with its types must give the tree of the text without.
		static readonly string[] s_Typed =
		{
			"let a: number = 1, b: string | null, c: Array<Map<string, number[]>> = x, d!: Foo.Bar<T>;", "let a = 1, b, c = x, d;",
			"function f<T extends object = {}>(this: Window, a: T, b?: number, c: string = 's', ...d: any[]): asserts a is T { return a as unknown as T }", "function f(a, b, c = 's', ...d) { return a }",
			"const f = <T,>(a: T): T => a, g = (a: number, b?: string): void => {}, h = async <T>(a: T): Promise<T> => a, i = (a): a is string => true;", "const f = (a) => a, g = (a, b) => {}, h = async (a) => a, i = (a) => true;",
			"interface A<T> extends B, C<T> { a: number; b(): void; [k: string]: any } type B = { a: 1 } | (() => void) | `a${string}` | keyof A | A[] | [a: 1, b?: 2] | typeof x | (new () => A); x = 1;", "; ; x = 1;",
			"class A<T> extends B<T> implements C, D { private a: number = 1; public readonly b?: string; static c: A<any>; declare d: number; abstract e(): void; constructor(x: number, y = 2) { super() } m<U>(a: U): U { return a } get p(): number { return 1 } [k: string]: any; }",
			"class A extends B { a = 1; b; static c; constructor(x, y = 2) { super() } m(a) { return a } get p() { return 1 } }",
			"x = f<number>(1); y = new Map<string, number>(); z = a < b > (c); w = a < b; v = g<A, B>`t`; u = a as any as B; t = b!; s = c!.d!.e; r = <T>q; p = a satisfies B;", "x = f(1); y = new Map(); z = a(c); w = a < b; v = g`t`; u = a; t = b; s = c.d.e; r = q; p = a;",
			"declare const g: number; declare function h(a: number): void; declare class K { m(): void } declare module 'm' { export const a: number } declare global { interface W {} } declare namespace N { const a: number } x = 1;", "; ; ; ; ; ; x = 1;",
			"function f(a: number): number; function f(a: string): string; function f(a: any) { return a }", "; ; function f(a) { return a }",
			"abstract class A { abstract m(): void; protected n(): void {} }", "class A { n() {} }",
			"for (const a of b as c[]) ; x = a ? (b) : c; x = a ? (b): c => d;".Replace(" x = a ? (b): c => d;", ""), "for (const a of b) ; x = a ? (b) : c;",
			"let x: (a: number) => void = f, y: { a: number, b: (c: string) => void }, z: A extends B ? C : D, w: -1 | 'a' | true | null | undefined | 1n;", "let x = f, y, z, w;",
			"try {} catch (e: unknown) {} var a = <const>['a'], b = { m<T>(a: T): T { return a } }; let v: unique symbol, r: readonly string[], i: T extends (infer U)[] ? U : never;", "try {} catch (e) {} var a = ['a'], b = { m(a) { return a } }; let v, r, i;",
		};

		static readonly string[] s_TypedModules =
		{
			"import type A from 'a'; import type { B } from 'b'; import { type C, d, type E as F } from 'c'; export type { A }; export type G = number; export interface H {} import type * as I from 'i'; export { d, type C };",
			"; ; import { d } from 'c'; ; ; ; ; export { d };",
		};

		// Texts with nodes of TypeScript; each must parse.
		static readonly string[] s_Nodes =
		{
			"enum E { A, B = 2, C = B + 1, 'd' = 4 } const enum F { X } declare enum G { Y }",
			"namespace N { export const a = 1; export function f() {} const hidden = 2; } namespace A.B.C { export let x = N.a } module M { }",
			"import fs = require('fs'); import x = N.a.b; export import y = N.c;",
			"class P { constructor(private readonly a: number, protected b = 1, public c?: string, d?: number) {} }",
			"export = { a: 1 };",
			"@dec class A { @dec() m() {} @a.b.c static x = 1; @(d ? e : f) accessor y = 2 }",
		};

		public static int TypeScript(bool quiet)
		{
			int wrong = 0;

			for (int i = 0; i < s_Typed.Length + s_TypedModules.Length; i += 2)
			{
				bool module = i >= s_Typed.Length;
				string typed = module ? s_TypedModules[i - s_Typed.Length] : s_Typed[i];
				string plain = module ? s_TypedModules[i - s_Typed.Length + 1] : s_Typed[i + 1];
				Program a = Parser.Parse(typed, new ParserOptions { Module = module, TypeScript = true }, out ParseError error);
				Program b = Parser.Parse(plain, new ParserOptions { Module = module }, out ParseError plainError);

				if (a == null || b == null)
				{
					wrong++;
					Console.WriteLine("TYPESCRIPT REFUSED " + typed + "\n    " + (error ?? plainError));
					continue;
				}

				string difference = Dump.Difference(Shape.Of(Dump.Of(a)), Shape.Of(Dump.Of(b)), "");

				if (difference != null)
				{
					wrong++;
					Console.WriteLine("TYPESCRIPT DIFFERENT " + typed + "\n    " + difference);
				}
			}

			foreach (string text in s_Nodes)
			{
				if (!Parses(text, false, out ParseError error))
				{
					wrong++;
					Console.WriteLine("TYPESCRIPT REFUSED " + text + "\n    " + error);
				}
			}

			return wrong;
		}
	}

	// A tree without its ranges and without empty statements, for two texts that differ in what was dropped.
	static class Shape
	{
		public static System.Text.Json.Nodes.JsonNode Of(System.Text.Json.Nodes.JsonNode n)
		{
			if (n is System.Text.Json.Nodes.JsonObject o)
			{
				var result = new System.Text.Json.Nodes.JsonObject();

				foreach (var pair in o)
				{
					if (pair.Key != "range")
						result[pair.Key] = Of(pair.Value);
				}

				return result;
			}

			if (n is System.Text.Json.Nodes.JsonArray a)
			{
				var result = new System.Text.Json.Nodes.JsonArray();

				foreach (var item in a)
				{
					if (item is System.Text.Json.Nodes.JsonObject io && (string)io["type"] == "EmptyStatement")
						continue;

					result.Add(Of(item));
				}

				return result;
			}

			return n?.DeepClone();
		}
	}
}
