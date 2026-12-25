// Disable warnings about XML documentation
#pragma warning disable 1591

using System;
using System.IO;
using System.Text;
using MoonSharp.Interpreter.CoreLib.StringLib;
using MoonSharp.Interpreter.Execution.VM;

namespace MoonSharp.Interpreter.CoreLib
{
	/// <summary>
	/// Class implementing string Lua functions 
	/// </summary>
	[MoonSharpModule(Namespace = "string")]
	public class StringModule
	{
		public const string BASE64_DUMP_HEADER = "MoonSharp_dump_b64::";

		public static void MoonSharpInit(Table globalTable, Table stringTable)
		{
			Table stringMetatable = new Table(globalTable.OwnerScript);
			stringMetatable.Set("__index", DynValue.NewTable(stringTable));
			globalTable.OwnerScript.SetTypeMetatable(DataType.String, stringMetatable);
		}


		[MoonSharpModuleMethod]
		public static DynValue dump(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			if (args.TypeAt(0) == DataType.ClrFunction)
				throw new ScriptRuntimeException("unable to dump given function");

			DynValue fn = args.AsType(0, "dump", DataType.Function, false);

			try
			{
				byte[] bytes;
				using (MemoryStream ms = new MemoryStream())
				{
					executionContext.GetScript().Dump(fn, ms);
					ms.Seek(0, SeekOrigin.Begin);
					bytes = ms.ToArray();
				}
				string base64 = Convert.ToBase64String(bytes);
				return DynValue.NewString(BASE64_DUMP_HEADER + base64);
			}
			catch (Exception ex)
			{
				throw new ScriptRuntimeException(ex.Message);
			}
		}


		[MoonSharpModuleMethod]
		public static DynValue @char(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			StringBuilder sb = LongText.Rent(executionContext.GetScript());

			for (int i = 0; i < args.Count; i++)
			{
				LuaValue number = args.GetLuaValue(i);

				if (number.Type == DataType.Number)
				{
					sb.Append(unchecked((char)Interop.Converters.NumericConversions.TruncateToInt32(number.Number)));
					continue;
				}

				DynValue v = args[i];
				double d = 0d;

				if (v.Type == DataType.String)
				{
					double? nd = v.CastToNumber();
					if (nd == null)
						args.AsType(i, "char", DataType.Number, false);
					else
						d = nd.Value;
				}
				else
				{
					args.AsType(i, "char", DataType.Number, false);
					d = v.Number;
				}

				sb.Append(unchecked((char)Interop.Converters.NumericConversions.TruncateToInt32(d)));
			}

			return executionContext.Result(LongText.Release(executionContext.GetScript(), sb));
		}


		[MoonSharpModuleMethod]
		public static DynValue @byte(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			return PerformByteLike(executionContext, args, "byte", true);
		}

		[MoonSharpModuleMethod]
		public static DynValue unicode(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			return PerformByteLike(executionContext, args, "unicode", false);
		}

		// string.byte of a Lua 5.2 script. Games that hash names with it have the results in their saved data.
		internal static int Unicode2Ascii(int i)
		{
			if (i >= 0 && i <= 255)
				return i;

			return (int)'?';
		}

		private static DynValue PerformByteLike(ScriptExecutionContext executionContext, CallbackArguments args, string name, bool ascii)
		{
			string s = LuaPatterns.CheckString(executionContext, args, 0, name);
			int start = LuaPatterns.OptInt(executionContext, args, 1, name, 1);
			s = StringRange.Apply(s, start, LuaPatterns.OptInt(executionContext, args, 2, name, start));

			bool lua55 = executionContext != null && executionContext.Lua55; // string.unicode only

			if (s.Length == 1)
				return lua55 ? executionContext.Result(LuaValue.FromInteger(s[0])) : executionContext.Result(ascii ? Unicode2Ascii(s[0]) : s[0]);

			if (s.Length > 0 && s.Length <= 250 && executionContext != null && executionContext.RunsLibraryFunction)
			{
				int first;
				LuaValue[] results = executionContext.ReserveResults(s.Length, out first);

				for (int i = 0; i < s.Length; i++)
				{
					if (lua55)
						results[first + i].SetInteger(s[i]);
					else
						results[first + i].SetNumber(ascii ? Unicode2Ascii(s[i]) : s[i]);
				}

				return ScriptExecutionContext.ResultInContext;
			}

			// Lua fails when the results do not fit on its stack (LUAI_MAXSTACK slots), before it makes them.
			if (s.Length >= TableModule.MaxUnpackResults)
				throw new ScriptRuntimeException("stack overflow (string slice too long)");

			executionContext.CheckResults(s.Length);
			DynValue[] rets = new DynValue[s.Length];

			for (int i = 0; i < s.Length; ++i)
				rets[i] = executionContext.Whole(ascii ? Unicode2Ascii(s[i]) : s[i]);

			return DynValue.NewTuple(rets);
		}


		private static int? AdjustIndex(string s, DynValue vi, int defval)
		{
			if (vi.IsNil())
				return defval;

			int i = Interop.Converters.NumericConversions.TruncateToInt32(Math.Round(vi.Number, 0));

			if (i == 0)
				return null;

			if (i > 0)
				return i - 1;

			return s.Length - i;
		}

		[MoonSharpModuleMethod]
		public static DynValue len(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			return executionContext.Result(LuaPatterns.CheckString(executionContext, args, 0, "len").Length);
		}



		[MoonSharpModuleMethod]
		public static DynValue match(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			return LuaPatterns.Find(executionContext, args, false);
		}


		[MoonSharpModuleMethod]
		public static DynValue gmatch(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			return LuaPatterns.GMatch(executionContext, args);
		}

		[MoonSharpModuleMethod]
		public static DynValue gsub(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			return LuaPatterns.GSub(executionContext, args);
		}

		[MoonSharpModuleMethod]
		public static DynValue find(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			return LuaPatterns.Find(executionContext, args, true);
		}


        [MoonSharpModuleMethod]
        public static DynValue lower(ScriptExecutionContext executionContext, CallbackArguments args)
        {
            string s = LuaPatterns.CheckString(executionContext, args, 0, "lower");

			try
			{
				return executionContext.Result(s.ToLowerInvariant());
			}
			catch (OutOfMemoryException)
			{
				throw ScriptRuntimeException.NotEnoughMemory();
			}
        }

        [MoonSharpModuleMethod]
        public static DynValue upper(ScriptExecutionContext executionContext, CallbackArguments args)
        {
            string s = LuaPatterns.CheckString(executionContext, args, 0, "upper");

			try
			{
				return executionContext.Result(s.ToUpperInvariant());
			}
			catch (OutOfMemoryException)
			{
				throw ScriptRuntimeException.NotEnoughMemory();
			}
        }

        // The longest string the CLR allocates (String's own limit on 64-bit runtimes).
        internal const int MaxStringLength = 0x3FFFFFDF;

        [MoonSharpModuleMethod]
        public static DynValue rep(ScriptExecutionContext executionContext, CallbackArguments args)
        {
			string s = LuaPatterns.CheckString(executionContext, args, 0, "rep");
			LuaValue arg_n = args.GetLuaValue(1);
			double n = arg_n.Type == DataType.Number ? arg_n.Number
				: arg_n.Type == LuaValue.IntegerType ? arg_n.Integer : args.AsType(1, "rep", DataType.Number, false).Number;
			string sep = args.GetLuaValue(2).Type != DataType.Nil ? LuaPatterns.CheckString(executionContext, args, 2, "rep") : null;

			// Not n >= 1 is also NaN; Lua 5.2 gives "" for an infinite count too.
			if (!(n >= 1) || double.IsInfinity(n))
				return executionContext.Result("");

			// The count truncates as Lua 5.2's luaL_checkint does; the separator goes between the copies, so
			// rep("", 3, ".") is "..".
			int count = n < int.MaxValue ? (int)n : int.MaxValue;
			long length = (long)s.Length * count + (long)(sep != null ? sep.Length : 0) * (count - 1);

			if (length == 0)
				return executionContext.Result("");

			// Longer than a CLR string can be: an error the script can catch, not an exception that ends the host.
			if (length > MaxStringLength)
				throw new ScriptRuntimeException("resulting string too large");

			executionContext.CheckBuffer((int)length);

			try
			{
				Script script = executionContext.GetScript();
				StringBuilder result = length <= 1024 ? LongText.Rent(script) : new StringBuilder((int)length);
				int turn = s.Length + (sep != null ? sep.Length : 0);

				for (int i = 0; i < count; ++i)
				{
					if (i != 0 && sep != null)
						result.Append(sep);

					result.Append(s);

					// Lets the host's interrupt handler stop string.rep('x', 1e9).
					if ((i & 1023) == 1023)
						executionContext.LibraryWork(1024);

					if (turn >= 1024)
						executionContext.StringWork(turn);
				}

				return executionContext.Result(length <= 1024 ? LongText.Release(script, result) : result.ToString());
			}
			catch (OutOfMemoryException)
			{
				throw ScriptRuntimeException.NotEnoughMemory();
			}
        }

		[MoonSharpModuleMethod]
		public static DynValue format(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			return LuaFormatter.Format(executionContext, args);
		}



        [MoonSharpModuleMethod]
        public static DynValue reverse(ScriptExecutionContext executionContext, CallbackArguments args)
        {
            string s = LuaPatterns.CheckString(executionContext, args, 0, "reverse");

            if (String.IsNullOrEmpty(s))
            {
                return executionContext.Result("");
            }

			try
			{
				// Not Array.Reverse: for a char[] it boxes every element on Mono, 300 ns per character.
				char[] elements = new char[s.Length];

				for (int i = 0, j = s.Length - 1; j >= 0; i++, j--)
					elements[i] = s[j];

				return executionContext.Result(new String(elements));
			}
			catch (OutOfMemoryException)
			{
				throw ScriptRuntimeException.NotEnoughMemory();
			}
        }

        [MoonSharpModuleMethod]
        public static DynValue sub(ScriptExecutionContext executionContext, CallbackArguments args)
        {
            DynValue arg_s = args.AsType(0, "sub", DataType.String, false);
			DynValue arg_i = args.AsType(1, "sub", DataType.Number, false);
            DynValue arg_j = args.AsType(2, "sub", DataType.Number, true);

			StringRange range = StringRange.FromLuaRange(arg_i, arg_j, -1);
            string s = range.ApplyToString(arg_s.String);

            return executionContext.Result(s);
        }

		[MoonSharpModuleMethod]
		public static DynValue startsWith(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			DynValue arg_s1 = args.AsType(0, "startsWith", DataType.String, true);
			DynValue arg_s2 = args.AsType(1, "startsWith", DataType.String, true);

			if (arg_s1.IsNil() || arg_s2.IsNil())
				return DynValue.False;

			return executionContext.Result(arg_s1.String.StartsWith(arg_s2.String, StringComparison.Ordinal));
		}

		[MoonSharpModuleMethod]
		public static DynValue endsWith(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			DynValue arg_s1 = args.AsType(0, "endsWith", DataType.String, true);
			DynValue arg_s2 = args.AsType(1, "endsWith", DataType.String, true);

			if (arg_s1.IsNil() || arg_s2.IsNil())
				return DynValue.False;

			return executionContext.Result(arg_s1.String.EndsWith(arg_s2.String, StringComparison.Ordinal));
		}

		[MoonSharpModuleMethod]
		public static DynValue contains(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			DynValue arg_s1 = args.AsType(0, "contains", DataType.String, true);
			DynValue arg_s2 = args.AsType(1, "contains", DataType.String, true);

			if (arg_s1.IsNil() || arg_s2.IsNil())
				return DynValue.False;

			return executionContext.Result(LuaPatterns.IndexOfPlain(executionContext.Processor, arg_s1.String, arg_s2.String, 0) >= 0);
		}

	}


}
