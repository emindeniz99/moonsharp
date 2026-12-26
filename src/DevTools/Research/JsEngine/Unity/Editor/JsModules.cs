using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;

namespace JsEngine.Editor
{
	/// <summary>
	/// The page <c>JavaScript Engine</c> in the project's settings: how much of JavaScript a game contains. Each tick is a scripting define symbol. Unity compiles nothing of a part that
	/// is off, so a game has nothing of it, whatever its stripping level is.
	/// </summary>
	static class JsModules
	{
		internal sealed class Module
		{
			public string Name, Symbol, Text;
			public bool Leaves; // the symbol leaves it out: a new project has the part
			public bool InSmall = true;
			public string Error; // what a script gets without it
			public string[] Globals = new string[0]; // the names that scripts know it by
			public string[] Needs = new string[0]; // the symbols of modules, which its tick ticks too, and of parts, which stay in the game with it
		}

		// What a game has unless it leaves it out. The names are those of Engine/LeftOut.cs, whose errors say them.
		internal static readonly Module[] Parts =
		{
			Part("Typed arrays", "TYPED_ARRAYS", false, "Uint8Array, ArrayBuffer and the like, for bytes from a file or the network", "ReferenceError: Uint8Array is not defined"),
			Part("Objects in console.log", "CONSOLE_TEXT", false, "console.log shows what is in an object, and console.table, count and time", "no error, but console.log({ a: 1 }) writes [object Object] in a release build"),
			Part("WeakRef and using", "WEAKREF", false, "objects that the engine may forget, and using, which closes something at the end of a block", "SyntaxError: using is not in this game"),
			Part("Proxy", "PROXY", false, "objects that answer for each read and write by code, which some libraries for state use", "ReferenceError: Proxy is not defined"),
			Part("Big integers", "BIG_INTEGERS", false, "whole numbers over 9007199254740991, such as 10n", "SyntaxError: a big integer such as 10n is not in this game"),
			Part("Decorators", "DECORATORS", false, "@name before a class or its members", "SyntaxError: a class with decorators is not in this game"),
			Part("eval and with", "EVAL", false, "code from a text: eval and new Function. JsGame.Engine.Run stays", "EvalError: Code from a text (eval, new Function) is not in this game"),
			Part("Regular expressions", "REGEXP", true, "/a+/, match, search and matchAll. split, replace and includes with a text stay", "SyntaxError: a regular expression is not in this game"),
			Part("\\p{..} in regular expressions", "UNICODE_PATTERNS", true, "\\p{L} for the letters of all languages, and other tables of Unicode", "SyntaxError: Invalid regular expression: /\\p{L}/u: \\p{..} is not in this game"),
			Part("TypeScript", "TYPESCRIPT", true, ".ts files", "SyntaxError: TypeScript (.ts) is not in this game"),
		};

		static Module Part(string name, string symbol, bool inSmall, string text, string error)
		{
			return new Module { Name = name, Symbol = "JSENGINE_NO_" + symbol, Leaves = true, InSmall = inSmall, Text = text, Error = error };
		}

		// A line for each folder in Modules of the package.
		internal static readonly Module[] All =
		{
			new Module { Name = "Temporal", Symbol = "JSENGINE_TEMPORAL", Globals = new[] { "Temporal" }, Text = "dates and times that know time zones, in place of Date. It keeps the big integers",
				Error = "ReferenceError: Temporal is not defined", Needs = new[] { "JSENGINE_NO_BIG_INTEGERS" } },
			new Module { Name = "Intl", Symbol = "JSENGINE_INTL", Globals = new[] { "Intl" }, Text = "numbers, prices, dates and plurals in the player's language; English alone until the game adds files",
				Error = "ReferenceError: Intl is not defined" },
			new Module { Name = "SourceMaps", Symbol = "JSENGINE_SOURCEMAPS", Text = "errors, the profiler and the debugger name the files that a bundler or a minifier made a script from",
				Error = "no error, but the places are those in the bundle" },
			new Module { Name = "JSX", Symbol = "JSENGINE_JSX", Text = "elements such as <Button color=\"red\" /> in .tsx and .jsx files, for React, Preact and the like",
				Error = "SyntaxError: Unexpected token '<'. JSX is not in this game" },
			new Module { Name = "Packages of npm", Symbol = "JSENGINE_PACKAGES", Globals = new[] { "require", "process" }, Text = "import from the folder node_modules beside Assets, and require",
				Error = "there is no file for import \"immer\"" },
			new Module { Name = "Bundled libraries", Symbol = "JSENGINE_PACKAGE", Text = "a library of npm that is one file, in the game or downloaded, as a part of the engine, and parts of the game that come after it was opened. A line for each in C#: JsGame.Options.Libraries.Add(JsPackage.Global(name, () => file.Code))" },
			new Module { Name = "Web", Symbol = "JSENGINE_WEB", Needs = new[] { "JSENGINE_PACKAGE", "JSENGINE_NO_TYPED_ARRAYS", "JSENGINE_NO_WEAKREF" }, Error = "ReferenceError: fetch is not defined",
				Text = "URL, fetch, WebSocket, TextEncoder and more that libraries of npm ask for. They are files in Modules/Web of this package: the sample Web gives the engine those that the game needs. "
					+ "It ticks Bundled libraries, which is in its KB, and keeps the typed arrays and WeakRef",
				Globals = ("DOMException Event CustomEvent EventTarget AbortController AbortSignal URL URLSearchParams atob btoa TextEncoder TextDecoder structuredClone performance crypto fetch Headers Request Response Blob File FormData "
					+ "WebSocket MessageEvent CloseEvent").Split(' ') },
			new Module { Name = "Atomics", Symbol = "JSENGINE_ATOMICS", Globals = new[] { "Atomics", "SharedArrayBuffer" }, Text = "with SharedArrayBuffer, for libraries that ask for them. It keeps the typed arrays",
				Error = "ReferenceError: Atomics is not defined", Needs = new[] { "JSENGINE_NO_TYPED_ARRAYS" } },
			new Module { Name = "DeterministicMath", Symbol = "JSENGINE_DETERMINISTICMATH", Text = "Math.sin, Math.pow and the like with the same last digit on every device" },
		};

		// Parts of the engine's own assembly: Engine/Api/Engine.Debugger.cs and JsHeap.cs.
		internal static readonly Module Debugger = new Module
		{
			Name = "Debugger and profiler in release builds too", Symbol = "JSENGINE_DEBUGGER",
			Text = "to look for a fault in a finished game. Who can connect to its port can run any code in the game. The editor and development builds have them without this tick"
		}, Heap = new Module
		{
			Name = "CountHeap and WhoKeeps in release builds too", Symbol = "JSENGINE_HEAP",
			Text = "to look for a leak in a finished game. With the stripping level High only a game that calls them grows. The editor and development builds have them without this tick"
		};

		// The assembly of the folder Console, whose code is only in the editor and in development builds, also with the tick.
		internal static readonly Module Console = new Module
		{
			Name = "Console in the running game", Symbol = "JSENGINE_CONSOLE",
			Text = "a button JS in the corner opens it, in the editor and in development builds: a line that you type runs in the game. A finished game does not have it"
		};

		static IEnumerable<Module> Every { get { return Parts.Concat(All).Append(Debugger).Append(Heap).Append(Console); } }
		internal static NamedBuildTarget Selected { get { return NamedBuildTarget.FromBuildTargetGroup(EditorUserBuildSettings.selectedBuildTargetGroup); } }

#if UNITY_EDITOR // the tests compile this for a player too
		// An error about a name that a module has says where its tick is.
		[InitializeOnLoadMethod]
		static void NameParts()
		{
			JsGame.PartFor = error =>
			{
				Module m = Array.Find(All, one => Array.Exists(one.Globals, name => error == "ReferenceError: " + name + " is not defined"));
				return m == null || IsOn(m, Selected) ? null : m.Name;
			};
		}
#endif

		static readonly Dictionary<string, bool> s_Changes = new Dictionary<string, bool>(); // ticks that Apply has not written yet, by their symbol
		static bool s_IsCustom; // chosen, though the ticks are those of Full or Small

		[SettingsProvider]
		internal static SettingsProvider Page()
		{
			s_Changes.Clear();
			s_IsCustom = false;
			return new SettingsProvider("Project/JavaScript Engine", SettingsScope.Project, new[] { "JavaScript", "TypeScript", "module", "size" }.Concat(Every.Select(m => m.Name))) { guiHandler = search => Show() };
		}

		static void Show()
		{
			bool isFull = Parts.All(IsTicked), isSmall = Parts.All(m => IsTicked(m) == m.InSmall);
			int before = s_IsCustom || !isFull && !isSmall ? 2 : isFull ? 0 : 1;
			int choice = EditorGUILayout.Popup("JavaScript in the game", before, new[] { "Full", "Small", "Custom" });

			if (choice != before)
			{
				s_IsCustom = choice == 2;

				foreach (Module m in Parts)
					if (choice < 2)
						Tick(m, choice == 0 || m.InSmall);
			}

			Text(choice == 0 ? "All of JavaScript." : choice == 1 ? "A download of " + KB("SMALL") + " KB less, without what most games never use: "
				+ string.Join(", ", Parts.Where(m => !m.InSmall).Select(m => m.Name)) + ". A script that uses such a part gets an error that names its tick."
				: "A part without its tick is not in the game. A script that uses it gets the error, in the editor too, and for syntax when its file is imported.");

			if (choice == 2)
				foreach (Module m in Parts)
					Show(m);

			EditorGUILayout.Space();
			EditorGUILayout.LabelField("More for the game", EditorStyles.boldLabel);

			foreach (Module m in All)
				Show(m);

			Show(Debugger);
			Show(Heap);
			Show(Console);
			EditorGUILayout.Space();
			Text("KB is what a part adds to the download of a phone, with the stripping level of this project (Player > Managed Stripping Level). Several together save a little more or less than their sum. "
				+ "The ticks are for all platforms.");

			using (new EditorGUI.DisabledScope(s_Changes.Count == 0))
				if (GUILayout.Button("Apply: Unity compiles again", GUILayout.ExpandWidth(false)))
					Apply();

			EditorGUILayout.Space();
			TypeErrors.Show();
		}

		static void Show(Module m)
		{
			bool isOn = IsTicked(m);
			string needing = isOn ? "" : string.Join(" and ", All.Where(other => other.Needs.Contains(m.Symbol) && IsTicked(other)).Select(other => other.Name));
			int kb = KB(m.Symbol);

			if (EditorGUILayout.ToggleLeft(m.Name + (kb > 0 ? " (" + kb + " KB)" : ""), isOn) != isOn)
				Tick(m, !isOn);

			EditorGUI.indentLevel += 2;
			Text(m.Text + "." + (m.Error != null ? " Without it: " + m.Error + "." : "") + (needing != "" ? " It stays in the game, for " + needing + "." : ""));
			EditorGUI.indentLevel -= 2;
		}

		static void Text(string text) { EditorGUILayout.LabelField(text, EditorStyles.wordWrappedMiniLabel); }
		static int KB(string symbol) { return JsSizes.Of(symbol, PlayerSettings.GetManagedStrippingLevel(Selected) == ManagedStrippingLevel.High); }

		static bool IsTicked(Module m)
		{
			bool isOn;
			return s_Changes.TryGetValue(m.Symbol, out isOn) ? isOn : IsOn(m, Selected);
		}

		static void Tick(Module m, bool on)
		{
			if (IsOn(m, Selected) == on)
				s_Changes.Remove(m.Symbol);
			else
				s_Changes[m.Symbol] = on;

			// Web is nothing without Package.
			foreach (Module other in All)
				if (on ? m.Needs.Contains(other.Symbol) : !m.Leaves && other.Needs.Contains(m.Symbol) && IsTicked(other))
					Tick(other, on);
		}

		internal static bool IsOn(Module m, NamedBuildTarget target)
		{
			string[] symbols;
			PlayerSettings.GetScriptingDefineSymbols(target, out symbols);
			return Array.IndexOf(symbols, m.Symbol) >= 0 != m.Leaves;
		}

		// For all platforms, so that a game is the same on each. Unity compiles again by itself.
		static void Apply()
		{
			Module[] changed = Every.Where(m => s_Changes.ContainsKey(m.Symbol)).ToArray();

			foreach (NamedBuildTarget target in new[] { NamedBuildTarget.Standalone, NamedBuildTarget.Server, NamedBuildTarget.iOS, NamedBuildTarget.Android, NamedBuildTarget.WebGL, Selected }.Distinct())
			{
				string[] symbols;
				PlayerSettings.GetScriptingDefineSymbols(target, out symbols);
				var all = new List<string>(symbols);

				foreach (Module m in changed)
				{
					all.Remove(m.Symbol);

					if (s_Changes[m.Symbol] != m.Leaves)
						all.Add(m.Symbol);
				}

				if (!all.SequenceEqual(symbols))
					PlayerSettings.SetScriptingDefineSymbols(target, all.ToArray());
			}

			s_Changes.Clear();
		}
	}
}
