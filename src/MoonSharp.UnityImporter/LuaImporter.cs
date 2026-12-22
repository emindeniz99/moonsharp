using System.IO;
using UnityEditor.AssetImporters;
using UnityEngine;

namespace MoonSharp.UnityImporter
{
	/// <summary>
	/// Imports .lua files as text assets, so they load like .txt files: from Resources, asset bundles or a
	/// serialized TextAsset field.
	///
	/// Unity rejects every importer of an extension that two importers claim. With the scripting define
	/// symbol MOONSHARP_NO_LUA_IMPORTER this one claims nothing, and is only offered for single files
	/// (the Importer menu in the Inspector, or AssetDatabase.SetImporterOverride).
	/// </summary>
#if MOONSHARP_NO_LUA_IMPORTER
	[ScriptedImporter(1, new string[0], new[] { "lua" })]
#else
	[ScriptedImporter(1, "lua")]
#endif
	public class LuaImporter : ScriptedImporter
	{
		public override void OnImportAsset(AssetImportContext ctx)
		{
			// Without its byte order mark, as TextAsset.text gives a .txt file.
			var script = new TextAsset(File.ReadAllText(ctx.assetPath));

			// References to the asset hold an id made from this name: it must never change.
			ctx.AddObjectToAsset("script", script);
			ctx.SetMainObject(script);
		}
	}
}
