// Disable warnings about XML documentation
#pragma warning disable 1591

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using MoonSharp.Interpreter.Compatibility;
using MoonSharp.Interpreter.CoreLib.IO;
using MoonSharp.Interpreter.Platforms;

namespace MoonSharp.Interpreter.CoreLib
{
	/// <summary>
	/// Class implementing io Lua functions. Proper support requires a compatible IPlatformAccessor
	/// </summary>
	[MoonSharpModule(Namespace = "io")]
	public class IoModule
	{
		public static void MoonSharpInit(Table globalTable, Table ioTable)
		{
			Table meta = new Table(ioTable.OwnerScript);
			DynValue __index = CallbackFunction.NewInternal(__index_callback, "__index_callback");
			meta.Set("__index", __index);
			ioTable.MetaTable = meta;

			// The platform's files are made on first use: most scripts use none, and the type of a file takes longer to
			// register than the rest of the library.
			Script script = globalTable.OwnerScript;

			for (StandardFileType file = StandardFileType.StdIn; file <= StandardFileType.StdErr; file++)
			{
				Stream stream = GetOptionsStream(script, file);

				if (stream != null)
					SetStandardFile(script, file, stream);
			}
		}

		// A file for a script. The type is registered here and not with the module.
		private static DynValue NewFile(FileUserDataBase file)
		{
			UserData.RegisterType<FileUserDataBase>(InteropAccessMode.Default, "file");
			return UserData.Create(file);
		}

		private static DynValue __index_callback(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			string name = args[1].CastToStringPlain();

			if (name == "stdin")
				return GetStandardFile(executionContext.GetScript(), StandardFileType.StdIn);
			else if (name == "stdout")
				return GetStandardFile(executionContext.GetScript(), StandardFileType.StdOut);
			else if (name == "stderr")
				return GetStandardFile(executionContext.GetScript(), StandardFileType.StdErr);
			else
				return DynValue.Nil;
		}

		private static DynValue GetStandardFile(Script S, StandardFileType file)
		{
			Table R = S.Registry;

			DynValue ff = R.Get("853BEAAF298648839E2C99D005E1DF94_STD_" + file.ToString());

			// The host may set Script.Options.Stdin/Stdout/Stderr after the script was created.
			Stream optionsStream = GetOptionsStream(S, file);

			if (ff.IsNil() || optionsStream != null && !ff.CheckUserDataType<StandardIOFileUserDataBase>("getstandardfile").Wraps(optionsStream))
			{
				SetStandardFile(S, file, optionsStream);
				ff = R.Get("853BEAAF298648839E2C99D005E1DF94_STD_" + file.ToString());
			}

			return ff;
		}

		private static Stream GetOptionsStream(Script S, StandardFileType file)
		{
			switch (file)
			{
				case StandardFileType.StdIn: return S.Options.Stdin;
				case StandardFileType.StdOut: return S.Options.Stdout;
				default: return S.Options.Stderr;
			}
		}

		private static Stream GetPlatformStandardStream(StandardFileType file)
		{
			try
			{
				return Script.GlobalOptions.Platform.IO_GetStandardStream(file);
			}
			catch (PlatformNotSupportedException)
			{
				// E.g. stdin on browser WebAssembly. Creating a script must not fail because
				// of it: the stream is replaced by one that fails only when it is used.
				return new UnavailableStream(file);
			}
		}

		private static void SetStandardFile(Script S, StandardFileType file, Stream optionsStream)
		{
			Table R = S.Registry;

			optionsStream = optionsStream ?? GetPlatformStandardStream(file);

			FileUserDataBase udb = null;

			if (file == StandardFileType.StdIn)
				udb = StandardIOFileUserDataBase.CreateInputStream(optionsStream);
			else
				udb = StandardIOFileUserDataBase.CreateOutputStream(optionsStream);

			R.Set("853BEAAF298648839E2C99D005E1DF94_STD_" + file.ToString(), NewFile(udb));
		}


		static FileUserDataBase GetDefaultFile(ScriptExecutionContext executionContext, StandardFileType file)
		{
			Table R = executionContext.GetScript().Registry;

			DynValue ff = R.Get("853BEAAF298648839E2C99D005E1DF94_" + file.ToString());

			if (ff.IsNil())
			{
				ff = GetStandardFile(executionContext.GetScript(), file);
			}

			return ff.CheckUserDataType<FileUserDataBase>("getdefaultfile(" + file.ToString() + ")");
		}


		// The default file of io.read, io.write and io.flush, as Lua 5.2's getiofile.
		static FileUserDataBase GetOpenDefaultFile(ScriptExecutionContext executionContext, StandardFileType type)
		{
			FileUserDataBase file = GetDefaultFile(executionContext, type);

			if (!file.isopen())
				throw new ScriptRuntimeException("standard {0} file is closed", type == StandardFileType.StdIn ? "input" : "output");

			return file;
		}

		static void SetDefaultFile(ScriptExecutionContext executionContext, StandardFileType file, FileUserDataBase fileHandle)
		{
			SetDefaultFile(executionContext.GetScript(), file, fileHandle);
		}

		internal static void SetDefaultFile(Script script, StandardFileType file, FileUserDataBase fileHandle)
		{
			Table R = script.Registry;
			R.Set("853BEAAF298648839E2C99D005E1DF94_" + file.ToString(), NewFile(fileHandle));
		}

		public static void SetDefaultFile(Script script, StandardFileType file, Stream stream)
		{
			if (file == StandardFileType.StdIn)
				SetDefaultFile(script, file, StandardIOFileUserDataBase.CreateInputStream(stream));
			else
				SetDefaultFile(script, file, StandardIOFileUserDataBase.CreateOutputStream(stream));
		}


		/// <summary>
		/// Closes the files that a script has opened and not closed, as Lua does at the end of a state. Call it when
		/// the script is done: text of the last writes can still wait in memory. Without it the files are closed when
		/// the garbage collector finds them, or when the process ends.
		/// </summary>
		/// <param name="script">The script.</param>
		public static void CloseFiles(Script script)
		{
			FileUserData.CloseFiles(script);
		}


		[MoonSharpModuleMethod]
		public static DynValue close(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			// A nil is a wrong argument, for example a file that did not open: it must not close the default output.
			FileUserDataBase outp = args.Count > 0 ? args.AsUserData<FileUserDataBase>(0, "close", false) : GetDefaultFile(executionContext, StandardFileType.StdOut);
			return outp.close(executionContext, args);
		}

		[MoonSharpModuleMethod]
		public static DynValue flush(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			FileUserDataBase outp = args.AsUserData<FileUserDataBase>(0, "close", true) ?? GetOpenDefaultFile(executionContext, StandardFileType.StdOut);
			return outp.FlushAll();
		}


		[MoonSharpModuleMethod]
		public static DynValue input(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			return HandleDefaultStreamSetter(executionContext, args, StandardFileType.StdIn);
		}

		[MoonSharpModuleMethod]
		public static DynValue output(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			return HandleDefaultStreamSetter(executionContext, args, StandardFileType.StdOut);
		}

		private static DynValue HandleDefaultStreamSetter(ScriptExecutionContext executionContext, CallbackArguments args, StandardFileType defaultFiles)
		{
			if (args.Count == 0 || args[0].IsNil())
			{
				var file = GetDefaultFile(executionContext, defaultFiles);
				return NewFile(file);
			}

			FileUserDataBase inp = null;

			if (args[0].Type == DataType.String || args[0].Type == DataType.Number)
			{
				string fileName = args[0].CastToStringPlain();
				inp = OpenOrRaise(executionContext, fileName, defaultFiles == StandardFileType.StdIn ? "r" : "w");
			}
			else
			{
				inp = args.AsUserData<FileUserDataBase>(0, defaultFiles == StandardFileType.StdIn ? "input" : "output", false).CheckIsOpen();
			}

			SetDefaultFile(executionContext, defaultFiles, inp);

			return NewFile(inp);
		}

		private static Encoding GetUTF8Encoding()
		{
			return new System.Text.UTF8Encoding(false); 
		}

		// io.lines ([filename, ...]): an iterator over the file's lines (or the given read formats) that closes the
		// file at its end; without a file name, over the default input, which stays open.
		[MoonSharpModuleMethod]
		public static DynValue lines(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			if (args.Count == 0 || args[0].IsNil())
				return GetDefaultFile(executionContext, StandardFileType.StdIn).CheckIsOpen().LinesIterator(args, 1, false, executionContext.Lua55);

			string filename = args.AsType(0, "lines", DataType.String, false).String;
			FileUserDataBase file = OpenOrRaise(executionContext, filename, "r");
			DynValue iterator = file.LinesIterator(args, 1, true, executionContext.Lua55);

			// Since Lua 5.4 the file is the fourth value, the one a generic for closes.
			if (executionContext.Lua55)
				return DynValue.NewTuple(iterator, DynValue.Nil, DynValue.Nil, NewFile(file));

			return iterator;
		}

		// What io.input, io.output and io.lines raise when a file does not open, as Lua 5.2's opencheckfile.
		private static FileUserDataBase OpenOrRaise(ScriptExecutionContext executionContext, string filename, string mode)
		{
			try
			{
				return Open(executionContext, filename, GetUTF8Encoding(), mode);
			}
			catch (Exception ex) when (!(ex is InterpreterException))
			{
				throw new ScriptRuntimeException("cannot open file '{0}' ({1})", filename, IoErrorText(ex));
			}
		}

		// Lua 5.2's l_checkmode: one of r, w, a, then an optional '+', then an optional 'b'.
		private static bool IsValidMode(string mode)
		{
			int i = 0;

			if (mode.Length == 0 || "rwa".IndexOf(mode[i++]) < 0)
				return false;

			if (i < mode.Length && mode[i] == '+')
				i++;

			if (i < mode.Length && mode[i] == 'b')
				i++;

			return i == mode.Length;
		}

		[MoonSharpModuleMethod]
		public static DynValue open(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			string filename = args.AsType(0, "open", DataType.String, false).String;
			DynValue vmode = args.AsType(1, "open", DataType.String, true);
			DynValue vencoding = args.AsType(2, "open", DataType.String, true);

			string mode = vmode.IsNil() ? "r" : vmode.String;

			if (!IsValidMode(mode))
				throw ScriptRuntimeException.BadArgument(1, "open", "invalid mode");


			try
			{
				string encoding = vencoding.IsNil() ? null : vencoding.String;

				// list of codes: http://msdn.microsoft.com/en-us/library/vstudio/system.text.encoding%28v=vs.90%29.aspx.
				// In addition, "binary" is available.
				Encoding e = null;
				bool isBinary = Framework.Do.StringContainsChar(mode, 'b');

				if (encoding == "binary")
				{
					isBinary = true;
					e = new BinaryEncoding();
				}
				else if (encoding == null)
				{
					if (!isBinary) e = GetUTF8Encoding();
					else e = new BinaryEncoding();
				}
				else
				{
					if (isBinary)
						throw new ScriptRuntimeException("Can't specify encodings other than nil or 'binary' for binary streams.");

					e = Encoding.GetEncoding(encoding);
				}

				return NewFile(Open(executionContext, filename, e, mode));
			}
			catch (Exception ex)
			{
				return Lua55.Library55.Failure(executionContext, DynValue.NewTuple(DynValue.Nil,
					DynValue.NewString(IoExceptionToLuaMessage(ex, filename)), DynValue.NewNumber(IoErrorNumber(ex))));
			}

		}

		public static string IoExceptionToLuaMessage(Exception ex, string filename)
		{
			return filename + ": " + IoErrorText(ex);
		}

		/// <summary>
		/// The text C's strerror gives for what a file name can go wrong with; other exceptions keep their message.
		/// </summary>
		internal static string IoErrorText(Exception ex)
		{
			switch (IoErrorNumber(ex))
			{
				case 2:
					return "No such file or directory";
				case 13:
					return "Permission denied";
				case 28:
					return "No space left on device";
				default:
					// .NET adds the full path to C's text: "Input/output error : '/mnt/x'".
					int path = ex.HResult > 0 ? ex.Message.IndexOf(" : '", StringComparison.Ordinal) : -1;
					return path < 0 ? ex.Message : ex.Message.Substring(0, path);
			}
		}

		// The errno values for the texts above (the same on Linux, macOS and Windows), and EIO for what has none.
		internal static int IoErrorNumber(Exception ex)
		{
			// An empty or malformed name is a name no file has.
			if (ex is FileNotFoundException || ex is DirectoryNotFoundException || ex is ArgumentException)
				return 2;

			if (ex is UnauthorizedAccessException)
				return 13;

			// .NET keeps C's errno here on Linux and macOS. ERROR_HANDLE_DISK_FULL and ERROR_DISK_FULL are the codes of
			// Windows, and of Mono everywhere.
			int code = ex is IOException ? ex.HResult : 0;

			if (code == unchecked((int)0x80070027) || code == unchecked((int)0x80070070))
				return 28;

			return code > 0 && code < 256 ? code : 5;
		}

		[MoonSharpModuleMethod]
		public static DynValue type(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			if (args.Count == 0)
				throw ScriptRuntimeException.BadArgumentValueExpected(0, "type");

			if (args[0].Type != DataType.UserData)
				return DynValue.Nil;

			FileUserDataBase file = args[0].UserData.Object as FileUserDataBase;

			if (file == null)
				return DynValue.Nil;
			else if (file.isopen())
				return DynValue.NewString("file");
			else
				return DynValue.NewString("closed file");
		}

		[MoonSharpModuleMethod]
		public static DynValue read(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			FileUserDataBase file = GetOpenDefaultFile(executionContext, StandardFileType.StdIn);
			return Lua55.Library55.Failure(executionContext, file.ReadFormats(args, executionContext.Lua55));
		}

		[MoonSharpModuleMethod]
		public static DynValue write(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			FileUserDataBase file = GetOpenDefaultFile(executionContext, StandardFileType.StdOut);
			return Lua55.Library55.Failure(executionContext, file.WriteAll(args, executionContext.Lua55));
		}

		[MoonSharpModuleMethod]
		public static DynValue tmpfile(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			try
			{
				string tmpfilename = Script.GlobalOptions.Platform.IO_OS_GetTempFilename();
				return NewFile(Open(executionContext, tmpfilename, GetUTF8Encoding(), "w+"));
			}
			catch (Exception ex) when (!(ex is InterpreterException))
			{
				return Lua55.Library55.Failure(executionContext, DynValue.NewTuple(DynValue.Nil, DynValue.NewString(IoErrorText(ex)), DynValue.NewNumber(IoErrorNumber(ex))));
			}
		}

		private static FileUserDataBase Open(ScriptExecutionContext executionContext, string filename, Encoding encoding, string mode)
		{
			return new FileUserData(executionContext.GetScript(), filename, encoding, mode);
		}


	}

}
