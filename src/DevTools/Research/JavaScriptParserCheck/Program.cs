// Parses each file with the engine's parser and with Acornima and compares the trees: kinds, operators, names,
// values, flags and the range of every node. A text that Acornima refuses must be refused too.
//
//   dotnet run -c Release -- [--module] [--time] FILE…     with no file: the cases of Cases.cs
//   dotnet run -c Release -- --test262 FOLDER              the tests of a checkout of tc39/test262, see Test262.cs
using System;
using System.Diagnostics;
using System.IO;
using System.Text.Json.Nodes;
using Acornima;
using JsEngine.Parsing;

namespace JsParserCheck
{
	static class Check
	{
		static int s_Same, s_Different, s_BothRefuse, s_OnlyWeRefuse, s_OnlyTheyRefuse;

		static int Main(string[] args)
		{
			bool module = false, time = false, quiet = false, test262 = false;
			int files = 0;

			foreach (string a in args)
			{
				if (a == "--module") module = true;
				else if (a == "--time") time = true;
				else if (a == "--quiet") quiet = true;
				else if (a == "--test262") test262 = true;
				else if (a == "--deep") return Deep.Run(args);
				else if (test262 && files == 0)
				{
					files++;
					Test262.Run(a, quiet);
					return 0;
				}
				else
				{
					files++;
					string text = File.ReadAllText(a);
					Compare(a, text, module || a.EndsWith(".mjs", StringComparison.Ordinal), quiet);

					if (time)
						Time(a, text, module);
				}
			}

			if (files == 0)
			{
				foreach (string text in Cases.Scripts)
					Compare(text, text, false, quiet);

				foreach (string text in Cases.Modules)
					Compare(text, text, true, quiet);

				foreach (string text in Cases.Wrong)
					Compare(text, text, false, quiet);

				int ts = Cases.TypeScript(quiet);
				Console.WriteLine("TypeScript: " + ts + " not as expected");
				s_Different += ts;
				int scopes = Scopes.Run();
				Console.WriteLine("scopes: " + scopes + " not as expected");
				s_Different += scopes;
			}

			Console.WriteLine("same tree " + s_Same + ", different " + s_Different + ", both refuse " + s_BothRefuse + ", only we refuse " + s_OnlyWeRefuse + ", only Acornima refuses " + s_OnlyTheyRefuse);
			return s_Different + s_OnlyWeRefuse + s_OnlyTheyRefuse == 0 ? 0 : 1;
		}

		static string Label(string name) { name = name.Replace('\n', ' '); return name.Length > 70 ? name.Substring(0, 70) + "…" : name; }

		static void Compare(string name, string text, bool module, bool quiet)
		{
			Acornima.Ast.Program theirs = null;
			string theirError = null;

			try
			{
				var parser = new Acornima.Parser(new Acornima.ParserOptions { EcmaVersion = EcmaVersion.Latest, RegExpParseMode = RegExpParseMode.Skip });
				theirs = module ? parser.ParseModule(text) : parser.ParseScript(text);
			}
			catch (ParseErrorException e)
			{
				theirError = e.Message;
			}

			JsEngine.Parsing.Program mine = JsEngine.Parsing.Parser.Parse(text, new JsEngine.Parsing.ParserOptions { Module = module }, out JsEngine.Parsing.ParseError error);

			if (mine == null || theirs == null)
			{
				if (mine == null && theirs == null)
				{
					s_BothRefuse++;
					return;
				}

				if (mine == null)
				{
					s_OnlyWeRefuse++;
					Console.WriteLine("ONLY WE REFUSE   " + Label(name) + "\n    " + error);
				}
				else
				{
					s_OnlyTheyRefuse++;
					Console.WriteLine("ONLY THEY REFUSE " + Label(name) + "\n    " + theirError);
				}

				return;
			}

			JsonNode theirJson = JsonNode.Parse(theirs.ToJson(new AstToJsonOptions { IncludeRange = true }, null));
			string difference = Dump.Difference(Dump.Of(mine), theirJson, "");

			if (difference == null)
			{
				s_Same++;
				return;
			}

			s_Different++;
			Console.WriteLine("DIFFERENT        " + Label(name) + "\n    " + difference);
		}

		static void Time(string name, string text, bool module)
		{
			var names = new NameTable();
			var options = new JsEngine.Parsing.ParserOptions { Module = module, Names = names };
			var acornima = new Acornima.Parser(new Acornima.ParserOptions { EcmaVersion = EcmaVersion.Latest, RegExpParseMode = RegExpParseMode.Skip });
			int rounds = Math.Max(20, 20_000_000 / Math.Max(1, text.Length));

			for (int pass = 0; pass < 2; pass++)
			{
				long before = GC.GetAllocatedBytesForCurrentThread();
				var watch = Stopwatch.StartNew();

				for (int i = 0; i < rounds; i++)
					JsEngine.Parsing.Parser.Parse(text, options, out _);

				double ours = watch.Elapsed.TotalMilliseconds / rounds;
				long ourBytes = (GC.GetAllocatedBytesForCurrentThread() - before) / rounds;
				before = GC.GetAllocatedBytesForCurrentThread();
				watch.Restart();

				for (int i = 0; i < rounds; i++)
				{
					if (module) acornima.ParseModule(text); else acornima.ParseScript(text);
				}

				double theirs = watch.Elapsed.TotalMilliseconds / rounds;
				long theirBytes = (GC.GetAllocatedBytesForCurrentThread() - before) / rounds;

				if (pass == 1)
					Console.WriteLine(name + ": " + text.Length + " characters; ours " + ours.ToString("0.000") + " ms and " + ourBytes + " bytes, Acornima " + theirs.ToString("0.000") + " ms and " + theirBytes + " bytes");
			}
		}
	}
}
