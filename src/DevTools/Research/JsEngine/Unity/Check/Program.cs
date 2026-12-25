// Plays the samples of the package on stubs of Unity (UnityStub.cs), in a scratch folder with the files in Assets, and changes the scripts while they run.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using JsEngine;
using JsEngine.Samples;
using UnityEditor;
using UnityEditor.AssetImporters;
using UnityEngine;

static class SampleCheck
{
	static int s_Bad;

	internal static int Main(string[] args)
	{
		Directory.SetCurrentDirectory(args[1]);
		Scene.Assemblies.Add(typeof(SampleCheck).Assembly);
		Scene.Import = path =>
		{
			UnityEngine.Object made;

			if (AssetDatabase.Made.TryGetValue(path.Replace('\\', '/'), out made))
				return made;

			var asset = new AssetImportContext(path.Replace('\\', '/'));
			new JsEngine.Editor.JsImporter().OnImportAsset(asset);
			return asset.mainObject;
		};
		Copy(Path.Combine(args[0], "Samples~"), "Assets");
		Copy(Path.Combine(args[0], "Editor", "Types"), "Packages/org.moonsharp.jsengine/Editor/Types");

		// JavaScript, and a change while the game runs
		Scene.Play();
		new GameObject("Sample").AddComponent<SpinnerSample>();
		Frames(4);
		Transform cube = Scene.Objects.Find(o => o.name == "Cube").transform;
		Is("Spinner", cube.Turned + " " + Lines(), "90 Hello from Cube");
		string spinner = "Assets/Spinner/Resources/Spinner.js", code = File.ReadAllText(spinner);
		Change(spinner, code.Replace("90 *", "10 *"));
		cube.Turned = 0;
		Frames(4);
#if UNITY_EDITOR
		const string took = "JavaScript: took the new code of Assets/Spinner/Resources/Spinner.js. Variables stay, and start() does not run again";
		Is("changed", (cube.Turned < 90) + Lines(), "True" + took);
		Frames(4);
		Change(spinner, code.Replace("90 *", "90 * *"));
		cube.Turned = 0;
		Frames(4);
		Is("a mistake", cube.Turned + " " + Lines(), "10 JsException: SyntaxError: Unexpected token '*' (" + spinner + ":10:39) |  at script () (at " + spinner + ":10)");
		Change(spinner, code.Replace("seconds, 0)", "seconds, 0); null.x"));
		Frames(4);
		string error = Lines().Split("; ").Last();
		Is("an error with its place", error, "JsException: TypeError: Cannot read properties of null (reading 'x') (" + spinner + ":10:57) |  at Spinner.update () (at " + spinner + ":10)");
		Frames(200);
		Is("the same error in every frame", string.Join(" | ", Lines().Split("; ").Select(l => l.Split('(')[0])),
			"Error: 10 times: TypeError: Cannot read properties of null  | Error: 100 times: TypeError: Cannot read properties of null  | Error: " + spinner + ": update");
		Change(spinner, code);
		cube.Turned = 0;
		Frames(4);
		Is("a repaired script", (cube.Turned > 0) + Lines(), "True" + took);
		Is("Unity's Profiler", string.Join(" ", Unity.Profiling.ProfilerMarker.Seen.Distinct()) + " " + Unity.Profiling.ProfilerMarker.Open.Count, "Spinner 0");
#else
		Is("a player that is finished has no markers", Unity.Profiling.ProfilerMarker.Seen.Count.ToString(), "0");
		Is("a player reads no files", cube.Turned + Lines(), "90");
#endif
		Recompile();
		cube.Turned = 0;
		Frames(4);
		Is("C# compiled in play mode", cube.Turned + " " + Lines() + " " + Scene.Objects.Count(o => o.name == "JavaScript"), "90 Hello from Cube 1");
		Import(cube, "Assets/End.js", "export default class extends JsBehaviour { onDestroy() { console.log(`end of ${this.name}`); } }");
		Scene.Stop();
		Is("the end of a script", Lines(), "end of Cube");
		Is("the end", Lines() + JsGame.Behaviours.Count + (JsGame.Runner == null), "0True");

#if UNITY_EDITOR
		// The debugger, which stays when a file changes and goes with the game
		Scene.Play();
		var debugged = new GameObject("Debugged").AddComponent<JsBehaviour>();
		typeof(JsBehaviour).GetField("debugger", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(debugged, true);
		File.WriteAllText("Assets/Stop.js", "export default class Stop extends JsBehaviour {\n\tupdate(seconds) {\n\t\tthis.all = seconds;\n\t}\n}");
		debugged.Script = (JsFile)Scene.Import("Assets/Stop.js");
		int port = int.Parse(System.Text.RegularExpressions.Regex.Match(Lines(), "port ([0-9]+)").Groups[1].Value);

		using (var editor = new CodeEditor(port, "Assets/Stop.js", 3))
		{
			Scene.Frame();
			Is("a stop", string.Join(" ", editor.Stops), "update:3");
			Change("Assets/Stop.js", "export default class Stop extends JsBehaviour {\n\tupdate(seconds) {\n\t\tconsole.log('changed');\n\t}\n}");
			Frames(3);
			editor.Stops.Clear();
			Scene.Frame();
			Is("a stop in the changed file", string.Join(" ", editor.Stops) + " " + editor.Output.Contains("changed"), "update:3 True");
			Change("Assets/Stop.js", "export default class Stop extends JsBehaviour {\n\tupdate(seconds) {\n\t\tconsole.log('wrong);\n\t}\n}");
			Frames(3);
			editor.Stops.Clear();
			Scene.Frame();
			Is("a stop in the old one, since the new one has a mistake", string.Join(" ", editor.Stops), "update:3");
			Scene.Stop();
			Is("the port is closed", System.Threading.SpinWait.SpinUntil(() => editor.IsClosed, 5000), true);
		}

		Lines();
#endif

		// TypeScript, a module, a class of C#
		Scene.Play();
		new GameObject("Sample").AddComponent<ArenaSample>();
		Frames(9);
		Is("Arena", Scene.Objects.Count(o => o.name.StartsWith("Enemy")) + " " + Math.Round(Scene.Objects.Find(o => o.name == "Enemy 1").transform.position.z, 4).ToString("F4"), "3 1.4861");
#if UNITY_EDITOR
		Lines();
		Recompile();
		Is("a class of the game, after C# was compiled in play mode", Lines(), "");
#endif
		Frames(20);
		Is("Arena, the end", Scene.Objects.Count(o => o.name.StartsWith("Enemy")) + " " + string.Join("; ", Lines().Split("; ").OrderBy(l => l)),
			"0 " + string.Join("; ", new[] { 1, 2, 3 }.SelectMany(k => new[] { 0, 10, 20 }.Select(left => "Enemy " + k + " has " + left + " left"))));
		Scene.Stop();

		// New scripts, kept for the next start
		Scene.Play();
		var update = new GameObject("Sample").AddComponent<UpdateSample>();
		Frames(1); Scene.Send(update, "GetNew"); Frames(2);
		Is("new scripts", Lines() + File.Exists("scripts-1.0.bytes"), "Sample: hello from the scripts of the build; Sample: hello from new scriptsTrue");
		Scene.Stop(); Scene.Play();
		update = new GameObject("Sample").AddComponent<UpdateSample>(); Frames(2);
		Is("the next start", Lines(), "Sample: hello from new scripts");
		Scene.Send(update, "GetBroken"); Frames(3);
		string broken = Lines();
		Is("scripts that fail", broken.StartsWith("JsException: TypeError: Cannot read properties of undefined") && broken.Contains("the scripts 1.0.1 are not used, and the game's own start again. Assets/Update/Resources/Greeter.js failed at its start: TypeError") && broken.EndsWith("; Sample: hello from the scripts of the build") && !File.Exists("scripts-1.0.bytes"), true);
		UpdateSample.Got(new byte[] { 1, 2, 3 }); Is("damaged bytes", Lines().Split('|')[0], "InvalidDataException: the scripts are damaged: something is missing ");
		Scene.Stop();

#if !UNITY_EDITOR && !DEVELOPMENT_BUILD
		// The switch of a component in a finished game, which has no debugger
		Scene.Play();
		var asks = new GameObject("Asks").AddComponent<JsBehaviour>();
		typeof(JsBehaviour).GetField("debugger", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(asks, true);
		JsGame.Engine.Run("1");
		Is("no debugger", Lines(), "Warning: JavaScript: a component has the switch Debugger, but this build has no debugger and no profiler for JavaScript. They are in the editor and in development builds, and with the tick in Project Settings > JavaScript Engine");
		Scene.Stop();
#endif

		// The importer
		var context = new AssetImportContext("Assets/Arena/Resources/Brain.ts");
		new JsEngine.Editor.JsImporter().OnImportAsset(context);
		var file = (JsFile)context.mainObject;
		Is("modules", string.Join(" ", context.Sources) + " " + file.Path + " " + file.m_Modules.Length, "Assets/Arena/Resources/steering.ts Assets/Arena/Resources/Brain.ts 2");
		File.WriteAllText("Assets/a.ts", "import { b } from './b'; import './nothing'; export const a = b;"); File.WriteAllText("Assets/b.js", "import { a } from './a.js'; export const b = 1;");
		file = (JsFile)Scene.Import("Assets/a.ts");
		Is("a circle and a file that is not there", file.m_Modules.Length + Lines(), "2import: Assets/a.ts: there is no file for import \"./nothing\"");
		File.WriteAllText("Assets/c.d.ts", "declare const x: ;"); File.WriteAllText("Assets/d.ts", "let = ;");
		Scene.Import("Assets/c.d.ts");
		Scene.Import("Assets/d.ts");
		Is("mistakes", Lines(), "import: SyntaxError: Unexpected strict mode reserved word (Assets/d.ts:1:1)");
		typeof(JsEngine.Editor.JsImporter).Assembly.GetType("JsEngine.Editor.JsFiles").GetMethod("OnPostprocessAllAssets", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)
			.Invoke(null, new object[] { new[] { "Assets/b.js", "Assets/a.ts", "Assets/WebGLTemplates/x/y.js", "Packages/p/q.js" }, null, null, null });
		Is(".js", string.Join(" ", AssetDatabase.Overridden), "Assets/b.js");

#if UNITY_EDITOR
		foreach (string wrong in new[] { "Assets/a.ts", "Assets/b.js", "Assets/d.ts", "Assets/Stop.js" }) File.Delete(wrong);
		JsScripts all = JsEngine.Editor.ScriptExport.All("3");
		Is("the scripts of the project", string.Join(" ", all.Files.Keys), "Assets/Arena/Resources/Brain.ts Assets/Arena/Resources/steering.ts Assets/End.js Assets/Spinner/Resources/Spinner.js Assets/Update/Resources/Greeter.js");
		string types = JsEngine.Editor.ScriptTypes.Text();
		foreach (string line in new[] { "declare class Enemy extends Behaviour {", "\tonDamaged(f: (obj: number) => void): () => void;", "\tget goal(): Vector3;", "\tset goal(value: Vector3Like);", "declare function setTimeout<A extends unknown[]>(", "declare var console: Console;", "interface GameObject {" })
			Is(line, types.Contains("\n" + line), true);
#endif

		// The page with the modules in the project's settings: a tick is a scripting define symbol for every platform.
		PlayerSettings.Defines["Android"] = new[] { "MINE" };
		SettingsProvider page = JsEngine.Editor.JsModules.Page();
		page.guiHandler("");
		string temporal = EditorGUILayout.Shown.Find(l => l.StartsWith("[ ] Temporal"));
		Is("a module is off", temporal != null, true);
		EditorGUILayout.Click = temporal.Substring(4);
		page.guiHandler("");
		Is("a module is on", string.Join(" ", PlayerSettings.Defines.OrderBy(d => d.Key, StringComparer.Ordinal).Select(d => d.Key + ":" + string.Join(",", d.Value))),
			"Android:MINE,JSENGINE_TEMPORAL Server:JSENGINE_TEMPORAL Standalone:JSENGINE_TEMPORAL WebGL:JSENGINE_TEMPORAL iPhone:JSENGINE_TEMPORAL");
		page.guiHandler("");
		Is("and off again", string.Join(" ", PlayerSettings.Defines.OrderBy(d => d.Key, StringComparer.Ordinal).Select(d => d.Key + ":" + string.Join(",", d.Value))), "Android:MINE Server: Standalone: WebGL: iPhone:");
		Is("the tick for the debugger", EditorGUILayout.Shown.Exists(l => l.StartsWith("[ ] Debugger and profiler in release builds too")), true);
		foreach (string module in Directory.GetFiles(Path.Combine(args[0], "Modules"), "*.asmdef", SearchOption.AllDirectories))
			Is(module + " has its line", JsEngine.Editor.JsModules.All.Count(m => File.ReadAllText(module).Contains("\"" + m.Symbol + "\"")), 1);

		foreach (JsEngine.Editor.JsModules.Module m in JsEngine.Editor.JsModules.All)
			Is(m.Name + " in the components", File.ReadAllText(Path.Combine(args[0], "Components", "JsEngine.Unity.asmdef")).Contains("\"JsEngine." + m.Name + "\""), true);

		// The tick alone gives it to the scripts, and without it an error says where the tick is.
		typeof(JsEngine.Editor.JsModules).GetMethod("NameParts", BindingFlags.Static | BindingFlags.NonPublic)?.Invoke(null, null); // Unity does it: InitializeOnLoadMethod
		Lines(); Scene.Play();
		JsBehaviour.Create(new GameObject("modules"), JsGame.Engine.Run("(class extends JsBehaviour { start() { console.log(typeof Temporal.PlainTime); } })")); Frames(2);
#if !JSENGINE_TEMPORAL
		Is("a forgotten tick", Lines().Split("; ").Last(), "Warning: JavaScript: this game does not contain Temporal. Project Settings > JavaScript Engine has a tick for it");
#else
		Is("a tick", Lines(), "function");
#endif
		Scene.Stop();

		Packages();
		s_Bad += UnityTests.RunAll();
		Console.WriteLine(s_Bad == 0 ? "SAMPLES_PASS" : "SAMPLES_FAIL");
		return s_Bad;
	}

	static void Write(string path, string text)
	{
		Directory.CreateDirectory(Path.GetDirectoryName(path));
		File.WriteAllText(path, text);
	}

	// A script in .tsx with packages beside Assets, which a finished game has as an asset.
	static void Packages()
	{
		Write("node_modules/react/package.json", "{ \"exports\": { \"./jsx-runtime\": \"./jsx.js\" } }");
		Write("node_modules/react/jsx.js", "exports.jsx = (type, props) => `<${type} ${Object.keys(props)}>${props.children}`;");
		Write("node_modules/greet/package.json", "{ \"main\": \"lib/greet\" }");
		Write("node_modules/greet/lib/greet.js", "exports.greet = name => `hello ${name}`; if (process.env.NODE_ENV !== 'production') require('./warnings');");
		Write("node_modules/greet/lib/warnings.js", "");
		Write("node_modules/greet/README.js", "");
		Write("Assets/UI/names.json", "{ \"first\": \"Ann\" }");
		Write("Assets/UI/label.tsx", "export const label = (text: string) => <b title=\"x\">{text}</b>;");
		const string panel = "import { greet } from 'greet';\nimport names from './names.json';\nimport { label } from './label';\nexport default class Panel extends JsBehaviour {\n\tstart(): void { console.log(label(greet(names.first))); }\n}\n";
		Write("Assets/UI/Panel.tsx", panel);
		Lines();
		var file = (JsFile)Scene.Import("Assets/UI/Panel.tsx");
#if JSENGINE_PACKAGES && JSENGINE_JSX && UNITY_EDITOR
		Is("a script with packages", string.Join(" ", file.m_Modules.Select(m => m.Path)) + Lines(), "Assets/UI/Panel.tsx Assets/UI/names.json Assets/UI/label.tsx");
		File.WriteAllText("Assets/UI/Wrong.tsx", "import 'none';\nimport 'react/other';\n<b>;");
		Scene.Import("Assets/UI/Wrong.tsx");
		Is("a mistake in .tsx", Lines(), "import: SyntaxError: JSX element 'b' has no corresponding closing tag (Assets/UI/Wrong.tsx:3:2)");
		File.WriteAllText("Assets/UI/Wrong.tsx", "import 'none';\nimport 'react/other';");
		Scene.Import("Assets/UI/Wrong.tsx");
		Is("packages that are not there", Lines(), "import: Assets/UI/Wrong.tsx: there is no package for import \"none\". Run npm install in the folder of the project, beside Assets; "
			+ "import: Assets/UI/Wrong.tsx: Package subpath './other' is not defined by \"exports\" in node_modules/react/package.json imported from Assets/UI/Wrong.tsx");
		File.Delete("Assets/UI/Wrong.tsx");

		var export = (UnityEditor.Build.IPreprocessBuildWithReport)Activator.CreateInstance(typeof(JsEngine.Editor.JsImporter).Assembly.GetType("JsEngine.Editor.PackageExport"));
		export.OnPreprocessBuild(null);
		Is("the files for a player", Lines(), "JavaScript: Assets/Resources/JsPackages.asset has 4 files of packages, 0 KB");
		export.OnPreprocessBuild(null);
		Is("nothing is new", Lines(), "");
		var all = (JsFile)AssetDatabase.Made["Assets/Resources/JsPackages.asset"];
		Is("those that are reached", string.Join(" ", all.m_Modules.Select(m => m.Path)), "node_modules/greet/lib/greet.js node_modules/greet/package.json node_modules/react/jsx.js node_modules/react/package.json");
		JsScripts scripts = JsEngine.Editor.ScriptExport.All("4");
		Is("new scripts have them too", string.Join(" ", scripts.Files.Keys.Where(k => !k.StartsWith("Assets/") || k.StartsWith("Assets/UI/"))),
			"Assets/UI/Panel.tsx Assets/UI/label.tsx Assets/UI/names.json node_modules/greet/lib/greet.js node_modules/greet/package.json node_modules/react/jsx.js node_modules/react/package.json");

#elif JSENGINE_PACKAGES && JSENGINE_JSX
		Lines();
		// What the editor writes
		var all = ScriptableObject.CreateInstance<JsFile>();
		all.m_Modules = new[] { "react/package.json", "react/jsx.js", "greet/package.json", "greet/lib/greet.js" }.Select(f => new JsFile.Module { Path = "node_modules/" + f, Code = File.ReadAllText("node_modules/" + f) }).ToArray();
		AssetDatabase.CreateAsset(all, "Assets/Resources/JsPackages.asset");
		file.m_Modules = new[] { "Panel.tsx", "names.json", "label.tsx" }.Select(f => new JsFile.Module { Path = "Assets/UI/" + f, Code = File.ReadAllText("Assets/UI/" + f) }).ToArray();
		var scripts = new JsScripts("4", all.m_Modules.Concat(file.m_Modules).ToDictionary(m => m.Path, m => m.Code));
#endif

#if JSENGINE_PACKAGES && JSENGINE_JSX
		Action<string, string> play = (what, wanted) =>
		{
			Scene.Play();
			new GameObject("Panel").AddComponent<JsBehaviour>().Script = file;
			Frames(2);
			Is(what, Lines(), wanted);
		};
#if UNITY_EDITOR
		play("the editor reads the folder", "<b title,children>hello Ann");
		Change("Assets/UI/Panel.tsx", panel.Replace("start(): void {", "update(): void { console.log(<i/>); }\n\tstart(): void {"));
		Frames(3);
		Is("a change in .tsx", Lines().Contains("<i >undefined"), true);
		File.WriteAllText("Assets/UI/Panel.tsx", panel);
		Scene.Stop();
		Lines();
#endif
		Directory.Move("node_modules", "node_modules-away");
		play("the asset", "<b title,children>hello Ann");
		var newer = scripts.Files.ToDictionary(f => f.Key, f => f.Value.Replace("hello", "good day"));
		newer.Remove("node_modules/greet/package.json");
		newer.Remove("node_modules/greet/lib/greet.js");
		newer["node_modules/greet/index.js"] = "exports.greet = name => `good day ${name}`;";
		JsGame.Start(new JsScripts("5", newer));
		Frames(3);
		Is("new scripts with a newer package", Lines(), "<b title,children>good day Ann");
		Scene.Stop();
#else
		Is("a script with packages in a project without the tick", Lines(), "import: Assets/UI/Panel.tsx: there is no file for import \"greet\". For a package of npm there is a tick in Project Settings > JavaScript Engine");
		Scene.Import("Assets/UI/label.tsx");
		Is("JSX without the tick", Lines(), "import: SyntaxError: Unexpected token '<'. JSX is not in this game: Project Settings > JavaScript Engine (Assets/UI/label.tsx:1:40)");
#endif
	}

	// C# was compiled in play mode: static fields begin anew, fields that Unity cannot keep are empty, and OnEnable is called, but not Awake.
	static void Recompile()
	{
		JsGame.End();
		JsGame.Behaviours.Clear();
		((List<Action<Engine>>)typeof(JsGame).GetField("s_Exports", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null)).RemoveAll(add => add.Method.DeclaringType.Assembly != typeof(JsGame).Assembly);

		foreach (Component c in Scene.Objects.SelectMany(o => o.Components).ToArray())
		{
			foreach (string name in new[] { "m_IsOpen", "IsOn", "IsWaiting", "m_Module", "m_Instance", "StartOnce", "UpdateEach", "FixedEach", "LateEach", "m_Enable", "m_Disable", "m_Destroy" })
			{
				FieldInfo f = c.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);

				if (f != null)
					f.SetValue(c, f.FieldType.IsValueType ? Activator.CreateInstance(f.FieldType) : null);
			}

			Scene.Send(c, "OnEnable");
		}
	}

	static void Frames(int count) { for (int k = 0; k < count; k++) Scene.Frame(); }

	static string Lines()
	{
		string all = string.Join("; ", Debug.Lines);
		Debug.Lines.Clear();
		return all;
	}

	static void Change(string path, string code)
	{
		File.WriteAllText(path, code);
		File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddSeconds(++s_Changes * 10));
	}

	static int s_Changes;

	static void Import(Transform to, string path, string code)
	{
		File.WriteAllText(path, code);
		to.gameObject.AddComponent<JsBehaviour>().Script = (JsFile)Scene.Import(path);
	}

	static void Copy(string from, string to)
	{
		foreach (string file in Directory.GetFiles(from, "*", SearchOption.AllDirectories).Where(f => !f.EndsWith(".meta")))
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
		Console.WriteLine("FAILED " + what + "\n  got    " + got + "\n  wanted " + wanted);
	}
}
