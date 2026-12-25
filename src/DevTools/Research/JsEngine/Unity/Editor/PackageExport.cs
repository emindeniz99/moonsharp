#if JSENGINE_PACKAGES && UNITY_EDITOR // a tick in Project Settings > JavaScript Engine; the tests compile this for a player too
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace JsEngine.Editor
{
	/// <summary>
	/// The files of node_modules that the scripts of the project reach, as one asset for players. Each build writes it anew if there is the folder node_modules. With the asset in
	/// version control another machine needs no npm to build or to play the game.
	/// </summary>
	sealed class PackageExport : IPreprocessBuildWithReport
	{
		const string Asset = "Assets/Resources/" + JsGame.PackageAsset + ".asset";

		public int callbackOrder { get { return 0; } }

		public void OnPreprocessBuild(BuildReport report)
		{
			if (Directory.Exists("node_modules"))
				Write();
		}

		[MenuItem("Assets/Write Packages of Scripts", false, 82)]
		static void Write()
		{
			JsFile.Module[] files = Collect().Select(f => new JsFile.Module { Path = f.Key, Code = f.Value }).ToArray();
			var asset = AssetDatabase.LoadAssetAtPath<JsFile>(Asset);

			if (asset == null && files.Length == 0 || asset != null && files.Select(f => f.Path + "\n" + f.Code).SequenceEqual(asset.m_Modules.Select(f => f.Path + "\n" + f.Code)))
				return;

			if (asset != null)
			{
				asset.m_Modules = files;
				EditorUtility.SetDirty(asset);
			}
			else
			{
				if (!AssetDatabase.IsValidFolder("Assets/Resources"))
					AssetDatabase.CreateFolder("Assets", "Resources");

				asset = ScriptableObject.CreateInstance<JsFile>();
				asset.m_Modules = files;
				AssetDatabase.CreateAsset(asset, Asset);
			}

			AssetDatabase.SaveAssets();
			Debug.Log("JavaScript: " + Asset + " has " + files.Length + " files of packages, " + files.Sum(f => f.Code.Length) / 1000 + " KB");
		}

		static JsPackages Packages { get { return new JsPackages(path => JsScripts.IsOfPackage(path) && File.Exists(path), File.ReadAllText); } }

		// By path.
		internal static IDictionary<string, string> Collect()
		{
			JsPackages packages = Packages;
			var mistakes = new List<string>();
			var options = new EngineOptions { ModuleLoader = Load };
#if JSENGINE_JSX
			options.Libraries.Add(JsJsx.Library);
#endif
			options.Libraries.Add(packages.Library);

			using (var engine = new Engine(options))
			{
				IDictionary<string, string> files = packages.Collect(engine, ScriptExport.Paths(), mistakes);

				// One with a mistake can be a file that no component has.
				foreach (string mistake in mistakes)
					Debug.LogWarning("JavaScript: " + mistake);

				return files;
			}
		}

		static JsSource Load(string specifier, string importer)
		{
			string path = ModulePaths.For(specifier, importer).Find(p => p.StartsWith("Assets/", StringComparison.Ordinal) && File.Exists(p));
			return path != null ? new JsSource(path, File.ReadAllText(path)) : null;
		}

		// For the importer: null if there is one, or why not.
		internal static string WhyNot(string package, string importer)
		{
			PackageFiles files = Packages.NewFiles(new Runtime());
			return files.Find(package, importer, false) != null ? null : files.Mistake ?? "there is no package for import \"" + package + "\". Run npm install in the folder of the project, beside Assets";
		}
	}
}
#endif
