using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using JsEngine;
using JsEngine.Parsing;

// The cases that Tests/typescript-cases/cases.cjs writes into a file, one after the other, each in a runtime of its own. Lines of fields with tabs between them:
//   prelude TEXT | case ID | jsx FORM, as in JS_JSX of App.cs | parse NAME MODULE TEXT | link FROM SPECIFIER TO | module NAME TEXT | run NAME MODULE TEXT | go
// (a NAME that ends in .ts and its like is read as TypeScript, any other one as JavaScript)
// and the answers: case ID | parse NAME ok-or-the-error | out TEXT | end KIND MESSAGE. A crash shows as a case without an end.
static class Cases
{
	public static int Run(string file, int first)
	{
		string prelude = "";
		var parts = new List<string[]>();
		var answers = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true };
		int number = 0;

		foreach (string line in File.ReadLines(file))
		{
			string[] fields = line.Split('\t');

			for (int k = 0; k < fields.Length; k++)
				fields[k] = Text(fields[k]);

			if (fields[0] == "prelude")
				prelude = fields[1];
			else if (fields[0] == "case")
				parts.Clear();

			parts.Add(fields);

			if (fields[0] == "go" && number++ >= first)
				One(parts, prelude, (kind, text) => answers.WriteLine(kind + "\t" + Line(text)));
		}

		return 0;
	}

	static void One(List<string[]> parts, string prelude, Action<string, string> say)
	{
		var links = new Dictionary<string, string>();
		var modules = new Dictionary<string, string>();
		var runs = new List<string[]>();
		string form = "react";

		foreach (string[] p in parts)
			switch (p[0])
			{
				case "case": say("case", p[1]); break;
				case "jsx": form = p[1]; break;
				case "parse": say("parse", p[1] + "\t" + Parse(p[1], p[3], p[2] == "1", form)); break;
				case "link": links[p[1] + "\n" + p[2]] = p[3]; break;
				case "module": modules[p[1]] = p[2]; break;
				case "run": runs.Add(p); break;
			}

		if (runs.Count == 0)
		{
			say("end", "none");
			return;
		}

		string end = "ran";

		try
		{
			var runtime = new Runtime { TimeLimitMs = 1000, MemoryLimit = 256 << 20 };
			Library.Buffers.Install(runtime);
			Library.BigInts.Install(runtime);
			App.InstallJsx(runtime, form);
			runtime.Console = (level, text) => say("out", text);
			runtime.UnhandledRejection = v => say("out", "unhandled " + runtime.ErrorFor(v).Message);
			runtime.Define("__out", (r, at, n, to) =>
			{
				say("out", r.TextOf(r.Stack[at + 1]));
				r.Stack[to].SetEmpty(Tag.Undefined);
				return true;
			});
			runtime.ModuleLoader = (specifier, referrer) =>
			{
				string name, text;

				if (referrer.Length == 0)
					name = specifier;
				else if (!links.TryGetValue(referrer + "\n" + specifier, out name))
					return null;

				return ThroughBytecode.Module(modules.TryGetValue(name, out text) ? new ModuleSource { Name = name, Text = text, IsTypeScript = Engine.IsTypeScript(name) } : null);
			};
			ThroughBytecode.Evaluate(runtime, prelude);

			foreach (string[] p in runs)
			{
				if (p[2] != "1")
				{
					ThroughBytecode.Evaluate(runtime, p[3], !p[1].EndsWith(".js"), p[1]);
					runtime.RunJobs();
					continue;
				}

				Value value;
				runtime.UnhandledRejection = null;
				JsObject module = runtime.ImportModule(p[1]);
				runtime.RunJobs();
				PromiseState state = runtime.StateOf(module, out value);

				if (state == PromiseState.Pending)
					end = "waits";
				else if (state == PromiseState.Rejected)
					throw runtime.ErrorFor(value);
			}
		}
		catch (JsError e) { end = (e.Message.Contains("the time limit is over") ? "endless" : e.Name ?? "thrown") + "\t" + e.Message; }
		catch (NotSupportedException e) { end = "not there\t" + e.Message; }
		catch (Exception e) { end = "crash\t" + e.GetType().Name + ": " + e.Message + " " + (e.StackTrace ?? "").Split('\n')[0].Trim(); }

		say("end", end);
	}

	static readonly Runtime s_Parses = new Runtime();

	static string Parse(string name, string text, bool module, string form)
	{
		try
		{
			ParseError error;
			App.InstallJsx(s_Parses, form);
			ParserOptions options = Compiler.OptionsFor(s_Parses, name, Engine.IsTypeScript(name));
			options.Module = module;
			Parser.Parse(text, options, out error);
			return error == null ? "ok" : error.ToString();
		}
		catch (Exception e)
		{
			return "crash: " + e.Message;
		}
	}

	static string Text(string s)
	{
		if (s.IndexOf('\\') < 0)
			return s;

		var text = new StringBuilder();

		for (int k = 0; k < s.Length; k++)
			if (s[k] != '\\')
				text.Append(s[k]);
			else
				text.Append(s[++k] == 'n' ? '\n' : s[k] == 'r' ? '\r' : s[k] == 't' ? '\t' : s[k] == 'u' ? (char)Convert.ToInt32(s.Substring((k += 4) - 3, 4), 16) : s[k]);

		return text.ToString();
	}

	// The first tab stays: it is between the kind of an answer and its text.
	static string Line(string s) { return s.Replace("\\", "\\\\").Replace("\n", "\\n").Replace("\r", "\\r"); }
}
