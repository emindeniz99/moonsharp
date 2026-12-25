// The types of Unity for scripts, components of scripts, UnityEvent, and what a frame with 1,000 scripts costs. Program.cs runs them.
using System;
using System.Collections.Generic;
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
			class Plain { constructor(self) { this.self = self; } start() { Debug.log('plain ' + this.self.transform.position.x); } }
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
		Equal("a class that extends nothing", Lines(), "plain 0");
		JsBehaviour.Create(new GameObject("n"), engine.Run("made"));
		Equal("no class", Lines().Split('|')[0], "InvalidOperationException: the script has no `export default class` ");

		// a promise and a timer go on in the frame
		engine.Run("(async () => { await null; Debug.log('later'); setTimeout(() => Debug.log('timer'), 400); })()");
		Scene.Frame(); Equal("tick", Lines(), "later"); Scene.Frame(); Equal("tick", Lines(), ""); Scene.Frame(); Equal("tick", Lines(), "timer");
		Scene.Stop();
		Equal("the end", Lines() + JsGame.Behaviours.Count, "0");
	}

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

	static void Messages()
	{
		Scene.Play();
		Engine engine = JsGame.Engine;
		JsExports.AddTo(engine);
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
		var copy = o.AddComponent<JsCollisions>(); all(); Scene.Frame(); // as Instantiate would leave it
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
#if !UNITY_6000_0_OR_NEWER
		return 0; // Check.Bytes of Tests/Api says why
#endif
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
		Behaviours();
		Hint();
		Messages();
		Hits();
		Events();
		Many();
		return s_Bad;
	}
}
