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
		if (args.Length > 2 && args[2] == "none")
			return LeftOut();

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
		Copy(Path.Combine(args[0], "Modules", "Web"), "Packages/org.moonsharp.jsengine/Modules/Web");
		Copy(Path.Combine(args[0], "Editor", "TypeCheck"), "Packages/org.moonsharp.jsengine/Editor/TypeCheck");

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

#if JSENGINE_PACKAGE
		// Parts that a game installs: the first start asks the server, the second does not. Then a newer list, and back.
		Func<string> parts = () => System.Text.RegularExpressions.Regex.Replace(Lines(), "[0-9a-f]{64}", "a part");
		FieldInfo kept = typeof(PartsSample).GetField("s_Parts", BindingFlags.Static | BindingFlags.NonPublic);
		int libraries = JsGame.Options.Libraries.Count;
		Scene.Play();
		var sample = new GameObject("Parts").AddComponent<PartsSample>(); Frames(2);
		Is("a part is installed", parts(), "parts: asks for parts.list; parts: asks for a part; parts: asks for a part; level 2, version 1: Gorm is waiting");
		Scene.Send(sample, "GetNewer"); Scene.Send(sample, "Play"); Frames(1);
		Is("a newer one", parts(), "parts: asks for parts.list; parts: asks for a part; list 2 is there, for the next start of the game; level 2, version 1: Gorm is waiting");
		Scene.Send(sample, "GoBack"); Is("back", parts(), "back at list 1, at the next start of the game");
		Scene.Stop(); kept.SetValue(null, null); JsGame.Options.Libraries.RemoveAt(libraries); // the game was closed

		// The same with an address: UnityWebRequest, and no network
		Scene.Play();
		var there = new GameObject("Parts"); there.SetActive(false); sample = there.AddComponent<PartsSample>();
		typeof(PartsSample).GetField("url", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(sample, "https://example.com/");
		there.SetActive(true); Frames(2);
		Is("the next start", parts(), "level 2, version 1: Gorm is waiting");
		Scene.Send(sample, "GetNewer");
		Is("without a network", parts(), "parts: asks for parts.list; no update: The file parts.list did not come");
		var server = (System.Collections.Generic.Dictionary<string, byte[]>)typeof(PartsSample).GetField("s_Server", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
		UnityEngine.Networking.UnityWebRequest.Server = address => server[address.Substring("https://example.com/".Length)];
		Scene.Send(sample, "GetNewer");
		Is("and with one", parts(), "parts: asks for parts.list; parts: asks for a part; list 5 is there, for the next start of the game");
		Scene.Stop(); JsGame.Options.Libraries.RemoveAt(libraries);
#endif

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
		Is("a circle and a file that is not there", file.m_Modules.Length + string.Join("; ", file.m_Mistakes) + Lines(), "2Assets/a.ts: there is no file for import \"./nothing\"");
		File.WriteAllText("Assets/c.d.ts", "declare const x: ;"); File.WriteAllText("Assets/d.ts", "let = ;");
		string mistakes = string.Join("; ", ((JsFile)Scene.Import("Assets/c.d.ts")).m_Mistakes) + string.Join("; ", ((JsFile)Scene.Import("Assets/d.ts")).m_Mistakes);
		Is("mistakes", mistakes + Lines(), "SyntaxError: Unexpected strict mode reserved word (Assets/d.ts:1:1)");
		typeof(JsEngine.Editor.JsImporter).Assembly.GetType("JsEngine.Editor.JsFiles").GetMethod("OnPostprocessAllAssets", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)
			.Invoke(null, new object[] { new[] { "Assets/b.js", "Assets/a.ts", "Assets/WebGLTemplates/x/y.js", "Packages/p/q.js" }, null, null, null });
		Is(".js", string.Join(" ", AssetDatabase.Overridden), "Assets/b.js");

#if UNITY_EDITOR
		foreach (string wrong in new[] { "Assets/a.ts", "Assets/b.js", "Assets/d.ts", "Assets/Stop.js" }) File.Delete(wrong);
		JsScripts all = JsEngine.Editor.ScriptExport.All("3");
		Is("the scripts of the project", string.Join(" ", all.Files.Keys), "Assets/Arena/Resources/Brain.ts Assets/Arena/Resources/steering.ts Assets/End.js Assets/Spinner/Resources/Spinner.js Assets/Update/Resources/Greeter.js Assets/Web/Resources/AskServer.js");
		string types = JsEngine.Editor.ScriptTypes.Text();
		foreach (string line in new[] { "declare class Enemy extends Behaviour {", "\tonDamaged(f: (obj: number) => void): () => void;", "\tget goal(): Vector3;", "\tset goal(value: Vector3Like);", "declare function setTimeout<A extends unknown[]>(", "declare var console: Console;", "interface GameObject {" })
			Is(line, types.Contains("\n" + line), true);

		string android = PlayerSettings.Defines.TryGetValue("Android", out string[] symbols) ? string.Join(";", symbols) : "";
		PlayerSettings.Defines["Android"] = new[] { "JSENGINE_WEB", "JSENGINE_ATOMICS" };
		Is("types of a module, with its tick", types.Split("interface AbortSignal ").Length + " " + types.Contains("interface EventTarget") + " " + JsEngine.Editor.ScriptTypes.Text().Split("interface AbortSignal ").Length + " " + JsEngine.Editor.ScriptTypes.Text().Contains("interface AbortSignal extends EventTarget"), "2 False 2 True");
		PlayerSettings.Defines["Android"] = android.Split(';', StringSplitOptions.RemoveEmptyEntries);
#endif

		SettingsPage();
		foreach (string module in Directory.GetFiles(Path.Combine(args[0], "Modules"), "*.asmdef", SearchOption.AllDirectories))
			// Zones is compiled with any of the modules that use it, and has no line.
			Is(module + " has its line", JsEngine.Editor.JsModules.All.Count(m => module.EndsWith("JsEngine." + m.Symbol.Substring("JSENGINE_".Length) + ".asmdef", StringComparison.OrdinalIgnoreCase) && File.ReadAllText(module).Contains("\"" + m.Symbol + "\"") && m.Needs.All(n => n.Contains("_NO_") || File.ReadAllText(module).Contains("\"" + n + "\""))), File.ReadAllText(module).Contains("||") ? 0 : 1);

		foreach (JsEngine.Editor.JsModules.Module m in JsEngine.Editor.JsModules.All)
			Is(m.Name + " in the components", File.ReadAllText(Path.Combine(args[0], "Components", "JsEngine.Unity.asmdef")).IndexOf("\"" + m.Symbol.Replace('_', '.') + "\"", StringComparison.OrdinalIgnoreCase) > 0, true);

		// The tick alone gives it to the scripts, and without it an error says where the tick is.
		typeof(JsEngine.Editor.JsModules).GetMethod("NameParts", BindingFlags.Static | BindingFlags.NonPublic)?.Invoke(null, null); // Unity does it: InitializeOnLoadMethod
		Lines(); Scene.Play();
		JsBehaviour.Create(new GameObject("modules"), JsGame.Engine.Run("(class extends JsBehaviour { start() { console.log(typeof Temporal.PlainTime); } })")); Frames(2);
#if !JSENGINE_TEMPORAL
		Is("a forgotten tick", Lines().Split("; ").Last(), "Warning: JavaScript: this game does not contain Temporal. Project Settings > JavaScript Engine has a tick for it");
#else
		Is("a tick", Lines(), "function");
#if JSENGINE_WEB
		Scene.Stop();
		JsLibrary url = JsWeb.Url(() => File.ReadAllText(Path.Combine(args[0], "Modules", "Web", "url.js")));
		JsGame.Options.Libraries.Add(url);
		Scene.Play();
		Is("the parts that a game adds and those of a tick", JsGame.Engine.Run("[new URL('../b?c=d#e', 'http://x/a/').href, Atomics.load(new Int8Array([7]), 0), Math.sin(2.5)].join()").AsString(), "http://x/b?c=d#e,7,0.5984721441039564");
		JsGame.Options.Libraries.Remove(url);
#endif
#endif
#if !JSENGINE_NO_BIG_INTEGERS || JSENGINE_TEMPORAL
		Is("big integers without a line of C#", JsGame.Engine.Run("String(2n ** 70n)").ToString(), "1180591620717411303424");
#endif
		Scene.Stop();

		// fetch and WebSocket with a network, as a game does it
		Scene.Play();
		var main = new MainThread();
		System.Threading.SynchronizationContext.SetSynchronizationContext(main);
		var web = new GameObject("Web");
		web.SetActive(false);
		var webSample = web.AddComponent<WebSample>();
#if UNITY_EDITOR
		Scene.Send(webSample, "Reset");
		Is("Unity fills the fields", webSample.Url.Path + " " + webSample.WebSocket.Path, "Packages/org.moonsharp.jsengine/Modules/Web/url.js Packages/org.moonsharp.jsengine/Modules/Web/websocket.js");
#else
		foreach (FieldInfo field in typeof(WebSample).GetFields())
			field.SetValue(webSample, Scene.Import("Packages/org.moonsharp.jsengine/Modules/Web/" + (field.Name == "DomException" ? "dom-exception" : field.Name == "StructuredClone" ? "structured-clone" : field.Name.ToLowerInvariant()) + ".js"));
#endif
		web.SetActive(true);
#if !JSENGINE_WEB
		Is("the sample without the tick", Lines(), "Warning: Project Settings > JavaScript Engine has a tick for Web, which this sample needs");
#else
		JsGame.Engine.Global.Set("server", Server.Start());
		JsGame.Engine.Run(@"(async () => {
			const answer = await fetch(server + 'request', { method: 'POST', body: 'x', headers: { 'X-Mine': 'yes' } }), none = await fetch(server + 'nothing'), redirect = await fetch(server + 'redirect');
			console.log([answer.status, await answer.text(), none.status, none.ok, redirect.redirected, await redirect.text()].join());
			console.log(await fetch('http://127.0.0.1:1/').catch(e => e.name), await fetch(server + 'slow', { signal: AbortSignal.timeout(20) }).catch(e => e.name));
			const socket = new WebSocket(server.replace('http', 'ws'), 'chat'), heard = [], next = type => new Promise(resolve => socket.addEventListener(type, resolve, { once: true }));
			await next('open'); socket.onmessage = e => heard.push(typeof e.data === 'string' ? e.data.length : new Uint8Array(e.data).join('-'));
			for (const data of ['ş', new Uint8Array([1, 2]), 'x'.repeat(40000)]) socket.send(data);
			while (heard.length < 3) await next('message');
			socket.send('bye'); const end = await next('close');
			console.log([socket.protocol, ...heard, end.code, end.reason, end.wasClean].join());
			const second = new WebSocket(server.replace('http', 'ws')); await new Promise(resolve => second.onopen = resolve); second.close(3001, 'enough'); const own = await new Promise(resolve => second.onclose = resolve);
			const nobody = new WebSocket('ws://127.0.0.1:1/'), lost = await new Promise(resolve => nobody.onclose = resolve);
			console.log(own.code, own.reason, lost.code, 'done');
		})();");
		string said = "";

		for (int k = 0; k < 1000 && !said.EndsWith("done"); k++)
		{
			System.Threading.Thread.Sleep(5);
			main.Run();
			Frames(1);
			said += (said.Length > 0 && Debug.Lines.Count > 0 ? "; " : "") + Lines();
		}

		Is("the sample Web", string.Join("; ", said.Split("; ").Where(l => !l.StartsWith("https://example.com/"))),
			"200,POST yes text/plain;charset=UTF-8 x,404,false,true,hello çok güzel; TypeError TimeoutError; chat,1,1-2,40000,4001,you said bye,true; 3001 enough 1006 done");
#endif
		System.Threading.SynchronizationContext.SetSynchronizationContext(null);
		Scene.Stop();

		Packages();
#if UNITY_EDITOR
		s_Bad += TypeCheckTests.Run(args.Length > 2 ? args[2] : null);
#endif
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
		Func<string, string> mistakes = path => string.Join("; ", ((JsFile)Scene.Import(path)).m_Mistakes) + Lines();
#if JSENGINE_PACKAGES && JSENGINE_JSX && UNITY_EDITOR
		Is("a script with packages", string.Join(" ", file.m_Modules.Select(m => m.Path)) + mistakes("Assets/UI/Panel.tsx"), "Assets/UI/Panel.tsx Assets/UI/names.json Assets/UI/label.tsx");
		File.WriteAllText("Assets/UI/Wrong.tsx", "import 'none';\nimport 'react/other';\n<b>;");
		Is("a mistake in .tsx", mistakes("Assets/UI/Wrong.tsx"), "SyntaxError: JSX element 'b' has no corresponding closing tag (Assets/UI/Wrong.tsx:3:2)");
		File.WriteAllText("Assets/UI/Wrong.tsx", "import 'none';\nimport 'react/other';");
		Is("packages that are not there", mistakes("Assets/UI/Wrong.tsx"), "Assets/UI/Wrong.tsx: there is no package for import \"none\". Run npm install in the folder of the project, beside Assets; "
			+ "Assets/UI/Wrong.tsx: Package subpath './other' is not defined by \"exports\" in node_modules/react/package.json imported from Assets/UI/Wrong.tsx");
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
		Is("a script with packages in a project without the tick", mistakes("Assets/UI/Panel.tsx"), "Assets/UI/Panel.tsx: there is no file for import \"greet\". For a package of npm there is a tick in Project Settings > JavaScript Engine");
		Is("JSX without the tick", mistakes("Assets/UI/label.tsx"), "SyntaxError: Unexpected token '<'. JSX is not in this game: Project Settings > JavaScript Engine, tick \"JSX\" (Assets/UI/label.tsx:1:40)");
#endif
	}

	// How much of JavaScript the game has: each tick is a scripting define symbol for every platform, and Apply writes them.
	static void SettingsPage()
	{
		string[] before = PlayerSettings.Defines.TryGetValue("Android", out before) ? before : null;
		PlayerSettings.Defines["Android"] = new[] { "MINE" };
		SettingsProvider page = JsEngine.Editor.JsModules.Page();
		Func<string> android = () => string.Join(" ", PlayerSettings.Defines["Android"]), iphone = () => PlayerSettings.Defines.ContainsKey("iPhone") ? string.Join(" ", PlayerSettings.Defines["iPhone"]) : "-";
		Func<string, bool> shows = line => EditorGUILayout.Shown.Exists(l => l.StartsWith(line));
		Action look = () => { EditorGUILayout.Shown.Clear(); page.guiHandler(""); };
		Action<string> tick = name => { look(); EditorGUILayout.Click = EditorGUILayout.Shown.Find(l => l.Substring(Math.Min(4, l.Length)).StartsWith(name)).Substring(4); page.guiHandler(""); EditorGUILayout.Click = null; look(); };
		Action apply = () => { GUILayout.Press = "Apply: Unity compiles again"; page.guiHandler(""); GUILayout.Press = null; look(); };
		const string small = "JSENGINE_NO_TYPED_ARRAYS JSENGINE_NO_CONSOLE_TEXT JSENGINE_NO_WEAKREF JSENGINE_NO_PROXY JSENGINE_NO_BIG_INTEGERS JSENGINE_NO_DECORATORS JSENGINE_NO_EVAL";

		look();
		Is("a new project has all", shows("JavaScript in the game: Full") + " " + shows("[x] Proxy") + " " + shows("[ ] Temporal") + " " + shows("[ ] Debugger and profiler in release builds too"), "True False True True");
		tick("Temporal");
		Is("nothing before Apply", android() + iphone(), "MINE-");
		apply();
		Is("a module is on", android() + "," + iphone(), "MINE JSENGINE_TEMPORAL,JSENGINE_TEMPORAL");
		tick("Temporal"); apply();
		Is("and off again", android() + "," + iphone(), "MINE,");
		EditorGUILayout.Choose = 1; look(); apply();
		Is("Small", android() + "," + iphone(), "MINE " + small + "," + small);
		Is("Small stays chosen", shows("JavaScript in the game: Small") + " " + shows("A download of " + JsEngine.Editor.JsSizes.Of("SMALL", false) + " KB less"), "True True");
		EditorGUILayout.Choose = 2; look();
		Is("Custom opens the ticks", shows("[ ] Proxy") + " " + shows("[x] TypeScript"), "True True");
		tick("TypeScript"); tick("Proxy"); apply();
		Is("Custom", iphone(), small.Replace(" JSENGINE_NO_PROXY", "") + " JSENGINE_NO_TYPESCRIPT");
		tick("Temporal");
		Is("what Temporal needs", EditorGUILayout.Shown.Exists(l => l.Contains("whole numbers") && l.EndsWith("It stays in the game, for Temporal.")), true);
		tick("Temporal");
		tick("Web"); tick("Atomics"); apply();
		Is("Web and what it needs", android().EndsWith(" JSENGINE_WEB JSENGINE_ATOMICS") && android().Contains("JSENGINE_PACKAGE") && EditorGUILayout.Shown.Exists(l => l.Contains("Uint8Array") && l.EndsWith("It stays in the game, for Web and Atomics.")), true);
		tick("Bundled"); tick("Atomics"); apply();
		Is("nothing without what it needs", android().Contains("WEB") || android().Contains("PACKAGE") || android().Contains("ATOMICS"), false);
		EditorGUILayout.Choose = 0; look(); apply();
		Is("Full again", android() + "," + iphone(), "MINE,");

		foreach (JsEngine.Editor.JsModules.Module m in JsEngine.Editor.JsModules.Parts.Concat(JsEngine.Editor.JsModules.All).Append(JsEngine.Editor.JsModules.Debugger).Append(JsEngine.Editor.JsModules.Heap))
			Is(m.Name + " has its KB", JsEngine.Editor.JsSizes.Of(m.Symbol, false) > 0, true);

		if (before != null)
			PlayerSettings.Defines["Android"] = before;
	}

	// A game without any of the parts. What the page says that a script gets is what it gets, and the file is refused when it is imported.
	static int LeftOut()
	{
		var scripts = new Dictionary<string, string>
		{
			{ "TYPED_ARRAYS", "new Uint8Array(1)" }, { "CONSOLE_TEXT", "console.log({ a: 1 })" }, { "WEAKREF", "{ using a = null; }" }, { "PROXY", "new Proxy({}, {})" }, { "BIG_INTEGERS", "1 + 10n" },
			{ "DECORATORS", "@f class A { }" }, { "EVAL", "eval('1')" }, { "REGEXP", "/a/.test('a')" }, { "UNICODE_PATTERNS", "/\\p{L}/u" }, { "TYPESCRIPT", "let a: number;" }
		};

		foreach (JsEngine.Editor.JsModules.Module m in JsEngine.Editor.JsModules.Parts)
		{
			string key = m.Symbol.Substring("JSENGINE_NO_".Length), got, where = "Project Settings > JavaScript Engine, tick \"" + m.Name + "\"";
			string line = null;
			var engine = new Engine(new EngineOptions { Console = (level, text) => line = text });

			try { engine.Run(scripts[key], key == "TYPESCRIPT" ? "a.ts" : "a.js"); got = line; }
			catch (JsException e) { got = e.Message; }

			if (key == "CONSOLE_TEXT")
				Is(m.Name, got, "[object Object]");
			else if (key == "UNICODE_PATTERNS") // the patterns are out too, so only the compiler of the page's text can be asked: Tests/left-out.sh does it for each part alone
				continue;
			else
				Is(m.Name, got.StartsWith(m.Error) && got.Contains(where) ? "" : got, "");
		}

		Console.WriteLine(s_Bad == 0 ? "LEFT_OUT_PASS" : "LEFT_OUT_FAIL");
		return s_Bad;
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
