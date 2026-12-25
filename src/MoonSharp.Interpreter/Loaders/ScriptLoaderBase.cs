using System;
using System.Collections.Generic;
using System.Text;

namespace MoonSharp.Interpreter.Loaders
{
	/// <summary>
	/// A base implementation of IScriptLoader, offering resolution of module names.
	/// </summary>
	public abstract class ScriptLoaderBase : IScriptLoader
	{
		/// <summary>
		/// Checks if a script file exists. 
		/// </summary>
		/// <param name="name">The script filename.</param>
		/// <returns></returns>
		public abstract bool ScriptFileExists(string name);

		/// <summary>
		/// Opens a file for reading the script code.
		/// It can return either a string, a byte[] or a Stream.
		/// If a byte[] is returned, the content is assumed to be a serialized (dumped) bytecode. If it's a string, it's
		/// assumed to be either a script or the output of a string.dump call. If a Stream, autodetection takes place.
		/// </summary>
		/// <param name="file">The file.</param>
		/// <param name="globalContext">The global context.</param>
		/// <returns>
		/// A string, a byte[] or a Stream.
		/// </returns>
		public abstract object LoadFile(string file, Table globalContext);


		/// <summary>
		/// Resolves the name of a module on a set of paths.
		/// </summary>
		/// <param name="modname">The modname.</param>
		/// <param name="paths">The paths.</param>
		/// <returns></returns>
		protected virtual string ResolveModuleName(string modname, string[] paths)
		{
			if (paths == null) 
				return null;

			foreach (string path in paths)
			{
				string file = ExpandPath(path, modname);

				if (ScriptFileExists(file))
					return file;
			}

			return null;
		}

		static string ExpandPath(string path, string modname)
		{
			return path.Replace("?", modname.Replace('.', '/'));
		}

		/// <summary>
		/// Resolves the name of a module to a filename (which will later be passed to OpenScriptFile).
		/// The resolution tries the paths in package.path first, then those of the LUA_PATH global variable,
		/// or of the ModulePaths array when that variable does not exist, that package.path does not list.
		/// With IgnoreLuaPathGlobal, only ModulePaths is used. Override to provide a different behaviour.
		/// </summary>
		/// <param name="modname">The modname.</param>
		/// <param name="globalContext">The global context.</param>
		/// <returns></returns>
		public virtual string ResolveModuleName(string modname, Table globalContext)
		{
			string[] paths = GetModulePaths(globalContext);

			if (paths == null)
				return null;

			long length = 0;

			foreach (string path in paths)
				length += 16 + FileNameLength(path, modname);

			if (length < 1 << 16)
				return ResolveModuleName(modname, paths);

			// A script chose a long name, long paths or many: one after the other, so that its limits are asked between them.
			foreach (string path in paths)
			{
				CountPath(globalContext.OwnerScript, path, modname, 0);
				string file = ResolveModuleName(modname, new[] { path });

				if (file != null)
					return file;
			}

			return null;
		}

		/// <summary>
		/// Asks the memory limit before a list of paths is split: each part is an object, also one of a character.
		/// </summary>
		internal static string CheckPathList(Script script, string path)
		{
			if (script != null)
				script.CheckBuffer((int)Math.Min(20L * path.Length, int.MaxValue));

			return path;
		}

		/// <summary>
		/// Asks the limits of the script before <see cref="ExpandPath"/>: the name goes into each '?', so the file name
		/// can be as long as both multiplied. <paramref name="written"/> is the length of the text that it is added to.
		/// </summary>
		internal static void CountPath(Script script, string path, string modname, int written)
		{
			long length = FileNameLength(path, modname);
			CoreLib.StringLib.LongText.CheckLength(written + length + 16);

			if (script != null)
			{
				script.CheckBuffer(written + (int)length + 16);
				script.MainProcessor.WorkInCall(16 + (int)(length >> 3));
			}
		}

		static long FileNameLength(string path, string modname)
		{
			long length = path.Length;

			if (modname.Length > 1)
				foreach (char c in path)
					if (c == '?')
						length += modname.Length - 1;

			return length;
		}

		string[] GetModulePaths(Table globalContext)
		{
			if (this.IgnoreLuaPathGlobal)
				return this.ModulePaths;

			string[] paths = this.ModulePaths;
			DynValue luaPath = globalContext.RawGet("LUA_PATH");

			if (luaPath != null && luaPath.Type == DataType.String)
				paths = UnpackStringPaths(CheckPathList(globalContext.OwnerScript, luaPath.String));

			// package.path holds the script's own paths (it starts empty), searched before the host's.
			DynValue package = globalContext.RawGet("package");

			if (package == null || package.Type != DataType.Table)
				return paths;

			string packagePath = package.Table.Get("path").CastToStringPlain();

			if (packagePath == null)
				throw new ScriptRuntimeException("'package.path' must be a string") { DoNotDecorateMessage = true };

			var all = new List<string>(UnpackStringPaths(CheckPathList(globalContext.OwnerScript, packagePath)));
			var known = new DataStructs.KeySet<string>(all.ToArray());

			if (paths != null)
				foreach (string path in paths)
					if (known.Add(path))
						all.Add(path);

			return all.ToArray();
		}

		/// <summary>
		/// The files that the default resolution tries for a module, as require lists them when it fails.
		/// </summary>
		internal string DescribeMissingModule(string modname, Table globalContext)
		{
			var sb = new StringBuilder();
			string[] paths = GetModulePaths(globalContext);

			if (paths != null)
				foreach (string path in paths)
				{
					CountPath(globalContext.OwnerScript, path, modname, sb.Length);
					sb.Append("\n\tno file '").Append(ExpandPath(path, modname)).Append('\'');
				}

			return sb.Length > 0 ? sb.ToString() : "\n\tno path to search: set ModulePaths of the script loader, to { \"?.lua\" } for example";
		}

		/// <summary>
		/// Gets or sets the paths that the "require" function searches, with "?" in the place of the module's name: "scripts/?.lua".
		/// If null, the default, only package.path and the global LUA_PATH are searched, which a new script does not have.
		/// <see cref="GetDefaultEnvironmentPaths"/> gives "?;?.lua" or the paths of the environment variables.
		/// </summary>
		public string[] ModulePaths { get; set; }

		/// <summary>
		/// Unpacks a string path in a form like "?;?.lua" to an array
		/// </summary>
		public static string[] UnpackStringPaths(string str)
		{
			string[] paths = Array.ConvertAll(str.Split(new char[] { ';' }, StringSplitOptions.RemoveEmptyEntries), s => s.Trim());
			return Array.FindAll(paths, s => s.Length > 0);
		}

		/// <summary>
		/// Gets the default environment paths.
		/// </summary>
		public static string[] GetDefaultEnvironmentPaths()
		{
			string[] modulePaths = null;

			if (modulePaths == null)
			{
				string env = Script.GlobalOptions.Platform.GetEnvironmentVariable("MOONSHARP_PATH");
				if (!string.IsNullOrEmpty(env)) modulePaths = UnpackStringPaths(env);

				if (modulePaths == null)
				{
					env = Script.GlobalOptions.Platform.GetEnvironmentVariable("LUA_PATH");
					if (!string.IsNullOrEmpty(env)) modulePaths = UnpackStringPaths(env);
				}

				if (modulePaths == null)
					modulePaths = UnpackStringPaths("?;?.lua");
			}

			return modulePaths;
		}



		/// <summary>
		/// Resolves a filename [applying paths, etc.]
		/// </summary>
		/// <param name="filename">The filename.</param>
		/// <param name="globalContext">The global context.</param>
		/// <returns></returns>
		public virtual string ResolveFileName(string filename, Table globalContext)
		{
			return filename;
		}

		/// <summary>
		/// Gets or sets a value indicating whether the LUA_PATH global and package.path are checked or not to get the path where modules
		/// are contained. If true, neither is checked, and only ModulePaths is used.
		/// </summary>
		public bool IgnoreLuaPathGlobal { get; set; }
	}
}
