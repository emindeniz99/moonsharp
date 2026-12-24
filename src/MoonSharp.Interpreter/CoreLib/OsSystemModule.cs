// Disable warnings about XML documentation
#pragma warning disable 1591

using System;

namespace MoonSharp.Interpreter.CoreLib
{
	/// <summary>
	/// Class implementing system related Lua functions from the 'os' module.
	/// Proper support requires a compatible IPlatformAccessor
	/// </summary>
	[MoonSharpModule(Namespace = "os")]
	public class OsSystemModule
	{
		[MoonSharpModuleMethod]
		public static DynValue execute(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			DynValue v = args.AsType(0, "execute", DataType.String, true);

			if (v.IsNil())
			{
				return DynValue.NewBoolean(true);
			}
			else
			{
				try
				{
					int exitCode = Script.GlobalOptions.Platform.OS_Execute(v.String);

					return DynValue.NewTuple(
						exitCode == 0 ? DynValue.True : DynValue.Nil,
						DynValue.NewString("exit"),
						executionContext.Whole(exitCode));
				}
				catch (Exception)
				{
					// +++ bad to swallow.. 
					return DynValue.Nil;
				}
			}
		}

		[MoonSharpModuleMethod]
		public static DynValue exit(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			int exitCode = 0;

			if (args[0].Type == DataType.Boolean)
			{
				exitCode = args[0].Boolean ? 0 : 1; // EXIT_SUCCESS and EXIT_FAILURE
			}
			else
			{
				DynValue v_exitCode = args.AsType(0, "exit", DataType.Number, true);

				if (v_exitCode.IsNotNil())
					exitCode = Interop.Converters.NumericConversions.TruncateToInt32(v_exitCode.Number);
			}

			Script.GlobalOptions.Platform.OS_ExitFast(exitCode);

			throw new InvalidOperationException("Unreachable code.. reached.");
		}

		[MoonSharpModuleMethod]
		public static DynValue getenv(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			DynValue varName = args.AsType(0, "getenv", DataType.String, false);

			string val = Script.GlobalOptions.Platform.GetEnvironmentVariable(varName.String);

			if (val == null)
				return DynValue.Nil;
			else
				return executionContext.Result(val);
		}

		// nil, the message and C's error number, as io.open returns them.
		private static DynValue Failure(string fileName, Exception ex)
		{
			return Failure(ex, IoModule.IoExceptionToLuaMessage(ex, fileName));
		}

		private static DynValue Failure(Exception ex, string message)
		{
			return DynValue.NewTuple(DynValue.Nil, DynValue.NewString(message),
				DynValue.NewNumber(IoModule.IoErrorNumber(ex)));
		}

		[MoonSharpModuleMethod]
		public static DynValue remove(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			string fileName = args.AsType(0, "remove", DataType.String, false).String;

			try
			{
				if (Script.GlobalOptions.Platform.OS_FileExists(fileName))
				{
					Script.GlobalOptions.Platform.OS_FileDelete(fileName);
					return DynValue.True;
				}
				else
				{
					return Lua55.Library55.Failure(executionContext, Failure(fileName, new System.IO.FileNotFoundException()));
				}
			}
			catch (Exception ex)
			{
				return Lua55.Library55.Failure(executionContext, Failure(fileName, ex));
			}
		}

		[MoonSharpModuleMethod]
		public static DynValue rename(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			string fileNameOld = args.AsType(0, "rename", DataType.String, false).String;
			string fileNameNew = args.AsType(1, "rename", DataType.String, false).String;

			try
			{
				if (!Script.GlobalOptions.Platform.OS_FileExists(fileNameOld))
				{
					throw new System.IO.FileNotFoundException();
				}

				Script.GlobalOptions.Platform.OS_FileMove(fileNameOld, fileNameNew);
				return DynValue.True;
			}
			catch (Exception ex)
			{
				return Lua55.Library55.Failure(executionContext, Failure(ex, IoModule.IoErrorText(ex))); // without a name: either file can be the cause
			}
		}

		[MoonSharpModuleMethod]
		public static DynValue setlocale(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			// The interpreter has one locale, that of C: numbers and dates never follow the machine. As in Lua, the
			// answer is the name of the locale, or nil for one that cannot be set; a library that tries another
			// locale and got a name ran its test for a decimal comma (dkjson does).
			DynValue locale = args.AsType(0, "setlocale", DataType.String, true);
			DynValue category = args.AsType(1, "setlocale", DataType.String, true);

			if (category.IsNotNil() && Array.IndexOf(s_LocaleCategories, category.String) < 0)
				throw new ScriptRuntimeException("bad argument #2 to 'setlocale' (invalid option '{0}')", category.String);

			if (locale.IsNil() || locale.String == "" || locale.String == "C" || locale.String == "POSIX")
				return DynValue.NewString("C");

			return DynValue.Nil;
		}

		static readonly string[] s_LocaleCategories = { "all", "collate", "ctype", "monetary", "numeric", "time" };

		[MoonSharpModuleMethod]
		public static DynValue tmpname(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			try
			{
				return DynValue.NewString(Script.GlobalOptions.Platform.IO_OS_GetTempFilename());
			}
			catch (Exception ex) when (!(ex is InterpreterException))
			{
				throw new ScriptRuntimeException("unable to generate a unique filename");
			}
		}
	}
}
