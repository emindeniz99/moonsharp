using System;
using UnityEngine;

// What a game's scripts call often, and no more: each member costs about 200 bytes in the game. Export the rest of a type that you need in your own assembly.
[assembly: JsEngine.JsExport(typeof(Vector2), Only = new[]
{
	nameof(Vector2.magnitude), nameof(Vector2.sqrMagnitude), nameof(Vector2.normalized), nameof(Vector2.zero), nameof(Vector2.one), nameof(Vector2.up), nameof(Vector2.right),
	nameof(Vector2.Distance), nameof(Vector2.Dot), nameof(Vector2.Angle), nameof(Vector2.Lerp), nameof(Vector2.MoveTowards), "op_Addition", "op_Subtraction", "op_Multiply", "op_Division"
})]
[assembly: JsEngine.JsExport(typeof(Vector3), Only = new[]
{
	nameof(Vector3.magnitude), nameof(Vector3.sqrMagnitude), nameof(Vector3.normalized), nameof(Vector3.zero), nameof(Vector3.one), nameof(Vector3.up), nameof(Vector3.down), nameof(Vector3.left),
	nameof(Vector3.right), nameof(Vector3.forward), nameof(Vector3.back), nameof(Vector3.Distance), nameof(Vector3.Dot), nameof(Vector3.Cross), nameof(Vector3.Angle), nameof(Vector3.Lerp),
	nameof(Vector3.MoveTowards), "op_Addition", "op_Subtraction", "op_Multiply", "op_Division"
})]
[assembly: JsEngine.JsExport(typeof(Quaternion), Only = new[]
{
	nameof(Quaternion.identity), nameof(Quaternion.eulerAngles), nameof(Quaternion.Euler), nameof(Quaternion.AngleAxis), nameof(Quaternion.LookRotation), nameof(Quaternion.Slerp),
	nameof(Quaternion.RotateTowards), nameof(Quaternion.Angle), nameof(Quaternion.Inverse), "op_Multiply"
})]
[assembly: JsEngine.JsExport(typeof(Color), Only = new[]
{
	nameof(Color.white), nameof(Color.black), nameof(Color.red), nameof(Color.green), nameof(Color.blue), nameof(Color.yellow), nameof(Color.gray), nameof(Color.clear), nameof(Color.Lerp)
})]
[assembly: JsEngine.JsExport(typeof(UnityEngine.Object), Name = "UnityObject", Only = new[]
{
	nameof(UnityEngine.Object.name), nameof(UnityEngine.Object.Destroy), nameof(UnityEngine.Object.Instantiate), nameof(UnityEngine.Object.DontDestroyOnLoad)
})]
[assembly: JsEngine.JsExport(typeof(GameObject), Only = new[]
{
	nameof(GameObject.transform), nameof(GameObject.activeSelf), nameof(GameObject.SetActive), nameof(GameObject.tag), nameof(GameObject.CompareTag), nameof(GameObject.layer),
	nameof(GameObject.Find)
})]
[assembly: JsEngine.JsExport(typeof(Component), Only = new[]
{
	nameof(Component.transform), nameof(Component.gameObject), nameof(Component.tag), nameof(Component.CompareTag)
})]
[assembly: JsEngine.JsExport(typeof(Behaviour), Only = new[] { nameof(Behaviour.enabled), nameof(Behaviour.isActiveAndEnabled) })]
[assembly: JsEngine.JsExport(typeof(Transform), Only = new[]
{
	nameof(Transform.position), nameof(Transform.localPosition), nameof(Transform.rotation), nameof(Transform.localRotation), nameof(Transform.eulerAngles), nameof(Transform.localScale),
	nameof(Transform.forward), nameof(Transform.right), nameof(Transform.up), nameof(Transform.parent), nameof(Transform.childCount), nameof(Transform.GetChild), nameof(Transform.Find),
	nameof(Transform.SetParent), nameof(Transform.Translate), nameof(Transform.Rotate), nameof(Transform.LookAt), nameof(Transform.SetPositionAndRotation), nameof(Transform.TransformPoint),
	nameof(Transform.InverseTransformPoint)
})]
[assembly: JsEngine.JsExport(typeof(Space))]
[assembly: JsEngine.JsExport(typeof(Time), Only = new[]
{
	nameof(Time.deltaTime), nameof(Time.unscaledDeltaTime), nameof(Time.fixedDeltaTime), nameof(Time.time), nameof(Time.timeScale), nameof(Time.frameCount)
})]
[assembly: JsEngine.JsExport(typeof(Input), Only = new[]
{
	nameof(Input.GetAxis), nameof(Input.GetAxisRaw), nameof(Input.GetButton), nameof(Input.GetButtonDown), nameof(Input.GetButtonUp), nameof(Input.GetKey), nameof(Input.GetKeyDown), nameof(Input.GetKeyUp),
	nameof(Input.GetMouseButton), nameof(Input.GetMouseButtonDown), nameof(Input.GetMouseButtonUp), nameof(Input.mousePosition)
})]

namespace JsEngine
{
	/// <summary>Vector3, Transform, GameObject, Time, Input, Debug and the like for scripts. JsGame gives them to its engine by itself.</summary>
	public static class UnityTypes
	{
		/// <summary>Gives them to the scripts of an engine. Once for each engine, before its first script.</summary>
		public static void AddTo(Engine engine)
		{
			JsExports.AddTo(engine);
			JsValue f = engine.NewFunction("getComponent", GetComponent);

			foreach (string name in new[] { "Component", "GameObject" })
				engine.Global.Get(name).Get("prototype").Set("getComponent", f);
		}

		// By the name that scripts have for the class, or by the class itself. Unity's own way by a text knows only the names of C#, and with two classes of one name it finds
		// something else in a player than in the editor.
		static JsValue GetComponent(JsArguments arguments)
		{
			UnityEngine.Object from = arguments.This.To<UnityEngine.Object>();
			var o = from as GameObject;
			Type type = arguments.Engine.Registry.TypeOf(arguments[0]);

			if (type == null || !typeof(Component).IsAssignableFrom(type))
				throw new ArgumentException("getComponent: scripts have no component " + (arguments[0].Type == JsType.String ? arguments[0].AsString() : "like this")
					+ ". Put [JsExport] at the class, or [assembly: JsExport(typeof(..))] for a class of Unity, and give its JsExports to the engine");

			Component found = o != null ? o.GetComponent(type) : ((Component)from).GetComponent(type);
			return found == null ? JsValue.Null : arguments.Engine.Export(found); // == of Unity: one that was destroyed is not there
		}
	}

	[JsExport, JsName("Debug")]
	static class ScriptDebug
	{
		public static void Log(JsValue message) { UnityEngine.Debug.Log(message.ToString()); }
		public static void LogWarning(JsValue message) { UnityEngine.Debug.LogWarning(message.ToString()); }
		public static void LogError(JsValue message) { UnityEngine.Debug.LogError(message.ToString()); }
		public static void DrawLine(Vector3 start, Vector3 end, Color color, float duration = 0) { UnityEngine.Debug.DrawLine(start, end, color, duration); }

		/// <summary>Whether Unity still has the object: a script does not see that it was destroyed.</summary>
		public static bool IsAlive(UnityEngine.Object o) { return o != null; }
	}
}
