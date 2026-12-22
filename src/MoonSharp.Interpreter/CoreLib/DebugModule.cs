// Disable warnings about XML documentation
#pragma warning disable 1591

using System;
using System.Text;
using MoonSharp.Interpreter.Debugging;
using MoonSharp.Interpreter.Execution.VM;
using MoonSharp.Interpreter.REPL;

namespace MoonSharp.Interpreter.CoreLib
{
	/// <summary>
	/// Class implementing debug Lua functions. Support for the debug module is partial. 
	/// </summary>
	[MoonSharpModule(Namespace = "debug")]
	public class DebugModule
	{
		[MoonSharpModuleMethod]
		public static DynValue debug(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			Script script = executionContext.GetScript();

			if (script.Options.DebugInput == null)
				throw new ScriptRuntimeException("debug.debug not supported on this platform/configuration");

			ReplInterpreter interpreter = new ReplInterpreter(script)
				{
					HandleDynamicExprs = false,
					HandleClassicExprsSyntax = true
				};

			while (true)
			{
				string s = script.Options.DebugInput(interpreter.ClassicPrompt + " ");

				try
				{
					DynValue result = interpreter.Evaluate(s);

					if (result != null && result.Type != DataType.Void)
						script.Options.DebugPrint(string.Format("{0}", result));
				}
				catch (InterpreterException ex)
				{
					script.Options.DebugPrint(string.Format("{0}", ex.DecoratedMessage ?? ex.Message));
				}
				catch (Exception ex)
				{
					script.Options.DebugPrint(string.Format("{0}", ex.Message));
				}
			}
		}

		[MoonSharpModuleMethod]
		public static DynValue getuservalue(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			DynValue v = args[0];

			if (v.Type != DataType.UserData)
				return DynValue.Nil;

			return v.UserData.UserValue ?? DynValue.Nil;
		}

		[MoonSharpModuleMethod]
		public static DynValue setuservalue(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			DynValue v = args.AsType(0, "setuservalue", DataType.UserData, false);
			DynValue t = args.AsType(0, "setuservalue", DataType.Table, true);

			return v.UserData.UserValue = t;
		}

		[MoonSharpModuleMethod]
		public static DynValue getregistry(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			return DynValue.NewTable(executionContext.GetScript().Registry);
		}

		[MoonSharpModuleMethod]
		public static DynValue getmetatable(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			DynValue v = args[0];
			Script S = executionContext.GetScript();

			Table meta = null;

			if (v.Type.CanHaveTypeMetatables())
				meta = S.GetTypeMetatable(v.Type);
			else if (v.Type == DataType.Table)
				meta = v.Table.MetaTable;

			// A table DynValue around null is not nil and breaks anything that touches it.
			return (meta != null) ? DynValue.NewTable(meta) : DynValue.Nil;
		}

		[MoonSharpModuleMethod]
		public static DynValue setmetatable(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			DynValue v = args[0];
			DynValue t = MetaTableModule.MetatableArgument(args);
			Table m = (t.IsNil()) ? null : t.Table;
			Script S = executionContext.GetScript();

			if (v.Type.CanHaveTypeMetatables())
				S.SetTypeMetatable(v.Type, m);
			else if (v.Type == DataType.Table)
				v.Table.MetaTable = m;
			else
				throw new ScriptRuntimeException("cannot debug.setmetatable on type {0}", v.Type.ToErrorTypeString());

			return v;
		}

		[MoonSharpModuleMethod]
		public static DynValue getupvalue(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			var index = (int)args.AsType(1, "getupvalue", DataType.Number, false).Number - 1;

			if (args[0].Type == DataType.ClrFunction)
				return DynValue.Nil;

			var fn = args.AsType(0, "getupvalue", DataType.Function, false).Function;

			if (index < 0 || index >= fn.GetUpvaluesCount())
				return DynValue.Nil;

			return DynValue.NewTuple(
				DynValue.NewString(fn.GetUpvalueName(index)),
				fn.GetUpvalue(index));
		}


		[MoonSharpModuleMethod]
		public static DynValue upvalueid(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			var index = (int)args.AsType(1, "getupvalue", DataType.Number, false).Number - 1;

			if (args[0].Type == DataType.ClrFunction)
				return DynValue.Nil;

			var fn = args.AsType(0, "getupvalue", DataType.Function, false).Function;

			if (index < 0 || index >= fn.GetUpvaluesCount())
				return DynValue.Nil;

			return DynValue.NewNumber(fn.Upvalues[index].Id);
		}


		[MoonSharpModuleMethod]
		public static DynValue setupvalue(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			var index = (int)args.AsType(1, "setupvalue", DataType.Number, false).Number - 1;

			if (args[0].Type == DataType.ClrFunction)
				return DynValue.Nil;

			var fn = args.AsType(0, "setupvalue", DataType.Function, false).Function;

			if (index < 0 || index >= fn.GetUpvaluesCount())
				return DynValue.Nil;

			fn.SetUpvalue(index, args[2]);

			return DynValue.NewString(fn.GetUpvalueName(index));
		}


		[MoonSharpModuleMethod]
		public static DynValue upvaluejoin(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			DynValue f1 = args.AsType(0, "upvaluejoin", DataType.Function, false);
			DynValue f2 = args.AsType(2, "upvaluejoin", DataType.Function, false);
			int n1 = args.AsInt(1, "upvaluejoin") - 1;
			int n2 = args.AsInt(3, "upvaluejoin") - 1;

			Closure c1 = f1.Function;
			Closure c2 = f2.Function;

			if (n1 < 0 || n1 >= c1.GetUpvaluesCount())
				throw ScriptRuntimeException.BadArgument(1, "upvaluejoin", "invalid upvalue index");
			
			if (n2 < 0 || n2 >= c2.GetUpvaluesCount())
				throw ScriptRuntimeException.BadArgument(3, "upvaluejoin", "invalid upvalue index");

			c2.Upvalues[n2] = c1.Upvalues[n1];

			return DynValue.Void;
		}


		[MoonSharpModuleMethod]
		public static DynValue traceback(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			StringBuilder sb = new StringBuilder();

			DynValue vmessage = args[0];
			DynValue vlevel = args[1];

			double defaultSkip = 1.0;
			int ownFrame = 0;

			Coroutine cor = executionContext.GetCallingCoroutine();

			if (vmessage.Type == DataType.Thread)
			{
				cor = vmessage.Coroutine;
				vmessage = args[1];
				vlevel = args[2];
				defaultSkip = 0.0;
			}
			else if (!executionContext.LentByProcessor)
			{
				// The message handler of xpcall, or called by pcall: there is no frame for level 0.
				ownFrame = 1;
			}

			if (vmessage.IsNotNil() && vmessage.Type != DataType.String && vmessage.Type != DataType.Number)
			{
				return vmessage;
			}

			string message = vmessage.CastToString();

			int skip = (int)((vlevel.CastToNumber()) ?? defaultSkip);

			WatchItem[] stacktrace = cor.GetStackTrace(Math.Max(0, skip - ownFrame), executionContext.CallingLocation);

			if (message != null)
				sb.AppendLine(message);

			sb.AppendLine("stack traceback:");

			foreach (WatchItem wi in stacktrace)
			{
				string name;

				if (wi.Name == null)
					if (wi.RetAddress < 0)
						name = "main chunk";
					else
						name = "?";
				else
					name = "function '" + wi.Name + "'";

				// a C# function's location is the call of it
				string loc = wi.Location != null && wi.Address >= 0 ? wi.Location.FormatLocation(executionContext.GetScript()) : "[clr]";
				sb.AppendFormat("\t{0}: in {1}\n", loc, name);
			}

			return DynValue.NewString(sb);
		}

		// getinfo ([thread,] f [, what])
		// The fields of Lua 5.2 but activelines (option 'L' adds nothing). Level 0 is getinfo itself.
		[MoonSharpModuleMethod]
		public static DynValue getinfo(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			Script script = executionContext.GetScript();
			Processor processor = executionContext.GetCallingCoroutine().Processor;
			int arg = 0;

			if (args[0].Type == DataType.Thread)
			{
				processor = args[0].Coroutine.Processor;
				arg = 1;
			}

			DynValue f = args[arg];
			string what = args.AsType(arg + 1, "getinfo", DataType.String, true).CastToString() ?? "flnStu";
			CallInfo call = new CallInfo() { Function = f, CurrentLine = -1, NameWhat = "" };

			if (f.Type != DataType.Function && f.Type != DataType.ClrFunction)
			{
				double? level = f.CastToNumber();

				if (!level.HasValue)
					throw ScriptRuntimeException.BadArgument(arg, "getinfo", "function or level expected");

				if (!processor.GetCallInfo((int)level.Value, out call))
					return DynValue.Nil;
			}

			Closure closure = call.Function.Function;
			Table t = new Table(script);

			foreach (char option in what)
			{
				switch (option)
				{
					case 'S':
						FunctionSource source = closure != null ? processor.GetFunctionSource(closure)
							: new FunctionSource() { What = "C", Name = "=[C]", FirstLine = -1, LastLine = -1 };
						bool prefixed = source.Name.StartsWith("=", StringComparison.Ordinal) || source.Name.StartsWith("@", StringComparison.Ordinal);

						t.Set("source", DynValue.NewString(source.Name));
						t.Set("short_src", DynValue.NewString(prefixed ? source.Name.Substring(1) : source.Name));
						t.Set("what", DynValue.NewString(source.What));
						t.Set("linedefined", DynValue.NewNumber(source.FirstLine));
						t.Set("lastlinedefined", DynValue.NewNumber(source.LastLine));
						break;
					case 'l':
						t.Set("currentline", DynValue.NewNumber(call.CurrentLine));
						break;
					case 'u':
						bool isVarArg = true;
						int parameters = closure != null ? processor.GetParameterCount(closure, out isVarArg) : 0;

						t.Set("nups", DynValue.NewNumber(closure != null ? closure.GetUpvaluesCount() : 0));
						t.Set("nparams", DynValue.NewNumber(parameters));
						t.Set("isvararg", DynValue.NewBoolean(isVarArg));
						break;
					case 'n':
						t.Set("name", call.Name != null ? DynValue.NewString(call.Name) : DynValue.Nil);
						t.Set("namewhat", DynValue.NewString(call.NameWhat));
						break;
					case 't':
						t.Set("istailcall", DynValue.NewBoolean(call.IsTailCall));
						break;
					case 'f':
						t.Set("func", call.Function);
						break;
					case 'L':
						break;
					default:
						throw ScriptRuntimeException.BadArgument(arg + 1, "getinfo", "invalid option");
				}
			}

			return DynValue.NewTable(t);
		}

		//[MoonSharpModuleMethod]
		//public static DynValue getlocal(ScriptExecutionContext executionContext, CallbackArguments args)
		//{
		//	Coroutine c;
		//	int funcIdx;
		//	Closure f;
		//	int nextArg = ParseComplexArgs("getlocal", executionContext, args, out c, out f, out funcIdx);

		//	int localIdx = args.AsInt(nextArg, "getlocal");

		//	if (f != null)
		//	{
				
		//	}
		//	else
		//	{

		//	}



		//}

		//private static int ParseComplexArgs(string funcname, ScriptExecutionContext executionContext, CallbackArguments args, out Coroutine c, out Closure f, out int funcIdx)
		//{
		//	DynValue arg1 = args[0];
		//	int argbase = 0;
		//	c = null;

		//	if (arg1.Type == DataType.Thread)
		//	{
		//		c = arg1.Coroutine;
		//		argbase = 1;
		//	}

		//	if (args[argbase].Type == DataType.Number)
		//	{
		//		funcIdx = (int)args[argbase].Number;
		//		f = null;
		//	}
		//	else
		//	{
		//		funcIdx = -1;
		//		f = args.AsType(argbase, funcname, DataType.Function, false).Function;
		//	}

		//	return argbase + 1;
		//}
	}
}
