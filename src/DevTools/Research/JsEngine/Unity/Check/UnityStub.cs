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
		public string name { get; set; } = "";
		public static void DontDestroyOnLoad(Object target) { }
		public static void Destroy(Object target) { Scene.Destroyed.Add((GameObject)target); }
	}

	public class ScriptableObject : Object
	{
		public static T CreateInstance<T>() where T : ScriptableObject { return Activator.CreateInstance<T>(); }
	}

	public class GameObject : Object
	{
		internal readonly List<Component> Components = new List<Component>();
		public GameObject() { transform = AddComponent<Transform>(); Scene.Objects.Add(this); }
		public GameObject(string name) : this() { this.name = name; }
		public Transform transform { get; }
		public static GameObject CreatePrimitive(PrimitiveType type) { return new GameObject(type.ToString()); }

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

	public enum PrimitiveType { Sphere, Capsule, Cylinder, Cube }

	public class Component : Object
	{
		public GameObject gameObject { get; internal set; }
		public Transform transform { get { return gameObject.transform; } }
		public new string name { get { return gameObject.name; } }
		public Component GetComponent(string type) { return gameObject.Components.Find(c => c.GetType().Name == type); }
	}

	public class Transform : Component
	{
		public float Turned;
		public Vector3 position { get; set; }
		public void Rotate(float xAngle, float yAngle, float zAngle) { Turned += yAngle; }
	}

	public class Behaviour : Component { }
	public class MonoBehaviour : Behaviour { }

	public struct Vector2 { public float x, y; }
	public struct Vector3
	{
		public float x, y, z;
		public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
	}

	public struct Quaternion { public float x, y, z, w; }
	public struct Color { public float r, g, b, a; }
	public static class Mathf { public static int Max(int a, int b) { return Math.Max(a, b); } }
	public static class Time { public static float deltaTime = 0.25f, realtimeSinceStartup; }
	public static class Application { public static bool isPlaying = true; }

	public enum LogType { Error, Assert, Warning, Log, Exception }
	public enum LogOption { None, NoStacktrace }

	public static class Debug
	{
		public static readonly List<string> Lines = new List<string>();
		public static void Log(object message) { Lines.Add(message.ToString()); }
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
		public static T Load<T>(string path) where T : Object { return (T)Scene.Import(Directory.GetFiles("Assets", path + ".*", SearchOption.AllDirectories).Single()); }
	}

	static class Scene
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

		// C# was compiled in play mode: static fields begin anew, fields that Unity cannot keep are empty, and OnEnable is called, but not Awake.
		public static void Recompile()
		{
			JsEngine.JsGame.End();
			JsEngine.JsGame.Behaviours.Clear();

			foreach (Component c in Objects.SelectMany(o => o.Components).ToArray())
			{
				foreach (string name in new[] { "m_IsOpen", "m_Engine", "m_Module", "m_Instance" })
				{
					FieldInfo f = c.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);

					if (f != null)
						f.SetValue(c, f.FieldType.IsValueType ? Activator.CreateInstance(f.FieldType) : null);
				}

				Send(c, "OnEnable");
			}
		}

		public static void Play()
		{
			foreach (RuntimeInitializeLoadType when in new[] { RuntimeInitializeLoadType.SubsystemRegistration, RuntimeInitializeLoadType.BeforeSceneLoad })
				foreach (MethodInfo m in typeof(Scene).Assembly.GetTypes().SelectMany(t => t.GetMethods(BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public)))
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

		public static Object Import(string path)
		{
			var context = new UnityEditor.AssetImporters.AssetImportContext(path.Replace('\\', '/'));
			new JsEngine.Editor.JsImporter().OnImportAsset(context);
			return context.mainObject;
		}
	}
}

namespace UnityEditor.Callbacks { public class DidReloadScripts : System.Attribute { } }

namespace UnityEditor
{
	public class MenuItem : Attribute { public MenuItem(string itemName, bool isValidateFunction, int priority) { } }
	public static class ProjectWindowUtil { public static void CreateAssetWithContent(string filename, string content) { } }
	public class AssetPostprocessor { }
	public class AssetImporter { public static AssetImporter GetAtPath(string path) { return null; } }
	public static class AssetDatabase { public static void Refresh() { } public static readonly List<string> Overridden = new List<string>(); public static void SetImporterOverride<T>(string path) where T : AssetImporter { Overridden.Add(path); } }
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
