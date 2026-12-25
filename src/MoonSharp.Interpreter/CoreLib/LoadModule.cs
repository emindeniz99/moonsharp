// Disable warnings about XML documentation
#pragma warning disable 1591

using System;
using System.Text;
using MoonSharp.Interpreter.CoreLib.StringLib;
using MoonSharp.Interpreter.Debugging;
using MoonSharp.Interpreter.Loaders;

namespace MoonSharp.Interpreter.CoreLib
{
	/// <summary>
	/// Class implementing loading Lua functions like 'require', 'load', etc.
	/// </summary>
	[MoonSharpModule]
	public class LoadModule
	{
		public static void MoonSharpInit(Table globalTable, Table ioTable)
		{
			DynValue package = globalTable.Get("package");

			if (package.IsNil())
			{
				package = DynValue.NewTable(globalTable.OwnerScript);
				globalTable["package"] = package;
			}
			else if (package.Type != DataType.Table)
			{
				throw new InternalErrorException("'package' global variable was found and it is not a table");
			}

			string cfg = System.IO.Path.DirectorySeparatorChar + "\n;\n?\n!\n-\n";
			package.Table.Set("config", DynValue.NewString(cfg));

			// package.path holds the paths a script adds. It starts empty rather than as a copy of the loader's
			// ModulePaths, which hosts often set, or replace with a new loader, after the Script is created:
			// ScriptLoaderBase searches them after package.path.
			Script script = globalTable.OwnerScript;
			package.Table.Set("path", DynValue.NewString(""));
			package.Table.Set("preload", DynValue.NewTable(script));

			Table pkg = package.Table;
			DynValue searchers = DynValue.NewTable(script);
			searchers.Table.Set(1, CallbackFunction.NewInternal((context, args) => SearchPreload(context, pkg, args), "searcher_preload"));
			searchers.Table.Set(2, CallbackFunction.NewInternal(SearchLoader, "searcher_loader"));
			package.Table.Set("searchers", searchers);
			// The Lua 5.1 name, which Lua 5.2 keeps for compatibility.
			if (!script.Lua55)
				package.Table.Set("loaders", searchers);

			// No C libraries: an empty cpath, and loadlib answers as a Lua 5.2 built without them does.
			package.Table.Set("cpath", DynValue.NewString(""));
			package.Table.Set("loadlib", CallbackFunction.NewInternal((context, args) => DynValue.NewTuple(DynValue.Nil,
				DynValue.NewString("dynamic libraries not enabled; check your Lua installation"), DynValue.NewString("absent")), "loadlib"));
			package.Table.Set("searchpath", CallbackFunction.NewInternal(SearchPath, "searchpath"));

			// As in Lua 5.2, package.loaded holds _G and package too (the libraries add themselves as they register).
			DynValue loaded = pkg.RawGet("loaded");

			if (loaded == null || loaded.Type != DataType.Table)
				pkg.Set("loaded", loaded = DynValue.NewTable(script));

			loaded.Table.Set("_G", DynValue.NewTable(globalTable));
			loaded.Table.Set("package", package);
		}

		// package.searchpath (name, path [, sep [, rep]]): the first file of path, with each '?' replaced by name (its
		// sep, '.' by default, replaced by rep, the directory separator), that the script loader finds, as require
		// would load it; otherwise nil and the files tried.
		static DynValue SearchPath(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			string name = args.AsType(0, "searchpath", DataType.String, false).String;
			string path = args.AsType(1, "searchpath", DataType.String, false).String;
			DynValue sep = args.AsType(2, "searchpath", DataType.String, true);
			DynValue rep = args.AsType(3, "searchpath", DataType.String, true);

			string s = sep.IsNil() ? "." : sep.String;
			if (s.Length > 0)
				name = Replace(executionContext, name, s, rep.IsNil() ? System.IO.Path.DirectorySeparatorChar.ToString() : rep.String);

			ScriptLoaderBase loader = executionContext.GetScript().Options.ScriptLoader as ScriptLoaderBase;
			var tried = new StringBuilder();
			Script script = executionContext.GetScript();

			foreach (string template in ScriptLoaderBase.CheckPathList(script, path).Split(';'))
			{
				if (template.Length == 0)
					continue;

				ScriptLoaderBase.CountPath(script, template, name, tried.Length);

				string file = template.Replace("?", name);

				if (loader != null && loader.ScriptFileExists(file))
					return DynValue.NewString(file);

				tried.Append("\n\tno file '").Append(file).Append('\'');
			}

			return DynValue.NewTuple(DynValue.Nil, DynValue.NewString(tried.ToString()));
		}

		// string.Replace, for a text that can become as long as the two lengths multiplied.
		static string Replace(ScriptExecutionContext executionContext, string text, string old, string by)
		{
			if ((long)text.Length * (old.Length + by.Length) <= 1 << 16)
				return text.Replace(old, by);

			var result = new StringBuilder();
			int from = 0;

			while (true)
			{
				int at = StringLib.LuaPatterns.IndexOfPlain(executionContext.Processor, text, old, from);
				int length = (at < 0 ? text.Length : at) - from;
				StringLib.LongText.CheckLength(result.Length + (long)length + by.Length);
				executionContext.CheckBuffer(result.Length + length + by.Length);
				result.Append(text, from, length);

				if (at < 0)
					return result.ToString();

				result.Append(by);
				executionContext.LibraryWork(1 + ((length + by.Length) >> 4));
				from = at + old.Length;
			}
		}

		// package.searchers[1]: the loader stored in package.preload[modname].
		static DynValue SearchPreload(ScriptExecutionContext executionContext, Table package, CallbackArguments args)
		{
			string name = args.AsType(0, "require", DataType.String, false).String;
			DynValue preload = package.Get("preload");
			DynValue loader = preload.Type == DataType.Table ? preload.Table.Get(name) : DynValue.Nil;

			if (loader.IsNil())
				return DynValue.NewString("\n\tno field package.preload['" + name + "']");

			return executionContext.Lua55 ? DynValue.NewTuple(loader, DynValue.NewString(":preload:")) : loader;
		}

		// package.searchers[2]: a Lua chunk found by the script loader (through package.path and
		// ModulePaths for loaders based on ScriptLoaderBase). Its extra value is the file name.
		static DynValue SearchLoader(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			string name = args.AsType(0, "require", DataType.String, false).String;
			Script S = executionContext.GetScript();
			IScriptLoader loader = S.Options.ScriptLoader;
			string file = null;

			try
			{
				file = loader.ResolveModuleName(name, S.Globals);

				if (file == null)
				{
					ScriptLoaderBase paths = loader as ScriptLoaderBase;

					return DynValue.NewString(paths != null
						? paths.DescribeMissingModule(name, S.Globals)
						: "\n\tno module '" + name + "' in " + loader.GetType().Name);
				}

				return DynValue.NewTuple(S.LoadFile(file, null, file, ChunkMode(S, null, BinaryChunks.FromScriptLoader)), DynValue.NewString(file));
			}
			catch (SyntaxErrorException ex) when (NameTheModule(ex, name, file))
			{
				throw; // never reached: the filter says no
			}
			catch (Exception ex) when (!(ex is InterpreterException))
			{
				// The loader could not read a file that is there: a Lua error, as from dofile and loadfile.
				throw new ScriptRuntimeException("error loading module '{0}'{1}:\n\t{2}", name,
					file != null ? " from file '" + file + "'" : "", IoModule.IoErrorText(ex)) { DoNotDecorateMessage = true };
			}
		}



		// A module that does not compile: Lua puts the module and its file before the message. The filter writes it
		// and lets the exception pass as the syntax error that it is.
		static bool NameTheModule(SyntaxErrorException ex, string name, string file)
		{
			ex.DecoratedMessage = "error loading module '" + name + "' from file '" + file + "':\n\t" + ex.DecoratedMessage;
			return false;
		}

		// load's mode argument for a chunk that a script loads: without its 'b' when the host allows dumps less than
		// this function needs.
		static string ChunkMode(Script script, string mode, BinaryChunks needs)
		{
			if (script.Options.BinaryChunks <= needs)
				return mode;

			return mode == null ? "t" : mode.Replace("b", "");
		}

		// load (ld [, source [, mode [, env]]])
		// ----------------------------------------------------------------
		// Loads a chunk.
		//
		// If ld is a string, the chunk is this string.
		//
		// If there are no syntactic errors, returns the compiled chunk as a function;
		// otherwise, returns nil plus the error message.
		//
		// source is used as the source of the chunk for error messages and debug
		// information (see §4.9). When absent, it defaults to ld, if ld is a string,
		// or to "=(load)" otherwise.
		//
		// The string mode controls whether the chunk can be text or binary: "b" (only binary chunks), "t" (only
		// text chunks) or "bt" (both, the default).
		[MoonSharpModuleMethod]
		public static DynValue load(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			return load_impl(executionContext, args, null);
		}

		// loadsafe (ld [, source [, mode [, env]]])
		// ----------------------------------------------------------------
		// Same as load, except that "env" defaults to the current environment of the function
		// calling load, instead of the actual global environment.
		[MoonSharpModuleMethod]
		public static DynValue loadsafe(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			return load_impl(executionContext, args, GetSafeDefaultEnv(executionContext));
		}

		// loadstring (string [, chunkname [, mode [, env]]])
		// ----------------------------------------------------------------
		// Lua 5.1's name for load. Lua 5.2's default build (LUA_COMPAT_ALL) keeps it as the same function, readers
		// included, so it is load under another name; only the name in its argument errors differs.
		[MoonSharpModuleMethod]
		public static DynValue loadstring(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			return load_impl(executionContext, args, null, "loadstring");
		}

		public static DynValue load_impl(ScriptExecutionContext executionContext, CallbackArguments args, Table defaultEnv)
		{
			return load_impl(executionContext, args, defaultEnv, "load");
		}

		private static DynValue load_impl(ScriptExecutionContext executionContext, CallbackArguments args, Table defaultEnv, string funcName)
		{
			try
			{
				Script S = executionContext.GetScript();
				DynValue ld = args[0];
				string script;

				if (ld.Type == DataType.Function || ld.Type == DataType.ClrFunction)
				{
					var pieces = new StringBuilder();

					// Lua 5.2's generic_reader: nil, nothing or "" ends the chunk; a number is its text; an error
					// raised by the reader is load's error result.
					while (true)
					{
						DynValue ret;

						try
						{
							ret = S.Call(ld).ToScalar();
						}
						catch (ScriptRuntimeException ex)
						{
							return DynValue.NewTuple(DynValue.Nil, ex.ErrorValue);
						}

						if (ret.IsNil())
							break;

						if (ret.Type != DataType.String && ret.Type != DataType.Number)
							return DynValue.NewTuple(DynValue.Nil, DynValue.NewString(executionContext.CallerPosition() + "reader function must return a string"));

						string piece = ret.CastToStringPlain();

						if (piece.Length == 0)
							break;

						LongText.Append(pieces, piece);
						LongText.CheckLength(pieces.Length);
						executionContext.CheckBuffer(pieces.Length);

						// A reader that never ends, such as load(os.date), need not run a single instruction.
						executionContext.LibraryWork(16 + (piece.Length >> 4));
					}

					script = LongText.ToString(pieces);
				}
				else if (ld.Type == DataType.String || ld.Type == DataType.Number)
				{
					script = ld.CastToStringPlain();
				}
				else
				{
					args.AsType(0, funcName, DataType.Function, false);
					return DynValue.Nil;
				}

				DynValue source = args.AsType(1, funcName, DataType.String, true);
				DynValue mode = args.AsType(2, funcName, DataType.String, true);

				// env can be any value, nil included when it is given: it becomes the chunk's _ENV.
				bool hasEnv = args.Count > 3;
				DynValue env = args[3];

				string chunkName = !source.IsNil() ? source.String : "=(load)";

				// Dumped code does not have the name of its source.
				if (S.Options.UseLuaErrorLocations && !script.StartsWith(StringModule.BASE64_DUMP_HEADER, StringComparison.Ordinal))
					chunkName = LuaChunkName(source.IsNil() && (ld.Type == DataType.String || ld.Type == DataType.Number) ? script : chunkName);

				DynValue fn = S.LoadString(script,
					hasEnv && env.Type == DataType.Table ? env.Table : defaultEnv,
					chunkName, ChunkMode(S, mode.String, BinaryChunks.Allowed), ofScript: true);

				if (hasEnv && env.Type != DataType.Table)
					fn.Function.SetUpvalue(0, env);

				return fn;
			}
			catch (SyntaxErrorException ex)
			{
				return DynValue.NewTuple(DynValue.Nil, DynValue.NewString(ex.DecoratedMessage ?? ex.Message));
			}
		}

		// Lua's name for a chunk whose name does not start with '=' or '@' (a string without a name is its own
		// name): =[string "its first line"], cut to 45 characters (luaO_chunkid).
		private static string LuaChunkName(string name)
		{
			if (name.StartsWith("=", StringComparison.Ordinal) || name.StartsWith("@", StringComparison.Ordinal))
				return name;

			int end = name.IndexOf('\n');

			if (end < 0 && name.Length < 45)
				return "=[string \"" + name + "\"]";

			return "=[string \"" + name.Substring(0, Math.Min(end < 0 ? name.Length : end, 45)) + "...\"]";
		}

		// loadfile ([filename [, mode [, env]]])
		// ----------------------------------------------------------------
		// Similar to load, but gets the chunk from file filename or from the standard input,
		// if no file name is given. INCOMPAT: stdin not supported
		[MoonSharpModuleMethod]
		public static DynValue loadfile(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			return loadfile_impl(executionContext, args, null);
		}

		// loadfile ([filename [, mode [, env]]])
		// ----------------------------------------------------------------
		// Same as loadfile, except that "env" defaults to the current environment of the function
		// calling load, instead of the actual global environment.
		[MoonSharpModuleMethod]
		public static DynValue loadfilesafe(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			return loadfile_impl(executionContext, args, GetSafeDefaultEnv(executionContext));
		}



		private static DynValue loadfile_impl(ScriptExecutionContext executionContext, CallbackArguments args, Table defaultEnv)
		{
			try
			{
				Script S = executionContext.GetScript();
				DynValue filename = args.AsType(0, "loadfile", DataType.String, false);
				DynValue mode = args.AsType(1, "loadfile", DataType.String, true);

				// As in load: env can be any value, nil included when it is given, and becomes the chunk's _ENV.
				bool hasEnv = args.Count > 2;
				DynValue env = args[2];

				DynValue fn = S.LoadFile(filename.String, hasEnv && env.Type == DataType.Table ? env.Table : defaultEnv, null,
					ChunkMode(S, mode.String, BinaryChunks.FromScriptLoader));

				if (hasEnv && env.Type != DataType.Table)
					fn.Function.SetUpvalue(0, env);

				return fn;
			}
			catch (SyntaxErrorException ex)
			{
				return DynValue.NewTuple(DynValue.Nil, DynValue.NewString(ex.DecoratedMessage ?? ex.Message));
			}
			catch (Exception ex) when (!(ex is InterpreterException))
			{
				return DynValue.NewTuple(DynValue.Nil, DynValue.NewString(CannotOpen(ex, args[0].String)));
			}
		}


		private static Table GetSafeDefaultEnv(ScriptExecutionContext executionContext)
		{
			Table env = executionContext.CurrentGlobalEnv;

			if (env == null)
				throw new ScriptRuntimeException("current environment cannot be backtracked.");

			return env;
		}

		//dofile ([filename])
		//--------------------------------------------------------------------------------------------------------------
		//Opens the named file and executes its contents as a Lua chunk. When called without arguments,
		//dofile executes the contents of the standard input (stdin). Returns all values returned by the chunk.
		//In case of errors, dofile propagates the error to its caller (that is, dofile does not run in protected mode).
		[MoonSharpModuleMethod]
		public static DynValue dofile(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			try
			{
				Script S = executionContext.GetScript();
				DynValue v = args.AsType(0, "dofile", DataType.String, false);

				DynValue fn = S.LoadFile(v.String, null, null, ChunkMode(S, null, BinaryChunks.FromScriptLoader));

				return DynValue.NewTailCallReq(new TailCallData() { Function = fn, Args = new DynValue[0], CountsAsNativeCall = true });
			}
			catch (SyntaxErrorException ex)
			{
				// the position in the file, not that of the call of dofile
				var error = new ScriptRuntimeException(ex) { DecoratedMessage = ex.Decoration };
				error.CopyDetails(ex);
				throw error;
			}
			catch (Exception ex) when (!(ex is InterpreterException))
			{
				throw new ScriptRuntimeException(CannotOpen(ex, args[0].String)).WithoutLuaPosition();
			}
		}

		// The script loader could not read the file (FileSystemScriptLoader throws FileNotFoundException, the
		// Unity loader a plain Exception): an error a script can catch, with Lua 5.2's text.
		private static string CannotOpen(Exception ex, string filename)
		{
			return "cannot open " + filename + ": " + IoModule.IoErrorText(ex);
		}

		//require (modname)
		//----------------------------------------------------------------------------------------------------------------
		//Loads the given module. The function starts by looking into the package.loaded table to determine whether
		//modname is already loaded. If it is, then require returns the value stored at package.loaded[modname].
		//Otherwise, it tries to find a loader for the module.
		//
		//To find a loader, require is guided by the package.searchers sequence. By changing this sequence, we can
		//change how require looks for a module. The default configuration queries package.preload[modname] first,
		//then the script loader (see SearchLoader).
		//
		//Once a loader is found, require calls the loader with two arguments: modname and an extra value dependent on
		//how it got the loader. If the loader returns any non-nil value, require assigns the returned value to
		//package.loaded[modname]. If the loader does not return a non-nil value and has not assigned any value to
		//package.loaded[modname], then require assigns true to this entry. In any case, require returns the final
		//value of package.loaded[modname]. Only that, also in Lua 5.5 mode, where Lua returns the extra value too: hosts
		//read the result of "return require 'm'" (docs/lua-differences.md).
		//
		//If there is any error loading or running the module, or if it cannot find any loader for the module, then require
		//signals an error.
		//
		//__require_clr_impl returns the module when package.loaded has it. Otherwise it runs the searchers and returns
		//package.loaded, the loader and its extra value. require calls the loader in Lua, so that a module can yield
		//while it loads and require keeps working under pcall and when the host calls it.
		[MoonSharpModuleMethod]
		public static DynValue __require_clr_impl(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			Script S = executionContext.GetScript();
			DynValue name;

			try
			{
				name = args.AsType(0, "require", DataType.String, false);
			}
			catch (ScriptRuntimeException ex)
			{
				throw RequireError(executionContext, ex.Message);
			}

			DynValue package = (executionContext.CurrentGlobalEnv ?? S.Globals).Get("package");

			if (package.Type != DataType.Table)
				throw RequireError(executionContext, "'package' must be a table");

			DynValue loaded = package.Table.Get("loaded");

			if (loaded.Type != DataType.Table)
			{
				loaded = DynValue.NewTable(S);
				package.Table.Set("loaded", loaded);
			}

			DynValue module = loaded.Table.Get(name);

			if (module.CastToBool())
				return module;

			DynValue searchers = package.Table.Get("searchers");

			if (searchers.Type != DataType.Table)
				throw RequireError(executionContext, "'package.searchers' must be a table");

			var notFound = new StringBuilder();

			for (int i = 1; ; i++)
			{
				DynValue searcher = searchers.Table.Get(i);

				if (searcher.IsNil())
					throw RequireError(executionContext, "module '" + name.String + "' not found:" + notFound);

				DynValue found = executionContext.Call(searcher, name);
				DynValue loader = found.ToScalar();

				if (loader.Type == DataType.Function || loader.Type == DataType.ClrFunction)
				{
					DynValue extra = (found.Type == DataType.Tuple && found.Tuple.Length > 1) ? found.Tuple[1] : DynValue.Nil;
					return DynValue.NewTuple(loaded, loader, extra);
				}

				// A searcher can be a C# function, and give a long text each time.
				executionContext.LibraryWork(16);

				if (loader.Type == DataType.String)
				{
					executionContext.StringWork(loader.String.Length);
					StringLib.LongText.CheckLength(notFound.Length + (long)loader.String.Length);
					executionContext.CheckBuffer(notFound.Length + loader.String.Length);
					notFound.Append(loader.String);
				}
			}
		}

		// Reports an error of require at require's caller, as Lua does, rather than inside require's own code:
		// frame 0 is __require_clr_impl, frame 1 require, frame 2 its caller. A caller in C# (pcall(require, ...),
		// the host) has no position, as in Lua.
		static ScriptRuntimeException RequireError(ScriptExecutionContext executionContext, string message)
		{
			var e = new ScriptRuntimeException(message);
			WatchItem[] stack = executionContext.GetCallingCoroutine().GetStackTrace(0, executionContext.CallingLocation);

			if (stack.Length > 2 && stack[2].Location != null && !stack[2].Location.IsClrLocation)
				e.DecorateMessage(executionContext.GetScript(), stack[2].Location);
			else
				e.DoNotDecorateMessage = true;

			return e;
		}


		[MoonSharpModuleMethod]
		public const string require = @"
function(name)
	local loaded, loader, extra = __require_clr_impl(name)
	if loader == nil then
		return loaded
	end
	local m = loader(name, extra)
	if m ~= nil then
		loaded[name] = m
	end
	m = loaded[name]
	if m == nil then
		m = true
		loaded[name] = m
	end
	return m
end";



	}
}
