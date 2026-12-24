// The parts of UnityEditor that the samples use, written from the 2021.3 Scripting API: the assets are files.
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace UnityEditor
{
	public class MonoScript : TextAsset
	{
		public readonly string Path;
		MonoScript(string path) : base("") { Path = path; }
		public static MonoScript FromMonoBehaviour(MonoBehaviour behaviour)
		{
			string name = behaviour.GetType().Name;
			return new MonoScript(AssetDatabase.Samples + "/" + name + "/" + name + ".cs");
		}
	}

	public static class AssetDatabase
	{
		public static string Samples;
		static readonly Dictionary<Object, string> s_Paths = new Dictionary<Object, string>();

		public static string GetAssetPath(Object asset)
		{
			return asset is MonoScript ? ((MonoScript)asset).Path : s_Paths[asset];
		}

		public static T LoadAssetAtPath<T>(string path) where T : Object
		{
			if (!File.Exists(path))
				return null;
			var asset = new TextAsset(File.ReadAllText(path)) { name = Path.GetFileNameWithoutExtension(path) };
			s_Paths.Add(asset, path);
			return (T)(Object)asset;
		}
	}
}
