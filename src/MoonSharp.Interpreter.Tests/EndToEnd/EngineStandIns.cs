#if !UNITY_5_3_OR_NEWER
// Stand-ins with the names and signatures of the engines' classes.
namespace UnityEngine
{
	public class Object
	{
		public string name { get; set; }
		public int GetInstanceID() { return 7; }
		public static int Destroyed;
		public static void Destroy(Object o) { Destroyed++; }
		public static Object Instantiate(Object o) { return o; }
		public static bool operator true(Object o) { return o != null; }
		public static bool operator false(Object o) { return o == null; }
		public static string operator +(Object o, string s) { return o.name + s; }
	}

	public class Component : Object
	{
		public string tag { get { return "Player"; } }
		public Component transform { get { return this; } }
		public Component GetComponent(string type) { return this; }
		public bool CompareTag(string tag) { return tag == this.tag; }
		public void SendMessage(string method) { Call(method); }
		public void SendMessage(string method, object value) { Call(method); }
		public void SendMessageUpwards(string method) { Call(method); }
		public void BroadcastMessage(string method) { Call(method); }

		protected void Call(string method)
		{
			System.Reflection.MethodInfo found = null;

			// Private methods too, also those of base classes, as Unity does.
			for (System.Type t = GetType(); t != null && found == null; t = t.BaseType)
				found = t.GetMethod(method, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);

			found.Invoke(this, null);
		}
	}

	public sealed class GameObject : Object
	{
		public string Sent = "";
		public void SendMessage(string method) { Sent += method; }
		public void SendMessage(string method, object value) { Sent += method + value; }
		public void SendMessageUpwards(string method) { Sent += method; }
		public void BroadcastMessage(string method) { Sent += method; }
		public Component GetComponent(string type) { return null; }
		public static GameObject Find(string name) { return new GameObject { name = name }; }
	}

	// The assembly shows two of its members.
	public class Animator : Component
	{
		public int Secrets;
		private void Secret() { Secrets++; }
	}

	public class MonoBehaviour : Component
	{
		public bool enabled { get; set; }
		public static int print;
		public static int Count { get; set; }
		public static event System.Action Loaded { add { } remove { } }
		public string Stopped = "";
		public void Invoke(string method, float time) { Call(method); }
		public void InvokeRepeating(string method, float time, float rate) { Call(method); }
		public void CancelInvoke() { Stopped += "all "; }
		public void CancelInvoke(string method) { Stopped += method + " "; }
		public string StartCoroutine(System.Collections.IEnumerator routine) { return "started"; }
		public string StartCoroutine(string method) { Call(method); return "by name"; }
		public string StartCoroutine(string method, object value) { Call(method); return "by name"; }
		public void StopCoroutine(string method) { Stopped += method + " "; }
	}
}

namespace UnityEngine.Events
{
	public class UnityEvent<T>
	{
		public T Last;
		public void Invoke(T value) { Last = value; }
	}
}

namespace Godot
{
	public class GodotObject
	{
		public string Called = "";
		public void Call(string method, params object[] args) { Called += method; }
		public void Set(string property, object value) { Called += property; }
		public string GetClass() { return "Node"; }
		public void Connect(string signal, GodotObject target, string method) { Called += method; }
		public static bool IsInstanceValid(GodotObject o) { return o != null; }
	}

	public class StringName
	{
		public static implicit operator StringName(string s) { return new StringName(); }
	}

	public class Node : GodotObject
	{
		public void RpcId(long peer, string method, params object[] args) { Called += method; }
		public void Rpc(in StringName method) { Called += "rpc"; }
		public void PropagateCall(StringName method) { Called += "propagate"; }
		public SceneTree GetTree() { return new SceneTree(); }
		public Tween CreateTween() { return new Tween(); }
		public MultiplayerApi Multiplayer { get { return new MultiplayerApi(); } }
	}

	public class Tween : GodotObject
	{
		public static int Reached;
		public string TweenProperty(GodotObject o, string property, object value, double duration) { Reached++; return property; }
		public string TweenInterval(double time) { return "waits"; }
	}

	public class MultiplayerApi : GodotObject
	{
		public string Rpc(int peer, GodotObject o, StringName method) { Tween.Reached++; return "rpc"; }
		public int GetUniqueId() { return 1; }
	}

	public static class ClassDB
	{
		public static string ClassCallStatic(StringName type, StringName method) { Tween.Reached++; return "called"; }
		public static bool ClassExists(string type) { return true; }
	}

	public class SceneTree : GodotObject
	{
		public static int Calls;
		public void CallGroup(string group, string method) { Calls++; }
		public int GetNodeCount() { return 5; }
	}

	// Godot 3
	public class Object
	{
		public string Called = "";
		public void Call(string method, params object[] args) { Called += method; }
		public void Connect(string signal, Object target, string method) { Called += method; }
	}
}

namespace UnityEngineering
{
	public class Component
	{
		public static int Answer() { return 42; }
		public string SendMessage(string text) { return "sent " + text; }
	}
}
#endif
