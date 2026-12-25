using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using JsEngine;

sealed class Broken
{
	readonly List<(string Name, string Text)> m_Texts = new List<(string, string)>();

	static readonly string[] s_Bits =
	{
		"(", ")", "[", "]", "{", "}", "`", "${", "'", "\"", "/", "//", "/*", "*/", "\\", "\\u", "\\u{", "\\x", "=>", "...", "?.", "??", "?", ":", ";", ",", "\n", "\r", "\u2028", "\0", "\ufeff", "\ud800", "\udc00", "\u200d",
		"#", "#x", "@", "=", "==", "+", "++", "-", "--", "*", "**", "<", "<<", ">", "!", "~", "&", "&&=", "|", "^", "%", ".", "0", "1n", "0x", "1e", "1_", "08", ".5.", "<!--", "-->", " ", "\t",
		" async ", " await ", " yield ", " let ", " const ", " var ", " class ", " extends ", " super", " super()", " static ", " get ", " set ", " function ", " function* ", " new ", " new.target ", " import ", " import(", " import.meta ", " export ",
		" default ", " return ", " throw ", " try{", "}catch{", "}finally{", " for(", " in ", " of ", " while(", " do ", " if(", " else ", " switch(", " case ", " break ", " continue ", " with(", " eval(", " arguments ", " this ", " null ",
		" typeof ", " delete ", " void ", " instanceof ", " debugger ", " using ", " accessor ", " enum ", " 'use strict';", "/(?<a>.)\\k<a>/gu", "/[/", "/(?", "/a{2,1}/", "/\\p{L}/v",
		" as ", " type ", " interface ", " declare ", " namespace ", " abstract ", " satisfies ", "<T,>", ": any", " readonly ", " private ", " keyof ", " infer "
	};

	static readonly string[] s_Deep = { "(", "[", "{", "`${", "a=>", "!", "-", "a?", "(a,", "[[", "{a:", "function f(){", "class A{x=", "class A extends ", "a?.[", "new ", "async()=>", "if(a)", "a:", "try{", "x=", "f(", "for(;;)", "a+(", "/(?:/", "(?:", "do ", "else ", "\\u", "<", "a<", ": A<", "...", "1+", "1**", "a??", "a.", "++", "await ", "yield ", "typeof " };

	public Broken()
	{
		string tests = Path.GetFullPath(Path.Combine(Here(), ".."));

		foreach (string folder in new[] { tests, Path.Combine(tests, "library"), Path.Combine(tests, "failing"), Path.Combine(tests, "typescript"), Path.Combine(tests, "modules") })
		{
			var files = new List<string>(Directory.GetFiles(folder));
			files.Sort(StringComparer.Ordinal);

			foreach (string file in files)
				if (file.EndsWith(".js") || file.EndsWith(".mjs") || file.EndsWith(".ts"))
					m_Texts.Add((file.EndsWith(".ts") ? "a.ts" : "a.js", File.ReadAllText(file)));
		}
	}

	static string Here([CallerFilePath] string file = "") { return Path.GetDirectoryName(file); }

	// Lines from one on until no bracket is open, brackets in texts and such counted too; null when that is far.
	static string Whole(string s, int start)
	{
		int open = 0;

		for (int k = start; k < s.Length && k < start + 6000 && open >= 0; k++)
		{
			open += "([{".IndexOf(s[k]) >= 0 ? 1 : ")]}".IndexOf(s[k]) >= 0 ? -1 : 0;

			if (s[k] == '\n' && open == 0 && k > start + 1)
				return s.Substring(start, k - start);
		}

		return null;
	}

	// A part of a file: mostly some lines, so that a good deal of it is whole.
	string Piece(Random r, out string name)
	{
		(string Name, string Text) from = m_Texts[r.Next(m_Texts.Count)];
		name = from.Name;
		string s = from.Text;

		for (int k = r.Next(5) * 4; k > 0; k--)
		{
			string whole = Whole(s, s.LastIndexOf('\n', r.Next(s.Length)) + 1);

			if (whole != null)
				return whole;
		}

		int most = r.Next(4) == 0 ? 4000 : 400, start = r.Next(s.Length);

		if (r.Next(4) != 0)
			start = s.LastIndexOf('\n', start) + 1;

		int end = Math.Min(s.Length, start + 1 + r.Next(most));

		if (r.Next(4) != 0)
		{
			int line = s.IndexOf('\n', end - 1);
			end = line < start || line - start > 2 * most ? end : line;
		}

		return s.Substring(start, end - start);
	}

	string Make(int seed, out string name)
	{
		var r = new Random(seed);
		var s = new StringBuilder(Piece(r, out name));
		string other;

		for (int n = Math.Max(0, r.Next(-3, 6)); n > 0; n--)
		{
			int at = r.Next(s.Length + 1), length = Math.Min(s.Length - at, r.Next(3) == 0 ? r.Next(100) : r.Next(6));

			switch (r.Next(12))
			{
				case 0: s.Remove(at, length); break;
				case 1: s.Length = at; break;
				case 2: s.Insert(at, s.ToString(at, length)); break;
				case 3: s.Remove(0, at); break;
				case 4: s.Insert(at, Piece(r, out other)); break;
				case 5: if (at < s.Length) s[at] = (char)(r.Next(4) == 0 ? r.Next(65536) : r.Next(128)); break;
				case 6:
					{
						// By bytes, as a file that arrived broken
						byte[] bytes = Encoding.UTF8.GetBytes(s.ToString());

						for (int k = r.Next(4); k >= 0 && bytes.Length > 0; k--)
							bytes[r.Next(bytes.Length)] = (byte)r.Next(256);

						s = new StringBuilder(Encoding.UTF8.GetString(bytes));
						break;
					}
				case 7:
					{
						string bit = s_Deep[r.Next(s_Deep.Length)], more = r.Next(3) == 0 ? s_Deep[r.Next(s_Deep.Length)] : "";

						if (r.Next(20) == 0)
							for (int k = r.Next(1000, 60000); k > 0; k--)
								s.Append(bit).Append(more);
						else
							s.Insert(at, string.Concat(System.Linq.Enumerable.Repeat(bit, r.Next(2, 40))));

						break;
					}
				default: s.Insert(at, s_Bits[r.Next(s_Bits.Length)]); break;
			}
		}

		return s.ToString();
	}

	public string Run(int seed, TextWriter list)
	{
		string name, text = Make(seed, out name);
		var options = new EngineOptions { TimeLimitMs = 200, MemoryLimit = 60 << 20, UnhandledError = e => Look(e), Console = (level, line) => { }, ModuleLoader = (one, from) => one == "main" ? new JsSource(name == "a.ts" ? "main.ts" : "main", text) : null };
		options.Libraries.Add(JsLibrary.TypedArrays);
		options.Libraries.Add(JsLibrary.BigIntegers);
		using var engine = new Engine(options);
		string how;

		try
		{
			CompiledScript script = engine.Compile(text, name);
			Note(list, name, text, true);

			try
			{
				script.Run();
				how = "ran";
			}
			catch (JsException e) { how = Look(e); }

			try { engine.Tick(1); } catch (JsException e) { Look(e); }
		}
		catch (JsException e)
		{
			if (e.IsLimit && text.Length > 5000)
				return "limit";

			if (!e.ErrorText.StartsWith("SyntaxError: "))
				throw new Exception("refused with " + e.ErrorText + "\n" + Show(text), e);

			Note(list, name, text, false);
			how = "refused";
		}

		// The same text as a module, which has rules of its own.
		if (seed % 4 == 0)
			try { engine.Import("main"); engine.Tick(1); } catch (JsException e) { Look(e); }

		// And the engine still works. The time is that of the clock, so a collection of the garbage of all four threads can use it up: not three times, but where the script left a
		// million objects, which the limit for memory counts then.
		for (int k = 0; ; k++)
			try
			{
				if (engine.Run("(() => { let n = 0; for (let k = 1; k < 4; k++) n += k; return n; })()").AsNumber() != 6)
					throw new Exception("6 is something else now\n" + Show(text));

				break;
			}
			catch (JsException e) when (e.IsLimit && (k < 2 || how == "limit"))
			{
				if (k > 1)
					break;
			}

		return how;
	}

	// An error of a script has words, and none is an exception of the engine in disguise.
	static string Look(JsException e)
	{
		if (e.InnerException != null || e.ErrorText == null || e.ErrorText.Contains("System.") || e.ErrorText.Contains("not there yet") && !e.ErrorText.Contains("holes"))
			throw new Exception("an error of another kind: " + e.ErrorText, e.InnerException);

		return e.IsLimit ? "limit" : "threw";
	}

	static string Show(string text) { return JsonSerializer.Serialize(text.Length > 1500 ? text.Substring(0, 1500) + ".." : text); }

	static void Note(TextWriter list, string name, string text, bool takes)
	{
		if (list != null && name == "a.js" && text.Length < 5000)
			lock (list)
				list.WriteLine(JsonSerializer.Serialize(new object[] { takes, text }));
	}
}
