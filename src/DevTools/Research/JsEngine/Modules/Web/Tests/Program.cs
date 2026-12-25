// web-tests run FILE.js: runs a script with all parts and prints what it logs and its last value.
// WEB_PARTS=FOLDER: with the .js files of the parts and harness.js, where they are not beside the program.
// WEB_IN_JAVASCRIPT=1: without the C# of the parts that can do it in JavaScript too.
// web-tests wpt WPT LIST [--only TEXT] [--out FILE]: the Web Platform Tests of LIST, a file in the checkout WPT on each line, against expected.txt beside LIST. README.md of the module says more.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using JsEngine;

static class WebTests
{
	// The folder with the texts of the parts and harness.js. A program of IL2CPP is somewhere else.
	static readonly string s_Parts = Environment.GetEnvironmentVariable("WEB_PARTS") ?? Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "parts"));

	// Without the C# of parts that can do it in JavaScript too.
	static readonly bool s_InJavaScript = Environment.GetEnvironmentVariable("WEB_IN_JAVASCRIPT") == "1";

	internal static Func<string> Text(string name) { return () => File.ReadAllText(Path.Combine(s_Parts, name)); }

	static Engine Make(Action<string> log, params JsLibrary[] more)
	{
		var options = new EngineOptions { Console = (level, text) => log(text), TimeLimitMs = 20000, UnhandledError = e => log("unhandled: " + e.Message), Libraries = { JsLibrary.TypedArrays, JsLibrary.BigIntegers, JsAtomics.Library } };

		foreach (JsLibrary library in more)
			options.Libraries.Add(library);

		if (s_InJavaScript)
		{
			options.Libraries.Add(JsPackage.Global("DOMException", Text("dom-exception.js")));
			options.Libraries.Add(JsPackage.Global("TextEncoder TextDecoder", Text("encoding.js")));
		}
		else
		{
			options.Libraries.Add(JsWeb.DOMException(Text("dom-exception.js")));
			options.Libraries.Add(JsWeb.Encoding(Text("encoding.js")));
		}

		options.Libraries.Add(JsWeb.Events(Text("events.js")));
		options.Libraries.Add(JsWeb.Base64(Text("base64.js")));
		options.Libraries.Add(JsWeb.Url(Text("url.js")));
		options.Libraries.Add(JsWeb.StructuredClone(Text("structured-clone.js")));
		options.Libraries.Add(JsWeb.Performance(Text("performance.js")));
		options.Libraries.Add(JsWeb.Crypto(Text("crypto.js")));
		return new Engine(options);
	}

	static int Main(string[] args)
	{
		if (args.Length >= 3 && args[0] == "wpt")
			return Wpt.Run(args[1], args[2], args.Skip(3).ToArray(), Make);

		if (args.Length != 2 || args[0] != "run")
		{
			Console.WriteLine("usage: web-tests run FILE.js | wpt WPT LIST [--only TEXT] [--out FILE]");
			return 64;
		}

		using Engine engine = Make(Console.WriteLine);

		try
		{
			JsValue v = engine.Run(File.ReadAllText(args[1]), Path.GetFileName(args[1]));
			JsValue result;

			for (int k = 0; k < 1000 && !v.TryGetResult(out result); k++)
				engine.Tick(0.01);

			Console.WriteLine(v.TryGetResult(out result) ? result.ToString() : "it waits");
			return 0;
		}
		catch (JsException e)
		{
			Console.WriteLine(e.Message);
			return 1;
		}
	}
}
