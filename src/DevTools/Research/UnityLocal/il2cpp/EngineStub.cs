// The four engine types the package uses, so that it runs in an IL2CPP program without the engine.
// Resources are the .lua files of the folder MOONSHARP_SCRIPTS.
using System;
using System.IO;
using System.Linq;

namespace UnityEngine
{
	public class Object
	{
		public string name { get; set; }
	}

	public class TextAsset : Object
	{
		public TextAsset(string text)
		{
			this.text = text;
		}

		public string text { get; }
	}

	public static class Resources
	{
		public static Object[] LoadAll(string path, Type systemTypeInstance)
		{
#if MEASURE_SIZE
			// The engine has this method. What it needs here must not count as code of the package.
			return new Object[0];
#else
			string dir = Environment.GetEnvironmentVariable("MOONSHARP_SCRIPTS");
			return dir == null ? new Object[0] : Directory.GetFiles(dir, "*.lua")
				.Select(f => (Object)new TextAsset(File.ReadAllText(f)) { name = Path.GetFileNameWithoutExtension(f) }).ToArray();
#endif
		}
	}

	public static class Debug
	{
		public static void Log(object message)
		{
			Console.WriteLine("Log: " + message);
		}

		public static void LogWarning(object message)
		{
			Console.WriteLine("LogWarning: " + message);
		}

		public static void LogErrorFormat(string format, params object[] args)
		{
			Console.WriteLine("LogError: " + format, args);
		}
	}

	public enum RuntimeInitializeLoadType { AfterSceneLoad, BeforeSceneLoad, AfterAssembliesLoaded, BeforeSplashScreen, SubsystemRegistration }

	// The engine calls these methods; here nothing does.
	[System.AttributeUsage(System.AttributeTargets.Method)]
	public class RuntimeInitializeOnLoadMethodAttribute : System.Attribute
	{
		public RuntimeInitializeOnLoadMethodAttribute(RuntimeInitializeLoadType loadType) { }
	}
}
