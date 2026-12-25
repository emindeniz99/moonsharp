// The parts of UnityEngine that Unity/Types exports, written from the scripting API of 6000.0, so that its scripts run without Unity. Enough of the arithmetic for the tests.
using System;
using System.Collections.Generic;

namespace UnityEngine
{
	public struct Vector2
	{
		public float x, y;
		public Vector2(float x, float y) { this.x = x; this.y = y; }
		public float magnitude { get { return (float)Math.Sqrt(sqrMagnitude); } }
		public float sqrMagnitude { get { return x * x + y * y; } }
		public Vector2 normalized { get { return this / magnitude; } }
		public static Vector2 zero { get { return new Vector2(0, 0); } }
		public static Vector2 one { get { return new Vector2(1, 1); } }
		public static Vector2 up { get { return new Vector2(0, 1); } }
		public static Vector2 right { get { return new Vector2(1, 0); } }
		public static float Distance(Vector2 a, Vector2 b) { return (a - b).magnitude; }
		public static float Dot(Vector2 lhs, Vector2 rhs) { return lhs.x * rhs.x + lhs.y * rhs.y; }
		public static float Angle(Vector2 from, Vector2 to) { return 0; }
		public static Vector2 Lerp(Vector2 a, Vector2 b, float t) { return a + (b - a) * t; }
		public static Vector2 MoveTowards(Vector2 current, Vector2 target, float maxDistanceDelta) { return target; }
		public static Vector2 operator +(Vector2 a, Vector2 b) { return new Vector2(a.x + b.x, a.y + b.y); }
		public static Vector2 operator -(Vector2 a, Vector2 b) { return new Vector2(a.x - b.x, a.y - b.y); }
		public static Vector2 operator *(Vector2 a, float d) { return new Vector2(a.x * d, a.y * d); }
		public static Vector2 operator /(Vector2 a, float d) { return new Vector2(a.x / d, a.y / d); }
	}

	public struct Vector3
	{
		public float x, y, z;
		public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
		public float magnitude { get { return (float)Math.Sqrt(sqrMagnitude); } }
		public float sqrMagnitude { get { return x * x + y * y + z * z; } }
		public Vector3 normalized { get { return this / magnitude; } }
		public static Vector3 zero { get { return new Vector3(0, 0, 0); } }
		public static Vector3 one { get { return new Vector3(1, 1, 1); } }
		public static Vector3 up { get { return new Vector3(0, 1, 0); } }
		public static Vector3 down { get { return new Vector3(0, -1, 0); } }
		public static Vector3 left { get { return new Vector3(-1, 0, 0); } }
		public static Vector3 right { get { return new Vector3(1, 0, 0); } }
		public static Vector3 forward { get { return new Vector3(0, 0, 1); } }
		public static Vector3 back { get { return new Vector3(0, 0, -1); } }
		public static float Distance(Vector3 a, Vector3 b) { return (a - b).magnitude; }
		public static float Dot(Vector3 lhs, Vector3 rhs) { return lhs.x * rhs.x + lhs.y * rhs.y + lhs.z * rhs.z; }
		public static Vector3 Cross(Vector3 a, Vector3 b) { return new Vector3(a.y * b.z - a.z * b.y, a.z * b.x - a.x * b.z, a.x * b.y - a.y * b.x); }
		public static float Angle(Vector3 from, Vector3 to) { return 0; }
		public static Vector3 Lerp(Vector3 a, Vector3 b, float t) { return a + (b - a) * t; }
		public static Vector3 MoveTowards(Vector3 current, Vector3 target, float maxDistanceDelta) { return target; }
		public static Vector3 operator +(Vector3 a, Vector3 b) { return new Vector3(a.x + b.x, a.y + b.y, a.z + b.z); }
		public static Vector3 operator -(Vector3 a, Vector3 b) { return new Vector3(a.x - b.x, a.y - b.y, a.z - b.z); }
		public static Vector3 operator *(Vector3 a, float d) { return new Vector3(a.x * d, a.y * d, a.z * d); }
		public static Vector3 operator *(float d, Vector3 a) { return a * d; }
		public static Vector3 operator /(Vector3 a, float d) { return new Vector3(a.x / d, a.y / d, a.z / d); }
	}

	public struct Quaternion
	{
		public float x, y, z, w;
		public Quaternion(float x, float y, float z, float w) { this.x = x; this.y = y; this.z = z; this.w = w; }
		public static Quaternion identity { get { return new Quaternion(0, 0, 0, 1); } }
		public Vector3 eulerAngles { get { return new Vector3(x, y, z); } set { x = value.x; y = value.y; z = value.z; } }
		public static Quaternion Euler(float x, float y, float z) { return new Quaternion(x, y, z, 1); }
		public static Quaternion Euler(Vector3 euler) { return Euler(euler.x, euler.y, euler.z); }
		public static Quaternion AngleAxis(float angle, Vector3 axis) { return Euler(axis * angle); }
		public static Quaternion LookRotation(Vector3 forward) { return new Quaternion(forward.x, forward.y, forward.z, 2); }
		public static Quaternion LookRotation(Vector3 forward, Vector3 upwards) { return new Quaternion(forward.x, forward.y, forward.z, 3); }
		public static Quaternion Slerp(Quaternion a, Quaternion b, float t) { return b; }
		public static Quaternion RotateTowards(Quaternion from, Quaternion to, float maxDegreesDelta) { return to; }
		public static float Angle(Quaternion a, Quaternion b) { return 0; }
		public static Quaternion Inverse(Quaternion rotation) { return rotation; }
		public static Quaternion operator *(Quaternion a, Quaternion b) { return b; }
		public static Vector3 operator *(Quaternion rotation, Vector3 point) { return point; }
	}

	public struct Color
	{
		public float r, g, b, a;
		public Color(float r, float g, float b, float a) { this.r = r; this.g = g; this.b = b; this.a = a; }
		public Color(float r, float g, float b) : this(r, g, b, 1) { }
		public static Color white { get { return new Color(1, 1, 1); } }
		public static Color black { get { return new Color(0, 0, 0); } }
		public static Color red { get { return new Color(1, 0, 0); } }
		public static Color green { get { return new Color(0, 1, 0); } }
		public static Color blue { get { return new Color(0, 0, 1); } }
		public static Color yellow { get { return new Color(1, 1, 0); } }
		public static Color gray { get { return new Color(0.5f, 0.5f, 0.5f); } }
		public static Color clear { get { return new Color(0, 0, 0, 0); } }
		public static Color Lerp(Color a, Color b, float t) { return b; }
	}

	public enum Space { World, Self }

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
		public Component GetComponent(string type) { return type == "Transform" ? (Component)transform : Behaviours.Find(b => b.GetType().Name == type); }
	}

	public class Component : Object
	{
		public GameObject gameObject { get; internal set; }
		public Transform transform { get { return ((Component)Alive).gameObject.transform; } }
		public string tag { get { return gameObject.tag; } set { gameObject.tag = value; } }
		public bool CompareTag(string tag) { return gameObject.CompareTag(tag); }
		public Component GetComponent(string type) { return gameObject.GetComponent(type); }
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
		public static Action<MonoBehaviour> Creating; // sets what the Inspector would
		bool m_HasStarted;
		internal void Begin() { if (Creating != null) Creating(this); All.Add(this); Say("Awake"); if (enabled) Say("OnEnable"); }
		internal void End() { All.Remove(this); if (enabled) Say("OnDisable"); Say("OnDestroy"); }
		// The tests know the methods of each class.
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

	namespace Events
	{
		public delegate void UnityAction();
		public delegate void UnityAction<T0>(T0 arg0);
		public abstract class UnityEventBase { }

		public class UnityEvent : UnityEventBase
		{
			UnityAction m_Calls;
			public void AddListener(UnityAction call) { m_Calls += call; }
			public void RemoveListener(UnityAction call) { m_Calls -= call; }
			public void Invoke() { if (m_Calls != null) m_Calls(); }
		}

		public class UnityEvent<T0> : UnityEventBase
		{
			UnityAction<T0> m_Calls;
			public void AddListener(UnityAction<T0> call) { m_Calls += call; }
			public void RemoveListener(UnityAction<T0> call) { m_Calls -= call; }
			public void Invoke(T0 arg0) { if (m_Calls != null) m_Calls(arg0); }
		}
	}

	public class TextAsset : Object
	{
		public TextAsset(string text) { this.text = text; }
		public string text { get; }
	}

	public static class Time
	{
		public static float deltaTime { get; set; } = 0.25f;
		public static float unscaledDeltaTime { get { return deltaTime; } }
		public static float fixedDeltaTime { get; set; } = 0.02f;
		public static float time { get; set; }
		public static float timeScale { get; set; } = 1;
		public static int frameCount { get; set; }
	}

	public static class Input
	{
		public static string Down = "";
		public static float GetAxis(string axisName) { return axisName == "Horizontal" ? 0.5f : 0; }
		public static float GetAxisRaw(string axisName) { return GetAxis(axisName); }
		public static bool GetButton(string buttonName) { return Down == buttonName; }
		public static bool GetButtonDown(string buttonName) { return Down == buttonName; }
		public static bool GetButtonUp(string buttonName) { return false; }
		public static bool GetKey(string name) { return Down == name; }
		public static bool GetKeyDown(string name) { return Down == name; }
		public static bool GetKeyUp(string name) { return false; }
		public static bool GetMouseButton(int button) { return false; }
		public static bool GetMouseButtonDown(int button) { return false; }
		public static bool GetMouseButtonUp(int button) { return false; }
		public static Vector3 mousePosition { get { return new Vector3(10, 20, 0); } }
	}

	public static class Debug
	{
		public static readonly List<string> Lines = new List<string>();
		public static void Log(object message) { Lines.Add("log " + message); }
		public static void LogWarning(object message) { Lines.Add("warning " + message); }
		public static void LogError(object message, Object context) { LogError(message); }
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
