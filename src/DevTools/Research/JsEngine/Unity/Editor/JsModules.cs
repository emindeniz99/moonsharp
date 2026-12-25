using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Build;

namespace JsEngine.Editor
{
	/// <summary>
	/// The page <c>JavaScript Engine</c> in the project's settings: a tick for each module. Unity compiles the assembly of a module only with its scripting define symbol, so a
	/// game without the tick has nothing of it, whatever its stripping level is.
	/// </summary>
	static class JsModules
	{
		internal sealed class Module
		{
			public string Name, Symbol, Text, Needs; // Needs: the symbol of another module
			public int KB; // more to download with it: IL2CPP for ARM64, with stripping High
			public string[] Globals = new string[0]; // the names that scripts know it by
		}

		// A line for each folder in Modules of the package. The sizes are those of Modules/README.md in the repository.
		internal static readonly Module[] All =
		{
			new Module { Name = "Temporal", Symbol = "JSENGINE_TEMPORAL", KB = 109, Globals = new[] { "Temporal" }, Text = "dates and times that know time zones, in place of Date" },
			new Module { Name = "Package", Symbol = "JSENGINE_PACKAGE", KB = 10, Text = "libraries of npm as a part of the engine. A line for each in C#: JsGame.Options.Libraries.Add(JsPackage.Global(name, () => file.Code))" },
			new Module
			{
				Name = "Web", Symbol = "JSENGINE_WEB", Needs = "JSENGINE_PACKAGE", KB = 25, Text = "ten parts that packages of npm ask for. A line for each in C#: JsGame.Options.Libraries.Add(JsWeb.Url(() => file.Code)), with the file url.js of Modules/Web in this package",
				Globals = ("DOMException Event CustomEvent EventTarget AbortController AbortSignal URL URLSearchParams atob btoa TextEncoder TextDecoder structuredClone performance crypto fetch Headers Request Response Blob File FormData "
					+ "WebSocket MessageEvent CloseEvent").Split(' ')
			},
			new Module { Name = "Atomics", Symbol = "JSENGINE_ATOMICS", KB = 7, Globals = new[] { "Atomics", "SharedArrayBuffer" }, Text = "with SharedArrayBuffer, for libraries that ask for them" },
			new Module { Name = "DeterministicMath", Symbol = "JSENGINE_DETERMINISTICMATH", KB = 14, Text = "Math.sin, Math.pow and the like with the same last digit on every device" },
		};

#if UNITY_EDITOR // the tests compile this for a player too
		// An error about a name that a module has says where its tick is.
		[InitializeOnLoadMethod]
		static void NameParts()
		{
			JsGame.PartFor = error =>
			{
				Module m = Array.Find(All, one => Array.Exists(one.Globals, name => error == "ReferenceError: " + name + " is not defined"));
				return m == null || IsOn(m, NamedBuildTarget.FromBuildTargetGroup(EditorUserBuildSettings.selectedBuildTargetGroup)) ? null : m.Name;
			};
		}
#endif

		[SettingsProvider]
		internal static SettingsProvider Page()
		{
			return new SettingsProvider("Project/JavaScript Engine", SettingsScope.Project, new[] { "JavaScript", "TypeScript", "Temporal", "module" }) { guiHandler = search => Show() };
		}

		// No module but a part of the engine's own assembly: Engine/Api/Engine.Debugger.cs.
		internal static readonly Module Debugger = new Module
		{
			Name = "Debugger and profiler in release builds too", Symbol = "JSENGINE_DEBUGGER", KB = 0,
			Text = "to look for a fault in a finished game. Who can connect to its port can run any code in the game. The editor and development builds have them without this tick"
		};

		static void Show()
		{
			EditorGUILayout.LabelField("Parts of JavaScript that only games with the tick contain. KB is what each adds to the download of a phone. Unity compiles after each change.", EditorStyles.wordWrappedLabel);

			foreach (Module m in All)
				Show(m);

			Show(Debugger);
		}

		static void Show(Module m)
		{
			bool isOn = IsOn(m, NamedBuildTarget.FromBuildTargetGroup(EditorUserBuildSettings.selectedBuildTargetGroup));

			if (EditorGUILayout.ToggleLeft(m.Name + ": " + m.Text + (m.KB > 0 ? ". " + m.KB + " KB" : ""), isOn) == isOn)
				return;

			if (!isOn && m.Needs != null)
				Set(Array.Find(All, other => other.Symbol == m.Needs), true);

			Set(m, !isOn);
		}

		static bool IsOn(Module m, NamedBuildTarget target)
		{
			string[] symbols;
			PlayerSettings.GetScriptingDefineSymbols(target, out symbols);
			return Array.IndexOf(symbols, m.Symbol) >= 0;
		}

		// For all platforms, so that a game is the same on each. Unity compiles again by itself.
		static void Set(Module m, bool on)
		{
			foreach (NamedBuildTarget target in new[] { NamedBuildTarget.Standalone, NamedBuildTarget.Server, NamedBuildTarget.iOS, NamedBuildTarget.Android, NamedBuildTarget.WebGL,
				NamedBuildTarget.FromBuildTargetGroup(EditorUserBuildSettings.selectedBuildTargetGroup) })
			{
				string[] symbols;

				if (IsOn(m, target) == on)
					continue;

				PlayerSettings.GetScriptingDefineSymbols(target, out symbols);
				var more = new List<string>(symbols);

				if (on)
					more.Add(m.Symbol);
				else
					more.Remove(m.Symbol);

				PlayerSettings.SetScriptingDefineSymbols(target, more.ToArray());
			}
		}
	}
}
