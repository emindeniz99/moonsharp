// What JsEngine.Unity adds to a game: size.sh measures it for a game with a component of its own (UNITY), with the engine too (ENGINE), with Unity's types for scripts (TYPES), with
// components of scripts (GAME), and with collisions (PHYSICS). PACKAGE and WEB: with these modules, for whose parts a game has a line each. Their texts are not in the numbers.
using System;
using UnityEngine;
#if !UNITY
using JsEngine;
#endif

public class Own : MonoBehaviour
{
	void Update() { transform.position += new Vector3(Time.deltaTime, 0, 0); }
}

static class Program
{
	static void Main()
	{
		try
		{
#if GAME || PHYSICS
#if PHYSICS
			JsGame.Add(JsPhysics.AddTo);
			JsGame.Add(JsPhysics2D.AddTo);
#endif
#if PACKAGE // no code of the package names it, so a game that does not either has only the hooks for it
			JsGame.Options.Libraries.Add(new JsParts("a", (d, s) => true, (f, done) => done(null), f => null, (f, b) => { }).Library);
#elif WEB
			foreach (JsLibrary part in new[] { JsWeb.DOMException(() => null), JsWeb.Events(() => null), JsWeb.Url(() => null), JsWeb.Base64(() => null), JsWeb.Encoding(() => null),
				JsWeb.StructuredClone(() => null), JsWeb.Performance(() => null), JsWeb.Crypto(() => null), JsWeb.Fetch(() => null, r => r.Answer(200)),
				JsWeb.WebSocket(() => null, s => { s.SendText = s.Received; s.SendBytes = s.Received; s.Close = (code, reason) => s.Closed(code, reason, true); s.Opened(); }) })
				JsGame.Options.Libraries.Add(part);
#endif
			JsBehaviour.Create(new GameObject(), JsGame.Engine.Run("class A extends JsBehaviour { } A"));
#elif !UNITY
			var engine = new Engine(new EngineOptions { Libraries = { JsLibrary.TypedArrays }, ModuleLoader = (name, from) => null, TimeLimitMs = 2000 });
#if TYPES
			UnityTypes.AddTo(engine);
#endif
			Console.WriteLine(engine.Run("7").AsNumber());
			engine.Import("a");
#endif
			new GameObject().AddComponent<Own>();
		}
		catch (Exception e)
		{
			Console.WriteLine(e.GetType().Name);
		}
	}
}
