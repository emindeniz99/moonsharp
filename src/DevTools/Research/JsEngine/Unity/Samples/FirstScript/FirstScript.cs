using System;
using UnityEngine;

namespace JsEngine.Samples
{
	/// <summary>Runs game.ts. Add this to a cube and press Play: the cube turns, and the Console shows what the script prints.</summary>
	public class FirstScript : MonoBehaviour
	{
		[Tooltip("game.ts")]
		public TextAsset game;
		[Tooltip("What it imports: turner.ts")]
		public TextAsset[] modules;

		Engine engine;
		JsValue update;

		void Start()
		{
			engine = new Engine(new EngineOptions
			{
				TimeLimitMs = 100,
				MemoryLimit = 32 * 1024 * 1024,
				ModuleLoader = Load,
				Console = (level, text) => Debug.Log(text),
				UnhandledError = e => Debug.LogError(e.Message)
			});
			engine.Global.Set("turn", engine.NewFunction("turn", arguments =>
			{
				transform.Rotate(0, (float)arguments[0].AsNumber(), 0);
				return default(JsValue);
			}));

			try
			{
				update = engine.Import("./" + game.name).Get("update");
			}
			catch (JsException e)
			{
				Debug.LogError(e.Message);
			}
		}

		// The asset that "./turner" or "./turner.js" means. All are TypeScript here, which the end of the name tells the engine.
		JsSource Load(string specifier, string importer)
		{
			string name = specifier.Substring(specifier.LastIndexOf('/') + 1).Split('.')[0];
			TextAsset file = name == game.name ? game : Array.Find(modules, m => m.name == name);
			return file == null ? null : new JsSource(name + ".ts", file.text);
		}

		void Update()
		{
			if (update.Type != JsType.Function)
				return;

			try
			{
				update.Call(Time.deltaTime);
				engine.Tick(Time.deltaTime);
			}
			catch (JsException e)
			{
				Debug.LogError(e.Message);
				update = default(JsValue); // once is enough, not in every frame
			}
		}

		void OnDestroy()
		{
			if (engine != null)
				engine.Dispose();
		}
	}
}
