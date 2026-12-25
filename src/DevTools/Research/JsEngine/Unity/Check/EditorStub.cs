// The few types of UnityEditor that the editor scripts use, from the 2021.3 Scripting API.
using System;
using System.IO;

namespace UnityEditor
{
	[AttributeUsage(AttributeTargets.Method)]
	public class MenuItem : Attribute { public MenuItem(string itemName) { } }

	public static class Selection { public static UnityEngine.Object activeObject { get { return null; } } }

	public static class AssetDatabase
	{
		public static string GetAssetPath(UnityEngine.Object o) { return ""; }
		public static void Refresh() { }
	}
}

namespace UnityEditor.AssetImporters
{
	public class AssetImportContext
	{
		public AssetImportContext(string path) { assetPath = path; }
		public string assetPath { get; }
		public UnityEngine.Object mainObject { get; private set; }
		public void AddObjectToAsset(string identifier, UnityEngine.Object obj) { }

		public void SetMainObject(UnityEngine.Object obj)
		{
			obj.name = Path.GetFileNameWithoutExtension(assetPath); // Unity names it after the file
			mainObject = obj;
		}
	}

	public abstract class ScriptedImporter
	{
		public abstract void OnImportAsset(AssetImportContext ctx);
	}

	[AttributeUsage(AttributeTargets.Class)]
	public class ScriptedImporterAttribute : Attribute
	{
		public ScriptedImporterAttribute(int version, string ext) { }
		public ScriptedImporterAttribute(int version, string[] exts, string[] overrideExts) { fileExtensions = exts; }
		public readonly string[] fileExtensions;
	}
}
