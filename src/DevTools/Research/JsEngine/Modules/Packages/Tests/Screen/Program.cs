using System;
using System.IO;
using System.Text;
using JsEngine;

// screen PACKAGES APP: runs app/APP.tsx with the folder PACKAGES that has node_modules, touches the buttons of what it draws, and writes the screen after each. test.py compares.
static class Program
{
	static int Main(string[] args)
	{
		string packages = args[0], app = Path.Combine(AppContext.BaseDirectory, "app");
		var source = new JsPackages(path => File.Exists(Path.Combine(app, path)) || File.Exists(Path.Combine(packages, path)),
			path => File.ReadAllText(File.Exists(Path.Combine(app, path)) ? Path.Combine(app, path) : Path.Combine(packages, path)));
		source.NodeEnv = Environment.GetEnvironmentVariable("NODE_ENV") ?? "production";
		using var engine = new Engine(new EngineOptions
		{
			Console = (level, text) => Console.WriteLine(text), UnhandledError = e => Console.WriteLine("unhandled: " + e.Message), TimeLimitMs = 5000, MemoryLimit = 128 * 1024 * 1024,
			Libraries = { JsJsx.From(args[1]), source.Library }, // app.tsx says nothing: its elements are of preact or react
		});
		JsExports.AddTo(engine);
		var screen = new Box("screen");
		engine.Global.Set("screen", engine.Export(screen));
		JsValue main;

		try
		{
			main = engine.Import("./" + args[1] + ".tsx");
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
