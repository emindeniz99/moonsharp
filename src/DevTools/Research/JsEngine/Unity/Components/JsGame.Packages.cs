#if JSENGINE_PACKAGES // a tick in Project Settings > JavaScript Engine
using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace JsEngine
{
	// Packages of npm in the folder node_modules beside Assets. The editor reads them there; a finished game has those files that its scripts reach in the asset
	// Resources/JsPackages, which Editor/PackageExport.cs writes. A project without the folder uses the asset in the editor too.
	public static partial class JsGame
	{
		internal const string PackageAsset = "JsPackages";
		static readonly Dictionary<string, string> s_PackageFiles = new Dictionary<string, string>(); // by path

		static bool HasPackageFile(string path) { return s_PackageFiles.ContainsKey(path) || IsOnDisk(path); }

		static string ReadPackageFile(string path)
		{
			string code;
			return s_PackageFiles.TryGetValue(path, out code) ? code : File.ReadAllText(path);
		}

		static bool IsOnDisk(string path)
		{
#if UNITY_EDITOR
			return JsScripts.IsOfPackage(path) && File.Exists(path);
#else
			return false;
#endif
		}

		static void FindPackages()
		{
			s_PackageFiles.Clear();

			// New scripts come with all that they need of packages, and what the game has can be an older one.
			if (Scripts != null)
				foreach (KeyValuePair<string, string> file in Scripts.Files)
					if (JsScripts.IsOfPackage(file.Key))
						s_PackageFiles[file.Key] = file.Value;

#if UNITY_EDITOR
			if (Directory.Exists("node_modules"))
				return;
#endif
			JsFile all = s_PackageFiles.Count > 0 ? null : Resources.Load<JsFile>(PackageAsset);

			if (all != null)
				foreach (JsFile.Module file in all.m_Modules)
					s_PackageFiles[file.Path] = file.Code;
		}
	}
}
#endif
