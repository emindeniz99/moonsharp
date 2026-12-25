using System;
using JsEngine;
using UnityEngine;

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
		js("cube.getComponent(Transform) === t && t.getComponent('Transform') === t", "true"); js("cube.getComponent('Nothing')", "Error: getComponent: scripts have no component Nothing. Put [JsExport] at the class, or [assembly: JsExport(typeof(..))] for a class of Unity, and give its JsExports to the engine");
		js("new Transform()", "TypeError: Transform cannot be made by a script"); js("new Time()", "TypeError: Time cannot be made by a script"); js("Object.keys({a: 1}).length + typeof UnityObject.find", "1undefined");
	}

	static int Main()
	{
		Types();
		Console.WriteLine(s_All - s_Bad + " of " + s_All + " passed");
		return s_Bad == 0 ? 0 : 1;
	}
}
