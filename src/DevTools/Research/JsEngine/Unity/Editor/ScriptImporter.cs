using System.IO;
using UnityEditor.AssetImporters;
using UnityEngine;

namespace JsEngine.Editor
{
	/// <summary>
	/// Imports TypeScript files and JavaScript modules as text assets, so they load like .txt files: from a TextAsset field, Resources or an asset bundle.
	/// .js is only offered for single files (the Importer menu in the Inspector), since other packages have files of that kind that are none of ours.
	/// Unity rejects every importer of an extension that two importers claim: with the scripting define symbol JSENGINE_NO_IMPORTER this one claims none.
	/// </summary>
#if JSENGINE_NO_IMPORTER
	[ScriptedImporter(1, new string[0], new[] { "ts", "mts", "mjs", "cjs", "js" })]
#else
	[ScriptedImporter(1, new[] { "ts", "mts", "mjs", "cjs" }, new[] { "js" })]
#endif
	public class ScriptImporter : ScriptedImporter
	{
		public override void OnImportAsset(AssetImportContext ctx)
		{
			// ReadAllText leaves the byte order mark out, as TextAsset.text does for a .txt file.
			var script = new TextAsset(File.ReadAllText(ctx.assetPath));

			// References to the asset hold an id made from this name: it must never change.
			ctx.AddObjectToAsset("script", script);
			ctx.SetMainObject(script);
		}
	}
}
