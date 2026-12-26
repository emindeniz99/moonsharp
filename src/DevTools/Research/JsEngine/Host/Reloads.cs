#if !UNITY_5_3_OR_NEWER || UNITY_EDITOR || DEVELOPMENT_BUILD // as in the engine
using System;
using System.Collections.Generic;
using System.IO;
using JsEngine;

// "reload FILE": modules that get another text while their objects live, from ../Tests/reload-fuzz.py. When the engine says of no change that a new start is needed for it, the
// old objects have to do what new ones do in an engine that never saw the old text.
static class Reloads
{
	public static int Run(string file)
	{
		int same = 0, told = 0, wrong = 0;

		foreach (string one in File.ReadAllText(file).Split(new[] { "\n//--- next\n" }, StringSplitOptions.RemoveEmptyEntries))
		{
			string[] parts = one.Split(new[] { "\n//--- part\n" }, StringSplitOptions.None);
			string text = parts[0];
			Engine changed = Make(() => text), fresh = Make(() => parts[1]);
			string[] make = parts[2].Split('\n'), ask = parts[3].Split('\n');

			foreach (Engine e in new[] { changed, fresh })
				foreach (string s in make)
					Ask(e, s);

			foreach (string s in ask)
				Ask(changed, s); // with caches that are full

			text = parts[1];
			changed.Reload("m.js");
			changed.Global.Set("m", changed.Import("m.js"));

			if (changed.Used.WhyNot != null || changed.Used.WhyOld() != null)
			{
				told++;
				continue;
			}

			string bad = null;

			foreach (string s in ask)
				if (bad == null && Ask(changed, s) != Ask(fresh, s))
					bad = s + "\n  reloaded: " + Ask(changed, s) + "\n  new: " + Ask(fresh, s) + "\n";

			if (bad == null)
				same++;
			else if (wrong++ < 3)
				Console.WriteLine(bad + parts[0] + "\n=>\n" + parts[1]);
		}

		Console.WriteLine("{0} as after a new start, {1} that need one and say so, {2} wrong", same, told, wrong);
		return wrong == 0 && same > 4 * told ? 0 : 1; // about one of ten needs a new start; more: something old is still held, or seems to be
	}

	static Engine Make(Func<string> text)
	{
		var engine = new Engine(new EngineOptions { HotReload = true, ModuleLoader = (name, from) => new JsSource(name, text()) });
		engine.Used.ReloadsWhole = true;
		engine.Global.Set("m", engine.Import("m.js"));
		engine.Run("var h = {};");
		return engine;
	}

	static string Ask(Engine e, string code)
	{
		try { return e.Run(code).ToString(); }
		catch (JsException x) { return "error " + x.ErrorText; }
	}
}
#endif
