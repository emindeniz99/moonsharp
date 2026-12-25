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

				// As in Lua. A platform without a console, such as Unity, gives null at once.
				if (s == null || (s == "cont" && !interpreter.HasPendingCommand))
					return DynValue.Void;

				try
				{
					DynValue result = interpreter.Evaluate(s);

					if (result != null && result.Type != DataType.Void)
						script.Options.DebugPrint(script.Lua55 ? result.ToPrintString(script) : result.ToString());
				}
				catch (InterpreterException ex) when (!(ex is ScriptInterruptedException))
				{
					script.Options.DebugPrint(string.Format("{0}", ex.DecoratedMessage ?? ex.Message));
				}
				catch (Exception ex) when (!(ex is ScriptInterruptedException))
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
			DynValue t = args.AsType(1, "setuservalue", DataType.Table, true);

			v.UserData.UserValue = t.IsNil() ? null : t;
			return v;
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
			{
				Table current = S.GetTypeMetatable(v.Type);

				// Replacing it would change what the read-only one protects: s:format() of every string.
				if (current != null && current.ReadOnly)
					throw ScriptRuntimeException.ReadOnlyTable();

				S.SetTypeMetatable(v.Type, m);
			}
			else if (v.Type == DataType.Table)
				v.Table.MetaTable = m;
			else
				throw new ScriptRuntimeException("cannot debug.setmetatable on type {0}", v.Type.ToErrorTypeString());

			return v;
		}

		// The function at arg and the index after it, from 0, of the functions on upvalues. The function is null, and the index
		// invalid, for one of C#, which has no upvalues.
		static Closure UpvalueArgument(ScriptExecutionContext executionContext, CallbackArguments args, int arg, string function, out int index)
		{
			long n = executionContext.Lua55 ? Lua55.Library55.Integer(args, arg + 1, function)
				: Interop.Converters.NumericConversions.TruncateToInt32(args.AsType(arg + 1, function, DataType.Number, false).Number);

			Closure closure = args[arg].Type == DataType.ClrFunction ? null : args.AsType(arg, function, DataType.Function, false).Function;
			index = closure != null && n >= 1 && n <= closure.GetUpvaluesCount() ? (int)n - 1 : -1;
			return closure;
		}

		[MoonSharpModuleMethod]
		public static DynValue getupvalue(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			int index;
			Closure fn = UpvalueArgument(executionContext, args, 0, "getupvalue", out index);
			return index < 0 ? DynValue.Void : DynValue.NewTuple(DynValue.NewString(fn.GetUpvalueName(index)), fn.GetUpvalue(index));
		}

		[MoonSharpModuleMethod]
		public static DynValue upvalueid(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			int index;
			Closure fn = UpvalueArgument(executionContext, args, 0, "upvalueid", out index);

			if (index >= 0)
				return executionContext.Whole(fn.Upvalues[index].Id);

			if (executionContext.Lua55)
				return DynValue.Nil;

			throw ScriptRuntimeException.BadArgument(1, "upvalueid", "invalid upvalue index");
		}

		// A function of another Script, which a C# function of the host can hand over, is not this script's to
		// change: its upvalues would hold values of this script, or share one with a function here.
		static void CheckOwner(ScriptExecutionContext executionContext, Closure fn)
		{
			if (fn.OwnerScript != executionContext.GetScript())
				throw new ScriptRuntimeException("attempt to change an upvalue of a function owned by another script");
		}

		[MoonSharpModuleMethod]
		public static DynValue setupvalue(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			if (args.Count < 3)
				throw ScriptRuntimeException.BadArgumentValueExpected(2, "setupvalue");

			int index;
			Closure fn = UpvalueArgument(executionContext, args, 0, "setupvalue", out index);

			if (index < 0)
				return DynValue.Void;

			CheckOwner(executionContext, fn);
			fn.SetUpvalue(index, args[2]);

			return DynValue.NewString(fn.GetUpvalueName(index));
		}

		// upvaluejoin (f1, n1, f2, n2): upvalue n1 of f1 becomes the variable that is upvalue n2 of f2.
		[MoonSharpModuleMethod]
		public static DynValue upvaluejoin(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			int n1, n2;
			Closure f1 = UpvalueArgument(executionContext, args, 0, "upvaluejoin", out n1);

			if (n1 < 0)
				throw ScriptRuntimeException.BadArgument(1, "upvaluejoin", "invalid upvalue index");

			Closure f2 = UpvalueArgument(executionContext, args, 2, "upvaluejoin", out n2);

			if (n2 < 0)
				throw ScriptRuntimeException.BadArgument(3, "upvaluejoin", "invalid upvalue index");

			CheckOwner(executionContext, f1);
			CheckOwner(executionContext, f2);
			f1.Upvalues[n1] = f2.Upvalues[n2];

			return DynValue.Void;
		}


		// traceback ([thread,] [message [, level]])
		// The text of Lua 5.2; positions are in the format of error messages.
		[MoonSharpModuleMethod]
		public static DynValue traceback(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			Script script = executionContext.GetScript();
			Processor running = executionContext.GetCallingCoroutine().Processor;
			Processor processor = running;
			int arg = 0;

			if (args[0].Type == DataType.Thread)
			{
				processor = args[0].Coroutine.Processor;
				arg = 1;
			}

			DynValue message = args[arg];

			if (message.IsNotNil() && message.Type != DataType.String && message.Type != DataType.Number)
				return message;

			int level = script.Lua55 ? unchecked((int)Lua55.Library55.Optional(args, arg + 1, "traceback", processor == running ? 1 : 0))
				: Interop.Converters.NumericConversions.TruncateToInt32(args[arg + 1].CastToNumber() ?? (processor == running ? 1 : 0));

			// The message handler of xpcall, or called by pcall: there is no frame for level 0.
			if (processor == running && !executionContext.LentByProcessor)
				level = Math.Max(0, level - 1);

			SourceRef location = processor == running ? executionContext.CallingLocation : null;
			StringBuilder sb = new StringBuilder();

			if (message.IsNotNil())
				sb.Append(message.CastToStringPlain()).Append('\n');

			sb.Append("stack traceback:");

			// The level counts as in debug.getinfo. The list also has the functions that ended in a tail call, which
			// Lua cannot show: `return spawn(x)` is the line that the reader of an error looks for.
			level = processor.LevelWithTailCallers(level);

			// As in Lua, a stack of more than 23 levels gives the levels up to 10 and the last 11.
			int last = processor.CountCallLevels() - 1;
			executionContext.LibraryWork(last);
			int cut = last > 22 ? 12 : 0;
			CallInfo call;

			while (processor.GetCallInfo(level++, out call, location, true))
			{
				if (level == cut)
				{
					sb.Append("\n\t...");
					level = last - 10;
					continue;
				}

				Closure closure = call.Function.Function;
				FunctionSource source = closure != null ? processor.GetFunctionSource(closure) : new FunctionSource() { What = "C" };
				string function;

				if (call.NameWhat.Length > 0)
					function = "function '" + call.Name + "'";
				else if (source.What == "main")
					function = "main chunk";
				else if (closure == null)
					function = call.Function.Type == DataType.ClrFunction && call.Function.Callback.Name != null
						? "function '" + call.Function.Callback.Name + "'" : "?";
				else
					function = source.Begin != null ? "function <" + source.Begin.FormatLocation(script, true) + ">" : "function <?>";

				string position = closure == null ? "[C]" : call.Location != null ? call.Location.FormatLocation(script) : "?";
				sb.Append("\n\t").Append(position).Append(": in ").Append(function);

				if (call.TailCaller)
					sb.Append(" (tail call)");

				if (call.IsTailCall)
					sb.Append("\n\t(...tail calls...)");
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
			string what = args.AsType(arg + 1, "getinfo", DataType.String, true).CastToStringPlain() ?? "flnStu";
			CallInfo call = new CallInfo() { Function = f, CurrentLine = -1, NameWhat = "" };

			if (f.Type != DataType.Function && f.Type != DataType.ClrFunction)
			{
				double? level = f.CastToNumber();

				if (!level.HasValue)
					throw ScriptRuntimeException.BadArgument(arg, "getinfo", "function or level expected");

				if (!processor.GetCallInfo(Interop.Converters.NumericConversions.TruncateToInt32(level.Value), out call))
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

						string shortName = prefixed ? source.Name.Substring(1) : source.Name;

						// With Lua's locations load marks its chunks ("=[string ...]"), so a name without a mark is a file's: "@" and
						// the name, as Lua has it. busted and luaunit read it to tell their own frames from those of a test.
						t.Set("source", DynValue.NewString(prefixed || !script.Options.UseLuaErrorLocations ? source.Name : "@" + source.Name));
						t.Set("short_src", DynValue.NewString(shortName));
						t.Set("what", DynValue.NewString(source.What));
						t.Set("linedefined", executionContext.Whole(source.FirstLine));
						t.Set("lastlinedefined", executionContext.Whole(source.LastLine));
						break;
					case 'l':
						t.Set("currentline", executionContext.Whole(call.CurrentLine));
						break;
					case 'u':
						bool isVarArg = true;
						int parameters = closure != null ? processor.GetParameterCount(closure, out isVarArg) : 0;

						t.Set("nups", executionContext.Whole(closure != null ? closure.GetUpvaluesCount() : 0));
						t.Set("nparams", executionContext.Whole(parameters));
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
					case 'r' when executionContext.Lua55:
						// What a hook is told about the values of a call or a return; there are no hooks.
						t.Set("ftransfer", DynValue.NewInteger(0));
						t.Set("ntransfer", DynValue.NewInteger(0));
						break;
					default:
						throw ScriptRuntimeException.BadArgument(arg + 1, "getinfo", "invalid option");
				}
			}

			return DynValue.NewTable(t);
		}

		// getlocal ([thread,] f, local): the name and the value of the local-th variable in scope of the function
		// at level f, or the name of a parameter of the function f.
		[MoonSharpModuleMethod]
		public static DynValue getlocal(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			return Local(executionContext, args, "getlocal", false);
		}

		// setlocal ([thread,] level, local, value): the name of the variable, or nothing when there is none.
		[MoonSharpModuleMethod]
		public static DynValue setlocal(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			return Local(executionContext, args, "setlocal", true);
		}

		private static DynValue Local(ScriptExecutionContext executionContext, CallbackArguments args, string name, bool set)
		{
			Processor processor = executionContext.GetCallingCoroutine().Processor;
			int arg = 0;

			if (args[0].Type == DataType.Thread)
			{
				processor = args[0].Coroutine.Processor;
				arg = 1;
			}

			DynValue f = args[arg];
			int n = args.AsInt(arg + 1, name);
			DynValue value = null;
			string local;
			CallInfo call = default(CallInfo);

			if (!set && (f.Type == DataType.Function || f.Type == DataType.ClrFunction))
			{
				local = f.Type == DataType.Function ? processor.ParameterName(f.Function, n) : null;
			}
			else
			{
				int level = args.AsInt(arg, name);
				bool negative = level < 0;

				// Level 0 of a coroutine that waits is yield in Lua, and its function here.
				if (arg == 1 && processor.State == CoroutineState.Suspended)
					level--;

				if (negative || (level >= 0 && !processor.GetCallInfo(level, out call)))
					throw ScriptRuntimeException.BadArgument(args.NumberInMessage(arg), name, "level out of range");

				local = level < 0 ? null : processor.Local(call.Frame, n, out value, set ? args[arg + 2] : null);
			}

			if (local == null)
				return DynValue.Nil;

			return value == null || set ? DynValue.NewString(local) : DynValue.NewTuple(DynValue.NewString(local), value);
		}
	}
}
