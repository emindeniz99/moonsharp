// The few types of UnityEditor.AssetImporters that ScriptImporter uses, from the 2021.3 Scripting API.
using System;
using System.IO;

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
