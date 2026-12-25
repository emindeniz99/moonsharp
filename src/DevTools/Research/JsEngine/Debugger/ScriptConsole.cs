#if !UNITY_5_3_OR_NEWER || UNITY_EDITOR || DEVELOPMENT_BUILD || JSENGINE_DEBUGGER // not in a finished game: Engine.Debugger.cs
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace JsEngine
{
	/// <summary>
	/// A line that somebody types, run in the engine between two scripts, as in the console of a browser: an expression or statements, TypeScript or JavaScript, with <c>await</c> outside of a function. What
	/// let and const declare stays, and can be declared again. <c>$_</c> is the last result, <c>$e</c> the last error of the game. For the debug console of a code editor and for the console in the game.
	/// </summary>
	sealed class ScriptConsole
	{
#if JSENGINE_NO_TYPESCRIPT
		const string File = "console.js";
#else
		const string File = "console.ts";
#endif
		const int MostNames = 50;

		static readonly Regex s_Declares = new Regex(@"^(let|const)\b(?=\s*[\w$\[{])"), s_Named = new Regex(@"^((?:async\s+)?function\b\s*\*?|class\b)\s*([\p{L}_$][\w$]*)"), s_Keeps = new Regex(@"^(?:let|const|var)\s+([\p{L}_$][\w$]*)\s*(?::[^=]*)?=(?!=)(.*?);?$", RegexOptions.Singleline),
			s_Awaits = new Regex(@"\bawait\b"),
			s_Path = new Regex(@"(?:[\p{L}_$][\w$]*\s*\.\s*)*[\p{L}_$]?[\w$]*$");

		sealed class Waiting
		{
			public JsValue Promise;
			public Action<string, bool> Done;
		}

		readonly Engine m_Engine;
		readonly List<Waiting> m_Waiting = new List<Waiting>();
		JsValue m_Complete;

		public ScriptConsole(Engine engine) { m_Engine = engine; }

		// What the text can mean, the likeliest first. {a: 1} is an object, as in a browser.
		static IEnumerable<string> Forms(string text)
		{
			Match named = s_Named.Match(text);

			if (s_Awaits.IsMatch(text))
			{
				Match kept = s_Keeps.Match(text);

				// const m = await import("./Assets/enemy") has to be there for the next line.
				if (kept.Success)
					yield return "(async () => (globalThis." + kept.Groups[1].Value + " = " + kept.Groups[2].Value + "\n))()";

				yield return "(async () => (" + text + "\n))()";
				int last = text.TrimEnd(';', ' ').LastIndexOf(';') + 1;

				if (last > 0)
					yield return "(async () => {" + text.Substring(0, last) + " return (" + text.Substring(last).TrimEnd(';', ' ') + "\n); })()";

				yield return "(async () => {" + text + "\n})()";
			}

			if (named.Success)
				yield return "var " + named.Groups[2].Value + " = " + text; // else a second one of the name is an error
			else
				yield return "(" + text + "\n)";

			yield return s_Declares.Replace(text, "var");
		}

		/// <summary>done gets what to show, and whether it is an error: now, or for an await in a later Tick.</summary>
		public void Run(string text, Action<string, bool> done)
		{
			text = text.Trim();

			if (text.Length == 0)
			{
				done("", false);
				return;
			}

			CompiledScript script = null;
			JsException mistake = null;
			bool waits = false;

			foreach (string form in Forms(text))
				try
				{
					script = m_Engine.Compile(form, File);
					waits = form.StartsWith("(async () => ", StringComparison.Ordinal) && s_Awaits.IsMatch(text);
					break;
				}
				catch (JsException e)
				{
					mistake = e;
				}

			if (script == null)
			{
				done(mistake.ErrorText, true);
				return;
			}

			try
			{
				JsValue v = script.Run();

				if (waits)
					m_Waiting.Add(new Waiting { Promise = v, Done = done });
				else
					Show(v, done);
			}
			catch (JsException e)
			{
				Show(e, done);
			}
		}

		void Show(JsValue v, Action<string, bool> done)
		{
			if (v.Type != JsType.Undefined)
				m_Engine.Global.Set("$_", v);

			done(m_Engine.Show(v.For(m_Engine)), false);
		}

		void Show(JsException e, Action<string, bool> done)
		{
			string text = e.ErrorText;

			// Where in the game's own files. The line itself is what was typed.
			foreach (string line in e.ScriptStack.Split('\n'))
				if (line.TrimStart().StartsWith("at ", StringComparison.Ordinal) && line.IndexOf(File, StringComparison.Ordinal) < 0)
					text += "\n" + line.TrimEnd();

			NoteError(e.Value);
			done(text, true);
		}

		public void NoteError(JsValue error)
		{
			if (error.IsFree(m_Engine))
				m_Engine.Global.Set("$e", error);
		}

		/// <summary>Once in each Tick: what an await has brought.</summary>
		public void Look()
		{
			for (int k = 0; k < m_Waiting.Count; k++)
			{
				Waiting w = m_Waiting[k];
				JsValue v;

				try
				{
					if (!w.Promise.TryGetResult(out v))
						continue;

					m_Waiting.RemoveAt(k--);
					Show(v, w.Done);
				}
				catch (JsException e)
				{
					m_Waiting.RemoveAt(k--);
					Show(e, w.Done);
				}
			}
		}

		/// <summary>The engine ends.</summary>
		public void End()
		{
			foreach (Waiting w in m_Waiting.ToArray())
				w.Done("the scripts have ended", true);

			m_Waiting.Clear();
		}

		/// <summary>The names that can stand at the end of the text, and where that name begins. No code of the game runs for it: a getter of a script is not asked.</summary>
		public List<string> Complete(string text, out int from)
		{
			var names = new List<string>();
			Match m = s_Path.Match(text);
			string path = Regex.Replace(m.Value, @"\s", "");
			string last = path.Substring(path.LastIndexOf('.') + 1);
			from = text.Length - last.Length;

			// f().na and [1].na: nobody knows of what. 1.5 is a number.
			if (path.Length == 0 || m.Index > 0 && (text[m.Index - 1] == '.' || char.IsDigit(text[m.Index - 1])))
				return names;

			try
			{
				if (m_Complete.IsNullish)
					m_Complete = m_Engine.Run(Names, File);

				JsValue found = m_Complete.Call(path, MostNames);

				for (int k = 0, count = (int)found.Get("length").AsNumber(); k < count; k++)
					names.Add(found.Get(k).AsString());
			}
			catch (JsException) { } // a proxy of the game

			return names;
		}

		const string Names = @"(function () {
	const find = Object.getOwnPropertyDescriptor, up = Object.getPrototypeOf, names = Object.getOwnPropertyNames, text = Function.prototype.toString;
	return function (path, most) {
		const parts = path.split('.'), last = parts.pop(), all = new Set();
		let o = globalThis;
		for (const part of parts) {
			let d, p = Object(o);
			while (p && !(d = find(p, part))) p = up(p);
			if (!d) return [];
			if ('value' in d) o = d.value; else if (d.get && text.call(d.get).includes('[native code]')) o = d.get.call(o); else return [];
			if (o === undefined || o === null) return [];
		}
		for (let p = Object(o); p; p = up(p))
			for (const name of names(p)) if (name.startsWith(last) && /^[\p{L}_$][\w$]*$/u.test(name) && !(parts.length === 0 && name === last)) all.add(name);
		return [...all].sort().slice(0, most);
	};
})()";
	}
}
#endif
