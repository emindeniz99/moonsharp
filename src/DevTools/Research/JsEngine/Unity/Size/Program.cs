// What JsEngine.Unity adds to a game: size.sh measures it without a symbol, with TYPES and with GAME.
using System;
using JsEngine;

static class Program
{
	static void Main()
	{
		try
		{
#if GAME
			JsBehaviour.Create(new UnityEngine.GameObject(), JsGame.Engine.Run("class A extends JsBehaviour { } A"));
#else
			var engine = new Engine(new EngineOptions { Libraries = { JsLibrary.TypedArrays }, ModuleLoader = (name, from) => null, TimeLimitMs = 2000 });
#if TYPES
			UnityTypes.AddTo(engine);
#endif
			Console.WriteLine(engine.Run("7").AsNumber());
			engine.Import("a");
#endif
		}
		catch (Exception e)
		{
			Console.WriteLine(e.GetType().Name);
		}
	}
}
