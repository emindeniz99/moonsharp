// web-tests run FILE.js: runs a script with all parts and prints what it logs and its last value.
// WEB_PARTS=FOLDER: with the .js files of the parts and harness.js, where they are not beside the program.
// WEB_IN_JAVASCRIPT=1: DOMException and the encoding without their C#, which can do it in JavaScript too.
// web-tests hostile SEED COUNT: Hostile.cs, scripts that do harm.
// web-tests host: Host.cs, what the other tests cannot ask.
// web-tests network [FILE.js]: network.js, or a script that finds the address in server, with HttpClient and ClientWebSocket against a server of its own.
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

	static readonly bool s_InJavaScript = Environment.GetEnvironmentVariable("WEB_IN_JAVASCRIPT") == "1";

	internal static Func<string> Text(string name) { return () => File.ReadAllText(Path.Combine(s_Parts, name)); }

	internal static Engine Make(Action<string> log, Action<JsRequest> send, Action<JsSocket> connect, Action<EngineOptions> change = null)
	{
		var options = new EngineOptions { Console = (level, text) => log(text), TimeLimitMs = 500000, UnhandledError = e => log("unhandled: " + e.Message), Libraries = { JsLibrary.TypedArrays, JsLibrary.BigIntegers, JsAtomics.Library } };

		if (s_InJavaScript)
		{
			options.Libraries.Add(JsPackage.Global("DOMException", Text("dom-exception.js")));
			options.Libraries.Add(JsPackage.Global("TextEncoder TextDecoder", Text("encoding.js")));
		}
		else
		{
			options.Libraries.Add(JsWeb.DOMException(Text("dom-exception.js")));
			options.Libraries.Add(JsWeb.Encoding(Text("encoding.js")));
			options.Libraries.Add(JsWeb.Fetch(Text("fetch.js"), send)); // it brings the C# of the two with it
			options.Libraries.Add(JsWeb.WebSocket(Text("websocket.js"), connect));
		}

		options.Libraries.Add(JsWeb.Events(Text("events.js")));
		options.Libraries.Add(JsWeb.Base64(Text("base64.js")));
		options.Libraries.Add(JsWeb.Url(Text("url.js")));
		options.Libraries.Add(JsWeb.StructuredClone(Text("structured-clone.js")));
		options.Libraries.Add(JsWeb.Performance(Text("performance.js")));
		options.Libraries.Add(JsWeb.Crypto(Text("crypto.js")));
		change?.Invoke(options);
		return new Engine(options);
	}

	static int Main(string[] args)
	{
		if (args.Length == 3 && args[0] == "hostile")
			return Hostile.Run(int.Parse(args[1]), int.Parse(args[2]));

		if (args.Length >= 3 && args[0] == "wpt")
			return Wpt.Run(args[1], args[2], args.Skip(3).ToArray(), (log, send, connect) => Make(log, send, connect));

#if !UNITY_5_3_OR_NEWER
		if (args.Length >= 1 && args[0] == "network")
		{
			var network = new HttpNetwork();
			return Print(Make(Console.WriteLine, network.Send, network.Connect), "globalThis.server = '" + Server.Start() + "';\n" + (args.Length > 1 ? File.ReadAllText(args[1]) : Text("network.js")()), "network.js", () =>
			{
				System.Threading.Thread.Sleep(5);
				network.Pump();
			});
		}

#endif
		if (args.Length == 1 && args[0] == "host")
			return Host.Run();

		if (args.Length != 2 || args[0] != "run")
		{
			Console.WriteLine("usage: web-tests run FILE.js | host | network [FILE.js] | wpt WPT LIST [--only TEXT] [--out FILE]");
			return 64;
		}

		return Print(Make(Console.WriteLine, Network.Send, Network.Connect), File.ReadAllText(args[1]), Path.GetFileName(args[1]), () => { });
	}

	// Runs a script until its last value is there, and prints that. 0 unless it is an error or says FAIL.
	static int Print(Engine engine, string script, string name, Action tick)
	{
		using (engine)
			try
			{
				JsValue v = engine.Run(script, name), result;

				for (int k = 0; k < 4000 && !v.TryGetResult(out result); k++)
				{
					tick();
					engine.Tick(0.01);
				}

				string text = v.TryGetResult(out result) ? result.ToString() : "it waits";
				Console.WriteLine(text);
				return text.Contains("_FAIL") || text == "it waits" ? 1 : 0;
			}
			catch (JsException e)
			{
				Console.WriteLine(e.Message);
				return 1;
			}
	}
}
