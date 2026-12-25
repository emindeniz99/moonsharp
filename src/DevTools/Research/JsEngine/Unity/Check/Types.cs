#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using JsEngine.Editor;
using UnityEditor;
using UnityEngine;

// The type errors of ../../TypeCheck, and mistakes in the syntax, in a Console whose entries stay until they are taken out. tgz: the package of TypeScript, or null: then only what comes before the compiler.
static class TypeCheckTests
{
	const string Own = "Packages/org.moonsharp.jsengine/Editor/Types/unity.d.ts", Tick = "Type errors of .ts files in the Console, found by TypeScript's own compiler, in the editor only";
	static readonly BindingFlags s_Static = BindingFlags.Static | BindingFlags.NonPublic;
	static int s_Bad;

	public static int Run(string tgz)
	{
		string home = Directory.GetCurrentDirectory();
		tgz = tgz == null ? null : Path.GetFullPath(tgz);
		Directory.CreateDirectory("../types/Assets");
		Directory.CreateDirectory("../types/Library");
		Copy("Packages", "../types/Packages");
		Directory.SetCurrentDirectory("../types");
		AssetDatabase.Postprocess = (imported, deleted) =>
		{
			foreach (Type one in new[] { typeof(TypeErrors), typeof(ScriptErrors) })
				one.GetMethod("OnPostprocessAllAssets", s_Static).Invoke(null, new object[] { imported, deleted, new string[0], new string[0] });
		};
		Is("both ways into the Console", ScriptErrors.CanRemove, true);
		Load();
		All(tgz);
		AssemblyReloadEvents.Reload();
		EditorApplication.Forget();
		Directory.SetCurrentDirectory(home);
		Debug.Lines.Clear();
		return s_Bad;
	}

	static void All(string tgz)
	{
		// What lets the compiler go when Play comes: another thread ends a script that runs, and the engine takes no other one
		var engine = new JsEngine.Engine();
		JsEngine.Runtime runtime = engine.Used;
		new Thread(() => { Thread.Sleep(50); runtime.EndSoon(); }) { IsBackground = true }.Start();

		foreach (string endless in new[] { "while (true);", "try { while (true); } finally { while (true); }" })
			try
			{
				engine.Run(endless);
			}
			catch (JsEngine.JsException e)
			{
				Is("the end of a script", e.IsLimit, true);
			}

		// A mistake in the syntax, without the tick
		Save("Assets/a.ts", "let = ;\n");
		Is("a mistake", Console_(), "SyntaxError: Unexpected strict mode reserved word (Assets/a.ts:1:1)");
		Is("its link", Debug.Sticky[0].Value.Split('\n')[1], "<a href=\"Assets/a.ts\" line=\"1\">Assets/a.ts:1</a>");
		Save("Assets/a.ts", "let = ;\n");
		Is("the same once more", Debug.Sticky.Count, 1);
		Open();
		Is("in a new editor", Console_(), "SyntaxError: Unexpected strict mode reserved word (Assets/a.ts:1:1)");
		Save("Assets/a.ts", "let a = 1;\n");
		Is("a repaired mistake", Console_(), "");

		// Off, and without a script
		Save("Assets/a.ts", "export const a: number = 1;\n");
		Is("off", IsBusy(), false);
		File.Delete("Assets/a.ts");
		Click(Tick);
		Is("on, without a .ts file", IsBusy() + string.Join("", Debug.Lines), "False");
		Save("Assets/x.js", "let x;");
		Is("a .js file", IsBusy() + string.Join("", Debug.Lines), "False");

		// Without the compiler
		Save("Assets/a.ts", "export const a: number = 1;\n");
		Save("Assets/a.ts", "export const a: number = 2;\n");
		Is("one warning", Debug.Lines.Count + Debug.Lines[0].Substring(0, 45), "1Warning: TypeScript: the types are not checke");
		Is("the page has the address and the size", Show().Last(), "[Fetch https://registry.npmjs.org/typescript/-/typescript-6.0.3.tgz (4.5 MB, Apache License 2.0)]");
		Debug.Lines.Clear();
		CompilerDownload.Fetch = () => new byte[] { 1, 2, 3 };
		Click(Show().Last().Trim('[', ']'));
		Until(() => !CompilerDownload.IsRunning);
		Is("another file", Debug.Lines.Single().Contains("thrown away") && Directory.GetFiles(".").Length == 0, true);
		CompilerDownload.Fetch = () => throw new System.Net.WebException("no network");
		Click(Show().Last().Trim('[', ']'));
		Until(() => !CompilerDownload.IsRunning);
		Is("no network", Debug.Lines.Last().Contains("did not come: no network"), true);

		if (tgz == null)
		{
			Console.WriteLine("the check of types was not tried: no TYPESCRIPT_TGZ");
			return;
		}

		Debug.Lines.Clear();
		CompilerDownload.Fetch = () => File.ReadAllBytes(tgz);
		Click(Show().Last().Trim('[', ']'));
		Until(() => !CompilerDownload.IsRunning);
		Done();
		Is("fetched, and no error", Console_(), "");
		Is("the page is done", Show().Last(), "[x] " + Tick);

		// An error in this file, one in another file that comes from it, and both repaired
		Save("Assets/b.ts", "import { a } from \"./a\";\nexport const b: number = a;\n");
		Done();
		Is("two files", Console_(), "");
		Save("Assets/a.ts", "export const a: string = 5;\n");
		Is("before the check", Console_(), "");
		Done();
		Is("errors in two files", Console_(), "error TS2322: Type 'number' is not assignable to type 'string'. (Assets/a.ts:1:14) | error TS2322: Type 'string' is not assignable to type 'number'. (Assets/b.ts:2:14)");
		Is("the link", Debug.Sticky.Find(e => e.Value.Contains("a.ts")).Value.Split('\n')[1], "<a href=\"Assets/a.ts\" line=\"1\">Assets/a.ts:1</a>");
		AssetDatabase.ImportAsset("Assets/a.ts");
		AssetDatabase.ImportAsset("Assets/b.ts");
		Is("imported again without a change", IsWorking(), false);
		Open();
		Is("a project that is opened with errors", Console_().Split('|').Length + " " + IsBusy(), "2 False");
		AssetDatabase.ImportAsset("Assets/a.ts");
		Is("which Unity imports again", IsBusy(), false);
		Save("Assets/a.ts", "// a line more\nexport const a: string = 5;\n");
		Done();
		Is("the new place", Console_().Contains("(Assets/a.ts:2:14)"), true);
		Save("Assets/a.ts", "export const a: number = 5;\n");
		Done();
		Is("both are gone", Console_(), "");

		// A mistake in the syntax is said once, though the compiler sees it too
		Save("Assets/a.ts", "export const a: number = ;\n");
		Done();
		Is("said once", Console_().Split('|').Count(m => m.Contains("a.ts")), 1);
		Save("Assets/a.ts", "export const a: number = 5;\n");
		Done();
		Is("and gone", Console_(), "");

		// Not while the game runs
		EditorApplication.Change(PlayModeStateChange.ExitingEditMode);
		EditorApplication.Change(PlayModeStateChange.EnteredPlayMode);
		Save("Assets/a.ts", "export const a: number = \"\";\n");
		Is("in play mode", IsBusy(), false);
		EditorApplication.Change(PlayModeStateChange.ExitingPlayMode);
		EditorApplication.Change(PlayModeStateChange.EnteredEditMode);
		Done();
		Is("afterwards", Console_().Contains("(Assets/a.ts:1:14)"), true);

		// The game's own classes: a class that C# does not have yet, and then has, with no file and no menu for its types
		Save("Assets/a.ts", "export const a: number = 5;\n");
		Save("Assets/c.ts", "export const w: Wallet = new Wallet();\nw.pay(5);\n");
		Done();
		Is("no such class", Console_().Contains("Cannot find name 'Wallet'"), true);
		string types = File.ReadAllText(Own);
		File.WriteAllText(Own, types + "\ndeclare class Wallet { pay(coins: number): void; }\n");
		Compile();
		Done();
		Is("C# has the class now", Console_(), "");
		Compile();
		Is("C# was compiled, and the classes are the same", IsBusy(), false);
		File.WriteAllText(Own, types + "\ndeclare class Wallet { pay(coins: string): void; }\n");
		Compile();
		Done();
		Is("C# has changed a method", Console_(), "error TS2345: Argument of type 'number' is not assignable to parameter of type 'string'. (Assets/c.ts:2:7)");
		Is("no file was written for it", File.Exists("Assets/JsEngine.d.ts"), false);

		// A reload in the middle of a check
		Save("Assets/c.ts", "export const w: Wallet = 1;\n");
		Compile();
		Done();
		Is("after a reload", Console_().Contains("Type 'number' is not assignable to type 'Wallet'"), true);

		// Settings of the user, which may be wrong
		Debug.Lines.Clear();
		File.WriteAllText("Assets/tsconfig.json", "{ \"compilerOptions\": { \"strict\": \"yes\" } }");
		AssetDatabase.Postprocess(new[] { "Assets/tsconfig.json" }, new string[0]);
		Done();
		Is("a wrong tsconfig.json", Console_().Contains("TypeScript: error TS5024"), true);
		File.Delete("Assets/tsconfig.json");
		AssetDatabase.Postprocess(new string[0], new[] { "Assets/tsconfig.json" });
		Done();
		Is("a repaired one", Console_().Contains("TS5024"), false);

		// Off, and the last file gone
		Click(Tick);
		Is("off again", Console_() + IsBusy(), "False");
		Click(Tick);
		Done();
		Is("on again", Console_().Contains("Assets/c.ts"), true);
		File.Delete("Assets/c.ts");
		AssetDatabase.Postprocess(new string[0], new[] { "Assets/c.ts" });
		Done();
		Is("a file is gone", Console_(), "");

		// A Unity without the two methods
		foreach (string field in new[] { "s_Log", "s_Remove" })
			typeof(ScriptErrors).GetField(field, s_Static).SetValue(null, null);

		Debug.Lines.Clear();
		Is("the page says it", Show().Any(l => l.Contains("until you clear it")), true);
		Save("Assets/a.ts", "export const a: number = \"\";\n");
		Done();
		Is("a common message", Debug.Sticky.Count + Debug.Lines.Single().Split('\n')[0], "0Error: error TS2322: Type 'string' is not assignable to type 'number'. (Assets/a.ts:1:14)");
		Debug.Lines.Clear();
		Save("Assets/a.ts", "export const a: number = 5;\n");
		Done();
		Is("and that it is repaired", string.Join("", Debug.Lines), "JavaScript: Assets/a.ts has no error any more");
	}

	// The scripts of the project are compiled: the static fields of the editor begin anew.
	static void Compile()
	{
		AssemblyReloadEvents.Reload();
		EditorApplication.Forget();
		Load();
	}

	static void Load()
	{
		foreach (Type one in new[] { typeof(TypeErrors), typeof(ScriptErrors) })
			one.GetMethod("AfterReload", s_Static).Invoke(null, null);

		EditorApplication.CallbackFunction then = EditorApplication.delayCall;
		EditorApplication.delayCall = null;
		then();
	}

	// Another start of the editor, with this project
	static void Open()
	{
		AssemblyReloadEvents.Reload();
		EditorApplication.Forget();
		Debug.Sticky.Clear();
		SessionState.Forget();
		Load();
	}

	static bool IsBusy() { return EditorApplication.update != null; }
	static bool IsWorking() { return SessionState.GetBool("JsEngine.TypeErrors.Waiting", false); }

	static void Done() { Until(() => !IsWorking()); }

	static void Until(Func<bool> isDone)
	{
		for (DateTime end = DateTime.UtcNow.AddSeconds(60); !isDone(); Thread.Sleep(2))
		{
			if (DateTime.UtcNow > end)
				throw new TimeoutException("the check of types does not end: " + string.Join("; ", Debug.Lines));

			if (EditorApplication.update != null)
				EditorApplication.update();
		}
	}

	static string Console_() { return string.Join(" | ", Debug.Sticky.Select(e => e.Value.Split('\n')[0]).OrderBy(m => m.Substring(Math.Max(0, m.LastIndexOf('('))), StringComparer.Ordinal)); }

	static List<string> Show()
	{
		EditorGUILayout.Shown.Clear();
		TypeErrors.Show();
		return EditorGUILayout.Shown;
	}

	static void Click(string what)
	{
		EditorGUILayout.Click = what;
		TypeErrors.Show();
		EditorGUILayout.Click = null;
	}

	static void Save(string path, string text)
	{
		File.WriteAllText(path, text);
		AssetDatabase.ImportAsset(path);
	}

	static void Copy(string from, string to)
	{
		foreach (string file in Directory.GetFiles(from, "*", SearchOption.AllDirectories))
		{
			string target = Path.Combine(to, Path.GetRelativePath(from, file));
			Directory.CreateDirectory(Path.GetDirectoryName(target));
			File.Copy(file, target);
		}
	}

	static void Is(string what, object got, object wanted)
	{
		if (Equals(got, wanted))
			return;

		s_Bad++;
		Console.WriteLine("FAILED type errors, " + what + "\n  got    " + got + "\n  wanted " + wanted);
	}
}
#endif
