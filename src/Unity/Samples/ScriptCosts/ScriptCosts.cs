using System;
using MoonSharp.Interpreter;
using MoonSharp.Interpreter.Diagnostics;
using UnityEngine;

// IL2CPP: the source generator of the package writes the bindings of the types named here while Unity compiles.
[assembly: MoonSharpUserDataTypes(typeof(Action<float>))]

namespace MoonSharp.Samples
{
	/// <summary>
	/// Writes the functions of a script that cost the most to the Console, every 300 frames. Add this to any object and press
	/// Play to see it with script-costs.lua. For a script of your game, in a development build:
	/// <c>gameObject.AddComponent&lt;ScriptCosts&gt;().Watch(script);</c>
	/// docs/profiling.md in the repository of MoonSharp says how to read the numbers.
	/// </summary>
	public class ScriptCosts : MonoBehaviour
	{
		[Tooltip("The example. Not used after Watch.")]
		public TextAsset luaFile;
		public int frames = 300;
		public int functions = 10;

		ScriptProfiler profiler;
		Action<float> update;
		int frame;

		public void Watch(Script script)
		{
			profiler = new ScriptProfiler(script) { Enabled = true };
			frame = 0;
		}

		void Start()
		{
			if (profiler != null)
				return;

			MoonSharp.Generated.GeneratedUserData.RegisterAll();
			var script = new Script();

			try
			{
				script.DoString(luaFile.text, null, luaFile.name + ".lua");
				update = script.Globals.Get("update").Function.ToDelegate<Action<float>>();
				Watch(script);
			}
			catch (InterpreterException e)
			{
				Debug.LogError(e.DecoratedMessage, this);
			}
		}

		void Update()
		{
			if (update != null)
				update(Time.deltaTime);

			if (profiler == null || ++frame < frames)
				return;

			Debug.Log(frames + " frames: " + profiler.ToString(functions));
			profiler.Reset();
			frame = 0;
		}

		void OnDestroy()
		{
			if (profiler != null)
				profiler.Enabled = false;
		}

#if UNITY_EDITOR
		// Unity calls this when you add the component.
		void Reset()
		{
			string path = UnityEditor.AssetDatabase.GetAssetPath(UnityEditor.MonoScript.FromMonoBehaviour(this));
			luaFile = UnityEditor.AssetDatabase.LoadAssetAtPath<TextAsset>(path.Replace("ScriptCosts.cs", "script-costs.lua"));
		}
#endif
	}
}
