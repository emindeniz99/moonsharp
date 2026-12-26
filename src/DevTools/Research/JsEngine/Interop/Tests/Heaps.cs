#if !UNITY_5_3_OR_NEWER || UNITY_EDITOR || DEVELOPMENT_BUILD || JSENGINE_HEAP
using System;
using System.Linq;
using System.Runtime.CompilerServices;
using Game;
using JsEngine;

// What keeps an object alive over the border: a script that holds one of C#, and C# that holds one of a script.
static class Heaps
{
#if ENABLE_IL2CPP
	const int Stays = 2; // its collector takes a number on the stack that looks like an address for one
#else
	const int Stays = 0;
#endif
	const string Setup = "class Wave {\n\tconstructor() { this.enemies = []; }\n}\nfunction listen(e) {\n\tconst wave = new Wave();\n\te.onDied(function onDied() { return wave; });\n}\n"
		+ "class Orc extends Enemy { constructor() { super(); this.wave = new Wave(); } }";

	[MethodImpl(MethodImplOptions.NoInlining)]
	static void Listen(Engine engine, Enemy e) { engine.Global.Get("listen").Call(engine.Export(e)); }

	[MethodImpl(MethodImplOptions.NoInlining)]
	static Func<int, int> Ask(Engine engine) { return engine.Run("(wave => { return function ask(n) { return wave.enemies.length; }; })(new Wave())").To<Func<int, int>>(); }

	[MethodImpl(MethodImplOptions.NoInlining)]
	static void Attach(Engine engine, Enemy e) { engine.Attach(e, engine.Run("Orc")); }

	static int CountOf(Engine engine, string kind) { return engine.CountHeap().Lines.Where(l => l.Kind == kind).Sum(l => l.Count); }

	public static void Run(Action<string, object, object> equal)
	{
		foreach (bool records in new[] { false, true })
		{
			using var engine = new Engine();
			JsExports.AddTo(engine);

			if (records)
				engine.RecordHeap();

			engine.Run(Setup, "wave.ts");
			string wave = records ? "wave" : "a variable";

			// A script holds an object of C#.
			var enemy = new Enemy();
			equal("nobody", engine.WhoKeeps(enemy), null);
			engine.Global.Set("game", engine.Run("({ targets: [] })"));
			engine.Run("(e => { game.targets.push(e); })").Call(engine.Export(enemy));
			equal("held by a script", engine.WhoKeeps(enemy), "globalThis.game.targets[0] = Enemy (C#)");
			equal("counted", CountOf(engine, "Enemy (C#)"), 1);
			engine.Run("game.targets.length = 0");

			// An event of C# holds a function of a script, and all that it holds.
			Listen(engine, enemy);
			equal("held by an event", engine.WhoKeepsAll("Wave"), "1 x Wave\n      1  C# (a listener of an event) -> function onDied (wave.ts:6) -> " + wave);
			equal("the listener", CountOf(engine, "function onDied"), 1);

			// A delegate.
			Func<int, int> ask = Ask(engine);
			equal("held by a delegate", engine.WhoKeepsAll("Wave").Contains("\n      1  C# (a delegate) -> function ask (script.js:1) -> " + wave), true);
			equal("it works", ask(1), 0);
			GC.KeepAlive(ask);
			ask = null;

			// The class of a script for an object that C# made.
			var orc = new Enemy();
			Attach(engine, orc);
			equal("held by its own object", engine.WhoKeepsAll("Wave").Contains("\n      1  C# (the object itself).wave"), true);
			equal("the object itself", engine.WhoKeeps(orc), "C# (the object itself) = Orc (C#)");
			GC.KeepAlive(orc);
			GC.KeepAlive(enemy);
		}

		// Nothing is left when C# has let go.
		using var last = new Engine();
		JsExports.AddTo(last);
		last.RecordHeap();
		last.Run(Setup, "wave.ts");
		LetGo(last);
		equal("let go", CountOf(last, "Wave") <= Stays, true);
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	static void LetGo(Engine engine)
	{
		var enemy = new Enemy();
		Listen(engine, enemy);
		Attach(engine, new Enemy());
		GC.KeepAlive(enemy);
	}
}
#endif
