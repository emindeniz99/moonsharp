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
			public string Name, Symbol, Text;
		}

		// A line for each folder in Modules of the package. The sizes are those of Modules/README.md in the repository.
		internal static readonly Module[] All =
		{
			new Module { Name = "Temporal", Symbol = "JSENGINE_TEMPORAL", Text = "Temporal, new dates and times: 95 to 110 KB more to download. In C#: Libraries.Add(JsTemporal.Library)" },
			new Module { Name = "Intl", Symbol = "JSENGINE_INTL", Text = "Intl, numbers, prices, dates and plurals in each language: 150 to 165 KB more to download. In C#: Libraries.Add(JsIntl.For(locale, files))" },
			new Module { Name = "Package", Symbol = "JSENGINE_PACKAGE", Text = "Packages, libraries of npm as a part of the engine. In C#: Libraries.Add(JsPackage.Global(name, () => text))" },
		};

		[SettingsProvider]
		internal static SettingsProvider Page()
		{
			return new SettingsProvider("Project/JavaScript Engine", SettingsScope.Project, new[] { "JavaScript", "TypeScript", "Temporal", "Intl", "module" }) { guiHandler = search => Show() };
		}

		static void Show()
		{
			EditorGUILayout.LabelField("Parts of the language that only games with the tick contain. Without it nothing of them is compiled.", EditorStyles.wordWrappedLabel);

			foreach (Module m in All)
			{
				bool isOn = IsOn(m, NamedBuildTarget.FromBuildTargetGroup(EditorUserBuildSettings.selectedBuildTargetGroup));

				if (EditorGUILayout.ToggleLeft(m.Text, isOn) != isOn)
					Set(m, !isOn);
			}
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
