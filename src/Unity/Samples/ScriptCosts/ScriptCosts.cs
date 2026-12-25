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
		[Tooltip("Draws the text on the screen too: for a phone without a cable.")]
		public bool onScreen;

		ScriptProfiler profiler;
		Action<float> update;
		int frame;
		string text = "";
		GUIStyle style;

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

			// Once for all these frames: the text is some KB of garbage, looking at the script makes none.
			text = frames + " frames: " + profiler.ToString(functions);
			Debug.Log(text);
			profiler.Reset();
			frame = 0;
		}

		void OnGUI()
		{
			if (!onScreen)
				return;

			if (style == null)
				style = new GUIStyle(GUI.skin.label) { fontSize = Mathf.Min(Screen.width, Screen.height) / 36, wordWrap = true };

			Rect safe = Screen.safeArea;
			GUILayout.BeginArea(new Rect(safe.x, Screen.height - safe.yMax, safe.width, safe.height));
			GUILayout.Label(text, style);
			GUILayout.EndArea();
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
