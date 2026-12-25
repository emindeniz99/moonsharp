// The types of Unity for scripts, components of scripts, UnityEvent, and what a frame with 1,000 scripts costs. Program.cs runs them.
using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using JsEngine;
using UnityEngine;
using UnityEngine.Events;

[assembly: JsExport(typeof(UnityAction), typeof(UnityAction<int>))]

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
		js("[Time.deltaTime, Time.frameCount, Input.getAxis('Horizontal'), Input.getKey('space'), Input.getMousePosition(q).y].join()", "0.25,0,0.5,false,20");
		js("Debug.log('hi'); Debug.log(5); Debug.logWarning({a: 1}); Debug.drawLine(p, q, Color.red); 0", "0"); Equal("log", Lines(), "hi; 5; Warning: { a: 1 }; line 10 1");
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
			Equal(code, Lines().Split('|')[0], "InvalidOperationException: " + file + " needs this line: export default class " + (k == 1 ? "Ship" : "MyScript") + " extends JsBehaviour { ");
		}

		Scene.Stop();

		while (k > 0)
			File.Delete("Assets/form" + --k + ".js");
	}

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
		JsGame.Start(make("4", "throw new Error('top');"), done); Scene.Frame();
		Equal("an error at the top: the scripts before go on", told().Replace("\n", "") + JsGame.Scripts.Version, "(JsException: Error: top) | JsException: Error: top (Assets/b.ts:1:7) |  at script () (at Assets/b.ts:1)2");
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

	internal static int RunAll()
	{
		Types();
		Forms();
		Behaviours();
		Later();
		Hint();
		Messages();
		Hits();
		Events();
		Many();
		return s_Bad;
	}
}
