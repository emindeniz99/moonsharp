using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.AssetImporters;
using UnityEngine;

namespace JsEngine.Editor
{
	/// <summary>
	/// Imports .ts, .tsx, .jsx, .mts, .mjs and .js files as <see cref="JsFile"/>, with the text of all files that they import. A mistake in the syntax is an error in the Console
	/// at once. Unity rejects every importer of an extension that two packages claim: with the scripting define symbol JSENGINE_NO_IMPORTER this one claims none, and
	/// can be chosen for a file in the Inspector.
	/// </summary>
#if JSENGINE_NO_IMPORTER
	[ScriptedImporter(1, new string[0], new[] { "ts", "tsx", "jsx", "mts", "mjs", "js" })]
#else
	[ScriptedImporter(1, new[] { "ts", "tsx", "jsx", "mts", "mjs" }, new[] { "js" })]
#endif
	public sealed class JsImporter : ScriptedImporter
	{
		public override void OnImportAsset(AssetImportContext ctx)
		{
			var file = ScriptableObject.CreateInstance<JsFile>();
			var modules = new List<JsFile.Module>();
			// A .d.ts file only tells an editor of types.
			bool isScript = !ctx.assetPath.EndsWith(".d.ts", StringComparison.OrdinalIgnoreCase);
			Add(ctx, modules, ctx.assetPath, File.ReadAllText(ctx.assetPath));

			for (int k = 0; k < modules.Count && isScript; k++)
			{
				string importer = modules[k].Path;
				Module read = Read(ctx, modules[k]);

				if (read == null)
					continue;

				foreach (string specifier in read.Requests)
				{
					List<string> paths = ModulePaths.For(specifier, importer);
					string path = paths.Find(File.Exists);

					// A name without a path is a package.
					if (path == null && specifier[0] != '.' && !specifier.StartsWith("Assets/", StringComparison.Ordinal))
					{
#if JSENGINE_PACKAGES && UNITY_EDITOR
						string mistake = PackageExport.WhyNot(specifier, importer);
#else
						string mistake = "there is no file for import \"" + specifier + "\". For a package of npm there is a tick in Project Settings > JavaScript Engine";
#endif
						if (mistake != null)
							ctx.LogImportError(importer + ": " + mistake, file);
					}
					else if (path == null)
					{
						// Imported again when it is there.
						foreach (string p in paths)
							ctx.DependsOnSourceAsset(p);

						ctx.LogImportError(importer + ": there is no file for import \"" + specifier + "\"", file);
					}
					else if (!modules.Exists(m => m.Path == path))
					{
						ctx.DependsOnSourceAsset(path);
						Add(ctx, modules, path, File.ReadAllText(path));
					}
				}
			}

			file.m_Modules = modules.ToArray();
			// References to the asset hold an id made from this name: it must never change.
			ctx.AddObjectToAsset("script", file);
			ctx.SetMainObject(file);
		}

		static void Add(AssetImportContext ctx, List<JsFile.Module> modules, string path, string code) { modules.Add(new JsFile.Module { Path = path, Code = code }); }

		// What the file imports, or null for one with a mistake.
		static Module Read(AssetImportContext ctx, JsFile.Module file)
		{
			if (file.Path.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
				return null;

			var module = new Module { Name = file.Path };
			string mistake;

			try
			{
				Compiler.CompileModule(JsScripts.NewReader(), module, file.Code, Engine.IsTypeScript(file.Path));
				return module;
			}
			catch (JsError e)
			{
				mistake = e.Message;
			}
			catch (NotSupportedException e)
			{
				mistake = e.Message + " (" + file.Path + ")";
			}

			// Each file says its own mistakes.
			if (file.Path == ctx.assetPath)
				ctx.LogImportError(mistake);

			return null;
		}
	}

	/// <summary>
	/// Unity may have an importer for .js of its own, and then another one has to be chosen for each file. This does it for the files below Assets, but not for those of
	/// WebGL templates and plugins, which are for a browser.
	/// </summary>
	sealed class JsFiles : AssetPostprocessor
	{
#if !JSENGINE_NO_IMPORTER
		static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
		{
			foreach (string path in imported)
				if (IsOurs(path) && !(AssetImporter.GetAtPath(path) is JsImporter))
					AssetDatabase.SetImporterOverride<JsImporter>(path);
		}
#endif

		internal static bool IsOurs(string path)
		{
			return path.StartsWith("Assets/", StringComparison.Ordinal) && path.EndsWith(".js", StringComparison.OrdinalIgnoreCase)
				&& path.IndexOf("/WebGLTemplates/", StringComparison.Ordinal) < 0 && path.IndexOf("/Plugins/", StringComparison.Ordinal) < 0;
		}
	}
}
