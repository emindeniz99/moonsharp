// The few types of UnityEngine and UnityEditor that the package and its samples use, from the 2021.3 Scripting API. This is no engine: Scene calls the messages of the
// components, and Resources asks the importer for the files below Assets.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;

namespace UnityEngine
{
	public class Object
	{
		public virtual string name { get; set; } = "";
		public static void DontDestroyOnLoad(Object target) { }
		public static void Destroy(Object target) { Scene.Destroyed.Add((GameObject)target); }
		public static void Destroy(Object target, float t) { Destroy(target); }
		public static Object Instantiate(Object original) { return new GameObject(original.name + "(Clone)"); }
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
		public void SetActive(bool value) { activeSelf = value; }
		public string tag { get; set; } = "Untagged";
		public bool CompareTag(string tag) { return this.tag == tag; }
		public int layer { get; set; }
		public static GameObject Find(string name) { return Scene.Objects.Find(o => o.name == name); }

		public Component GetComponent(Type type) { return Components.Find(type.IsInstanceOfType); }

		public T AddComponent<T>() where T : Component
		{
			var c = Activator.CreateInstance<T>();
			c.gameObject = this;
			Components.Add(c);
			Scene.Send(c, "Awake");
			Scene.Send(c, "OnEnable");
			return c;
		}
	}

	public class Component : Object
	{
		public GameObject gameObject { get; internal set; }
		public Transform transform { get { return gameObject.transform; } }
		public string tag { get { return gameObject.tag; } set { gameObject.tag = value; } }
		public bool CompareTag(string tag) { return gameObject.CompareTag(tag); }
		public override string name { get { return gameObject.name; } set { gameObject.name = value; } }
		public Component GetComponent(Type type) { return gameObject.GetComponent(type); }
	}

	public class Transform : Component
	{
		public float Turned;
		public Vector3 position { get; set; }
		public Vector3 localPosition { get; set; }
		public Quaternion rotation { get; set; }
		public Quaternion localRotation { get; set; }
		public Vector3 eulerAngles { get; set; }
		public Vector3 localScale { get; set; }
		public Vector3 forward { get { return Vector3.forward; } }
		public Vector3 right { get { return Vector3.right; } }
		public Vector3 up { get { return Vector3.up; } }
		public Transform parent { get; set; }
		public int childCount { get { return 0; } }
		public Transform GetChild(int index) { return null; }
		public Transform Find(string n) { return null; }
		public void SetParent(Transform p) { parent = p; }
		public void Translate(Vector3 translation) { position += translation; }
		public void Rotate(float xAngle, float yAngle, float zAngle) { Turned += yAngle; }
		public void LookAt(Vector3 worldPosition) { }
		public void SetPositionAndRotation(Vector3 position, Quaternion rotation) { this.position = position; this.rotation = rotation; }
		public Vector3 TransformPoint(Vector3 position) { return position; }
		public Vector3 InverseTransformPoint(Vector3 position) { return position; }
	}

	public class TextAsset : Object { public string text { get { return ""; } } }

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

	public class Behaviour : Component { }
	public class MonoBehaviour : Behaviour { }

	public static class Mathf { public static int Max(int a, int b) { return Math.Max(a, b); } }
	public static class Application { public static bool isPlaying = true; }

	public enum LogType { Error, Assert, Warning, Log, Exception }
	public enum LogOption { None, NoStacktrace }

	public static class Debug
	{
		public static readonly List<string> Lines = new List<string>();
		public static void Log(object message) { Lines.Add(message.ToString()); }
		public static void LogWarning(object message) { Lines.Add("Warning: " + message); }
		public static void LogError(object message) { Lines.Add("Error: " + message); }
		public static void LogError(object message, Object context) { LogError(message); }
		public static void DrawLine(Vector3 start, Vector3 end, Color color, float duration) { }
		public static void LogFormat(LogType type, LogOption options, Object context, string format, params object[] args) { Lines.Add((type == LogType.Log ? "" : type + ": ") + string.Format(format, args)); }
		// As the Console shows it: the message, and the first line of the stack.
		public static void LogException(Exception e) { Lines.Add(e.GetType().Name + ": " + e.Message + " |" + e.StackTrace.Split('\n')[0]); }
		public static void LogException(Exception e, Object context) { LogException(e); }
	}

	public class SerializeField : Attribute { }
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
			string file = Directory.GetFiles("Assets", path + ".*", SearchOption.AllDirectories).Single();
			return typeof(T) == typeof(Shader) ? (T)(Object)new Shader { name = file } : (T)Scene.Import(file);
		}
	}

	public static class Scene
	{
		public static readonly List<GameObject> Objects = new List<GameObject>(), Destroyed = new List<GameObject>();
		static readonly HashSet<Component> s_Started = new HashSet<Component>();

		public static void Send(Component c, string message)
		{
			MethodInfo m = c.GetType().GetMethod(message, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, null, Type.EmptyTypes, null);

			if (m != null && m.DeclaringType != typeof(Transform))
				m.Invoke(c, null);
		}

		public static void Frame()
		{
			Time.realtimeSinceStartup += Time.deltaTime;
			Component[] all = Objects.SelectMany(o => o.Components).OrderBy(c => c.GetType().Name == "JsRunner").ToArray();

			foreach (Component c in all)
				if (s_Started.Add(c))
					Send(c, "Start");

			foreach (Component c in all)
				Send(c, "Update");

			foreach (GameObject o in Destroyed.Distinct().ToArray())
			{
				foreach (Component c in o.Components)
					Send(c, "OnDestroy");

				Objects.Remove(o);
			}

			Destroyed.Clear();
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

namespace UnityEditor
{
	public class MenuItem : Attribute { public MenuItem(string itemName, bool isValidateFunction, int priority) { } }
	public static class ProjectWindowUtil { public static void CreateAssetWithContent(string filename, string content) { } }
	public class AssetPostprocessor { }
	public class AssetImporter { public static AssetImporter GetAtPath(string path) { return null; } }
	public static class AssetDatabase { public static T LoadAssetAtPath<T>(string path) where T : UnityEngine.Object { return (T)UnityEngine.Scene.Import(path); } public static void Refresh() { } public static readonly List<string> Overridden = new List<string>(); public static void SetImporterOverride<T>(string path) where T : AssetImporter { Overridden.Add(path); } }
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
