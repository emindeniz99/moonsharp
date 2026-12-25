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

	public struct Hash128
	{
		string m_Text;

		public static Hash128 Compute(string data)
		{
			return new Hash128 { m_Text = data };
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

		public static void LogError(object message)
		{
			Logged.Add("error: " + message);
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

		public MenuItem(string itemName, bool isValidateFunction) : this(itemName)
		{
			validate = isValidateFunction;
		}

		public string menuItem;
		public bool validate;
	}

	public static class Menu
	{
		public static readonly HashSet<string> Checked = new HashSet<string>();

		public static void SetChecked(string menuPath, bool isChecked)
		{
			if (isChecked)
				Checked.Add(menuPath);
			else
				Checked.Remove(menuPath);
		}
	}

	[AttributeUsage(AttributeTargets.Method)]
	public class InitializeOnLoadMethodAttribute : Attribute
	{
	}

	public class AssetPostprocessor
	{
	}

	public enum PlayModeStateChange
	{
		EnteredEditMode,
		ExitingEditMode,
		EnteredPlayMode,
		ExitingPlayMode
	}

	public static class EditorApplication
	{
		public delegate void CallbackFunction();

		public static CallbackFunction delayCall;
		public static bool isPlaying, isPlayingOrWillChangePlaymode;
		public static event Action<PlayModeStateChange> playModeStateChanged;

		public static void Play(bool play)
		{
			isPlayingOrWillChangePlaymode = play;
			playModeStateChanged?.Invoke(play ? PlayModeStateChange.ExitingEditMode : PlayModeStateChange.ExitingPlayMode);
			isPlaying = play;
			playModeStateChanged?.Invoke(play ? PlayModeStateChange.EnteredPlayMode : PlayModeStateChange.EnteredEditMode);
		}

		/// <summary>The next frame of the editor.</summary>
		public static void Frame()
		{
			CallbackFunction calls = delayCall;
			delayCall = null;
			calls?.Invoke();
		}
	}

	public static class BuildPipeline
	{
		public static bool isBuildingPlayer;
	}

	public static class FileUtil
	{
		public static string GetPhysicalPath(string logicalPath)
		{
			return logicalPath;
		}
	}

	public class AssetImporter
	{
		public static AssetImporter GetAtPath(string path)
		{
			return path.EndsWith(".lua", StringComparison.OrdinalIgnoreCase) && AssetDatabase.LuaFilesHaveAnImporter ? new MoonSharp.UnityImporter.LuaImporter() : null;
		}
	}

	/// <summary>
	/// The .lua files under Assets of the current folder. As Unity documents it, an asset is imported again when its file
	/// has changed, or a custom dependency that its importer named.
	/// </summary>
	public static class AssetDatabase
	{
		class Asset
		{
			public string Source, Dependency;
			public UnityEngine.Hash128 Hash;
			public UnityEngine.TextAsset Text;
		}

		static readonly Dictionary<string, Asset> s_Assets = new Dictionary<string, Asset>();
		static readonly Dictionary<string, UnityEngine.Hash128> s_Dependencies = new Dictionary<string, UnityEngine.Hash128>();
		static bool s_Importing;

		public static bool LuaFilesHaveAnImporter = true;
		public static int Imports;

		public static string TextOf(string path)
		{
			return s_Assets[path].Text.text;
		}

		public static bool IsAssetImportWorkerProcess()
		{
			return false;
		}

		public static string[] GetAllAssetPaths()
		{
			return Directory.GetFiles("Assets", "*", SearchOption.AllDirectories).Select(p => p.Replace('\\', '/')).OrderBy(p => p, StringComparer.Ordinal).ToArray();
		}

		public static void RegisterCustomDependency(string dependency, UnityEngine.Hash128 hashOfValue)
		{
			if (s_Importing)
				throw new InvalidOperationException("RegisterCustomDependency during an import");

			s_Dependencies[dependency] = hashOfValue;
		}

		public static void Refresh()
		{
			string[] files = GetAllAssetPaths().Where(p => AssetImporter.GetAtPath(p) != null).ToArray();

			var imported = new List<string>();

			foreach (string gone in s_Assets.Keys.Except(files).ToArray())
				s_Assets.Remove(gone);

			foreach (string file in files)
			{
				string source = File.ReadAllText(file);

				if (s_Assets.TryGetValue(file, out Asset asset) && asset.Source == source && asset.Hash.Equals(HashOf(asset.Dependency)))
					continue;

				var ctx = new AssetImporters.AssetImportContext(file);
				s_Importing = true;
				new MoonSharp.UnityImporter.LuaImporter().OnImportAsset(ctx);
				s_Importing = false;
				Imports++;
				imported.Add(file);
				s_Assets[file] = new Asset { Source = source, Dependency = ctx.CustomDependency, Hash = HashOf(ctx.CustomDependency), Text = (UnityEngine.TextAsset)ctx.mainObject };
			}

			UnityEngine.Resources.Assets.Clear();
			UnityEngine.Resources.Assets.AddRange(s_Assets.Where(a => a.Key.Contains("/Resources/MoonSharp/Scripts/")).Select(a => a.Value.Text));

			// Unity finds the method by its name.
			if (imported.Count > 0)
				typeof(MoonSharp.UnityImporter.ReloadInPlayMode).GetMethod("OnPostprocessAllAssets", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)
					.Invoke(null, new object[] { imported.ToArray(), new string[0], new string[0], new string[0] });
		}

		static UnityEngine.Hash128 HashOf(string dependency)
		{
			return dependency != null && s_Dependencies.TryGetValue(dependency, out UnityEngine.Hash128 hash) ? hash : new UnityEngine.Hash128();
		}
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

	public interface IPreprocessBuildWithReport : IOrderedCallback
	{
		void OnPreprocessBuild(Reporting.BuildReport report);
	}

	public class BuildFailedException : Exception
	{
		public BuildFailedException(string message) : base(message)
		{
		}

		public BuildFailedException(Exception innerException) : base("", innerException)
		{
		}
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

		public string CustomDependency { get; private set; }

		public void DependsOnCustomDependency(string dependency)
		{
			CustomDependency = dependency;
		}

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

	public abstract class ScriptedImporter : AssetImporter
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
