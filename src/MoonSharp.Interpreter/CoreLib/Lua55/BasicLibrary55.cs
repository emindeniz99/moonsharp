using System;
using System.Text;
using MoonSharp.Interpreter.CoreLib.StringLib;
using MoonSharp.Interpreter.Execution.VM;

namespace MoonSharp.Interpreter.CoreLib.Lua55
{
	/// <summary>
	/// The basic functions that differ in Lua 5.5: <c>select</c> wants an integer, <c>collectgarbage</c> has
	/// other options and results, <c>warn</c> exists. One instance holds what a script can switch.
	/// </summary>
	internal sealed class BasicLibrary55
	{
		bool m_WarningsOn;
		bool m_Stopped;
		string m_CollectorMode = "generational";

		public static void Install(Table globals)
		{
			BasicLibrary55 state = new BasicLibrary55();

			if (globals.RawGetValue("select").Type != DataType.Nil)
				Library55.Add(globals, "select", select);

			if (globals.RawGetValue("collectgarbage").Type != DataType.Nil)
				Library55.Add(globals, "collectgarbage", state.collectgarbage);

			if (globals.RawGetValue("print").Type != DataType.Nil)
				Library55.Add(globals, "warn", state.warn);

			if (globals.RawGetValue("ipairs").Type != DataType.Nil)
			{
				Library55.Add(globals, "ipairs", ipairs);
				// As the one it replaces: it makes nothing, so the memory limit counts nothing for its results.
				((CallbackFunction)globals.RawGetValue("ipairs").Object).MovesValues = true;
			}

			if (globals.RawGetValue("assert").Type != DataType.Nil)
				Library55.Add(globals, "assert", assert);

			if (globals.RawGetValue("setmetatable").Type != DataType.Nil)
				Library55.Add(globals, "setmetatable", setmetatable);
		}

		static DynValue select(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			if (args.TypeAt(0) == DataType.String && args.StringAt(0).StartsWith("#", StringComparison.Ordinal))
				return BasicModule.select(executionContext, args);

			// An index past the last value gives nothing, also one that no int holds.
			if (Library55.Integer(args, 0, "select") >= args.Count)
				return DynValue.Void;

			long n = Library55.Integer(args, 0, "select");

			if (n < 0)
				n += args.Count;

			if (n < 1)
				throw ScriptRuntimeException.BadArgumentIndexOutOfRange("select", 0);

			DynValue[] values = new DynValue[Math.Max(0, args.Count - n)];

			for (int i = 0; i < values.Length; i++)
				values[i] = args[(int)n + i];

			return DynValue.NewTupleNested(values);
		}

		// Any value: the loop reads its elements as v[i] does. A table takes the shared way, which has a fast loop, and so
		// does an object from C# that says itself how it is walked.
		static DynValue ipairs(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			if (args.Count == 0)
				throw ScriptRuntimeException.BadArgumentValueExpected(0, "ipairs");

			if (args.TypeAt(0) == DataType.Table || executionContext.GetMetamethod(args[0], "__ipairs") != null)
				return TableIteratorsModule.ipairs(executionContext, args);

			return DynValue.NewTuple(s_NextElement, args[0], DynValue.NewInteger(0));
		}

		static readonly DynValue s_NextElement = CallbackFunction.NewInternal((executionContext, args) =>
		{
			long i = unchecked(Library55.Integer(args, 1, "for iterator") + 1);
			DynValue value = StringLib.LuaPatterns.Index(executionContext, args[0], DynValue.NewInteger(i));
			return value.IsNil() ? DynValue.Nil : DynValue.NewTuple(DynValue.NewInteger(i), value);
		}, "ipairs_next");

		static DynValue assert(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			if (args.Count == 0)
				throw ScriptRuntimeException.BadArgumentValueExpected(0, "assert");

			if (args.GetLuaValue(0).CastToBool() || args.Count == 1 || args.TypeAt(1) == DataType.String)
				return BasicModule.assert(executionContext, args);

			// Any other message is the error as it is, as with error; nil is not an error's value.
			DynValue message = args[1];
			return executionContext.Raise(new ScriptRuntimeException(message.IsNil() ? DynValue.NewString("<no error object>") : message));
		}

		static DynValue setmetatable(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			if (args.Count == 1 && args.TypeAt(0) == DataType.Table)
				throw ScriptRuntimeException.BadArgument(1, "setmetatable", "nil or table expected, got no value");

			if (args.TypeAt(0) == DataType.Table && args.TypeAt(1) != DataType.Nil && args.TypeAt(1) != DataType.Table)
				throw ScriptRuntimeException.BadArgument(1, "setmetatable", "nil or table expected, got " + args[1].Type.ToErrorTypeString());

			return MetaTableModule.setmetatable(executionContext, args);
		}

		static readonly string[] s_Parameters = { "minormul", "majorminor", "minormajor", "pause", "stepmul", "stepsize" };
		static readonly int[] s_ParameterValues = { 20, 50, 68, 250, 200, 9600 };

		// The options and results of Lua 5.5 over the CLR collector, which a script can neither stop nor tune:
		// what BasicModule.collectgarbage says about Lua 5.2's holds here.
		DynValue collectgarbage(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			string option = args.Count == 0 || args.TypeAt(0) == DataType.Nil ? "collect" : Library55.String(args, 0, "collectgarbage");

			switch (option)
			{
				case "collect":
					BasicModule.Collect(executionContext);
					return executionContext.Result(0L);
				case "count":
					return executionContext.Result(GC.GetTotalMemory(false) / 1024.0);
				case "stop":
				case "restart":
					// The collector of .NET runs on; isrunning tells what the script asked for.
					m_Stopped = option == "stop";
					return executionContext.Result(0L);
				case "step":
					Library55.Optional(args, 1, "collectgarbage", 0);
					return DynValue.True;
				case "isrunning":
					return m_Stopped ? DynValue.False : DynValue.True;
				case "incremental":
				case "generational":
					string previous = m_CollectorMode;
					m_CollectorMode = option;
					return executionContext.Result(previous);
				case "param":
					int parameter = Array.IndexOf(s_Parameters, Library55.String(args, 1, "collectgarbage"));

					if (parameter < 0)
						throw ScriptRuntimeException.BadArgument(1, "collectgarbage", "invalid option '" + Library55.String(args, 1, "collectgarbage") + "'");

					if (args.Count > 2 && args.TypeAt(2) != DataType.Nil)
						Library55.Integer(args, 2, "collectgarbage");

					return executionContext.Result((long)s_ParameterValues[parameter]);
				default:
					throw ScriptRuntimeException.BadArgument(0, "collectgarbage", "invalid option '" + option + "'");
			}
		}

		// warn(msg1, ...): the pieces of one warning, or a control message that starts with '@' (lauxlib.c).
		// Warnings are off until a script or the host sends "@on".
		DynValue warn(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			StringBuilder message = new StringBuilder();

			for (int i = 0; i < Math.Max(1, args.Count); i++)
			{
				LongText.Append(message, Library55.String(args, i, "warn"));
				executionContext.CheckBuffer(message.Length);
			}

			if (args.Count == 1 && message.Length > 0 && message[0] == '@')
			{
				string control = message.ToString();

				if (control == "@on")
					m_WarningsOn = true;
				else if (control == "@off")
					m_WarningsOn = false;
			}
			else if (m_WarningsOn)
			{
				ScriptOptions options = executionContext.GetScript().Options;
				(options.WarningHandler ?? options.DebugPrint)(LongText.Concat("Lua warning: ", LongText.ToString(message)));
			}

			return DynValue.Void;
		}
	}
}
