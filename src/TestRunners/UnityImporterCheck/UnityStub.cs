// The parts of Unity's API that the importer and UnityAssetsScriptLoader use, written from the 2021.3
// Scripting API (https://docs.unity3d.com/2021.3/Documentation/ScriptReference/). The importer also
// compiled against Unity 2021.1's real assemblies on 2026-12-22, and the whole package against those of
// 2021.3.45f2 and 6000.0.85f1 on 2026-12-23; the behaviour here is only what the documentation says.
using System;
using System.Collections.Generic;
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
		/// <summary>The imported assets of the one Resources folder.</summary>
		public static readonly List<Object> Assets = new List<Object>();

		public static Object[] LoadAll(string path, Type systemTypeInstance)
		{
			return Assets.Where(systemTypeInstance.IsInstanceOfType).ToArray();
		}
	}

	public enum RuntimeInitializeLoadType
	{
		AfterSceneLoad,
		BeforeSceneLoad,
		AfterAssembliesLoaded,
		BeforeSplashScreen,
		SubsystemRegistration
	}

	[AttributeUsage(AttributeTargets.Method)]
	public class RuntimeInitializeOnLoadMethodAttribute : Attribute
	{
		public RuntimeInitializeOnLoadMethodAttribute(RuntimeInitializeLoadType loadType)
		{
			this.loadType = loadType;
		}

		public RuntimeInitializeLoadType loadType { get; }

		/// <summary>Calls the methods of a load type, as Unity does when play mode starts.</summary>
		public static int Run(System.Reflection.Assembly assembly, RuntimeInitializeLoadType loadType)
		{
			int count = 0;
			const System.Reflection.BindingFlags all = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.DeclaredOnly;

			foreach (Type type in assembly.GetTypes())
			{
				foreach (System.Reflection.MethodInfo method in type.GetMethods(all))
				{
					var attribute = (RuntimeInitializeOnLoadMethodAttribute)GetCustomAttribute(method, typeof(RuntimeInitializeOnLoadMethodAttribute));

					if (attribute != null && attribute.loadType == loadType)
					{
						method.Invoke(null, null);
						count++;
					}
				}
			}

			return count;
		}
	}

	public static class Debug
	{
		/// <summary>The lines of the console.</summary>
		public static readonly List<object> Logged = new List<object>();

		public static void Log(object message)
		{
			Logged.Add(message);
		}

		public static void LogWarning(object message)
		{
			Logged.Add("warning: " + message);
		}

		public static void LogErrorFormat(string format, params object[] args)
		{
			Console.WriteLine("LogError: " + format, args);
		}
	}
}

namespace UnityEditor
{
	[AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
	public sealed class MenuItem : Attribute
	{
		public MenuItem(string itemName)
		{
			menuItem = itemName;
		}

		public string menuItem;
	}

	public static class TypeCache
	{
		/// <summary>The class whose marked methods the project has.</summary>
		public static Type Project;

		public static IList<System.Reflection.MethodInfo> GetMethodsWithAttribute<T>() where T : Attribute
		{
			const System.Reflection.BindingFlags all = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
			return Project.GetMethods(all).Where(m => m.IsDefined(typeof(T), false)).ToList();
		}
	}
}

namespace UnityEditor.Build
{
	public interface IOrderedCallback
	{
		int callbackOrder { get; }
	}

	public interface IUnityLinkerProcessor : IOrderedCallback
	{
		string GenerateAdditionalLinkXmlFile(Reporting.BuildReport report, UnityLinker.UnityLinkerBuildPipelineData data);
	}
}

namespace UnityEditor.Build.Reporting
{
	public class BuildReport
	{
	}
}

namespace UnityEditor.UnityLinker
{
	public class UnityLinkerBuildPipelineData
	{
	}
}

namespace UnityEditor.PackageManager
{
	public class PackageInfo
	{
		/// <summary>The folders of the installed packages, by name.</summary>
		public static readonly Dictionary<string, string> Installed = new Dictionary<string, string>();

		public string resolvedPath { get; private set; }

		public static PackageInfo FindForAssetPath(string assetPath)
		{
			string[] parts = assetPath.Split('/');
			return parts[0] == "Packages" && Installed.TryGetValue(parts[1], out string folder) ? new PackageInfo { resolvedPath = folder } : null;
		}
	}
}

namespace UnityEditor.AssetImporters
{
	public class AssetImportContext
	{
		readonly Dictionary<string, UnityEngine.Object> m_Objects = new Dictionary<string, UnityEngine.Object>();

		public AssetImportContext(string assetPath)
		{
			this.assetPath = assetPath;
		}

		public string assetPath { get; }

		public UnityEngine.Object mainObject { get; private set; }

		public void AddObjectToAsset(string identifier, UnityEngine.Object obj)
		{
			m_Objects.Add(identifier, obj);
		}

		public void SetMainObject(UnityEngine.Object obj)
		{
			if (!m_Objects.ContainsValue(obj))
				throw new InvalidOperationException("the main object is not part of the asset");

			// Unity names the main object after the file, without its last extension.
			obj.name = Path.GetFileNameWithoutExtension(assetPath);
			mainObject = obj;
		}
	}

	public abstract class ScriptedImporter
	{
		public abstract void OnImportAsset(AssetImportContext ctx);
	}

	[AttributeUsage(AttributeTargets.Class, Inherited = false)]
	public class ScriptedImporterAttribute : Attribute
	{
		public ScriptedImporterAttribute(int version, string ext) : this(version, new[] { ext }, null)
		{
		}

		public ScriptedImporterAttribute(int version, string[] exts, string[] overrideExts)
		{
			fileExtensions = exts;
			overrideFileExtensions = overrideExts;
		}

		public string[] fileExtensions { get; }

		public string[] overrideFileExtensions { get; }
	}
}
