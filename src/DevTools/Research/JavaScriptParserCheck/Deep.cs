// Texts that nest as deep as a hostile author can write them: the parser must answer with an error, not with a
// stack overflow, which ends the process.
//
//   --deep                     every shape at 100,000 levels with the default limit: each must be refused or parsed
//   --deep SHAPE LEVELS KB     one shape without a limit on a thread with a stack of KB: prints `survived`, or the
//                              process dies; a script around it finds how much stack a level takes
using System;
using System.Text;
using System.Threading;
using JsEngine.Parsing;

namespace JsParserCheck
{
	static class Deep
	{
		static readonly string[] s_Shapes =
		{
			"paren", "", "(", "1", ")", "",
			"array", "", "[", "1", "]", "",
			"object", "", "({a:", "1", "})", "",
			"block", "", "{", "", "}", "",
			"function", "", "function f(){", "", "}", "",
			"arrow", "", "x=>", "1", "", "",
			"assign", "", "a=", "1", "", "",
			"conditional", "", "a?b:", "1", "", "",
			"unary", "", "- ", "1", "", "",
			"not", "", "!", "1", "", "",
			"new", "", "new ", "a", "", "",
			"await", "async function f(){ ", "await ", "1", "", "}",
			"exponent", "", "a**", "1", "", "",
			"class", "", "class A { static { ", "", "} }", "",
			"classexpr", "", "(class extends ", "a", "{})", "",
			"template", "", "`${", "1", "}`", "",
			"call", "", "f(", "1", ")", "",
			"member", "", "a[", "1", "]", "",
			"if", "", "if (a) ", ";", "", "",
			"while", "", "while (a) ", ";", "", "",
			"label", "", "a: ", ";", "", "",   // the same label twice is refused; it must not crash before
			"pattern", "var ", "[", "a", "]", " = 1",
			"objpattern", "var ", "{a:", "a", "}", " = 1",
			"elseif", "", "if (a) ; else ", ";", "", "",
			"typeof", "", "typeof ", "a", "", "",
			"spread", "", "[...", "a", "]", "",
			"yield", "function* g(){ ", "yield ", "1", "", "}",
			"comma", "", "(a,", "1", ")", "",
			"binaryright", "", "a+(", "1", ")", "",
			"switch", "", "switch (a) { case 1: ", "", "}", "",
			"try", "", "try { ", "", "} catch (e) {}", "",
		};

		static readonly string[] s_TypeScript =
		{
			"tstype", "let a: ", "Array<", "number", ">", "",
			"tsparen", "let a: ", "(", "number", ")", "",
			"tsunion", "let a: ", "keyof ", "number", "", "",
			"tscond", "type A = ", "B extends C ? ", "D", " : E", "",
			"tsnamespace", "", "namespace a { ", "", "}", "",
			"tsgeneric", "f<", "Array<", "a", ">", ">()",
			"tsas", "", "(", "a", " as any)", "",
		};

		// name, before, what opens a level, the middle, what closes a level, after
		static string Build(string[] shapes, int at, int levels)
		{
			var b = new StringBuilder(shapes[at + 1]);

			for (int i = 0; i < levels; i++) b.Append(shapes[at + 2]);
			b.Append(shapes[at + 3]);
			for (int i = 0; i < levels; i++) b.Append(shapes[at + 4]);
			return b.Append(shapes[at + 5]).ToString();
		}

		public static int Run(string[] args)
		{
			if (args.Length >= 4)
			{
				string[] shapes = Array.IndexOf(s_Shapes, args[1]) >= 0 ? s_Shapes : s_TypeScript;
				int at = Array.IndexOf(shapes, args[1]);
				string text = Build(shapes, at, int.Parse(args[2]));
				var thread = new Thread(() => Parser.Parse(text, new ParserOptions { MaxDepth = int.MaxValue, TypeScript = shapes == s_TypeScript }, out _), int.Parse(args[3]) * 1024);
				thread.Start();
				thread.Join();
				Console.WriteLine("survived");
				return 0;
			}

			int wrong = 0;

			for (int pass = 0; pass < 2; pass++)
			{
				string[] shapes = pass == 0 ? s_Shapes : s_TypeScript;

				for (int i = 0; i < shapes.Length; i += 6)
				{
					foreach (int levels in new[] { 30, 100_000 })
					{
						string text = Build(shapes, i, levels);
						JsEngine.Parsing.Program program = null;
						ParseError error = null;
						// a small stack, as a thread of a game has it
						var thread = new Thread(() => program = Parser.Parse(text, new ParserOptions { TypeScript = shapes == s_TypeScript }, out error), 256 * 1024);
						thread.Start();
						thread.Join();
						// Deep down any answer is right but the end of the process: a type argument that nests too deep is read again as a comparison.
						bool expected = levels > 30 || program != null || shapes[i] == "label";

						if (!expected)
						{
							wrong++;
							Console.WriteLine("DEEP " + shapes[i] + " at " + levels + " levels: " + (error == null ? "parsed" : error.ToString()));
						}
						else if (levels > 30 && args.Length > 1)
						{
							Console.WriteLine(shapes[i] + ": " + (program != null ? "parsed" : error.Message));
						}
					}
				}
			}

			Console.WriteLine("deep nesting: " + wrong + " not as expected");
			return wrong == 0 ? 0 : 1;
		}
	}
}
