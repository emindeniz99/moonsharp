using System;
using System.Diagnostics;
using System.Text;
using MoonSharp.Interpreter;
using UnityEngine;

namespace MoonSharp.Samples
{
	/// <summary>
	/// Runs a script that somebody else wrote, with limits on time, instructions and memory. Add this to any object and
	/// press Play. The buttons put in scripts that reach a limit; the text below shows what the player sees then.
	///
	/// IL2CPP: the script gets a C# function that takes the interpreter's own types, so this needs no bindings and
	/// nothing is generated while the game runs. More about scripts you do not trust: docs/safe-scripts.md in the
	/// repository of MoonSharp.
	/// </summary>
	public class PlayerScripts : MonoBehaviour
	{
		public TextAsset example;

		public int milliseconds = 50;
		public int instructions = 5000000;
		public int memory = 8 * 1024 * 1024;

		const int MaxCode = 10000, MaxOutput = 2000;

		static readonly string[,] Examples =
		{
			{ "Endless loop", "while true do end" },
			{ "Too much memory", "local t = {}\nwhile true do t[#t + 1] = 'x' .. #t end" },
			{ "Mistake", "print('one')\nprint(nothing.here)" },
			{ "Files", "print(io, os.execute, load, require)" },
		};

		string code = "", answer = "";

		void Start()
		{
			code = example.text;
		}

		string Run(string code)
		{
			// DoString also runs compiled scripts, which nothing checks: a changed one can end the game.
			if (code.StartsWith("MoonSharp_dump_b64::", StringComparison.Ordinal))
				return "Only source code, please.";

			// A new Script for each run: no script finds what another one left. SoftSandbox has no files, no programs and
			// no load.
			var script = new Script(CoreModules.Preset_SoftSandbox);
			var output = new StringBuilder();

			script.Options.DebugPrint = line =>
			{
				if (output.Length < MaxOutput)
					output.AppendLine(line.Length <= 200 ? line : line.Substring(0, 200) + "...");
			};
			script.MemoryLimit = memory;

			long end = Stopwatch.GetTimestamp() + Stopwatch.Frequency * milliseconds / 1000;
			bool late = false;
			script.Options.InterruptHandler = count =>
			{
				late = Stopwatch.GetTimestamp() >= end;
				return late || count >= instructions;
			};

			try
			{
				script.DoString(code, null, "script");
				output.Append("Finished.");
			}
			catch (ScriptInterruptedException)
			{
				output.Append(late ? "Stopped: it ran longer than " + milliseconds + " ms." : "Stopped: it ran more than " + instructions + " instructions.");
			}
			catch (InterpreterException e)
			{
				// A mistake with its line, and also "not enough memory".
				string message = e.DecoratedMessage;
				output.Append("Error: " + (message.Length <= 500 ? message : message.Substring(0, 500) + "..."));
			}

			return output.ToString();
		}

		void OnGUI()
		{
			code = GUILayout.TextArea(code, MaxCode, GUILayout.Width(400), GUILayout.Height(200));

			if (GUILayout.Button("Run"))
				answer = Run(code);

			for (int i = 0; i < Examples.GetLength(0); i++)
				if (GUILayout.Button(Examples[i, 0]))
					code = Examples[i, 1];

			GUILayout.Label(answer);
		}

#if UNITY_EDITOR
		// Unity calls this when you add the component.
		void Reset()
		{
			string path = UnityEditor.AssetDatabase.GetAssetPath(UnityEditor.MonoScript.FromMonoBehaviour(this));
			example = UnityEditor.AssetDatabase.LoadAssetAtPath<TextAsset>(path.Replace("PlayerScripts.cs", "player-script.lua"));
		}
#endif
	}
}
