// The files of test262 (a checkout of tc39/test262, read as text and never run) through both parsers.
//
// Each file says in its header whether it must be refused when parsed (negative, phase parse) and in which mode it
// runs. As test262 asks, a file runs as it is and once more with "use strict" before it, unless a flag says otherwise.
// Three questions per text: does our parser accept what must be accepted and refuse what must be refused; does
// Acornima (for comparison); and where both accept, are the trees the same.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json.Nodes;
using Acornima;
using JsEngine.Parsing;

namespace JsParserCheck
{
	static class Test262
	{
		public static void Run(string folder, bool quiet)
		{
			string root = Path.Combine(folder, "test");
			var files = new List<string>(Directory.EnumerateFiles(root, "*.js", SearchOption.AllDirectories));
			files.Sort(StringComparer.Ordinal);
			int texts = 0, weAcceptWrongly = 0, weRefuseWrongly = 0, theyAcceptWrongly = 0, theyRefuseWrongly = 0, trees = 0, different = 0, crashed = 0, later = 0, patterns = 0, unwritable = 0;
			var byFolder = new SortedDictionary<string, int>(StringComparer.Ordinal);

			foreach (string file in files)
			{
				if (file.Contains("_FIXTURE") || file.Contains(Path.DirectorySeparatorChar + "staging" + Path.DirectorySeparatorChar))
					continue;

				string text = File.ReadAllText(file);
				int from = text.IndexOf("/*---", StringComparison.Ordinal), to = text.IndexOf("---*/", StringComparison.Ordinal);

				if (from < 0 || to < 0)
					continue;

				string header = text.Substring(from, to - from);
				bool negative = header.Contains("phase: parse");

				// after ES2025, and what Acornima does not read either
				if (header.Contains("source-phase-imports") || header.Contains("import-defer") || header.Contains("explicit-resource-management"))
				{
					later++;
					continue;
				}

				// a regular expression is text for the parser; the engine's compiler of patterns refuses a wrong one
				if (negative && (file.Contains("RegExp") || file.Contains("regexp")))
				{
					patterns++;
					continue;
				}

				string flags = "";
				int flagsAt = header.IndexOf("flags:", StringComparison.Ordinal);

				if (flagsAt >= 0)
				{
					int end = header.IndexOf(']', flagsAt);
					flags = end > 0 ? header.Substring(flagsAt, end - flagsAt) : "";
				}

				bool module = flags.Contains("module"), raw = flags.Contains("raw");
				string name = file.Substring(root.Length + 1).Replace('\\', '/');

				for (int strict = 0; strict < 2; strict++)
				{
					if (strict == 0 && flags.Contains("onlyStrict") || strict == 1 && (flags.Contains("noStrict") || raw || module))
						continue;

					string source = strict == 1 ? "\"use strict\";\n" + text : text;
					texts++;
					Acornima.Ast.Program theirs = null;

					try
					{
						var parser = new Acornima.Parser(new Acornima.ParserOptions { EcmaVersion = EcmaVersion.Latest, RegExpParseMode = RegExpParseMode.Skip });
						theirs = module ? parser.ParseModule(source) : parser.ParseScript(source);
					}
					catch (ParseErrorException)
					{
					}
					catch (Exception e)
					{
						Console.WriteLine("ACORNIMA THROWS " + e.GetType().Name + " " + name);
					}

					JsEngine.Parsing.Program mine = null;
					JsEngine.Parsing.ParseError error = null;

					try
					{
						mine = JsEngine.Parsing.Parser.Parse(source, new JsEngine.Parsing.ParserOptions { Module = module }, out error);
					}
					catch (Exception e)
					{
						crashed++;
						Console.WriteLine("WE THROW " + e.GetType().Name + " " + name + ": " + e.Message);
						continue;
					}

					string what = null;

					if (negative && mine != null) { weAcceptWrongly++; what = "WE ACCEPT   "; }
					else if (!negative && mine == null) { weRefuseWrongly++; what = "WE REFUSE   "; }

					if (negative && theirs != null) theyAcceptWrongly++;
					else if (!negative && theirs == null) theyRefuseWrongly++;

					if (what == null && mine != null && theirs != null)
					{
						trees++;
						string difference;

						try
						{
							JsonNode theirJson = JsonNode.Parse(theirs.ToJson(new AstToJsonOptions { IncludeRange = true }, null), null, new System.Text.Json.JsonDocumentOptions { MaxDepth = 4096 });
							difference = Dump.Difference(Dump.Of(mine), theirJson, "");
						}
						catch (ArgumentException)
						{
							// Acornima's JSON cannot hold a text with half of a surrogate pair
							trees--;
							unwritable++;
							difference = null;
						}

						if (difference != null)
						{
							different++;
							what = "DIFFERENT   ";
							error = null;

							if (!quiet)
								Console.WriteLine(what + (strict == 1 ? "strict " : "") + name + "\n    " + difference);
						}
					}
					else if (what != null && !quiet)
					{
						Console.WriteLine(what + (strict == 1 ? "strict " : "") + name + (error != null ? "\n    " + error : "") + (theirs == null == negative ? "" : "   (Acornima too)"));
					}

					if (what != null)
					{
						string[] parts = name.Split('/');
						string key = what + (parts.Length > 2 ? parts[0] + "/" + parts[1] + "/" + parts[2] : name);
						byFolder[key] = byFolder.TryGetValue(key, out int n) ? n + 1 : 1;
					}
				}
			}

			foreach (var pair in byFolder)
				Console.WriteLine(pair.Value.ToString().PadLeft(6) + "  " + pair.Key);

			Console.WriteLine("texts " + texts + "; we accept what must be refused " + weAcceptWrongly + ", we refuse what must be accepted " + weRefuseWrongly
				+ "; Acornima " + theyAcceptWrongly + " and " + theyRefuseWrongly + "; trees compared " + trees + ", different " + different + ", not comparable " + unwritable + "; exceptions of ours " + crashed
				+ "; files left out: " + later + " of proposals after ES2025, " + patterns + " with a wrong regular expression");
		}
	}
}
