using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using JsEngine;

// screen PACKAGES APP [time]: runs app/APP.tsx with the folder PACKAGES that has node_modules, touches the buttons of what it draws, and writes the screen after each. screen.sh compares.
static class ScreenApp
{
	static int Main(string[] args)
	{
		if (args[0] == "api")
			return Api.RunAll();

		string packages = args[0], app = Environment.GetEnvironmentVariable("SCREEN_APP") ?? Path.Combine(AppContext.BaseDirectory, "app");
		var source = new JsPackages(path => File.Exists(Path.Combine(app, path)) || File.Exists(Path.Combine(packages, path)),
			path => File.ReadAllText(File.Exists(Path.Combine(app, path)) ? Path.Combine(app, path) : Path.Combine(packages, path)));
		source.NodeEnv = Environment.GetEnvironmentVariable("NODE_ENV") ?? "production";
		var options = new EngineOptions
		{
			Console = (level, text) => Console.WriteLine(text), UnhandledError = e => Console.WriteLine("unhandled: " + e.Message), TimeLimitMs = 5000, MemoryLimit = 128 * 1024 * 1024,
			Libraries = { JsJsx.From(args[1]), source.Library }, // app.tsx says nothing: its elements are of preact or react
		};
		string entry = "./" + args[1] + ".tsx";

#if !UNITY_5_3_OR_NEWER
		IDictionary<string, string> files;

		// As a game that is built: only the files that the app reaches.
		using (var first = new Engine(new EngineOptions { Libraries = { JsJsx.From(args[1]), source.Library } }))
		{
			var mistakes = new List<string>();
			files = source.Collect(first, new[] { entry }, mistakes);
			mistakes.ForEach(Console.WriteLine);
		}

		if (args.Length > 2)
			Console.Error.WriteLine(args[1] + ": " + files.Count + " files, " + files.Values.Sum(f => f.Length) / 1000 + " KB");

		options.Libraries[1] = new JsPackages(files.ContainsKey, path => files[path]) { NodeEnv = source.NodeEnv }.Library;
#endif

		// The time for a new engine up to the first screen: when .NET has compiled nothing yet, and later.
		for (int round = 0; args.Length > 2 && round < 30; round++)
		{
			var clock = System.Diagnostics.Stopwatch.StartNew();
			using var one = new Engine(options);
			JsExports.AddTo(one);
			var root = new Box("screen");
			one.Global.Set("screen", one.Export(root));
			one.Import(entry);
			double loaded = clock.Elapsed.TotalMilliseconds;

			for (int frame = 0; frame < 5; frame++)
				one.Tick(0.016);

			if (round % 29 == 0)
				Console.Error.WriteLine("round " + (round + 1) + ": loaded after " + loaded.ToString("F1") + " ms, drawn after " + clock.Elapsed.TotalMilliseconds.ToString("F1") + (root.Draw().Length == 0 ? " nothing" : ""));
		}

		using var engine = new Engine(options);
		JsExports.AddTo(engine);
		var screen = new Box("screen");
		engine.Global.Set("screen", engine.Export(screen));
		JsValue main;

		try
		{
			main = engine.Import(entry);
		}
		catch (JsException e)
		{
			Console.WriteLine(e.Message + "\n" + e.ScriptStack);
			return 1;
		}

		void Show(string what)
		{
			Box.Changes = 0;

			// What a renderer plans with timers of 0 to 50 ms comes in the next frames.
			for (int frame = 0; frame < 5; frame++)
				engine.Tick(0.016);

			Console.WriteLine("--- " + what + ": " + Box.Changes + " changes");
			Console.Write(screen.Draw());
		}

		void Touch(string type, string text)
		{
			Console.WriteLine();
			Box box = screen.Find(type, text);

			if (box == null)
				throw new Exception("there is no " + type + " with " + text);

			box.Touch(engine);
			Show(type + " " + text);
		}

		Show("start");
		Touch("button", "+1");
		Touch("button", "+2");
		Touch("button", "+1");
		Touch("row", "shield");
		Touch("button", "turn");
		Touch("button", "drop");
		Touch("button", "light");
		Console.WriteLine();
		engine.Tick(0.1);
		Show("later");
		Console.WriteLine();
		main.Invoke("unmount");
		Show("end");
		return 0;
	}
}
