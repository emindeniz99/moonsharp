using System;
using System.Collections.Generic;
using System.Reflection;
using JsEngine;
using JsEngine.Unity;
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
	static int s_Bad, s_All;

	static void Equal(string what, object got, object wanted)
	{
		s_All++;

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
		js("t.rotate(0, 90, 0); t.eulerAngles.y", "90"); js("cube.name + cube.tag + cube.compareTag('Player') + cube.getComponent('Transform').childCount", "cubeUntaggedfalse0");
		js("const child = new GameObject('child'); child.transform.setParent(t); [t.childCount, t.getChild(0).gameObject === child, t.find('child') === child.transform, child.transform.parent === t].join()", "1,true,true,true");
		js("child.transform.setParent(null); child.transform.parent", "null"); js("const copy = UnityObject.instantiate(cube, p, Quaternion.identity); copy.name + copy.transform.position.x", "cube(Clone)10");
		js("[Time.deltaTime, Time.frameCount, Input.getAxis('Horizontal'), Input.getKey('space'), Input.getMousePosition(q).y].join()", "0.25,0,0.5,false,20");
		js("Debug.log('hi'); Debug.log(5); Debug.logWarning({a: 1}); Debug.drawLine(p, q, Color.red); 0", "0"); Equal("log", Lines(), "log hi; log 5; warning { a: 1 }; line 10 1");
		js("[Debug.isAlive(child), UnityObject.destroy(child), Debug.isAlive(child), Debug.isAlive(null)].join()", "true,,false,false"); js("child.name", "Error: The object of type 'GameObject' has been destroyed but you are still trying to access it.");
		js("new Transform()", "TypeError: Transform cannot be made by a script"); js("new Time()", "TypeError: Time cannot be made by a script"); js("Object.keys({a: 1}).length + typeof UnityObject.find", "1undefined");
	}

	// What Unity does by name.
	static readonly Dictionary<string, Action<MonoBehaviour>> s_Messages = new Dictionary<string, Action<MonoBehaviour>>();

	static void Send(MonoBehaviour to, string message)
	{
		Action<MonoBehaviour> call;
		string key = message;

		if (to is JsLoop)
			key = message == "Update" ? "Loop.Update" : message == "FixedUpdate" ? "Loop.FixedUpdate" : message == "LateUpdate" ? "Loop.LateUpdate" : "Loop." + message;

		if (!s_Messages.TryGetValue(key, out call))
		{
			MethodInfo m = to.GetType().GetMethod(message, BindingFlags.Instance | BindingFlags.NonPublic);

			if (m != null && to is JsLoop)
			{
				var typed = (Action<JsLoop>)Delegate.CreateDelegate(typeof(Action<JsLoop>), m);
				call = b => typed((JsLoop)b);
			}
			else if (m != null)
			{
				var typed = (Action<JsBehaviour>)Delegate.CreateDelegate(typeof(Action<JsBehaviour>), m);
				call = b => typed((JsBehaviour)b);
			}

			s_Messages[key] = call;
		}

		if (call != null)
			call(to);
	}

	static void Frame()
	{
		MonoBehaviour.Frame("FixedUpdate");
		MonoBehaviour.Frame("Update");
		MonoBehaviour.Frame("LateUpdate");
	}

	static void Behaviours()
	{
		Engine engine = Make();
		JsLoop loop = JsLoop.Create(engine);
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
			class NoMethods extends JsBehaviour { }
			class Quits extends JsBehaviour { update() { UnityObject.destroy(this.gameObject); made.push('quits'); } }
			let made = [];");
		var o = new GameObject("a");
		JsBehaviour b = loop.Add(o, engine.Run("Life"));
		Equal("made", Lines(), "log made atrue; log on");
		Frame();
		Equal("first frame", Lines(), "log fixed 0.02; log start; log update 0.25; log late true");
		b.enabled = false; Frame(); b.enabled = true; Frame();
		Equal("off and on", Lines(), "log off; log on; log fixed 0.02; log update 0.25; log late true");
		b.enabled = false; b.enabled = true; Frame();
		Equal("off and on in one frame", Lines(), "log off; log on; log fixed 0.02; log update 0.25; log late true");
		b.Script.To<Action<float>>("shout")(3);
		Equal("a method of one's own", Lines() + ReferenceEquals(o.GetComponent("JsBehaviour"), b) + engine.Export(b).Equals(b.Script), "log shout 3TrueTrue");
		UnityEngine.Object.Destroy(o); Frame();
		Equal("destroyed", Lines(), "log off; log destroyed");

		loop.Add(new GameObject("bad"), engine.Run("Bad")); loop.Add(new GameObject("none"), engine.Run("NoMethods"));
		JsBehaviour after = loop.Add(new GameObject("after"), engine.Run("(class extends JsBehaviour { update() { Debug.log('after'); } })"));
		Frame();
		string error = Lines();
		Equal("an error", error.StartsWith("error TypeError: Cannot read properties of null (reading 'x') (script.js:") && error.EndsWith("; log after"), true);
		Frame();
		Equal("once", Lines(), "log after");
		after.enabled = false;

		engine.Global.Set("add", engine.NewFunction("add", a => loop.Add(a[0].To<GameObject>(), engine.Run("Maker")).Script));
		loop.Add(new GameObject("m"), engine.Run("Maker"));
		loop.Add(new GameObject("q"), engine.Run("Quits"));
		for (int k = 0; k < 4; k++) Frame();
		Equal("made and destroyed in update", engine.Run("made.join()") + Lines(), "m,quits,m1");

		// by the name in the Inspector
		var field = typeof(JsBehaviour).GetField("scriptClass", BindingFlags.Instance | BindingFlags.NonPublic);
		Action<string> byName = name => { MonoBehaviour.Creating = c => { if (c is JsBehaviour) field.SetValue(c, name); }; new GameObject("n").AddComponent<JsBehaviour>(); MonoBehaviour.Creating = null; };
		byName("Life"); Frame();
		Equal("by its name", Lines(), "log made ntrue; log on; log fixed 0.02; log start; log update 0.25; log late true");
		byName("Missing"); Equal("no such class", Lines(), "error The script class Missing: ReferenceError: Missing is not defined (script.js:1:1)");
		byName("made"); Equal("no class", Lines().StartsWith("error The script class made: the value is ["), true);
		byName("Vector3"); Equal("another class", Lines(), "error The script class Vector3: Error: the class extends Vector3, which JsEngine.Unity.JsBehaviour is not");

		// a promise and a timer go on in the frame
		engine.Run("(async () => { await null; Debug.log('later'); setTimeout(() => Debug.log('timer'), 400); })()");
		foreach (MonoBehaviour one in MonoBehaviour.All.ToArray()) if (!(one is JsLoop)) one.enabled = false;
		Lines(); Frame(); Equal("tick", Lines(), "log later"); Frame(); Equal("tick", Lines(), ""); Frame(); Equal("tick", Lines(), "log timer");

		UnityEngine.Object.Destroy(loop.gameObject);
		foreach (MonoBehaviour one in MonoBehaviour.All.ToArray()) UnityEngine.Object.Destroy(one.gameObject);
		Equal("the end", Lines() + (JsLoop.Main == null), "True");
		byName("Life"); Equal("no loop", Lines(), "error There is no JsLoop yet for the script class Life: call JsLoop.Create before this object is there");
		MonoBehaviour.All.Clear();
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
		Equal("an error in it", Lines(), "error Error: click (script.js:1:30)");
		engine.Dispose(); button.onClick.Invoke();
		Equal("after Dispose", Lines(), "");
	}

	// Nothing of a frame with 1,000 scripts is garbage. Prints the time and the bytes of a frame.
	static void Many()
	{
		const int Count = 1000;
		Engine engine = Make();
		JsLoop loop = JsLoop.Create(engine);
		var button = new Button();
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
			all[k] = loop.Add(new GameObject("mover"), type);

		Action frame = () => { MonoBehaviour.Frame("FixedUpdate"); MonoBehaviour.Frame("Update"); button.hit.Invoke(1); };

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
		Equal("they ran", all[999].Script.Get("hits").AsNumber() >= 400 && all[999].Script.Get("time").AsNumber() > 7 && all[0].transform.position.x != 0, true);
		UnityEngine.Object.Destroy(loop.gameObject);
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

	static int Main()
	{
		MonoBehaviour.Send = Send;
		Types();
		Behaviours();
		Events();
		Many();
		Console.WriteLine(s_All - s_Bad + " of " + s_All + " passed");
		return s_Bad == 0 ? 0 : 1;
	}
}
