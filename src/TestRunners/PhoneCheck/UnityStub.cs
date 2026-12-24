// The parts of UnityEngine that the phone test app, the samples of the package (UnitySamplesCheck) and
// UnityAssetsScriptLoader use, written from the 2021.3
// Scripting API. PhoneCheck.csproj also compiles the app against real UnityEngine assemblies. This is no engine:
// what OnGUI draws goes to GUILayout.Drawn, and Resources reads the folder Resources next to the program.
using System;
using System.Collections.Generic;
using System.IO;

namespace UnityEngine
{
	public class Object { public string name { get; set; } }
	public class GameObject : Object
	{
		public readonly Transform transform = new Transform();
		public T AddComponent<T>() where T : Component, new() { return new T { gameObject = this }; }
	}
	public class Component : Object
	{
		public GameObject gameObject { get; set; }
		public Transform transform { get { return gameObject.transform; } }
	}
	public class Transform : Component
	{
		public float Turned;
		public void Rotate(float x, float y, float z) { Turned += y; }
	}
	public class Behaviour : Component { }
	public class MonoBehaviour : Behaviour { }

	public class TextAsset : Object
	{
		public TextAsset(string text) { this.text = text; }
		public string text { get; private set; }
	}

	public static class Resources
	{
		public static T Load<T>(string path) where T : Object
		{
			foreach (string ending in new[] { ".txt", ".lua" })
			{
				string file = Path.Combine(Application.dataPath, "Resources", path + ending);
				if (File.Exists(file))
					return (T)(Object)new TextAsset(File.ReadAllText(file)) { name = Path.GetFileName(path) };
			}
			return null;
		}

		// Done when the test says that a frame went by.
		public static readonly List<ResourceRequest> Loading = new List<ResourceRequest>();
		public static ResourceRequest LoadAsync<T>(string path) where T : Object
		{
			var request = new ResourceRequest { Path = path };
			Loading.Add(request);
			return request;
		}

		public static void Frame()
		{
			ResourceRequest[] loading = Loading.ToArray();
			Loading.Clear();
			foreach (ResourceRequest request in loading)
				request.Finish(Load<TextAsset>(request.Path));
		}

		public static Object[] LoadAll(string path, Type type)
		{
			var all = new List<Object>();
			string folder = Path.Combine(Application.dataPath, "Resources", path);
			foreach (string file in Directory.Exists(folder) ? Directory.GetFiles(folder) : new string[0])
				all.Add(new TextAsset(File.ReadAllText(file)) { name = Path.GetFileNameWithoutExtension(file) });
			return all.ToArray();
		}
	}

	public class AsyncOperation
	{
		public bool isDone { get; protected set; }
		public event Action<AsyncOperation> completed;
		protected void Completed() { isDone = true; if (completed != null) completed(this); }
	}
	public class ResourceRequest : AsyncOperation
	{
		public string Path;
		public Object asset { get; private set; }
		public void Finish(Object loaded) { asset = loaded; Completed(); }
	}

#if UNITY_2023_1_OR_NEWER
	// As in the Scripting API of 2023.1: a class with GetAwaiter, and an awaiter that is a struct.
	public class Awaitable
	{
		public static readonly List<Awaitable> Waiting = new List<Awaitable>();
		float m_Seconds;
		bool m_Done;
		Action m_Continuation;

		public static Awaitable WaitForSecondsAsync(float seconds, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken))
		{
			var awaitable = new Awaitable { m_Seconds = seconds };
			Waiting.Add(awaitable);
			return awaitable;
		}

		public static void Frame(float seconds)
		{
			foreach (Awaitable awaitable in Waiting.ToArray())
			{
				if ((awaitable.m_Seconds -= seconds) > 0)
					continue;
				Waiting.Remove(awaitable);
				awaitable.m_Done = true;
				if (awaitable.m_Continuation != null)
					awaitable.m_Continuation();
			}
		}

		public Awaiter GetAwaiter() { return new Awaiter(this); }

		public struct Awaiter : System.Runtime.CompilerServices.INotifyCompletion
		{
			readonly Awaitable m_Awaitable;
			internal Awaiter(Awaitable awaitable) { m_Awaitable = awaitable; }
			public bool IsCompleted { get { return m_Awaitable.m_Done; } }
			public void OnCompleted(Action continuation) { m_Awaitable.m_Continuation = continuation; }
			public void GetResult() { if (!m_Awaitable.m_Done) throw new InvalidOperationException("not done"); }
		}
	}
#endif

	public enum RuntimeInitializeLoadType { SubsystemRegistration = 4 }
	[AttributeUsage(AttributeTargets.Method)]
	public class RuntimeInitializeOnLoadMethodAttribute : Attribute
	{
		public RuntimeInitializeOnLoadMethodAttribute(RuntimeInitializeLoadType loadType) { }
	}

	public static class Debug
	{
		public static bool isDebugBuild { get { return false; } }
		public static void Log(object message) { Console.WriteLine(message); }
		public static void LogWarning(object message) { Console.WriteLine("warning: " + message); }
		public static void LogError(object message) { Console.WriteLine("error: " + message); }
		public static void LogError(object message, Object context) { LogError(message); }
		public static void LogErrorFormat(string format, params object[] args) { LogError(string.Format(format, args)); }
		public static void LogException(Exception exception) { Console.WriteLine("exception: " + exception); }
	}

	public static class Application
	{
		public static string dataPath { get { return AppDomain.CurrentDomain.BaseDirectory; } }
		public static string persistentDataPath { get { return Path.Combine(dataPath, "persistent"); } }
		public static string unityVersion { get { return "2021.3.0f1"; } }
		public static int targetFrameRate { get; set; }
	}

	public static class Time
	{
		static readonly System.Diagnostics.Stopwatch s_Watch = System.Diagnostics.Stopwatch.StartNew();
		public static float deltaTime { get; set; }
		public static float realtimeSinceStartup { get { return (float)s_Watch.Elapsed.TotalSeconds; } }
	}

	public struct Vector2
	{
		public float x, y;
	}

	public struct Color
	{
		public float r, g, b, a;
		public Color(float r, float g, float b) { this.r = r; this.g = g; this.b = b; a = 1; }
		public static Color white { get { return new Color(1, 1, 1); } }
		public static Color black { get { return new Color(0, 0, 0); } }
		public static bool operator ==(Color x, Color y) { return x.Equals(y); }
		public static bool operator !=(Color x, Color y) { return !x.Equals(y); }
		public override bool Equals(object other) { return base.Equals(other); }
		public override int GetHashCode() { return base.GetHashCode(); }
	}

	public struct Rect
	{
		public float x, y, width, height;
		public Rect(float x, float y, float width, float height) { this.x = x; this.y = y; this.width = width; this.height = height; }
		public float yMax { get { return y + height; } }
	}

	public enum CameraClearFlags { SolidColor = 2 }
	public class Camera : Behaviour
	{
		public CameraClearFlags clearFlags { get; set; }
		public Color backgroundColor { get; set; }
	}

	public static class SleepTimeout { public const int NeverSleep = -1; }
	public static class Screen
	{
		public static int sleepTimeout { get; set; }
		public static int width { get { return 1170; } }
		public static int height { get { return 2532; } }
		public static Rect safeArea { get { return new Rect(0, 102, 1170, 2289); } }
	}

	public enum BatteryStatus { Unknown }
	public static class SystemInfo
	{
		public static string deviceModel { get { return "Stub1,1"; } }
		public static string operatingSystem { get { return System.Environment.OSVersion.ToString(); } }
		public static int processorCount { get { return System.Environment.ProcessorCount; } }
		public static float batteryLevel { get { return 0.5f; } }
		public static BatteryStatus batteryStatus { get { return BatteryStatus.Unknown; } }
	}

	public static class Mathf
	{
		public static int Max(int a, int b) { return System.Math.Max(a, b); }
		public static int Min(int a, int b) { return System.Math.Min(a, b); }
		public static int RoundToInt(float f) { return (int)System.Math.Round(f); }
	}

	public enum FontStyle { Normal, Bold }
	public enum TextAnchor { UpperLeft, UpperCenter }
	public class GUIStyleState { public Color textColor { get; set; } }
	public class GUIStyle
	{
		public GUIStyle() { normal = new GUIStyleState(); }
		public GUIStyle(GUIStyle other) : this() { fontSize = other.fontSize; wordWrap = other.wordWrap; }
		public GUIStyleState normal { get; set; }
		public int fontSize { get; set; }
		public bool wordWrap { get; set; }
		public FontStyle fontStyle { get; set; }
		public TextAnchor alignment { get; set; }
	}
	public class GUISkin
	{
		public GUIStyle label { get { return new GUIStyle(); } }
		public GUIStyle button { get { return new GUIStyle(); } }
	}
	public static class GUI { public static GUISkin skin { get { return new GUISkin(); } } }
	public class GUILayoutOption { }
	public static class GUIUtility { public static string systemCopyBuffer { get; set; } }

	public static class GUILayout
	{
		public static readonly List<string> Drawn = new List<string>();
		public static bool Pressed;
		public static string PressedButton, Typed;
		public static void Label(string text, params GUILayoutOption[] options) { Drawn.Add(text); }
		public static bool Button(string text, params GUILayoutOption[] options) { return text == PressedButton; }
		public static string TextArea(string text, int maxLength, params GUILayoutOption[] options) { return Typed ?? text; }
		public static GUILayoutOption Width(float width) { return new GUILayoutOption(); }
		public static void BeginArea(Rect rect) { }
		public static void EndArea() { }
		public static void Label(string text, GUIStyle style, params GUILayoutOption[] options) { Drawn.Add(text); }
		public static bool Button(string text, GUIStyle style, params GUILayoutOption[] options) { Drawn.Add(text); return Pressed; }
		public static GUILayoutOption Height(float height) { return new GUILayoutOption(); }
		public static Vector2 BeginScrollView(Vector2 position, params GUILayoutOption[] options) { return position; }
		public static void EndScrollView() { }
	}

	public enum EventType { MouseDown, MouseDrag = 3 }
	public class Event
	{
		public static Event current { get { return new Event(); } }
		public EventType type { get { return EventType.MouseDown; } }
		public Vector2 delta { get { return new Vector2(); } }
	}
}

namespace UnityEngine.Scripting
{
	public static class GarbageCollector
	{
		public enum Mode { Disabled, Enabled, Manual }
#if ENABLE_IL2CPP
		// The functions of libil2cpp that the engine calls (src/DevTools/Research/UnityLocal builds such a program).
		[System.Runtime.InteropServices.DllImport("__Internal")] static extern void il2cpp_gc_enable();
		[System.Runtime.InteropServices.DllImport("__Internal")] static extern void il2cpp_gc_disable();
		[System.Runtime.InteropServices.DllImport("__Internal")] static extern bool il2cpp_gc_is_incremental();
		static Mode s_Mode = Mode.Enabled;
		public static Mode GCMode
		{
			get { return s_Mode; }
			set
			{
				if (value == s_Mode) return;
				if (value == Mode.Disabled) il2cpp_gc_disable(); else il2cpp_gc_enable();
				s_Mode = value;
			}
		}
		public static bool isIncremental { get { return il2cpp_gc_is_incremental(); } }
#else
		public static Mode GCMode { get; set; }
		public static bool isIncremental { get { return false; } }
#endif
	}
}
