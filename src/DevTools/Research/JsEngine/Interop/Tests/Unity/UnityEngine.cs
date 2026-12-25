// The parts of UnityEngine that Unity/Types exports, written from the scripting API of 6000.0, so that its scripts run without Unity. Enough of the arithmetic for the tests.
using System;
using System.Collections.Generic;

namespace UnityEngine
{
	public class Object
	{
		bool m_IsDestroyed;
		string m_Name = "";
		public string name { get { return Alive.m_Name; } set { Alive.m_Name = value; } }
		public static implicit operator bool(Object o) { return o != null; }
		public static bool operator ==(Object a, Object b) { return ReferenceEquals(a, b) || ReferenceEquals(a, null) && b.m_IsDestroyed || ReferenceEquals(b, null) && a.m_IsDestroyed; }
		public static bool operator !=(Object a, Object b) { return !(a == b); }
		public override bool Equals(object o) { return ReferenceEquals(this, o); }
		public override int GetHashCode() { return System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(this); }
		protected Object Alive { get { return m_IsDestroyed ? throw new Exception("The object of type '" + GetType().Name + "' has been destroyed but you are still trying to access it.") : this; } }
		public static void Destroy(Object obj) { Destroy(obj, 0); }

		public static void Destroy(Object obj, float t)
		{
			if (obj is GameObject o)
				foreach (MonoBehaviour c in o.Behaviours.ToArray())
					Destroy(c);
			else if (obj is MonoBehaviour b)
				b.End();

			obj.m_IsDestroyed = true;
		}

		public static Object Instantiate(Object original) { return new GameObject(original.name + "(Clone)"); }
		public static Object Instantiate(Object original, Vector3 position, Quaternion rotation) { var o = new GameObject(original.name + "(Clone)"); o.transform.position = position; return o; }
		public static void DontDestroyOnLoad(Object target) { }
	}

	public class GameObject : Object
	{
		internal readonly List<MonoBehaviour> Behaviours = new List<MonoBehaviour>();
		readonly Transform m_Transform = new Transform();
		public GameObject() { m_Transform.gameObject = this; }
		public GameObject(string name) : this() { this.name = name; }
		public Transform transform { get { return m_Transform; } }
		public bool activeSelf { get; private set; } = true;
		public void SetActive(bool value) { activeSelf = value; }
		public string tag { get; set; } = "Untagged";
		public bool CompareTag(string tag) { return this.tag == tag; }
		public int layer { get; set; }
		public static GameObject Find(string name) { return null; }
		public T AddComponent<T>() where T : MonoBehaviour, new() { var c = new T { gameObject = this }; Behaviours.Add(c); c.Begin(); return c; }
		public Component GetComponent(Type type) { return type == typeof(Transform) ? (Component)transform : Behaviours.Find(b => type.IsInstanceOfType(b)); }
		public Component GetComponent(string type) { return type == "Transform" ? (Component)transform : Behaviours.Find(b => b.GetType().Name == type); }
	}

	public class Component : Object
	{
		public GameObject gameObject { get; internal set; }
		public Transform transform { get { return ((Component)Alive).gameObject.transform; } }
		public string tag { get { return gameObject.tag; } set { gameObject.tag = value; } }
		public bool CompareTag(string tag) { return gameObject.CompareTag(tag); }
		public Component GetComponent(string type) { return gameObject.GetComponent(type); }
		public Component GetComponent(Type type) { return gameObject.GetComponent(type); }
	}

	public class Transform : Component
	{
		readonly List<Transform> m_Children = new List<Transform>();
		Transform m_Parent;
		public Vector3 position { get; set; }
		public Vector3 localPosition { get { return position; } set { position = value; } }
		public Quaternion rotation { get; set; } = Quaternion.identity;
		public Quaternion localRotation { get { return rotation; } set { rotation = value; } }
		public Vector3 eulerAngles { get { return rotation.eulerAngles; } set { rotation = Quaternion.Euler(value); } }
		public Vector3 localScale { get; set; } = Vector3.one;
		public Vector3 forward { get { return Vector3.forward; } set { } }
		public Vector3 right { get { return Vector3.right; } set { } }
		public Vector3 up { get { return Vector3.up; } set { } }
		public Transform parent { get { return m_Parent; } set { SetParent(value); } }
		public int childCount { get { return m_Children.Count; } }
		public Transform GetChild(int index) { return m_Children[index]; }
		public Transform Find(string n) { return m_Children.Find(c => c.gameObject.name == n); }
		public void SetParent(Transform p) { if (m_Parent != null) m_Parent.m_Children.Remove(this); m_Parent = p; if (p != null) p.m_Children.Add(this); }
		public void Translate(Vector3 translation) { position += translation; }
		public void Translate(Vector3 translation, Space relativeTo) { position += translation; }
		public void Translate(float x, float y, float z) { position += new Vector3(x, y, z); }
		public void Rotate(Vector3 eulers) { eulerAngles += eulers; }
		public void Rotate(float xAngle, float yAngle, float zAngle) { eulerAngles += new Vector3(xAngle, yAngle, zAngle); }
		public void LookAt(Transform target) { }
		public void LookAt(Vector3 worldPosition) { }
		public void SetPositionAndRotation(Vector3 position, Quaternion rotation) { this.position = position; this.rotation = rotation; }
		public Vector3 TransformPoint(Vector3 position) { return this.position + position; }
		public Vector3 InverseTransformPoint(Vector3 position) { return position - this.position; }
	}

	public class Behaviour : Component
	{
		bool m_IsEnabled = true;

		public bool enabled
		{
			get { return m_IsEnabled; }
			set
			{
				if (m_IsEnabled == value)
					return;

				m_IsEnabled = value;
				((MonoBehaviour)this).Say(value ? "OnEnable" : "OnDisable");
			}
		}

		public bool isActiveAndEnabled { get { return m_IsEnabled && gameObject.activeSelf; } }
	}

	// Unity calls the methods by name; here a list of them does, so that it works as IL2CPP code and shows what each frame costs.
	public class MonoBehaviour : Behaviour
	{
		public static readonly List<MonoBehaviour> All = new List<MonoBehaviour>();
		bool m_HasStarted;
		internal void Begin() { All.Add(this); Say("Awake"); if (enabled) Say("OnEnable"); }
		internal void End() { All.Remove(this); if (enabled) Say("OnDisable"); Say("OnDestroy"); }
		// Messages.cs of the tests knows the methods of each class.
		public static Action<MonoBehaviour, string> Send = (b, message) => { };
		internal void Say(string message) { Send(this, message); }

		public static void Frame(string message)
		{
			for (int k = 0; k < All.Count; k++)
				if (All[k].isActiveAndEnabled && !All[k].m_HasStarted)
				{
					All[k].m_HasStarted = true;
					All[k].Say("Start");
				}

			for (int k = 0; k < All.Count; k++)
				if (All[k].isActiveAndEnabled)
					All[k].Say(message);
		}
	}

	public class TextAsset : Object
	{
		public TextAsset(string text) { this.text = text; }
		public string text { get; }
	}

	public static class Debug
	{
		public static readonly List<string> Lines = new List<string>();
		public static void Log(object message) { Lines.Add("log " + message); }
		public static void LogWarning(object message) { Lines.Add("warning " + message); }
		public static void LogError(object message) { Lines.Add("error " + message); }
		public static void LogException(Exception e, Object context = null) { Lines.Add("exception " + e.Message); }
		public static void DrawLine(Vector3 start, Vector3 end, Color color, float duration) { Lines.Add("line " + end.x + " " + color.r); }
	}

	[AttributeUsage(AttributeTargets.All)] public class SerializeField : Attribute { }
	[AttributeUsage(AttributeTargets.All)] public class TooltipAttribute : Attribute { public TooltipAttribute(string text) { } }
	[AttributeUsage(AttributeTargets.All)] public class DefaultExecutionOrder : Attribute { public DefaultExecutionOrder(int order) { } }
	[AttributeUsage(AttributeTargets.All)] public class AddComponentMenu : Attribute { public AddComponentMenu(string name) { } }
	[AttributeUsage(AttributeTargets.All)] public class DisallowMultipleComponent : Attribute { }
}
