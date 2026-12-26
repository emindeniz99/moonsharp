// The types of Unity for scripts, components of scripts, UnityEvent, and what a frame with 1,000 scripts costs. Program.cs runs them.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using JsEngine;
using UnityEngine;
using UnityEngine.Events;

[assembly: JsExport(typeof(UnityAction), typeof(UnityAction<int>), typeof(Func<double, double>), typeof(Action<long>))]

[JsExport]
public class Button
{
	public UnityEvent onClick { get; } = new UnityEvent();
	public UnityEvent<int> hit = new UnityEvent<int>();
}

static class UnityTests
{
	static int s_Bad;

	static void Equal(string what, object got, object wanted)
	{
		if (!Equals(got, wanted))
		{
			s_Bad++;
			Console.WriteLine("FAILED " + what + "\n  got    " + got + "\n  wanted " + wanted);
		}
	}

	static string Thrown(Action f)
	{
		try { f(); return "nothing"; }
		catch (Exception e) { return e.GetType().Name + ": " + e.Message; }
	}

	static Engine Make()
	{
		var engine = new Engine(new EngineOptions { UnhandledError = e => Debug.LogError(e.Message) });
		UnityTypes.AddTo(engine);
		JsExports.AddTo(engine);
		return engine;
	}

	static string Lines()
	{
		string all = string.Join("; ", Debug.Lines);
		Debug.Lines.Clear();
		return all;
	}

	static void Types()
	{
		Engine engine = Make();
		Action<string, string> js = (code, wanted) =>
		{
			string got;

			try { got = engine.Run(code).ToString(); }
			catch (JsException e) { got = e.ErrorText; }

			Equal(code, got, wanted);
		};

		var cube = new GameObject("cube");
		engine.Global.Set("cube", engine.Export(cube));
		js("const t = cube.transform; t === cube.transform && t instanceof Component && t instanceof UnityObject && cube instanceof UnityObject", "true");
		js("t.position = {x: 1, y: 2, z: 3}; t.translate(1, 0, 0); t.translate(new Vector3(0, 1, 0)); const p = t.getPosition(); [p.x, p.y, p.z].join()", "2,3,3");
		js("p.x = 10; t.position = p; const q = new Vector3(); t.getPosition(q) === q && q.x", "10");
		js("Vector3.distance(Vector3.zero, {x: 3, y: 4, z: 0})", "5"); js("Vector3.multiply(2, Vector3.up).y + Vector3.multiply(Vector3.one, 3).x", "5"); js("Vector3.subtract(p, Vector3.one, q).y + q.y", "4");
		js("const r = new Quaternion(); [Quaternion.lookRotation(p, r) === r, r.w, Quaternion.lookRotation(p, Vector3.up).w].join()", "true,2,3"); js("Quaternion.multiply(r, p) instanceof Vector3 && Quaternion.multiply(r, r) instanceof Quaternion", "true");
		js("t.rotate(0, 90, 0); t.eulerAngles.y", "90"); js("cube.name + cube.tag + cube.compareTag('Player') + cube.getComponent(Transform).childCount", "cubeUntaggedfalse0");
		js("const child = new GameObject('child'); child.transform.setParent(t); [t.childCount, t.getChild(0).gameObject === child, t.find('child') === child.transform, child.transform.parent === t].join()", "1,true,true,true");
		js("child.transform.setParent(null); child.transform.parent", "null"); js("const copy = UnityObject.instantiate(cube, p, Quaternion.identity); copy.name + copy.transform.position.x", "cube(Clone)10");
		js("[Time.deltaTime, Time.frameCount > 0, Input.getAxis('Horizontal'), Input.getKey('space'), Input.getMousePosition(q).y].join()", "0.25,true,0.5,false,20");
#if JSENGINE_NO_CONSOLE_TEXT
		const string shown = "[object Object]";
#else
		const string shown = "{ a: 1 }";
#endif
		js("Debug.log('hi'); Debug.log(5); Debug.logWarning({a: 1}); Debug.drawLine(p, q, Color.red); 0", "0"); Equal("log", Lines(), "hi; 5; Warning: " + shown + "; line 10 1");
		js("[Debug.isAlive(child), UnityObject.destroy(child), Debug.isAlive(null)].join()", "true,,false"); Scene.Frame(); js("Debug.isAlive(child)", "false"); js("child.name", "Error: The object of type 'GameObject' has been destroyed but you are still trying to access it.");
		js("new Transform()", "TypeError: Transform cannot be made by a script"); js("new Time()", "TypeError: Time cannot be made by a script"); js("Object.keys({a: 1}).length + typeof UnityObject.find", "1undefined");
	}

	// A script has one form.
	static void Forms()
	{
		Scene.Play();
		int k = 0;

		foreach (string code in new[] { "export default class Ship { constructor(self) { } }", "export default class extends Map { }", "class Ship extends JsBehaviour { }" })
		{
			string file = "Assets/form" + k++ + ".js";
			File.WriteAllText(file, code);
			new GameObject("form").AddComponent<JsBehaviour>().Script = (JsFile)Scene.Import(file);
			Equal(code, Lines().Split('|')[0], "InvalidOperationException: " + file + " needs this line: export default class " + (k == 1 ? "Ship" : "MyScript") + " extends JsBehaviour { " + (k == 1 ? ".. } Remove the constructor and use `this`, which is the component: this.transform " : ""));
		}

		JsBehaviour.Create(new GameObject("form"), JsGame.Engine.Run("(class extends JsBehaviour { constructor(self) { this.t = self.transform; } })"));
		Equal("half of the old form", Lines().Split('|')[0], "InvalidOperationException: the script: a constructor gets no arguments. Remove the constructor and use `this`, which is the component: this.transform ");
		Scene.Stop();

		while (k > 0)
			File.Delete("Assets/form" + --k + ".js");
	}

#if UNITY_EDITOR
	// A file is saved while the game runs: objects keep their variables, and where that cannot be the scripts start again and say why.
	static void Reloads()
	{
		const string took = "JavaScript: took the new code of Assets/live.ts. Variables stay, and start() does not run again", again = "JavaScript: started again, since ";
		string ship = @"import { step } from './part'; import { other } from './part';
			export default class Ship extends JsBehaviour {
				count = 0; hit = () => { console.log('hit ' + this.count); };
				constructor() { super(); console.log('made'); }
				start() { console.log('start'); setInterval(this.hit, 500); }
				update(seconds: number) { this.count += step(); }
				onDestroy() { console.log('destroyed ' + this.count); }
			}";
		File.WriteAllText("Assets/live.ts", ship); File.WriteAllText("Assets/part.ts", "export const other = 1; export function step() { return 1; }");
		Scene.Play();
		var b = new GameObject("live").AddComponent<JsBehaviour>();
		b.Script = (JsFile)Scene.Import("Assets/live.ts");
		Engine engine = JsGame.Engine;
		int hour = 0;

		// Saves files and plays until the editor has looked.
		Func<string[], string> save = files =>
		{
			Lines();

			for (int k = 0; k < files.Length; k += 2)
			{
				File.WriteAllText(files[k], files[k + 1]);
				File.SetLastWriteTimeUtc(files[k], DateTime.UtcNow.AddHours(++hour));
			}

			Scene.Frame(); Scene.Frame(); Scene.Frame();
			return string.Join("; ", Lines().Split(new[] { "; " }, StringSplitOptions.None).Where(l => !l.StartsWith("hit") || l.Contains("!")).Select(l => l.Split('|')[0].Trim()));
		};
		Func<string, string> change = text => save(new[] { "Assets/live.ts", ship = text });
		Func<double> count = () => b.Instance.Get("count").AsNumber();

		Scene.Frame(); Scene.Frame();
		Equal("begins", Lines().StartsWith("made; start"), true);
		double before = count(); JsValue instance = b.Instance;
		Equal("update", change(ship.Replace("+= step()", "+= 100 * step()")), took);
		Equal("the variables stay", count() > 100 && count() % 100 >= before && count() % 100 < before + 3 && b.Instance.Equals(instance), true);
		Equal("a timer has the new code", change(ship.Replace("'hit ' + ", "'hit! ' + ")).Contains("hit! "), true);
		Equal("a new method of Unity", change(ship.Replace("onDestroy()", "lateUpdate() { this.late = true; } onDestroy()")).Contains(took) + " " + b.Instance.Get("late"), "True true");
		Equal("and gone", change(ship.Replace("lateUpdate() { this.late = true; } ", "")).Contains(took) + " " + (b.LateEach == null), "True True");
		Equal("onTriggerEnter2D, which nobody sends", change(ship.Replace("onDestroy()", "onTriggerEnter2D() { } onDestroy()")).Contains("onTriggerEnter2D() of a script is never called"), true);

		// Two files, and the one that needs the other comes first
		string part = "export const other = 1, more = 5; export function step() { return 1; }";
		string both = save(new[] { "Assets/live.ts", ship = ship.Replace("{ other }", "{ more }").Replace("100 * step()", "more * step()"), "Assets/part.ts", part });
		Equal("two files", both.Contains("took the new code of Assets/part.ts, Assets/live.ts") && !both.Contains("Error"), true);

		// A mistake changes nothing, and its repair neither
		before = count();
		Equal("a mistake", change(ship + "}").Contains("SyntaxError: Unexpected token '}' (Assets/live.ts:"), true);
		Equal("goes on", count() > before && b.Instance.Equals(instance), true);
		Equal("repaired", change(ship = ship.Substring(0, ship.Length - 1)).Contains("Error"), false);
		before = count();

		// A file that is not there yet
		string missing = change("import { late } from './late';\n" + ship.Replace("more * step()", "late"));
		Equal("no such file", missing.Contains("Cannot find module './late'"), true);
		string there = save(new[] { "Assets/late.ts", "export const late = 1000;" });
		Equal("now it is there", there.Contains("took the new code of Assets/live.ts") + " " + (count() > before + 1000) + b.Instance.Equals(instance) + ReferenceEquals(engine, JsGame.Engine), "True TrueTrueTrue");

		// Not a file of the project
		File.WriteAllText("private.ts", "export const secret = 1;");
		Equal("the disk of the developer", save(new[] { "Assets/idle.js", "import { secret } from '../private.ts'; console.log(secret);" , "Assets/live.ts", "import './idle.js';\n" + ship }).Contains("Cannot find module '../private.ts'"), true);
		save(new[] { "Assets/idle.js", "", "Assets/live.ts", ship });

		// The map beside a bundle, for JsSourceMaps: nothing starts again when it changes, and it is one of the project too.
		Directory.CreateDirectory("Assets/dist");
		File.WriteAllText("Assets/dist/game.js.map", "{}"); File.WriteAllText("private.map", "{}");
		Func<string, string, JsSource> load = JsGame.Options.ModuleLoader;
		JsSource map = load("./game.js.map", "Assets/dist/game.js");
		Equal("a map", map.Name + " " + map.Code + " " + (load("./none.js.map", "Assets/dist/game.js") == null) + " " + (load("../../private.map", "Assets/dist/game.js") == null), "Assets/dist/game.js.map {} True True");
		instance = b.Instance;
		save(new[] { "Assets/dist/game.js.map", "{ }" });
		Equal("a map that changes", b.Instance.Equals(instance) + " " + ReferenceEquals(engine, JsGame.Engine), "True True");

		// What only a new object has
		string last = "";
		Func<string, string, string> start = (from, to) =>
		{
			string all = change(ship.Replace(from, to));
			Equal("a new object after " + to, all.Contains("destroyed ") && all.Contains("; made") && all.Contains("; start"), true);
			last = all.Substring(all.IndexOf(again) + again.Length);
			return last.Split(new[] { "; " }, StringSplitOptions.None)[0];
		};
		Equal("a field", start("count = 0;", "count = 0; speed = 5;"), "the field speed of Ship is new (Assets/live.ts)");
		Equal("its value", start("speed = 5", "speed = 6"), "the field speed of Ship has changed (Assets/live.ts)");
		Equal("another engine", ReferenceEquals(engine, JsGame.Engine), false);
		Equal("a function in a field", change(ship.Replace("'hit! ' + ", "'hit!! ' + ")).Contains(took), true);
		Equal("constructor", start("super();", "super(); this.x = 1;"), "constructor() of Ship has changed (Assets/live.ts)");
		Equal("start", start("console.log('start');", "console.log('start'); this.y = 1;"), "start() of Ship has changed (Assets/live.ts)");
		Equal("a function in start", change(ship.Replace("setInterval(this.hit, 500);", "setInterval(this.hit, 500); setTimeout(() => { console.log('x!'); }, 1e9);")).Contains(again), true);
		Equal("and its text", change(ship.Replace("'x!'", "'y!'")).Contains(took), true);
		start("this.y = 1;", "const far = 3; setInterval(() => { console.log('z!'); }, 500);");
		Equal("a function that is held wants another variable", start("'z!'", "'z!' + far"), "a function that is held never saw the variable far, which it wants now (Assets/live.ts)");
		Equal("the first private method", start("onDestroy()", "#far() { return 1; } onDestroy()"), "a private method of Ship is new (Assets/live.ts)");
		Equal("an async method", change(ship.Replace("onDestroy()", "waits() { return new Promise(r => { this.go = r; }); } async loop() { while (true) { await this.waits(); console.log('round'); } } onDestroy()")).Contains(took), true);
		Equal("that runs", start("setInterval(this.hit, 500);", "setInterval(this.hit, 500); this.loop();"), "start() of Ship has changed (Assets/live.ts)");
		Equal("that waits, and something else changes", change(ship.Replace("'hit!! ' + ", "'hit!!! ' + ")).Contains(took), true);
		Equal("that waits, and changes", start("console.log('round')", "console.log('another round')"), "a function (loop) waits in its middle, with the old text (Assets/live.ts)");
		string gone = save(new[] { "Assets/late.ts", "export const later = 5;" }); // the new start ends with the error that names the place, and the old scripts go on
		Equal("an export that is gone", gone.Contains("does not provide an export named 'late'") + " " + gone.Contains("destroyed"), "True False");
		Equal("and back", save(new[] { "Assets/late.ts", "export const late = 1000;" }).Contains("Error"), false);
		Equal("another parent", start("export default class Ship extends JsBehaviour", "class Base extends JsBehaviour { } export default class Ship extends Base").Contains("Ship"), true);
		File.Delete("Assets/part.ts"); File.Delete("Assets/late.ts"); Lines(); Scene.Frame(); Scene.Frame(); Scene.Frame();
		Equal("a file that is gone", Lines().Contains(again + "Assets/late.ts is gone"), true);

		// A new start with a mistake in it: the old scripts go on, until a change repairs it
		before = count();
		string wrong = change(ship.Replace("speed = 6", "speed = 7") + " null.x;");
		Equal("a mistake in a new start", wrong.Contains("Cannot read properties of null") && !wrong.Contains("destroyed") && count() > before, true);
		Equal("a good one", change(ship.Replace(" null.x;", "")).Contains(again), true);

		// A file that never ran
		File.WriteAllText("Assets/idle.js", "export default class Idle extends JsBehaviour { update() { console.log('idle!'); } start( }");
		new GameObject("idle").AddComponent<JsBehaviour>().Script = (JsFile)Scene.Import("Assets/idle.js");
		Equal("a mistake from the beginning", Lines().Contains("SyntaxError"), true);
		before = count();
		Equal("begins now", save(new[] { "Assets/idle.js", "export default class Idle extends JsBehaviour { update() { console.log('idle!'); } }" }).Contains("idle!") && count() > before, true);
		Scene.Stop();

		foreach (string file in new[] { "live.ts", "idle.js", "../private.ts" })
			File.Delete("Assets/" + file);

		Lines();
	}
#endif

	static void Behaviours()
	{
		Scene.Play();
		Engine engine = JsGame.Engine;
		engine.Run(@"
			class Life extends JsBehaviour {
				constructor() { super(); Debug.log('made ' + this.gameObject.name + this.enabled); this.t = this.transform; }
				start() { Debug.log('start'); }
				onEnable() { Debug.log('on'); }
				onDisable() { Debug.log('off'); }
				onDestroy() { Debug.log('destroyed'); }
				fixedUpdate(s) { Debug.log('fixed ' + s.toFixed(2)); }
				update(s) { Debug.log('update ' + s); }
				lateUpdate(s) { Debug.log('late ' + (this.t === this.transform)); }
				shout(n) { Debug.log('shout ' + n); return this; }
			}
			class Bad extends JsBehaviour { update() { null.x; } }
			class Maker extends JsBehaviour { start() { made.push(this.gameObject.name); } update() { if (made.length < 3) add(new GameObject('m' + made.length)); } }
			class Quits extends JsBehaviour { update() { UnityObject.destroy(this.gameObject); made.push('quits'); } }
			class Plain { start() { } }
			let made = [];");
		var o = new GameObject("a");
		JsBehaviour b = JsBehaviour.Create(o, engine.Run("Life"));
		Equal("made", Lines(), "made atrue; on");
		Scene.Frame();
		Equal("first frame", Lines(), "start; fixed 0.02; update 0.25; late true");
		b.enabled = false; Scene.Frame(); b.enabled = true; Scene.Frame();
		Equal("off and on", Lines(), "off; on; fixed 0.02; update 0.25; late true");
		o.SetActive(false); o.SetActive(true); Scene.Frame();
		Equal("off and on in one frame", Lines(), "off; on; fixed 0.02; update 0.25; late true");
		b.Instance.To<Action<float>>("shout")(3);
		Equal("a method of one's own", Lines() + ReferenceEquals(o.GetComponent(typeof(JsBehaviour)), b) + engine.Export(b).Equals(b.Instance), "shout 3TrueTrue");
		b.enabled = false; Lines(); JsBehaviour off = JsBehaviour.Create(o, engine.Run("Life"));
		off.enabled = false; Scene.Frame(); off.enabled = true; Scene.Frame();
		Equal("start waits for enabled", Lines(), "made atrue; on; off; on; start; fixed 0.02; update 0.25; late true");
		UnityEngine.Object.Destroy(off); Scene.Frame();
		Equal("destroyed", Lines(), "fixed 0.02; update 0.25; late true; off; destroyed");
		Equal("forgotten", b.Instance.IsNullish + " " + off.Instance.IsNullish, "False True");
		UnityEngine.Object.Destroy(o); Scene.Frame(); Scene.Frame();
		Equal("the object destroyed", Lines() + JsGame.Behaviours.Count, "destroyed0");
		var asleep = new GameObject("asleep"); asleep.SetActive(false); JsBehaviour.Create(asleep, engine.Run("Life"));
		Equal("not active", Lines(), ""); asleep.SetActive(true); Equal("active", Lines(), "made asleeptrue; on"); UnityEngine.Object.Destroy(asleep); Scene.Frame(); Lines();

		JsBehaviour bad = JsBehaviour.Create(new GameObject("bad"), engine.Run("Bad"));
		JsBehaviour after = JsBehaviour.Create(new GameObject("after"), engine.Run("(class extends JsBehaviour { update() { Debug.log('after'); } })"));
		Scene.Frame();
		string error = Lines();
		Equal("an error", error.StartsWith("JsException: TypeError: Cannot read properties of null (reading 'x') (script.js:") && error.EndsWith("; after"), true);
		Scene.Frame();
		Equal("again: it is counted, and the others go on", Lines(), "after");
		bad.enabled = after.enabled = false;

		engine.Global.Set("add", engine.NewFunction("add", a => JsBehaviour.Create(a[0].To<GameObject>(), engine.Run("Maker")).Instance));
		JsBehaviour.Create(new GameObject("m"), engine.Run("Maker"));
		JsBehaviour.Create(new GameObject("q"), engine.Run("Quits"));
		for (int k = 0; k < 4; k++) Scene.Frame();
		Equal("made and destroyed in update", engine.Run("made.join()") + Lines(), "m,quits,m1");
		JsBehaviour.Create(new GameObject("p"), engine.Run("Plain")); Scene.Frame();
		Equal("a class that extends nothing", Lines().Split('|')[0], "InvalidOperationException: the script of a component is a class with this line: class Plain extends JsBehaviour { ");
		JsBehaviour.Create(new GameObject("n"), engine.Run("made"));
		Equal("no class", Lines().Split('|')[0], "InvalidOperationException: the script of a component is a class with this line: class MyScript extends JsBehaviour { ");


		// a promise and a timer go on in the frame
		engine.Run("(async () => { await null; Debug.log('later'); setTimeout(() => Debug.log('timer'), 400); })()");
		Scene.Frame(); Equal("tick", Lines(), "later"); Scene.Frame(); Equal("tick", Lines(), ""); Scene.Frame(); Equal("tick", Lines(), "timer");
		Scene.Stop();
		Equal("the end", Lines() + JsGame.Behaviours.Count, "0");
	}

#if UNITY_EDITOR
	// The console: lines that run between two frames.
	static void TypedLines()
	{
		Scene.Play(); Lines();
		string said = null;
		Func<string, string> run = line => { said = "(later)"; JsGame.Engine.Console.Run(line, (text, isError) => said = (isError ? "! " : "") + text); return said; };
		JsBehaviour ship = JsBehaviour.Create(new GameObject("ship"), JsGame.Engine.Run("globalThis.Ship = class Ship extends JsBehaviour { hp = 5; get secret() { globalThis.asked = true; return 1; } hit(by) { this.hp -= by; if (this.hp < 0) throw new Error('sunk'); return this.hp; } }"));
		Scene.Frame();

		foreach (string[] one in new[]
		{
			new[] { "1 + 1", "2" }, new[] { "$_ * 10 // ten", "20" }, new[] { "'a'", "'a'" }, new[] { "{ a: 1 }", "{ a: 1 }" }, new[] { "", "" }, new[] { "undefined", "undefined" },
			new[] { "let n: number = 4", "undefined" }, new[] { "let n = 5; n + 1", "6" }, new[] { "const [p, q] = [n, 7]", "undefined" }, new[] { "p + q", "12" },
			new[] { "function twice(x: number) { return 2 * x; }", "undefined" }, new[] { "function twice(x) { return 3 * x; }", "undefined" }, new[] { "twice(n)", "15" }, new[] { "class A { x = 1 }", "undefined" }, new[] { "class A { x = 2 }", "undefined" }, new[] { "new A().x", "2" },
			new[] { "for (let k = 0; k < 3; k++) n += k; n", "8" }, new[] { "ship = GameObject.find('ship').getComponent(JsBehaviour); ship.hit(2)", "3" }, new[] { "nothing.x", "! ReferenceError: nothing is not defined" }, new[] { "$e.name", "'ReferenceError'" },
			new[] { "1 +", "! SyntaxError: Unexpected end of input" }, new[] { "[1, 2].map(x => x * n)", "[ 8, 16 ]" }, new[] { "await 5", "(later)" },
		})
			Equal(one[0], run(one[0]), one[1]);

		Scene.Frame(); Scene.Frame();
		Equal("await", said + run("$_"), "55");
		Equal("an error of the game", run("ship.hit(9)").Split('\n')[0] + run("ship.hit(9)").Contains("at Ship.hit"), "! Error: sunkTrue");
		run("await ship.wait(0.5); ship.hp = 100; ship.hp"); Scene.Frame(); string soon = said; Scene.Frame(); Scene.Frame();
		Equal("an await in the game", soon + said, "(later)100");
		Equal("what it did", run("ship.hp"), "100");
		run("await Promise.reject(new TypeError('no'))"); Scene.Frame(); Scene.Frame();
		Equal("one that fails", said, "! TypeError: no");
		File.WriteAllText("Assets/kept.ts", "export const five: number = 5;"); run("const kept = await import('./Assets/kept')"); Scene.Frame(); Scene.Frame(); Scene.Frame();
		Equal("an import", said.Contains("five") + run("kept.five"), "True5");
		Equal("endless", run("while (true);").StartsWith("! Error: the time limit"), true);

		int from;
		Func<string, string> names = text => string.Join(" ", JsGame.Engine.Console.Complete(text, out from)) + " " + from;
		Equal("names", names("ship.h"), "hasOwnProperty hit hp 5");
		Equal("of a class of C#", names("2 * ship.transform.pos"), "position 19");
		Equal("of all", names("GameOb"), "GameObject 0");
		Equal("a getter of a script is not asked", names("ship.secret.to") + run("typeof asked"), " 12'undefined'");
		Equal("nobody knows", names("f().x") + names("1.t") + names("nothing.x") + names("'a'") + names(""), " 4 2 8 3 0");
		Lines();

		// The same from a code editor, over the debugger's connection
		int port = JsGame.Engine.StartDebugger();
		var editor = new CodeEditor(port, "Assets/none.js", 1);
		Func<string, string> ask = json => { editor.Send(json.Contains("\"column\"") ? "completions" : "evaluate", json); for (int k = 0; k < 400 && !editor.HasAnswer; k++) { Scene.Frame(); System.Threading.Thread.Sleep(5); } return editor.TakeAnswer(); };
		Equal("evaluate", ask("{\"expression\":\"ship.hp + 1\",\"context\":\"repl\"}").Contains("\"result\":\"101\""), true);
		Equal("evaluate a mistake", ask("{\"expression\":\"null.x\",\"context\":\"repl\"}").Contains("\"message\":\"TypeError: Cannot read properties of null"), true);
		Equal("evaluate with await", ask("{\"expression\":\"await JsBehaviour.waitFrame(); ship.hp\",\"context\":\"repl\"}").Contains("\"result\":\"100\""), true);
		Equal("completions", ask("{\"text\":\"ship.hi\",\"column\":8}").Contains("\"targets\":[{\"label\":\"hit\",\"start\":6,\"length\":2}]"), true);
		Equal("a watch waits for a stop", ask("{\"expression\":\"1\",\"context\":\"watch\"}").Contains("the script is not stopped"), true);
		editor.Dispose();
		Scene.Stop(); Lines();
	}
#endif

	// The window for these lines, which only the editor and development builds have.
	static void ConsoleInGame()
	{
		System.Reflection.MethodInfo begin = typeof(JsConsole).GetMethod("Begin", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
#if UNITY_EDITOR
		Scene.Play(); Lines(); begin.Invoke(null, null);
		var console = (JsConsole)Scene.Objects.Find(o => o.name == "JavaScript Console").GetComponent(typeof(JsConsole));
		Action draw = (Action)Delegate.CreateDelegate(typeof(Action), console, "OnGUI");
		Func<string> pass = () => { UnityEditor.EditorGUILayout.Shown.Clear(); draw(); return string.Join(" ", UnityEditor.EditorGUILayout.Shown); };
		Func<string, string> click = what => { UnityEditor.EditorGUILayout.Click = what; pass(); UnityEditor.EditorGUILayout.Click = null; return pass(); };
		Func<string, string> type = text => { GUILayout.Typed = text; pass(); return pass(); };
		Func<KeyCode, char, bool> key = (code, c) => { Event.current = new Event { type = EventType.KeyDown, keyCode = code, character = c }; pass(); bool used = Event.current.IsUsed; Event.current = new Event(); return used; };
		const string Buttons = " [Run] [<] [>] [Last error] [Clear] [X]";
		Equal("closed", pass(), "[JS]");
		Equal("open", click("JS"), "{}" + Buttons);
		Equal("names", type("GameOb"), "[GameObject] {GameOb}" + Buttons);
		Equal("a name", click("GameObject"), "{GameObject}" + Buttons);
		type("1 + 2"); key(KeyCode.Return, '\0');
		Equal("a line", pass(), "> 1 + 2 3 {}" + Buttons);
		type("console.log('hello'); null.x");
		Equal("an error", click("Run"), "> 1 + 2 3 > console.log('hello'); null.x hello TypeError: Cannot read properties of null (reading 'x') {}" + Buttons);
		Equal("history", click("<") + click("<") + click(">") + click(">"), string.Concat(new[] { "console.log('hello'); null.x", "1 + 2", "console.log('hello'); null.x", "" }.Select(l => "> 1 + 2 3 > console.log('hello'); null.x hello TypeError: Cannot read properties of null (reading 'x') {" + l + "}" + Buttons)));
		click("Clear"); JsBehaviour.Create(new GameObject("o"), JsGame.Engine.Run("(class Bad extends JsBehaviour { start() { missing(); } })")); Scene.Frame(); Lines();
		Equal("the last error, with its place", click("Last error").Split('\n').Length > 1 && pass().Contains("missing is not defined") && pass().Contains("at Bad.start"), true);
		click("Clear"); type("await JsBehaviour.waitFrame(); 7"); click("Run");
		string before = pass(); Scene.Frame(); Scene.Frame(); Scene.Frame();
		Equal("await", before + "|" + pass(), "> await JsBehaviour.waitFrame(); 7 {}" + Buttons + "|> await JsBehaviour.waitFrame(); 7 7 {}" + Buttons);
		type("`a"); Equal("a backtick is a character", key(KeyCode.BackQuote, '\0') + pass(), "False" + pass()); Equal("and open", JsConsole.IsOpen, true);
		key(KeyCode.Escape, '\0'); Equal("Escape", pass(), "[JS]"); key(KeyCode.BackQuote, '\0'); Equal("the key", JsConsole.IsOpen, true); Equal("its character", key(KeyCode.None, '`') + " " + key(KeyCode.None, '`'), "True False");
		JsConsole.IsOpen = JsConsole.ShowsButton = false; Equal("without a button", pass(), ""); JsConsole.ShowsButton = true;
		for (int k = 0; k < 300; k++) Debug.LogFormat(LogType.Log, LogOption.None, null, "{0}", new string('x', 5000)); JsConsole.IsOpen = true;
		Equal("not endless", pass().Length < 200 * 4100, true);
		Scene.Stop(); Lines();
#else
		Equal("a finished game has nothing of it", begin == null && typeof(JsConsole).GetMethods(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.DeclaredOnly).Length == 0, true);
#endif
	}

	// this.wait and the like. A frame is a quarter of a second.
	static void Waits()
	{
		Scene.Play(); Lines();
		Func<string, JsBehaviour> make = body => { var b = JsBehaviour.Create(new GameObject("w"), JsGame.Engine.Run("(class W extends JsBehaviour { " + body + " })")); Scene.Frame(); return b; };
		Func<int, string> frames = n => { for (int k = 0; k < n; k++) Scene.Frame(); return Lines(); };

		make("async start() { console.log('a'); await this.wait(0.5); console.log('b'); await this.waitFrame(); console.log('c'); }");
		Equal("half a second", Lines() + "|" + frames(1) + "|" + frames(1) + "|" + frames(1) + "|" + frames(3), "a||b|c|");
		make("async start() { for (let k = 0; k < 3; k++) { await this.wait(0); console.log(k); } }");
		Equal("no time at all, once per frame", Lines() + "|" + frames(1) + "|" + frames(1) + "|" + frames(1), "0|1|2|");
		JsBehaviour each = make("async update() { if (this.once) return; this.once = 1; await this.waitFrame(); console.log('next'); }");
		Equal("a frame from update", Lines() + "|" + frames(1), "|next");
		UnityEngine.Object.Destroy(each.gameObject); // an async update makes a promise in each frame

		Time.timeScale = 0;
		make("async start() { this.waitUnscaled(0.5).then(() => console.log('real')); this.waitFrame().then(() => console.log('frame')); await this.wait(0.5); console.log('scaled'); }");
		Equal("a paused game", Lines() + "|" + frames(1) + "|" + frames(1) + "|" + frames(4), "|frame|real|");
		Time.timeScale = 1;
		Equal("goes on", frames(1) + "|" + frames(1), "|scaled");

		JsGame.Engine.Run("globalThis.door = { open: 0, asked: 0 }");
		make("async start() { await this.waitUntil(() => (door.asked++, door.open)); console.log('in'); await this.waitUntil(() => door.open); console.log('at once'); }");
		string before = frames(3);
		JsGame.Engine.Run("door.open = 'yes'");
		Equal("until", before + "|" + frames(1) + "|" + JsGame.Engine.Run("door.asked"), "|in; at once|6");
		make("async start() { try { await this.waitUntil(() => door.lock.open); } catch (e) { console.log(e.name); } this.waitUntil(() => { if (door.open === 2) null.x; }); }");
		Equal("a test that fails", Lines(), "TypeError");
		JsGame.Engine.Run("door.open = 2");
		Equal("later, and nobody catches", frames(2).StartsWith("JsException: TypeError: Cannot read properties of null"), true);

		// The end of the component, and what it does not end
		JsBehaviour gone = make("async start() { this.destroyed.addEventListener('abort', () => console.log('signal')); try { await this.wait(1); console.log('never'); } finally { console.log('finally ' + this.destroyed.aborted); } }");
		JsBehaviour other = make("async start() { await this.wait(0.75); console.log('other'); JsBehaviour.wait(0.5).then(() => console.log('nobodys')); }");
		UnityEngine.Object.Destroy(gone.gameObject);
		Equal("destroyed", Lines() + "|" + frames(1) + "|" + frames(1), "|signal|finally true");
		Equal("another one", frames(1), "other");
		UnityEngine.Object.Destroy(other.gameObject);
		Equal("a wait of nobody", frames(4), "nobodys");
		make("onDestroy() { this.wait(1).catch(e => console.log(e.name + ': ' + e.message)); }");
		UnityEngine.Object.Destroy(Scene.Objects[Scene.Objects.Count - 1]);
		Equal("a wait in the end", frames(2), "AbortError: the component was destroyed");

		// Signals
		JsGame.Engine.Run("globalThis.c = new AbortController()");
		make("async start() { try { await this.wait(9, c.signal); } catch (e) { console.log(e.name); } try { await this.waitFrame(c.signal); } catch (e) { console.log('again ' + (e === c.signal.reason)); } }");
		before = frames(2);
		JsGame.Engine.Run("c.abort()");
		Equal("a signal", before + "|" + frames(1), "|AbortError; again true");
		make("start() { this.waitUntil(() => false, AbortSignal.any([this.destroyed, AbortSignal.timeout(400)])).catch(e => console.log(e.name)); this.wait(5, AbortSignal.abort('why')).catch(e => console.log(e)); }");
		Equal("any and timeout", Lines() + "|" + frames(1) + "|" + frames(2), "why||TimeoutError");
		Equal("wrong ones", JsGame.Engine.Run("[() => JsBehaviour.wait(), () => JsBehaviour.wait('2'), () => JsBehaviour.waitUntil(true), () => (0, JsBehaviour.wait)(1), () => JsBehaviour.wait(1, {}), () => new AbortSignal()].map(f => { try { f(); return 'nothing'; } catch (e) { return e.message.split(':')[0]; } }).join()").ToString(),
			"wait needs the seconds, a number,wait needs the seconds, a number,waitUntil needs a function,wait is a method,wait,Illegal constructor");

		// Hundreds that wait, and no garbage
		make("start() { for (let k = 0; k < 400; k++) { this.wait(1e6); this.waitUnscaled(1e6, c2.signal); this.waitUntil(() => door.open === 3); } } constructor() { super(); globalThis.c2 = new AbortController(); }");
		for (int k = 0; k < 100; k++) Scene.Frame();
		Bytes(Scene.Frame);
		Equal("bytes in a frame while 1,200 wait", Bytes(Scene.Frame), 0L);
		double best = double.MaxValue;

		for (int k = 0; k < 200; k++)
		{
			long start = System.Diagnostics.Stopwatch.GetTimestamp();
			Scene.Frame();
			best = Math.Min(best, (System.Diagnostics.Stopwatch.GetTimestamp() - start) * 1e6 / System.Diagnostics.Stopwatch.Frequency);
		}

		Console.WriteLine("  1,200 waits: " + best.ToString("F0") + " us for a frame");
		Lines();
		Scene.Stop();
		Equal("the end of the game", Lines(), "");
	}

	// JsGame.Options.Cache: three starts of the game, the third one with scripts that came later. The editor always compiles.
	static void OnlyOnce()
	{
		string filler = "// " + new string('x', 1000) + "\n", said = "";
		File.WriteAllText("Assets/c.ts", filler + "export default class C extends JsBehaviour { start() { console.log('compiled ' + this.start); } }");
		var file = (JsFile)Scene.Import("Assets/c.ts");
		var scripts = new JsScripts("2", new Dictionary<string, string> { { "Assets/c.ts", filler + "export default class C extends JsBehaviour { start() { console.log('later'); } }" } });

		for (int k = 0; k < 4; k++)
		{
			JsCache cache = JsGame.Options.Cache = JsCache.InFolder("compiled", Application.buildGUID);
			Scene.Play();

			if (k > 1)
				JsGame.Start(scripts);

			new GameObject("c").AddComponent<JsBehaviour>().Script = file; Scene.Frame(); Scene.Frame();
			cache.Write();
			said += Lines() + " " + cache.Loaded + "+" + cache.Compiled + "; ";
			Equal("no error of the cache", cache.LastError, null);

			for (int j = 0; j < 500 && Directory.Exists("compiled") && Directory.GetFiles("compiled", "*.jsbc").Length < (k < 2 ? 1 : 2); j++)
				System.Threading.Thread.Sleep(10); // Tick writes on another thread

			JsGame.Start(null);
			Scene.Stop(); Lines();
		}

		JsGame.Options.Cache = null;
		const string own = "compiled start() { console.log('compiled ' + this.start); }";
#if UNITY_EDITOR
		Equal("compiled in the editor", said, own + " 0+0; " + own + " 0+0; later 0+0; later 0+0; ");
#else
		// New scripts are read once to find mistakes in them before anything changes, and once to run.
		Equal("compiled only once", said, own + " 0+1; " + own + " 1+0; later 0+2; later 2+0; ");
#endif
	}

	static void Later()
	{
		File.WriteAllText("Assets/a.ts", "import { by } from './b'; export default class A extends JsBehaviour { start() { console.log('own ' + by); } onDestroy() { console.log('end'); } }");
		File.WriteAllText("Assets/b.ts", "export const by = 1;");
		var file = (JsFile)Scene.Import("Assets/a.ts");
		string said = "";
		Action<Exception> done = e => said += e == null ? "good " : "(" + e.GetType().Name + ": " + e.Message.Split('(')[0].Trim() + ") ";
		Func<string, string, JsScripts> make = (version, b) => new JsScripts(version, new Dictionary<string, string> { { "Assets/b.ts", b } });
		Func<string> told = () => { string s = said; said = ""; return s + "| " + Lines(); };

		// in place of a file, in a game that runs
		Scene.Play();
		new GameObject("a").AddComponent<JsBehaviour>().Script = file; Scene.Frame(); Lines();
		JsGame.Start(make("2", "export const by: number = 2;"), done);
		Equal("not before the next frame", told(), "| "); Scene.Frame();
		Equal("new scripts", told() + JsGame.Scripts.Version, "| end; own 22"); Scene.Frame(); Equal("after the first frame", told(), "good | ");

		// what goes wrong
		string wrong = "nothing";
		try { JsGame.Start(make("3", "export const by = ;"), done); } catch (JsException e) { wrong = e.FileName + ":" + e.Line; }
		Scene.Frame(); Equal("a mistake", wrong + told() + JsGame.Scripts.Version, "Assets/b.ts:1| 2");
		JsGame.Start(make("4", "export const by = 4; throw new Error('top');"), done); Scene.Frame();
		Equal("an error at the top: the scripts before go on", told().Replace("\n", "") + JsGame.Scripts.Version, "(JsException: Error: top) | JsException: Error: top (Assets/b.ts:1:28) |  at script () (at Assets/b.ts:1)2");
		JsGame.Start(make("4", "throw new Error('top');"), done); Scene.Frame(); // what fails here in a.ts is no fault of the a.ts that goes on: see the next ones
		Equal("an import that is gone", told().StartsWith("(JsException: SyntaxError: The requested module './b' does not provide an export named 'by') ") + JsGame.Scripts.Version, "True2");
		JsGame.Start(make("4", "throw new Error('top'); export const by = 4;"), done); Scene.Frame();
		Equal("and an error at the top after it", told().Replace("\n", "") + JsGame.Scripts.Version, "(JsException: Error: top) | JsException: Error: top (Assets/b.ts:1:7) |  at script () (at Assets/b.ts:1)2");
		JsGame.Start(make("4", "export const on = 1;"), done); Scene.Frame();
		Equal("a file without what another one imports", told().Replace("\n", "").Split('|')[0] + JsGame.Scripts.Version, "(JsException: SyntaxError: The requested module './b' does not provide an export named 'by') 2");
		foreach (string late in new[] { "constructor() { super(); null.x; }", "start() { null.x; }", "update() { null.x; }", "fixedUpdate() { null.x; }", "lateUpdate() { null.x; }", "start() { Promise.reject(new TypeError('Cannot read properties of null')); }", "onEnable() { for (;;) { } }" })
		{
			JsGame.Options.TimeLimitMs = 50;
			JsGame.Start(new JsScripts("5", new Dictionary<string, string> { { "Assets/a.ts", "export default class extends JsBehaviour { " + late + " }" } }), done);
			for (int k = 0; k < 3; k++) Scene.Frame();
			string all = told();
			Equal(late, (late.Contains("for") ? all.Contains("time") : all.StartsWith("(JsException: TypeError: Cannot read properties of null) ")) + " " + all.EndsWith("; own 1") + (JsGame.Scripts == null), "True TrueTrue");
			JsGame.Options.TimeLimitMs = 2000;
		}
		JsGame.Start(new JsScripts("6", new Dictionary<string, string> { { "Assets/a.ts", "let n = 0; export default class extends JsBehaviour { update() { if (++n > 2) null.x; } }" } }), done);
		for (int k = 0; k < 5; k++) Scene.Frame();
		Equal("an error later is one of the game", told().Contains("good") && JsGame.Scripts.Version == "6", true);
		// One file failed, once. New scripts that do not begin leave that as it is, so the next ones may fail there too.
		Func<string, string, JsScripts> only = (version, a) => new JsScripts(version, new Dictionary<string, string> { { "Assets/a.ts", a } });
		JsGame.Start(only("7", "let n = 0; export default class extends JsBehaviour { update() { if (++n === 3) null.x; } }"), done);
		for (int k = 0; k < 5; k++) Scene.Frame();
		told(); JsGame.Start(only("8", "import { none } from './b'; export default none;"), done); Scene.Frame();
		Equal("scripts that do not begin", told().Contains("does not provide an export named 'none'") + JsGame.Scripts.Version, "True7");
		JsGame.Start(only("9", "export default class extends JsBehaviour { update() { null.x; } }"), done); Scene.Frame(); Scene.Frame();
		Equal("what failed before them is no fault of the next ones", told().Contains("good") + JsGame.Scripts.Version, "True9");
		JsGame.Start(null, done); Scene.Frame(); Scene.Frame(); Equal("the own ones again", told() + (JsGame.Scripts == null), "good | own 1True");
		JsGame.Start(make("7", "export const by = 7;"), done); JsGame.Start(make("8", "export const by = 8;"), done); Scene.Frame(); Scene.Frame();
		Equal("two at once", told(), "(OperationCanceledException: JsGame.Start was called again) good | end; own 8");
		JsGame.Start(make("7", "export const by = 7;"), e => { said += "again "; JsGame.Start(make("9", "export const by = 9;"), done); }); JsGame.Start(make("8", "export const by = 8;"), e => said += e.GetType().Name + " "); Scene.Frame(); Scene.Frame();
		Equal("one that starts again when it hears that", told(), "again OperationCanceledException good | end; own 9");
		Scene.Stop(); Lines(); Equal("the next play begins with the own ones", JsGame.Scripts == null, true);

		// from the start, as with bytes that the game kept
		Scene.Play(); JsGame.Start(make("9", "export const by = 9;"), done);
		new GameObject("a").AddComponent<JsBehaviour>().Script = file; Scene.Frame(); Equal("at the start", told(), "good | own 9"); Scene.Stop(); Lines();
		Scene.Play(); JsGame.Start(make("10", "null.x;"), done);
		new GameObject("a").AddComponent<JsBehaviour>().Script = file; Scene.Frame(); Scene.Frame(); Equal("at the start, with an error", told().EndsWith("; own 1") + "" + (JsGame.Scripts == null), "TrueTrue"); Scene.Stop(); Lines();
		Scene.Play(); JsGame.Start(make("11", "await new Promise(f => setTimeout(f, 600)); export const by = 11;"), done);
		new GameObject("a").AddComponent<JsBehaviour>().Script = file; Scene.Frame(); Scene.Frame(); Equal("one that waits", told(), "| "); Scene.Frame(); Scene.Frame(); Equal("no more", told(), "good | own 11"); Scene.Stop(); Lines();

		// Other scripts of the game that fail, with the new files and without them
		Func<string, string, JsScripts> one = (path, code) => new JsScripts("12", new Dictionary<string, string> { { path, code } });
		Func<string, string, JsBehaviour> add = (name, code) =>
		{
			File.WriteAllText("Assets/" + name, code);
			var b = new GameObject(name).AddComponent<JsBehaviour>();
			b.Script = (JsFile)Scene.Import("Assets/" + name);
			return b;
		};
		const string good = "export const by = 12;";
		string old = "export default class extends JsBehaviour { update() { null.x; } }", ill = "export default class { ( }";
		Scene.Play(); new GameObject("a").AddComponent<JsBehaviour>().Script = file; add("old.js", old); add("ill.js", ill); Scene.Frame(); Lines();
		JsGame.Start(one("Assets/b.ts", good), done); Scene.Frame(); Scene.Frame(); Equal("two that failed before", told().StartsWith("good | end; ") + "" + JsGame.Scripts?.Version, "True12");
		JsGame.Start(one("Assets/a.ts", "export default class extends JsBehaviour { start() { null.x; } }"), done); Scene.Frame();
		string why = told();
		Equal("and one that did not", why.Contains("the scripts 12 are not used, and the game's own start again. Assets/a.ts failed at its start: TypeError: Cannot read properties of null (reading 'x') (Assets/a.ts:1:") + "" + (JsGame.Scripts == null), "TrueTrue");
		Scene.Stop(); Lines();

		foreach (string text in new[] { good, "null.x; " + good })
		{
			Scene.Play(); JsGame.Engine.Run("1"); JsGame.Start(one("Assets/b.ts", text), done); // something of the game has used the engine already
			new GameObject("a").AddComponent<JsBehaviour>().Script = file; add("old.js", old); Scene.Frame(); Scene.Frame();
			string kept = told();
			Equal("kept ones, with one that fails in the build too: " + text, kept.StartsWith("good | own 12; JsException") + " " + kept.Contains("Assets/a.ts failed at its start: TypeError") + kept.Contains("own 1;"), text == good ? "True FalseFalse" : "False TrueTrue");
			Scene.Stop(); Lines();
		}

		// An error after its first update is one of the game, also when no fixedUpdate has come yet
		Scene.Play(); JsGame.Start(one("Assets/a.ts", "let n = 0; export default class extends JsBehaviour { update() { if (++n == 3) null.x; } }"), done);
		new GameObject("a").AddComponent<JsBehaviour>().Script = file;
		for (int k = 0; k < 5; k++) { Scene.Send(JsGame.Runner, "Update"); Scene.Send(JsGame.Runner, "LateUpdate"); }
		Equal("a fast editor", told().StartsWith("| JsException: TypeError") + "" + JsGame.Scripts?.Version, "True12"); Scene.Frame(); Equal("and its first fixedUpdate", told(), "good | "); Scene.Stop(); Lines();
		Scene.Play(); new GameObject("a").AddComponent<JsBehaviour>().Script = file; JsGame.Start(one("Assets/b.ts", good), done);
		Equal("too late", told().Contains("scripts of the build have begun before JsGame.Start"), true); Scene.Frame(); Scene.Stop(); Lines(); said = "";
		File.Delete("Assets/old.js"); File.Delete("Assets/ill.js");

		// the bytes
		RSA key = RSA.Create();
		key.ImportParameters(Key);
		Func<byte[], byte[], bool> isSigned = (data, signature) => key.VerifyData(data, signature, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
		var set = new JsScripts("1.0\n2", new Dictionary<string, string> { { "b.ts", "\u011f\ud83d\ude00" }, { "a.ts", "" } });
		byte[] bytes = set.ToBytes(data => key.SignData(data, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));
		JsScripts read = JsScripts.Read(bytes, isSigned);
		Equal("read", read.Version + read.Files.Count + read.Files["b.ts"] + read.Files["a.ts"], "1.0\n22\u011f\ud83d\ude00");
		Equal("the same bytes", Convert.ToBase64String(read.ToBytes()), Convert.ToBase64String(new JsScripts("1.0\n2", new Dictionary<string, string> { { "a.ts", "" }, { "b.ts", "\u011f\ud83d\ude00" } }).ToBytes()));
		Func<byte[], string> refuses = data => { try { JsScripts.Read(data, isSigned); return "nothing"; } catch (InvalidDataException e) { return e.Message.Split(':')[0]; } };
		Equal("no signature", refuses(set.ToBytes()), "the signature of the scripts is wrong"); Equal("another one", refuses(set.ToBytes(data => new byte[256])), "the signature of the scripts is wrong");
		Equal("a check that throws", Thrown(() => JsScripts.Read(bytes, (data, signature) => throw new Exception("oh"))), "InvalidDataException: the signature of the scripts is wrong"); Equal("no scripts", refuses(new byte[] { 1, 2, 3, 4, 5 }), "these are no scripts of JsScripts.ToBytes");
		byte[] large = (byte[])bytes.Clone(); large[39] = 0x7f; Equal("a signature of 2 GB", refuses(large), "the scripts are damaged");
		byte[] content; using (var w = new MemoryStream()) { w.WriteByte(1); w.WriteByte(65); w.Write(new byte[] { 1, 0, 0, 0, 0xff, 0xff, 0xff, 0xff, 0x0f }, 0, 9); content = w.ToArray(); }
		byte[] odd; using (var w = new MemoryStream()) using (SHA256 sha = SHA256.Create()) { w.Write(bytes, 0, 4); w.Write(sha.ComputeHash(content), 0, 32); w.Write(new byte[4], 0, 4); w.Write(content, 0, content.Length); odd = w.ToArray(); }
		Equal("a text with a length below 0", Thrown(() => JsScripts.Read(odd)), "InvalidDataException: the scripts are damaged: something is missing");
		int passed = 0;

		for (int k = 0; k < bytes.Length; k++)
		{
			byte was = bytes[k]; bytes[k] ^= 0x90; passed += refuses(bytes) == "nothing" ? 1 : 0; bytes[k] = was;
			var part = new byte[k]; Array.Copy(bytes, part, k); passed += refuses(part) == "nothing" ? 1 : 0;
		}

		Equal("each byte changed, and each end", passed, 0);

		// with bytecode: alone, beside a text, and of another version
		Func<string, string, byte[]> compiled = (path, code) => { using (var engine = new Engine()) { var stream = new MemoryStream(); engine.CompileModule(code, path).Save(stream); return stream.ToArray(); } };
		byte[] ours = compiled("Assets/b.ts", "export const by: number = 21;"), other = (byte[])ours.Clone(); other[4]++;
		read = JsScripts.Read(new JsScripts("21", new[] { new JsSource("Assets/b.ts", ours) }).ToBytes(data => key.SignData(data, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1)), isSigned);
		Equal("bytecode in a set", read.Files.Count + " " + read.Bytecode.Count + " " + Convert.ToBase64String(read.Bytecode["Assets/b.ts"].Bytecode), "0 1 " + Convert.ToBase64String(ours));
		bytes = read.ToBytes(); bytes[3] = (byte)'1'; Equal("a set that says that it has none", Thrown(() => JsScripts.Read(bytes)), "InvalidDataException: the scripts are damaged: there is something behind them");
		Scene.Play(); JsGame.Start(read, done); new GameObject("a").AddComponent<JsBehaviour>().Script = file; Scene.Frame(); Equal("a script as bytecode", told(), "good | own 21"); Scene.Stop(); Lines();
		Scene.Play(); JsGame.Start(new JsScripts("22", new[] { new JsSource("Assets/b.ts", other), new JsSource("Assets/b.ts", "export const by = 22;") }), done);
		new GameObject("a").AddComponent<JsBehaviour>().Script = file; Scene.Frame(); Equal("the text when the version is another one", told(), "good | own 22"); Scene.Stop(); Lines();
		Equal("another version without the text", Thrown(() => JsGame.Start(new JsScripts("23", new[] { new JsSource("Assets/b.ts", other) }), done)).StartsWith("JsException: Error: Assets/b.ts is bytecode of version"), true); Lines(); told();
	}

	// Made for this test, and used nowhere else.
	static readonly RSAParameters Key = new RSAParameters
	{
		Exponent = new byte[] { 1, 0, 1 },
		Modulus = Convert.FromBase64String("jK8WZ40MOGXnD6PgFfKO/jmCLD5KuKo9q1ZASBoAiLyqaJoNaqUnTBEYI/iVvzMusWXLkv+quVP9nBNiJPblSNVrl9ZLwt4sWGwsD1+NhV6e45jienq4GOwHbAY5gtEh5jCMKHAbgXnOgUpLIqekiODpUX9mJQBUX1AxAN+2wNGU7BlE3OvmQeXZkfb7nXQTiW5YwSjbmGdDr7qLHNDx0XUozclKRpveobPh6xNU20irtPLz1o7q2f4yGFEzjSbpQQw9+M/2UiASPaaOtmI0YeqFxrklvuwIjJ+GkpiqlpfrGyWhg/YtjrN08JiCOiVS0gbt70UgAmTz5tsOOYPO1Q=="),
		D = Convert.FromBase64String("FLbE7DtC1N0AL/fXizO7JShvh7cmRllemicpcNRPRtLMnnksR4sIpbUQol88ITpWgi00U7EMQJxix4O9HCc0LEysOl+FqSwQSHao6ByQGFaNu4Iruo/uIlFCaH/kIORNAvkb8epLyn0WUEgRlwkq+zJueB7zebg6NAx5IqFN5cbeJIHtI2JSWYkjE6PkU+F1LM8A48RBWx4ankL+GPAJWuT0uu5LztaB/u9y0RUmzdbigW1nUgyJDCpDJXJvyJN/aEJMU9BOQclQ7A5hu+yPzW3TzcRgJiZLDHMmG3q/S41sLXjd3bJdx+4UK0FFbwS9B09bQBsUTLluBOmgIvvwcw=="),
		P = Convert.FromBase64String("xJVLWPN7kWt5iNhckawVrLL3QoTHDEYH2yA8zxyW0rzRTRTtycYjr4U4LRWxG+bMezP/DguXHmY9IQlkapr+F2ig9ynMnWLXA5JcLmsiMma7Otnn9XAf9McAyWACm5CoU2C0lATuiJEVakYHS6/Gb5wRcxSatt/kYH5g+28O7xc="),
		Q = Convert.FromBase64String("tzSQ1Sd+REKcvh0T6IJ3YMuOgenYAqx4HWDgDs1uml3k4TQZ66A7CX5QSJdAZl/YtAfR2m0Rvgch9W9mC//19l7GLc0gPI7+Rv7TNaOZlHCJQzczv9jVaRXoUXFwdWTeBhhoxDSseaVy9Fvrx/Fr32cHaZj0qDOU1pKaOe7JhPM="),
		DP = Convert.FromBase64String("o05O0K88SLratKbgh5dITjZCF/1LidOndQ6b1YYveROoX/tx6nvyaz4lQ7bQcZhS6EpyqI1SVcujHo254KGvUWz2wzzzIQ/aBLqSX3FacDpNcX9SJd+mfGbRLXjX0bnjS5h7irdqHQNBog5YwzRbiZ5CFLLaL+9gvhRepqFE67M="),
		DQ = Convert.FromBase64String("sAyKVNpzoqKkPqhwlhCxKMnS8pJE6iTT899Az9inPR2XMLXBZsR9ltzTxz3ZO8dE1ZNiHFSNJR9ziYd393YK5KokJKUmIiuCu7RqP/QrRBJ0RKwKRYPXZ/kOWxz4ZUb9d7wDCPBZATh0485lH6il8XLvE5FRIUUX9K3CGIOXEPM="),
		InverseQ = Convert.FromBase64String("qiId/Q7AUJWCX20LMKeida7S7R0d70nBFZZAGvareldI0dGpufUs+FrKnWHwSTM7gZwLQd5biUDjM+3OdL++myS7K6Fir2qXd8OEDJfUjg/WJWOS0uMv6nApOOcT6Ca2LoU34p0uoCxhiclhz/Yvxs10NnMM5BGrmWeNPVfJbsc=")
	};

	static void Hint()
	{
		Scene.Play();
		JsValue type = JsGame.Engine.Run(@"(class extends JsBehaviour {
	start() { this.first = this.transform.position; }
	update() { const { x, z } = this.transform.position; this.n = this.transform.position.y + x + z; if (this.all) { this.p = this.transform.position; } }
})", "mover.js");
		JsBehaviour b = JsBehaviour.Create(new GameObject("a"), type);
		Scene.Frame();
		Equal("no hint for one number", Lines(), "");
		b.Instance.Set("all", true); Scene.Frame(); Scene.Frame();
#if UNITY_EDITOR
		string said = Lines();
		Equal("a hint, once", said.StartsWith("JavaScript: each read of Transform.position is a new object") && said.Contains("getPosition(p)") && said.Contains("line=\"3\">mover.js:3<") && !said.Contains("; "), true);
#else
		Equal("no hint in a player", Lines(), "");
#endif
		Scene.Stop();
	}

	static int Hidden(GameObject o) { return o.Components.FindAll(c => c.hideFlags != HideFlags.None).Count; }

	// As Instantiate would leave it: without an owner.
	static Component Copy(GameObject o, string type)
	{
		Type t = o.Components.Find(c => c.GetType().Name == type).GetType();
		return (Component)typeof(GameObject).GetMethod("AddComponent").MakeGenericMethod(t).Invoke(o, null);
	}

	static void Messages()
	{
		Scene.Play();
		Engine engine = JsGame.Engine;
		string without = @"(class extends JsBehaviour { onTriggerExit2D() { } })";
		JsBehaviour early = JsBehaviour.Create(new GameObject("early"), engine.Run(without));
#if UNITY_EDITOR
		Equal("a warning without JsPhysics2D", Lines(), "Warning: JavaScript: onTriggerExit2D() of a script is never called. Scripts get collisions with one line of C#: JsGame.Add(JsPhysics2D.AddTo);");
#endif
		Equal("nothing without it", Hidden(early.gameObject) + Lines(), "0");
		JsGame.Add(JsPhysics.AddTo);
		JsGame.Add(JsPhysics2D.AddTo);
		JsValue wall = engine.Run(@"
			class Wall extends JsBehaviour {
				hits = 0;
				onCollisionEnter(c) { Debug.log(`hit by ${c.gameObject.name} ${c.relativeVelocity.x} ${c.collider.gameObject === c.gameObject}`); }
				onTriggerExit(other) { Debug.log(`${other.name} left ${other.isTrigger}`); }
				onCollisionExit2D(c) { Debug.log(`2D ${c.relativeVelocity.y}`); }
				onTriggerEnter2D(other) { null.x; }
				onApplicationPause(paused) { Debug.log(`paused ${paused}`); }
			}
			Wall");
		var o = new GameObject("wall");
		JsBehaviour b = JsBehaviour.Create(o, wall), none = JsBehaviour.Create(new GameObject("none"), engine.Run("(class extends JsBehaviour { update() { } })"));
		Equal("components for messages", Hidden(o) + " " + Hidden(none.gameObject), "4 0");
		var ball = new GameObject("ball");
		var hit = new Collision { collider = ball.AddComponent<Collider>(), relativeVelocity = new Vector3(3, 0, 0) };
		var hit2D = new Collision2D { collider = ball.AddComponent<Collider2D>(), relativeVelocity = new Vector2(0, 4) };
		Action all = () =>
		{
			Scene.Send(o, "OnCollisionEnter", hit); Scene.Send(o, "OnCollisionExit", hit); Scene.Send(o, "OnTriggerEnter", hit.collider); Scene.Send(o, "OnTriggerExit", hit.collider);
			Scene.Send(o, "OnCollisionEnter2D", hit2D); Scene.Send(o, "OnCollisionExit2D", hit2D); Scene.Send(o, "OnTriggerEnter2D", hit2D.collider); Scene.Send(o, "OnTriggerExit2D", hit2D.collider);
			Scene.Send(JsGame.Runner.gameObject, "OnApplicationPause", true);
		};
		all();
		Equal("messages", Lines().Split('(')[0], "hit by ball 3 true; ball left false; 2D 4; JsException: TypeError: Cannot read properties of null ");
		all();
		Equal("again", Lines(), "hit by ball 3 true; ball left false; 2D 4; paused true");
		b.enabled = false; all();
		Equal("not enabled: Unity sends what the physics has", Lines(), "hit by ball 3 true; ball left false; 2D 4");
		GameObject p = Scene.Objects.Find(x => x.name == "wall"); Component copy = Copy(p, "JsCollisions"); all(); Scene.Frame();
		Equal("a copy without an owner", Hidden(o) + " " + o.Components.Contains(copy), "4 False"); Lines();
		b.Script = null; all(); Scene.Frame();
		Equal("the script went", Lines() + Hidden(o), "0");
		Scene.Stop();
	}

	// A collision for a script makes no garbage: Unity gives the same Collision object each time (Physics.reuseCollisionCallbacks).
	static void Hits()
	{
		Scene.Play();
		JsBehaviour b = JsBehaviour.Create(new GameObject("wall"), JsGame.Engine.Run("(class extends JsBehaviour { n = 0; onCollisionEnter(c) { if (c.gameObject.compareTag('Untagged')) this.n++; } })"));
		var hit = new Collision { collider = new GameObject("ball").AddComponent<Collider>() };
		var send = (Action<Collision>)Delegate.CreateDelegate(typeof(Action<Collision>), b.Messages, "OnCollisionEnter");
		for (int k = 0; k < 100; k++) send(hit);
		Equal("bytes of a collision", Bytes(() => send(hit)), 0L);
		Equal("hits", b.Instance.Get("n").AsNumber(), 200.0);
		Scene.Stop();
	}

	static void Events()
	{
		Engine engine = Make();
		var button = new Button();
		engine.Global.Set("button", engine.Export(button));
		engine.Run("let n = 0; const off = button.onClick(() => n++), off2 = button.onHit(x => { n += x; });");
		button.onClick.Invoke(); button.hit.Invoke(10);
		Equal("UnityEvent", engine.Run("n").AsNumber(), 11.0);
		engine.Run("off(); off2(); off2();"); button.onClick.Invoke(); button.hit.Invoke(10);
		Equal("UnityEvent let go", engine.Run("n").AsNumber(), 11.0);
		engine.Run("button.onClick(() => { throw new Error('click'); })"); button.onClick.Invoke();
		Equal("an error in it", Lines(), "Error: Error: click (script.js:1:30)");
		engine.Dispose(); button.onClick.Invoke();
		Equal("after Dispose", Lines(), "");
	}

	// Nothing of a frame with 1,000 scripts is garbage. Prints the time and the bytes of a frame.
	static void Many()
	{
		const int Count = 1000;
		Scene.Play();
		Engine engine = JsGame.Engine;
		var button = new Button();
		JsExports.AddTo(engine);
		engine.Global.Set("button", engine.Export(button));
		JsValue type = engine.Run(@"
			class Mover extends JsBehaviour {
				speed = 2; hits = 0; time = 0; p = new Vector3(); t = this.transform;
				constructor() { super(); button.onHit(n => { this.hits += n; }); }
				update(seconds) {
					const p = this.t.getPosition(this.p);
					p.x += this.speed * seconds;
					if (p.x > 10 || p.x < -10) this.speed = -this.speed;
					this.t.position = p;
				}
				fixedUpdate(seconds) { this.time += seconds; this.t.rotate(0, 90 * seconds, 0); }
			}
			Mover");
		var all = new JsBehaviour[Count];

		for (int k = 0; k < Count; k++)
			all[k] = JsBehaviour.Create(new GameObject("mover"), type);

		Action frame = () => { Scene.Frame(); button.hit.Invoke(1); };

		for (int k = 0; k < 200; k++)
			frame();

		Bytes(frame); // Unity's collector counts blocks of 4,096 bytes, and one can still be missing here
		long bytes = Bytes(frame);
		double best = double.MaxValue;

		for (int k = 0; k < 200; k++)
		{
			long start = System.Diagnostics.Stopwatch.GetTimestamp();
			frame();
			best = Math.Min(best, (System.Diagnostics.Stopwatch.GetTimestamp() - start) * 1e3 / System.Diagnostics.Stopwatch.Frequency);
		}

		Console.WriteLine("  1,000 scripts with update, fixedUpdate and an event: " + best.ToString("F3") + " ms and " + bytes + " bytes for a frame");
		Equal("bytes of a frame", bytes, 0L);
		Equal("they ran", all[999].Instance.Get("hits").AsNumber() >= 400 && all[999].Instance.Get("time").AsNumber() > 7 && all[0].transform.position.x != 0, true);
		Scene.Stop();
	}

#if ENABLE_IL2CPP
	[System.Runtime.InteropServices.DllImport("__Internal")] static extern void il2cpp_gc_disable();
	[System.Runtime.InteropServices.DllImport("__Internal")] static extern void il2cpp_gc_enable();

	static long Bytes(Action frame)
	{
		GC.Collect();
		il2cpp_gc_disable();
		long before = GC.GetTotalMemory(false);
		for (int k = 0; k < 100; k++) frame();
		long after = GC.GetTotalMemory(false);
		il2cpp_gc_enable();
		return (after - before) / 100;
	}
#else
	static long Bytes(Action frame)
	{
		long before = GC.GetAllocatedBytesForCurrentThread();
		for (int k = 0; k < 100; k++) frame();
		return (GC.GetAllocatedBytesForCurrentThread() - before) / 100;
	}
#endif

#if UNITY_EDITOR
	// What a second thread gets when it meets the first one, in the editor and in development builds: Engine.Threads.cs.
	static void Threads()
	{
		const string met = "InvalidOperationException: Thread # calls a JavaScript engine while thread # is in it";
		var engine = new Engine(new EngineOptions { ModuleLoader = (name, from) => new JsSource(name, name == "bad.js" ? "throw 1" : "export const a = 1") });
		JsExports.AddTo(engine);
		Func<double, double> twice = engine.Run("n => { const a = [n, n]; return a[0] + a[1]; }").To<Func<double, double>>();
		Action<long> big = engine.Run("n => { }").To<Action<long>>();
		JsValue f = engine.Run("n => n * 2"), waiting = engine.Run("Promise.resolve(1)");
		var button = new Button();
		Func<Action, string> elsewhere = what =>
		{
			string got = null;
			var thread = new System.Threading.Thread(() => got = System.Text.RegularExpressions.Regex.Replace(Thrown(what), "hread [0-9]+", "hread #"));
			thread.Start();
			thread.Join();
			return got;
		};
		var all = new Dictionary<string, Action>
		{
			{ "Run", () => engine.Run("1") }, { "Compile", () => engine.Compile("1") }, { "Import", () => engine.Import("a.js") }, { "Tick", () => engine.Tick(0.1) }, { "Call", () => f.Call(1) }, { "a delegate", () => twice(1) },
			{ "Get", () => engine.Global.Get("a") }, { "Set", () => engine.Global.Set("a", 1) }, { "Export", () => engine.Export(button) }, { "NewObject", () => engine.NewObject() }, { "NewArray", () => engine.NewArray() },
			{ "NewPromise", () => engine.NewPromise() }, { "NewFunction", () => engine.NewFunction("g", c => default(JsValue)) }, { "NewBytes", () => engine.NewBytes(new ArraySegment<byte>(new byte[4])) },
			{ "TryGetResult", () => { JsValue result; waiting.TryGetResult(out result); } }, { "Dispose", () => engine.Dispose() },
		};
		var results = new List<string>();
		engine.Global.Set("meet", engine.NewFunction("meet", c => { foreach (KeyValuePair<string, Action> one in all) results.Add(one.Key + ": " + elsewhere(one.Value)); return default(JsValue); }));

		Equal("the script goes on", engine.Run("let sum = 0; for (let k = 0; k < 3; k++) { const kept = [k, k + 1]; if (k === 1) meet(); sum += kept[0] + kept[1]; } sum").ToString(), "9");
		foreach (string one in results) Equal("a second thread, " + one, one.Contains(met) || one.EndsWith("InvalidOperationException: another thread is using this engine") || one.StartsWith("Dispose: ") && one.EndsWith("the engine is running a script"), true);
		Equal("all were tried", results.Count, all.Count);

		// Whatever happened, the next thread can have it: nothing stays closed.
		foreach (Action wrong in new Action[] { () => engine.Run("throw 1"), () => engine.Run("("), () => big(long.MaxValue), () => engine.Export(new object()), () => engine.Import("bad.js"), () => engine.Reload("a.js"), () => engine.Run("meet.call(null, nothing)") })
			Equal("after an error", Thrown(wrong) != "nothing" && elsewhere(() => Equal("alone", twice(4), 8.0)) == "nothing", true);

		// Two that call as often as they can: each call is right or says what is wrong, and nothing else happens.
		int right = 0, refused = 0, bad = 0;
		var watch = System.Diagnostics.Stopwatch.StartNew();
		Action race = () =>
		{
			for (int k = 1; watch.ElapsedMilliseconds < 400; k++)
				try { System.Threading.Interlocked.Add(ref twice(k) == 2.0 * k ? ref right : ref bad, 1); engine.NewObject(); engine.Run("[1, 2].map(n => n * " + k + ").length"); }
				catch (InvalidOperationException e) { System.Threading.Interlocked.Add(ref e.Message.Contains("while thread") ? ref refused : ref bad, 1); }
				catch (Exception) { System.Threading.Interlocked.Increment(ref bad); }
		};
		var other = new System.Threading.Thread(() => race());
		other.Start();
		race();
		other.Join();
		Equal("two threads at once: " + right + " right, " + refused + " refused, " + bad + " wrong", right > 0 && refused > 0 && bad == 0, true);
		engine.Dispose();
		engine.Dispose();
		Equal("after Dispose", elsewhere(() => engine.NewObject()).Split(':')[0], "ObjectDisposedException");
	}
#endif

	internal static int RunAll()
	{
		Types();
		Forms();
#if UNITY_EDITOR
		Threads();
		Reloads();
#endif
		Behaviours();
		Later();
		Waits();
#if UNITY_EDITOR
		TypedLines();
#endif
		ConsoleInGame();
		OnlyOnce();
		Hint();
		Messages();
		Hits();
		Events();
		Many();
		return s_Bad;
	}
}
