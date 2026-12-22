// The parts of Unity's API that the importer and UnityAssetsScriptLoader use, written from the 2021.3
// Scripting API (https://docs.unity3d.com/2021.3/Documentation/ScriptReference/). The names and
// signatures are Unity's, as src/MoonSharp.UnityImporter compiles against the real assemblies; the
// behaviour is only what the documentation says.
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
