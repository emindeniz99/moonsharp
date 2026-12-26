// The types of UnityEngine and UnityEditor that the package exports and uses, from the 2021.3 Scripting API, with enough of the arithmetic for the tests. This is no engine: Scene calls the messages of the
// components, and Resources asks the importer for the files below Assets.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;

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
		internal bool IsDestroyed;
		public HideFlags hideFlags { get; set; }
		string m_Name = "";
		public virtual string name { get { return Alive.m_Name; } set { Alive.m_Name = value; } }
		public static implicit operator bool(Object o) { return o != null; }
		public static bool operator ==(Object a, Object b) { return ReferenceEquals(a, b) || ReferenceEquals(a, null) && b.IsDestroyed || ReferenceEquals(b, null) && a.IsDestroyed; }
		public static bool operator !=(Object a, Object b) { return !(a == b); }
		public override bool Equals(object o) { return ReferenceEquals(this, o); }
		public override int GetHashCode() { return System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(this); }
		protected Object Alive { get { return IsDestroyed ? throw new Exception("The object of type '" + GetType().Name + "' has been destroyed but you are still trying to access it.") : this; } }
		public static void Destroy(Object obj) { Scene.Destroyed.Add(obj); }
		public static void Destroy(Object obj, float t) { Scene.Destroyed.Add(obj); }
		public static Object Instantiate(Object original) { return new GameObject(original.name + "(Clone)"); }
		public static Object Instantiate(Object original, Vector3 position, Quaternion rotation) { var o = new GameObject(original.name + "(Clone)"); o.transform.position = position; return o; }
		public static void DontDestroyOnLoad(Object target) { }
	}

	public class ScriptableObject : Object
	{
		public static T CreateInstance<T>() where T : ScriptableObject { return Activator.CreateInstance<T>(); }
	}

	public class GameObject : Object
	{
		public readonly List<Component> Components = new List<Component>();
		public GameObject() { transform = AddComponent<Transform>(); Scene.Objects.Add(this); }
		public GameObject(string name) : this() { this.name = name; }
		public Transform transform { get; }
		public bool activeSelf { get; private set; } = true;
		public string tag { get; set; } = "Untagged";
		public bool CompareTag(string tag) { return this.tag == tag; }
		public int layer { get; set; }
		public static GameObject Find(string name) { return Scene.Objects.Find(o => o.name == name); }
		public Component GetComponent(Type type) { return Components.Find(type.IsInstanceOfType); }

		public void SetActive(bool value)
		{
			if (value == activeSelf)
				return;

			activeSelf = value;

			foreach (Component c in Components.ToArray())
				if (value)
					c.Begin();
				else if (c.IsAwake && c.IsEnabled)
					Scene.Send(c, "OnDisable");
		}

		public T AddComponent<T>() where T : Component
		{
			var c = Activator.CreateInstance<T>();
			c.gameObject = this;
			Components.Add(c);

			if (activeSelf)
				c.Begin();

			return c;
		}
	}

	public class Component : Object
	{
		internal bool IsAwake, HasStarted, IsEnabled = true;
		internal Action Update, FixedUpdate, LateUpdate;
		public GameObject gameObject { get; internal set; }
		public Transform transform { get { return ((Component)Alive).gameObject.transform; } }
		public override string name { get { return ((Component)Alive).gameObject.name; } set { gameObject.name = value; } }
		public string tag { get { return gameObject.tag; } set { gameObject.tag = value; } }
		public bool CompareTag(string tag) { return gameObject.CompareTag(tag); }
		public Component GetComponent(Type type) { return gameObject.GetComponent(type); }

		internal void Begin()
		{
			if (!IsAwake)
			{
				IsAwake = true;
				// Delegates, because MethodInfo.Invoke makes garbage.
				Update = Scene.Find(this, "Update");
				FixedUpdate = Scene.Find(this, "FixedUpdate");
				LateUpdate = Scene.Find(this, "LateUpdate");
				Scene.Send(this, "Awake");
			}

			if (IsEnabled)
				Scene.Send(this, "OnEnable");
		}
	}

	public class Transform : Component
	{
		readonly List<Transform> m_Children = new List<Transform>();
		Transform m_Parent;
		public float Turned;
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
		public void Rotate(float xAngle, float yAngle, float zAngle) { eulerAngles += new Vector3(xAngle, yAngle, zAngle); Turned += yAngle; }
		public void LookAt(Transform target) { }
		public void LookAt(Vector3 worldPosition) { }
		public void SetPositionAndRotation(Vector3 position, Quaternion rotation) { this.position = position; this.rotation = rotation; }
		public Vector3 TransformPoint(Vector3 position) { return this.position + position; }
		public Vector3 InverseTransformPoint(Vector3 position) { return position - this.position; }
	}

	public class Behaviour : Component
	{
		public bool isActiveAndEnabled { get { return IsEnabled && gameObject.activeSelf; } }

		public bool enabled
		{
			get { return IsEnabled; }
			set
			{
				if (IsEnabled == value)
					return;

				IsEnabled = value;

				if (gameObject.activeSelf)
					Scene.Send(this, value ? "OnEnable" : "OnDisable");
			}
		}
	}

	public class MonoBehaviour : Behaviour
	{
		// To its end at once.
		public void StartCoroutine(System.Collections.IEnumerator steps) { while (steps.MoveNext()) { } }
	}

	public class Collider : Component { public bool enabled { get; set; } public bool isTrigger { get; set; } }
	public class Collider2D : Behaviour { public bool isTrigger { get; set; } }

	public class Collision
	{
		public GameObject gameObject { get { return collider.gameObject; } }
		public Transform transform { get { return collider.transform; } }
		public Collider collider { get; set; }
		public Vector3 relativeVelocity { get; set; }
	}

	public class Collision2D
	{
		public GameObject gameObject { get { return collider.gameObject; } }
		public Transform transform { get { return collider.transform; } }
		public Collider2D collider { get; set; }
		public Vector2 relativeVelocity { get; set; }
	}

	public enum HideFlags { None, HideInHierarchy, HideInInspector }

	public class TextAsset : Object { public string text { get; set; } }

	public class Mesh : Object
	{
		public Vector3[] vertices { get; set; }
		public int[] triangles { get; set; }
		public void RecalculateBounds() { }
	}

	public class Shader : Object { }
	public class Material : Object { public Material(Shader shader) { Scene.Shaders.Add(shader.name); } }
	public class MeshFilter : Component { public Mesh mesh { get; set; } }
	public class MeshRenderer : Component { public Material material { get; set; } }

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

	public static class Mathf { public static int Max(int a, int b) { return Math.Max(a, b); } public static float Max(float a, float b) { return Math.Max(a, b); } public static int Clamp(int value, int min, int max) { return Math.Max(min, Math.Min(max, value)); } }
	public static class Time
	{
		public static float deltaTime { get; set; } = 0.25f;
		public static float unscaledDeltaTime { get { return deltaTime; } }
		public static float fixedDeltaTime { get; set; } = 0.02f;
		public static float time { get; set; }
		public static double timeAsDouble { get; internal set; }
		public static double unscaledTimeAsDouble { get; internal set; }
		public static float realtimeSinceStartup { get; set; }
		public static float timeScale { get; set; } = 1;
		public static int frameCount { get; set; }
	}

	public static class Application { public static string version = "1.0", persistentDataPath = ".", buildGUID = "0123456789abcdef"; public static bool isPlaying = true; public delegate void LogCallback(string condition, string stackTrace, LogType type); public static event LogCallback logMessageReceived; internal static void Say(string text, string stack, LogType type) { if (logMessageReceived != null) logMessageReceived(text, stack, type); } }
	public static class Screen { public static int width = 1170, height = 2532; public static float dpi = 460; }

	public enum LogType { Error, Assert, Warning, Log, Exception }
	public enum LogOption { None, NoStacktrace }

	public static class Debug
	{
		public static readonly List<string> Lines = new List<string>();
		public static void DrawLine(Vector3 start, Vector3 end, Color color, float duration) { Lines.Add("line " + end.x + " " + color.r); }
		// What only Unity's own packages see: an entry of the Console that stays until it is taken out.
		public static readonly List<KeyValuePair<int, string>> Sticky = new List<KeyValuePair<int, string>>();
		internal static void LogSticky(int identifier, LogType logType, LogOption logOptions, string message, Object context) { Sticky.Add(new KeyValuePair<int, string>(identifier, message)); }
		internal static void RemoveLogEntriesByIdentifier(int identifier) { Sticky.RemoveAll(e => e.Key == identifier); }
		public static void LogWarning(object message, Object context) { LogWarning(message); }
		public static void LogWarning(object message) { Lines.Add("Warning: " + message); }
		public static void LogError(object message, Object context) { LogError(message); }
		public static void LogError(object message) { Lines.Add("Error: " + message); }
		public static void Log(object message) { Lines.Add(message.ToString()); }
		public static void LogFormat(LogType type, LogOption options, Object context, string format, params object[] args) { Lines.Add((type == LogType.Log ? "" : type + ": ") + string.Format(format, args)); Application.Say(string.Format(format, args), "", type); }
		// As the Console shows it: the message, and the first line of the stack.
		public static void LogException(Exception e) { Lines.Add(e.GetType().Name + ": " + e.Message + " |" + e.StackTrace.Split('\n')[0]); Application.Say(e.GetType().Name + ": " + e.Message, e.StackTrace, LogType.Exception); }
		public static void LogException(Exception e, Object context) { LogException(e); }
	}

	public struct Hash128
	{
		string m_Hash;
		public static Hash128 Compute(string data) { using (var md5 = System.Security.Cryptography.MD5.Create()) return new Hash128 { m_Hash = BitConverter.ToString(md5.ComputeHash(System.Text.Encoding.Unicode.GetBytes(data))).Replace("-", "").ToLowerInvariant() }; }
		public override string ToString() { return m_Hash ?? new string('0', 32); }
		public static bool operator ==(Hash128 a, Hash128 b) { return a.ToString() == b.ToString(); }
		public static bool operator !=(Hash128 a, Hash128 b) { return !(a == b); }
		public override bool Equals(object o) { return o is Hash128 h && h == this; }
		public override int GetHashCode() { return ToString().GetHashCode(); }
	}

	public class SerializeField : Attribute { }

	public static class PlayerPrefs
	{
		static readonly Dictionary<string, object> s_All = new Dictionary<string, object>();
		public static string GetString(string key, string missing) { return s_All.TryGetValue(key, out object v) ? (string)v : missing; }
		public static int GetInt(string key, int missing) { return s_All.TryGetValue(key, out object v) ? (int)v : missing; }
		public static void SetString(string key, string value) { s_All[key] = value; }
		public static void SetInt(string key, int value) { s_All[key] = value; }
	}
	public class ContextMenu : Attribute { public ContextMenu(string itemName) { } }
	public class TooltipAttribute : Attribute { public TooltipAttribute(string text) { } }
	public class AddComponentMenu : Attribute { public AddComponentMenu(string name) { } }
	public class DefaultExecutionOrder : Attribute { public DefaultExecutionOrder(int order) { } }
	public enum RuntimeInitializeLoadType { AfterSceneLoad, BeforeSceneLoad, AfterAssembliesLoaded, BeforeSplashScreen, SubsystemRegistration }
	public class RuntimeInitializeOnLoadMethodAttribute : Attribute { public RuntimeInitializeOnLoadMethodAttribute(RuntimeInitializeLoadType type) { Type = type; } public RuntimeInitializeLoadType Type; }

	public static class Resources
	{
		public static T[] FindObjectsOfTypeAll<T>() { return Scene.Objects.SelectMany(o => o.Components).OfType<T>().ToArray(); }

		public static T Load<T>(string path) where T : Object
		{
			Object made;

			if (UnityEditor.AssetDatabase.Made.TryGetValue("Assets/Resources/" + path + ".asset", out made))
				return (T)made;

			string[] files = Directory.GetFiles("Assets", path + ".*", SearchOption.AllDirectories);

			if (files.Length == 0)
				return null;

			string file = files[0];
			return typeof(T) == typeof(Shader) ? (T)(Object)new Shader { name = file } : (T)Scene.Import(file);
		}
	}

	public static class Scene
	{
		public static readonly List<GameObject> Objects = new List<GameObject>();
		public static readonly List<Object> Destroyed = new List<Object>();

		internal static Action Find(Component c, string message)
		{
			MethodInfo m = c is MonoBehaviour ? c.GetType().GetMethod(message, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, null, Type.EmptyTypes, null) : null;
			return m == null ? null : (Action)Delegate.CreateDelegate(typeof(Action), c, m);
		}

		public static void Send(Component c, string message)
		{
			Action call = Find(c, message);

			if (call != null)
				call();
		}

		// A message of the physics, to all components of an object, also to those that are not enabled.
		public static void Send(GameObject to, string message, object argument)
		{
			foreach (Component c in to.Components.ToArray())
			{
				MethodInfo m = c.GetType().GetMethod(message, BindingFlags.Instance | BindingFlags.NonPublic);

				if (m != null)
					m.Invoke(c, new[] { argument });
			}
		}

		public static void Frame()
		{
			Time.realtimeSinceStartup += Time.deltaTime;
			Time.timeAsDouble += Time.deltaTime * Time.timeScale;
			Time.unscaledTimeAsDouble += Time.deltaTime;
			Time.frameCount++;
			Start();
			Each(0);
			Start();
			Each(1);
			Each(2);

			while (Destroyed.Count > 0)
			{
				Object one = Destroyed[Destroyed.Count - 1];
				Destroyed.RemoveAt(Destroyed.Count - 1);

				if (one.IsDestroyed)
					continue;

				if (one is GameObject o)
				{
					foreach (Component c in o.Components.ToArray())
						End(c);

					Objects.Remove(o);
				}
				else if (one is Component c)
				{
					End(c);
					c.gameObject.Components.Remove(c);
				}

				one.IsDestroyed = true;
			}
		}

		static void End(Component c)
		{
			if (!c.IsAwake)
				return;

			if (c.IsEnabled && c.gameObject.activeSelf)
				Send(c, "OnDisable");

			Send(c, "OnDestroy");
			c.IsDestroyed = true;
		}

		static void Start()
		{
			for (int k = 0; k < Objects.Count; k++)
				for (int n = 0; n < Objects[k].Components.Count; n++)
				{
					Component c = Objects[k].Components[n];

					if (!c.HasStarted && c.IsAwake && c.IsEnabled && Objects[k].activeSelf)
					{
						c.HasStarted = true;
						Send(c, "Start");
					}
				}
		}

		static void Each(int phase)
		{
			// JsRunner comes last, as DefaultExecutionOrder says.
			for (int turn = 0; turn < 2; turn++)
				for (int k = 0; k < Objects.Count; k++)
					for (int n = 0; n < Objects[k].Components.Count; n++)
					{
						Component c = Objects[k].Components[n];
						Action call = phase == 0 ? c.FixedUpdate : phase == 1 ? c.Update : c.LateUpdate;

						if (call != null && c.HasStarted && c.IsEnabled && Objects[k].activeSelf && turn == 1 == (c.name == "JavaScript"))
							call();
					}
		}

		public static void Play()
		{
			foreach (RuntimeInitializeLoadType when in new[] { RuntimeInitializeLoadType.SubsystemRegistration, RuntimeInitializeLoadType.BeforeSceneLoad })
				foreach (MethodInfo m in Assemblies.SelectMany(a => a.GetTypes()).SelectMany(t => t.GetMethods(BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public)))
					if (m.GetCustomAttribute<RuntimeInitializeOnLoadMethodAttribute>() is RuntimeInitializeOnLoadMethodAttribute a && a.Type == when)
						m.Invoke(null, null);
		}

		public static void Stop()
		{
			foreach (Component c in Objects.SelectMany(o => o.Components).ToArray())
				Send(c, "OnApplicationQuit");

			Destroyed.AddRange(Objects);
			Frame();
		}

		public static readonly HashSet<string> Shaders = new HashSet<string>();
		public static readonly HashSet<Assembly> Assemblies = new HashSet<Assembly> { typeof(Scene).Assembly };
		// The importer, which is in another assembly.
		public static Func<string, Object> Import;
	}
}

namespace UnityEditor.Callbacks { public class DidReloadScripts : System.Attribute { } }
namespace UnityEditor { public class InitializeOnLoadMethodAttribute : System.Attribute { } }

namespace UnityEditor
{
	public class MenuItem : Attribute { public MenuItem(string itemName, bool isValidateFunction, int priority) { } }
	public static class ProjectWindowUtil { public static void CreateAssetWithContent(string filename, string content) { } }
	public class AssetPostprocessor { }
	public enum BuildTargetGroup { Standalone = 1, iOS = 4, Android = 7, WebGL = 13 }
	public static class EditorUserBuildSettings { public static BuildTargetGroup selectedBuildTargetGroup = BuildTargetGroup.Android; }
	public enum SettingsScope { User, Project }
	public class SettingsProviderAttribute : Attribute { }

	public class SettingsProvider
	{
		public SettingsProvider(string path, SettingsScope scopes, IEnumerable<string> keywords = null) { settingsPath = path; }
		public string settingsPath { get; }
		public Action<string> guiHandler { get; set; }
	}

	public static class PlayerSettings
	{
		public static readonly Dictionary<string, string[]> Defines = new Dictionary<string, string[]>();
		public static void GetScriptingDefineSymbols(Build.NamedBuildTarget buildTarget, out string[] defines) { if (!Defines.TryGetValue(buildTarget.TargetName, out defines)) defines = new string[0]; }
		public static ManagedStrippingLevel Stripping = ManagedStrippingLevel.Minimal;
		public static ManagedStrippingLevel GetManagedStrippingLevel(Build.NamedBuildTarget buildTarget) { return Stripping; }
		public static void SetScriptingDefineSymbols(Build.NamedBuildTarget buildTarget, string[] defines) { Defines[buildTarget.TargetName] = defines; }
	}

	public static class EditorGUILayout
	{
		public static readonly List<string> Shown = new List<string>();
		public static string Click; // the tick that the next look at the page changes
		public static bool ToggleLeft(string label, bool value, params UnityEngine.GUILayoutOption[] options) { Shown.Add((value ? "[x] " : "[ ] ") + label); return label == Click ? !value : value; }
		public static void LabelField(string label, UnityEngine.GUIStyle style, params UnityEngine.GUILayoutOption[] options) { Shown.Add(label); }
		public static void Space() { }
		public static int Choose = -1; // what the next look at the page chooses
		public static int Popup(string label, int selectedIndex, string[] displayedOptions, params UnityEngine.GUILayoutOption[] options)
		{
			int now = Choose < 0 ? selectedIndex : Choose;
			Choose = -1;
			Shown.Add(label + ": " + displayedOptions[now]);
			return now;
		}
	}

	public static class EditorGUI
	{
		public static int indentLevel { get; set; }
		public static bool IsDisabled;
		public struct DisabledScope : IDisposable
		{
			public DisabledScope(bool disabled) { IsDisabled = disabled; }
			public void Dispose() { IsDisabled = false; }
		}
	}

	public static class EditorStyles { public static UnityEngine.GUIStyle wordWrappedLabel { get { return null; } } public static UnityEngine.GUIStyle wordWrappedMiniLabel { get { return null; } } public static UnityEngine.GUIStyle boldLabel { get { return null; } } }
	public enum ManagedStrippingLevel { Disabled, Low, Medium, High, Minimal }

	public enum PlayModeStateChange { EnteredEditMode, ExitingEditMode, EnteredPlayMode, ExitingPlayMode }

	public static class EditorApplication
	{
		public delegate void CallbackFunction();
		public static CallbackFunction update, delayCall;
		public static event Action quitting;
		public static event Action<PlayModeStateChange> playModeStateChanged;
		public static bool isPlayingOrWillChangePlaymode, isCompiling, isUpdating;
		public static void Change(PlayModeStateChange state) { isPlayingOrWillChangePlaymode = state == PlayModeStateChange.ExitingEditMode || state == PlayModeStateChange.EnteredPlayMode; playModeStateChanged(state); }
		public static void Forget() { update = delayCall = null; quitting = null; playModeStateChanged = null; }
	}

	public static class AssemblyReloadEvents { public delegate void AssemblyReloadCallback(); public static event AssemblyReloadCallback beforeAssemblyReload; public static void Reload() { beforeAssemblyReload(); beforeAssemblyReload = null; } }

	public static class SessionState
	{
		static readonly HashSet<string> s_True = new HashSet<string>();
		public static bool GetBool(string key, bool defaultValue) { return s_True.Contains(key) || defaultValue; }
		public static void SetBool(string key, bool value) { if (value) s_True.Add(key); else s_True.Remove(key); }
		public static void EraseBool(string key) { s_True.Remove(key); }
		public static void Forget() { s_True.Clear(); }
	}

	public class FilePathAttribute : Attribute { public enum Location { PreferencesFolder, ProjectFolder } public FilePathAttribute(string relativePath, Location location) { } }
	public class ScriptableSingleton<T> : UnityEngine.ScriptableObject where T : UnityEngine.ScriptableObject { public static T instance { get; } = CreateInstance<T>(); protected virtual void Save(bool saveAsText) { } }
	public class AssetImporter { public static AssetImporter GetAtPath(string path) { return null; } }
	public static class EditorUtility { public static void SetDirty(UnityEngine.Object target) { } public static string SaveFilePanel(string title, string directory, string defaultName, string extension) { return defaultName + "." + extension; } }
	public static class AssetDatabase { public static readonly Dictionary<string, UnityEngine.Object> Made = new Dictionary<string, UnityEngine.Object>(); public static void CreateAsset(UnityEngine.Object asset, string path) { Made[path] = asset; } public static void SaveAssets() { } public static bool IsValidFolder(string path) { return false; } public static string CreateFolder(string parentFolder, string newFolderName) { return ""; }
		public static string[] FindAssets(string filter, string[] folders) { var all = new List<string>(Made.Keys); all.AddRange(Directory.GetFiles("Assets", "*.*", SearchOption.AllDirectories).Where(f => f.EndsWith(".ts") || f.EndsWith(".js") || f.EndsWith(".tsx") || f.EndsWith(".jsx"))); return all.ToArray(); }
		public static Action<string[], string[]> Postprocess;
		public static UnityEngine.Object LoadMainAssetAtPath(string path) { return null; }
		public static void ImportAsset(string path) { Postprocess(new[] { path }, new string[0]); }
		public static string GUIDToAssetPath(string guid) { return guid.Replace('\\', '/'); } public static T LoadAssetAtPath<T>(string path) where T : UnityEngine.Object { return !File.Exists(path) && !Made.ContainsKey(path) ? null : typeof(T) == typeof(UnityEngine.TextAsset) ? (T)(UnityEngine.Object)new UnityEngine.TextAsset { text = File.ReadAllText(path) } : (T)UnityEngine.Scene.Import(path); } public static void Refresh() { } public static readonly List<string> Overridden = new List<string>(); public static void SetImporterOverride<T>(string path) where T : AssetImporter { Overridden.Add(path); } }
}

namespace Unity.Profiling
{
	public struct ProfilerCategory { public static ProfilerCategory Scripts { get { return default; } } }

	public struct ProfilerMarker
	{
		public static readonly List<string> Open = new List<string>(), Seen = new List<string>();
		readonly string m_Name;
		public ProfilerMarker(ProfilerCategory category, string name) { m_Name = name; }
		public void Begin() { Open.Add(m_Name); Seen.Add(m_Name); }
		public void End() { if (Open.Count == 0 || Open[Open.Count - 1] != m_Name) throw new InvalidOperationException("the end of " + m_Name); Open.RemoveAt(Open.Count - 1); }
	}
}

namespace UnityEditor.Build.Reporting { public class BuildReport { } }

namespace UnityEditor.Build
{
	public interface IOrderedCallback { int callbackOrder { get; } }
	public interface IPreprocessBuildWithReport : IOrderedCallback { void OnPreprocessBuild(Reporting.BuildReport report); }

	public struct NamedBuildTarget
	{
		public static readonly NamedBuildTarget Standalone = new NamedBuildTarget { TargetName = "Standalone" }, Server = new NamedBuildTarget { TargetName = "Server" }, iOS = new NamedBuildTarget { TargetName = "iPhone" },
			Android = new NamedBuildTarget { TargetName = "Android" }, WebGL = new NamedBuildTarget { TargetName = "WebGL" };
		public string TargetName { get; private set; }
		public static NamedBuildTarget FromBuildTargetGroup(BuildTargetGroup group) { return new NamedBuildTarget { TargetName = group.ToString() }; }
	}
}

namespace UnityEngine
{
	public class GUILayoutOption { }
	public class GUIStyle { public GUIStyle() { } public GUIStyle(GUIStyle other) { } public bool wordWrap { get; set; } public bool richText { get; set; } }
	public class GUISkin { public GUIStyle label = new GUIStyle(), textField = new GUIStyle(); }
	public class GUIContent { public static GUIContent none = new GUIContent(); }
	public struct Rect { public Rect(float x, float y, float width, float height) { } }
	public struct Matrix4x4 { public static Matrix4x4 Scale(Vector3 vector) { return default; } }
	public enum EventType { KeyDown = 4, Repaint = 7, Layout = 8 }
	public enum KeyCode { None, Tab = 9, Return = 13, Escape = 27, BackQuote = 96, UpArrow = 273, DownArrow = 274, KeypadEnter = 271 }
	public class Event { public static Event current = new Event(); public EventType type = EventType.Repaint; public KeyCode keyCode; public char character; public void Use() { type = EventType.Layout; IsUsed = true; } public bool IsUsed; }

	// Click: the button of the next pass; Typed: what the field then has. Shown: the labels and buttons of the last pass.
	public static class GUI
	{
		public static Matrix4x4 matrix { get; set; }
		public static int depth { get; set; }
		public static Color contentColor { get; set; }
		public static GUISkin skin { get; } = new GUISkin();
		static string s_Next, s_Focused = "";
		public static bool Button(Rect position, string text) { return GUILayout.Button(text); }
		public static void Box(Rect position, GUIContent content) { }
		public static void SetNextControlName(string name) { s_Next = name; }
		public static string GetNameOfFocusedControl() { return s_Focused; }
		public static void FocusControl(string name) { if (name == s_Next) s_Focused = name; }
	}
	public static class GUILayout { public static bool Button(string text, params GUILayoutOption[] options) { UnityEditor.EditorGUILayout.Shown.Add("[" + text + "]"); return !UnityEditor.EditorGUI.IsDisabled && (text == Press || text == UnityEditor.EditorGUILayout.Click); }
		public static string Press; // the button that the next look at the page of the settings presses
		public static string Typed;
		public static void BeginArea(Rect screenRect) { } public static void EndArea() { } public static void EndScrollView() { } public static void BeginHorizontal(params GUILayoutOption[] options) { } public static void EndHorizontal() { }
		public static Vector2 BeginScrollView(Vector2 scrollPosition, params GUILayoutOption[] options) { return scrollPosition; }
		public static void Label(string text, GUIStyle style, params GUILayoutOption[] options) { UnityEditor.EditorGUILayout.Shown.Add(text); }
		public static string TextField(string text, GUIStyle style, params GUILayoutOption[] options) { text = Typed ?? text; Typed = null; UnityEditor.EditorGUILayout.Shown.Add("{" + text + "}"); return text; }
		public static GUILayoutOption ExpandWidth(bool expand) { return null; }
	}
}

namespace UnityEditor.AssetImporters
{
	public class AssetImportContext
	{
		public AssetImportContext(string path) { assetPath = path; }
		public string assetPath { get; }
		public UnityEngine.Object mainObject { get; private set; }
		public readonly List<string> Sources = new List<string>();
		public void AddObjectToAsset(string identifier, UnityEngine.Object obj) { }
		public void DependsOnSourceAsset(string path) { Sources.Add(path); }
		public void LogImportError(string message, UnityEngine.Object obj = null) { UnityEngine.Debug.Lines.Add("import: " + message); }

		public void SetMainObject(UnityEngine.Object obj)
		{
			obj.name = Path.GetFileNameWithoutExtension(assetPath); // Unity names it after the file
			mainObject = obj;
		}
	}

	public abstract class ScriptedImporter : AssetImporter { public abstract void OnImportAsset(AssetImportContext ctx); }

	[AttributeUsage(AttributeTargets.Class)]
	public class ScriptedImporterAttribute : Attribute { public ScriptedImporterAttribute(int version, string[] exts, string[] overrideExts) { } }
}
