// What the parser says about variables, which no other parser can be asked: each case has a text and the facts as
// one line. A variable is `name` and then c (captured by a function inside), a (assigned after its declaration) and
// n (a read must ask whether the declaration ran), in the order of the places where they can be read from (the
// name that a class has inside itself comes first); `name?` is a use that a with
// or an eval may answer when the script runs; a function is `<` and what it uses: t (this), g (arguments), e (eval).
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using JsEngine.Parsing;

namespace JsParserCheck
{
	static class Scopes
	{
		static readonly string[] s_Cases =
		{
			"let a = 1; function f() { return a } a = 2;", "a:can f:",
			"let a = 1; const g = () => a;", "a:c g:",
			"let x = x;", "x:n",
			"{ f(); let y = 1; function f() { return y } }", "y:cn f: f:a", // a function in a block sets a var outside of it too
			"switch (v) { case 0: let s = 1; break; case 1: s; }", "s:n",
			"function f(a, b = a) { return () => a + b }", "f: a:c b:c",
			"function f(a = b, b) {}", "f: a: b:n",
			"class A { static make() { return new A() } }", "A:c A:",
			"class B extends (() => B)() {}", "B:cn B:",
			"class C { [C.name]() {} }", "C:n C:",
			"var o = { m() { return this } }; const h = () => this;", "o: <t <t h:",
			"function f() { with (o) { return q } } var q", "f: q? q:c",
			"function f() { eval('1'); return () => z } let z;", "f:ca <tge eval? z? z:can", // the text can use this and arguments, and read and write each variable around it
			"for (let i = 0; i < 3; i++) { fs.push(() => i) }", "i:ca",
			"function f() { return arguments.length } const g = () => arguments;", "f: <g <g g:",
			"function f() { const g = () => arguments[0]; return g }", "f: <g <g g:",
			"let n = 0; n++; n += 1; [n] = [1]; ({n} = o); for (n of []) ;", "n:a",
			"const k = 1; { const k = 2; (function () { return k })() }", "k: k:c",
			"function outer() { let v; function inner() { v = 1 } return inner }", "outer: v:can inner:",
			"try { t } catch (e) { e; } var t;", "e: t:",
			"(function fact(n) { return n ? n * fact(n - 1) : 1 })", "fact: n:",
			"let late = () => late2; let late2 = 1;", "late: late2:cn",
			"function f(a) { 'use strict'; return function () { return this } }", "f: a: <t",
		};

		public static int Run()
		{
			int wrong = 0;

			for (int i = 0; i < s_Cases.Length; i += 2)
			{
				JsEngine.Parsing.Program program = Parser.Parse(s_Cases[i], new ParserOptions(), out ParseError error);
				string facts = program == null ? error.ToString() : Facts(program);

				if (facts != s_Cases[i + 1])
				{
					wrong++;
					Console.WriteLine("SCOPES " + s_Cases[i] + "\n    " + facts + "\n    expected " + s_Cases[i + 1]);
				}
			}

			return wrong;
		}

		sealed class Item { public int At; public string Text; }

		static string Facts(JsEngine.Parsing.Program program)
		{
			var items = new List<Item>();
			var seen = new HashSet<object>();
			Walk(program, items, seen);
			items.Sort((a, b) => a.At.CompareTo(b.At));
			var text = new StringBuilder();

			foreach (Item item in items)
				text.Append(text.Length > 0 ? " " : "").Append(item.Text);

			return text.ToString();
		}

		static void Walk(object o, List<Item> items, HashSet<object> seen)
		{
			if (o == null || !seen.Add(o))
				return;

			if (o is Scope scope)
			{
				for (int i = 0; i < scope.Count; i++)
				{
					Variable v = scope.Variables[i];
					int at = v.Declared == int.MaxValue ? scope.Start : v.Declared;
					items.Add(new Item { At = at, Text = v.Name + ":" + (v.Captured ? "c" : "") + (v.Assigned ? "a" : "") + (v.NeedsCheck ? "n" : "") });
				}

				if (scope == scope.Function && (scope.UsesThis || scope.UsesArguments || scope.HasEval) && scope.Parent != null)
					items.Add(new Item { At = scope.Start, Text = "<" + (scope.UsesThis ? "t" : "") + (scope.UsesArguments ? "g" : "") + (scope.HasEval ? "e" : "") });

				return;
			}

			if (o is Identifier id && id.Dynamic)
				items.Add(new Item { At = id.Start, Text = id.Name + "?" });

			foreach (FieldInfo field in o.GetType().GetFields(BindingFlags.Public | BindingFlags.Instance))
			{
				object value = field.GetValue(o);

				if (value is Node || value is Scope)
					Walk(value, items, seen);
				else if (value is Node[] nodes)
				{
					foreach (Node n in nodes)
						Walk(n, items, seen);
				}
			}
		}
	}
}
