using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using MoonSharp.Interpreter.Tree;

namespace MoonSharp.Interpreter.Serialization.Json
{
	/// <summary>
	/// Class performing conversions between Tables and Json.
	/// NOTE : the conversions are done respecting json syntax but using Lua constructs. This means mostly that:
	/// 1) Lua string escapes can be accepted while they are not technically valid JSON, and viceversa
	/// 2) Null values are represented using a static userdata of type JsonNull
	/// 3) Do not use it when input cannot be entirely trusted
	/// </summary>
	public static class JsonTableConverter
	{
		/// <summary>
		/// Converts a table to a json string
		/// </summary>
		/// <param name="table">The table.</param>
		/// <returns></returns>
		public static string TableToJson(this Table table)
		{
			StringBuilder sb = new StringBuilder();
			TableToJson(sb, table, 1);
			return sb.ToString();
		}

		/// <summary>
		/// Tables to json.
		/// </summary>
		/// <param name="sb">The sb.</param>
		/// <param name="table">The table.</param>
		private static void TableToJson(StringBuilder sb, Table table, int depth)
		{
			// Deep or cyclic tables would otherwise recurse until the process dies.
			if (depth > Execution.VM.Processor.MAX_NATIVE_NESTING || !Execution.VM.Processor.HasStackLeft(depth))
				throw new ScriptRuntimeException("json nesting exceeds {0} levels", Execution.VM.Processor.MAX_NATIVE_NESTING);

			// A small table that holds itself twice at each of 60 levels is 2^60 values: let the interrupt handler
			// of the script that is running stop it.
			CountWork(table, 4);

			bool first = true;

			if (!IsSequence(table))
			{
				sb.Append("{");
				foreach (TablePair pair in table.Pairs)
				{
					CountWork(table, 1);
					CheckBuffer(table, sb);
					string key = ObjectKey(pair.Key);

					if (key != null && IsValueJsonCompatible(pair.Value))
					{
						if (!first)
							sb.Append(',');

						AppendString(sb, key, table.OwnerScript);
						sb.Append(':');
						ValueToJson(sb, pair.Value, depth, table.OwnerScript);

						first = false;
					}
				}
				sb.Append("}");
			}
			else
			{
				sb.Append("[");
				for (int i = 1; i <= table.Length; i++)
				{
					CountWork(table, 1);
					CheckBuffer(table, sb);
					DynValue value = table.Get(i);
					if (IsValueJsonCompatible(value))
					{
						if (!first)
							sb.Append(',');

						ValueToJson(sb, value, depth, table.OwnerScript);

						first = false;
					}
				}
				sb.Append("]");
			}
		}

		// For the interrupt handler, which runs every 10,000 units. Each value is one; a number, a string and a table add theirs.
		private static void CountWork(Table table, int units)
		{
			if (table.OwnerScript != null)
				table.OwnerScript.MainProcessor.WorkInCall(units);
		}

		// Tables that appear many times make a text much larger than they are.
		private static void CheckBuffer(Table table, StringBuilder sb)
		{
			if (table.OwnerScript != null)
				table.OwnerScript.CheckBuffer(sb.Length);
		}

		// A table is a JSON array when its keys are exactly 1..n; other keys make it an object.
		private static bool IsSequence(Table table)
		{
			int length = table.Length;

			if (length == 0)
				return false;

			int keys = 0;
			CountWork(table, table.Places >> 3); // the places of keys that are gone have no pair

			foreach (TablePair pair in table.Pairs)
			{
				if (pair.Value.IsNil())
					continue;

				double key = pair.Key.Type == DataType.Number ? pair.Key.Number : 0;

				if (key < 1 || key > length || key != Math.Floor(key))
					return false;

				if ((++keys & 3) == 0)
					CountWork(table, 1);
			}

			return keys == length;
		}

		// Object keys: strings, and integer numbers written as strings; other keys are skipped.
		private static string ObjectKey(DynValue key)
		{
			if (key.Type == DataType.String)
				return key.String;

			if (key.IsInteger)
				return key.ToPrintStringPlain();

			if (key.Type == DataType.Number && Math.Floor(key.Number) == key.Number && Math.Abs(key.Number) < 9007199254740992.0)
				return ((long)key.Number).ToString(CultureInfo.InvariantCulture);

			return null;
		}

		/// <summary>
		/// Converts a generic object to JSON
		/// </summary>
		public static string ObjectToJson(object obj)
		{
			// Integers: only their text is wanted, and a long is not rounded for it.
			DynValue v = ObjectValueConverter.Convert(null, obj, JsonNull.Create(), JsonEmptyArray.Create(), true, 1);
			StringBuilder sb = new StringBuilder();
			ValueToJson(sb, v, 0, null);
			return sb.ToString();
		}



		private static void ValueToJson(StringBuilder sb, DynValue value, int depth, Script script)
		{
			switch (value.Type)
			{
				case DataType.Boolean:
					sb.Append(value.Boolean ? "true" : "false");
					break;
				case DataType.Number:
					// a fraction takes 0.8 us (x64): 2,500 of them are 2 ms
					if (script != null)
						script.MainProcessor.WorkInCall(3);

					if (value.IsInteger)
						sb.Append(value.ToPrintStringPlain());
					else if (double.IsNaN(value.Number) || double.IsInfinity(value.Number))
						sb.Append("null"); // JSON has no text for them; JSON.stringify writes null too
					else
						sb.Append(NumberFormatting.ToShortestString(value.Number));
					break;
				case DataType.String:
					AppendString(sb, value.String ?? "", script);
					break;
				case DataType.Table:
					TableToJson(sb, value.Table, depth + 1);
					break;
				case DataType.UserData:
					if (ExactInteger.IsExactInteger(value))
						sb.Append(value.UserData.Object.ToString());
					else
						sb.Append(JsonEmptyArray.IsJsonEmptyArray(value) ? "[]" : "null");
					break;
				case DataType.Nil:
				case DataType.Void:
				default:
					sb.Append("null");
					break;
			}
		}

		/// <summary>
		/// Appends <paramref name="s"/> in quotes. The text can become six times as long, so a long one asks the limits
		/// of the <paramref name="script"/>, when there is one, on its way.
		/// </summary>
		private static void AppendString(StringBuilder sb, string s, Script script)
		{
			const int Piece = 1 << 14;
			int copied = 0;
			sb.Append('"');

			for (int i = 0; i < s.Length; i++)
			{
				string escaped = Escaped(s[i]);

				if (escaped != null)
				{
					sb.Append(s, copied, i - copied).Append(escaped);
					copied = i + 1;
				}

				if ((i & (Piece - 1)) == Piece - 1 && script != null)
				{
					script.MainProcessor.WorkInCall(Piece / 8);
					script.CheckBuffer(sb.Length + i + 1 - copied);
				}
			}

			sb.Append(s, copied, s.Length - copied).Append('"');

			if (script != null)
				script.MainProcessor.WorkInCall((s.Length & (Piece - 1)) / 8);
		}

		private static string Escaped(char c)
		{
			switch (c)
			{
				case '\\': return @"\\";
				case '/': return @"\/";
				case '"': return "\\\"";
				case '\f': return @"\f";
				case '\b': return @"\b";
				case '\n': return @"\n";
				case '\r': return @"\r";
				case '\t': return @"\t";
				// JSON has no short form for the other control characters, and does not allow them as they are.
				default: return c < ' ' ? "\\u" + ((int)c).ToString("x4") : null;
			}
		}

		private static bool IsValueJsonCompatible(DynValue value)
		{
			return value.Type == DataType.Boolean || value.IsNil() ||
				value.Type == DataType.Number || value.Type == DataType.String ||
				value.Type == DataType.Table ||
				JsonNull.IsJsonNull(value) ||
				JsonEmptyArray.IsJsonEmptyArray(value) ||
				ExactInteger.IsExactInteger(value);
		}

		/// <summary>
		/// The name of <see cref="ParseString"/> in MoonSharp 2.0.
		/// </summary>
		/// <param name="json">The json.</param>
		/// <param name="script">The script to which the table is assigned (null for prime tables).</param>
		/// <returns>A table containing the representation of the given json.</returns>
		[Obsolete("Use JsonTableConverter.ParseString(json, script).Table")]
		public static Table JsonToTable(string json, Script script = null)
		{
			return ParseString(json, script).Table;
		}

		/// <summary>
		/// Converts a json string, an object or an array, to a table.
		/// </summary>
		/// <param name="json">The json.</param>
		/// <param name="script">The script to which the table is assigned (null for prime tables).</param>
		/// <param name="emptyArrays">Whether empty arrays should be parsed as JsonEmptyArray rather than a Table.</param>
		/// <param name="bigIntegers">How to represent integer literals outside +/-(2^53-1).</param>
		/// <returns>A table containing the representation of the given json.</returns>
		public static DynValue ParseString(string json, Script script = null, bool emptyArrays = false,
			JsonBigIntegerMode bigIntegers = JsonBigIntegerMode.Number)
		{
			if (script != null)
				script.CheckBuffer(json.Length / 2); // the lexer has a byte for each character

			Lexer L = Lexer.ForJson(json, script != null ? script.MainProcessor : null);

			if (script != null && script.MemoryLimit != 0)
				script.Unfinished = new List<Table>();

			try
			{
				if (L.Current.Type == TokenType.Brk_Open_Curly)
					return ParseJsonObject(L, script, emptyArrays, bigIntegers, 1);
				else if (L.Current.Type == TokenType.Brk_Open_Square)
					return ParseJsonArray(L, script, emptyArrays, bigIntegers, 1);
				else
					throw new SyntaxErrorException(L.Current, "Unexpected token : '{0}'", L.Current.Text);
			}
			finally
			{
				if (script != null)
					script.Unfinished = null;
			}
		}

		// The memory limit counts a table from its first value on, before the one that will hold it does.
		private static Table NewUnfinishedTable(Script script)
		{
			Table t = new Table(script);

			if (script != null && script.Unfinished != null)
				script.Unfinished.Add(t);

			return t;
		}

		private static DynValue Finished(Table t)
		{
			Script script = t.OwnerScript;

			if (script != null && script.Unfinished != null)
				script.Unfinished.RemoveAt(script.Unfinished.Count - 1);

			return DynValue.NewTable(t);
		}

		private static void AssertToken(Lexer L, TokenType type)
		{
			if (L.Current.Type != type)
				throw new SyntaxErrorException(L.Current, "Unexpected token : '{0}'", L.Current.Text);
		}
		// Deeply nested input would otherwise recurse until the process dies.
		private static void CheckDepth(Lexer L, int depth)
		{
			if (depth > Execution.VM.Processor.MAX_NATIVE_NESTING || !Execution.VM.Processor.HasStackLeft(depth))
				throw new SyntaxErrorException(L.Current, "json nesting exceeds {0} levels", Execution.VM.Processor.MAX_NATIVE_NESTING);
		}

		private static DynValue ParseJsonArray(Lexer L, Script script, bool emptyArray, JsonBigIntegerMode bigIntegers, int depth)
		{
			CheckDepth(L, depth);
			Table t = NewUnfinishedTable(script);

			L.Next();

			while (L.Current.Type != TokenType.Brk_Close_Square)
			{
				DynValue v = ParseJsonValue(L, script, emptyArray, bigIntegers, depth);
				t.Append(v);
				L.Next();

				if (L.Current.Type == TokenType.Comma)
					L.Next();
			}

			DynValue array = Finished(t);
			return emptyArray && t.Length == 0 ? JsonEmptyArray.Create() : array;
		}

		private static DynValue ParseJsonObject(Lexer L, Script script, bool emptyArray, JsonBigIntegerMode bigIntegers, int depth)
		{
			CheckDepth(L, depth);
			Table t = NewUnfinishedTable(script);

			L.Next();

			while (L.Current.Type != TokenType.Brk_Close_Curly)
			{
				AssertToken(L, TokenType.String);
				string key = L.Current.Text;
				L.Next();
				AssertToken(L, TokenType.Colon);
				L.Next();
				DynValue v = ParseJsonValue(L, script, emptyArray, bigIntegers, depth);
				t.Set(key, v);
				L.Next();

				if (L.Current.Type == TokenType.Comma)
					L.Next();
			}

			return Finished(t);
		}

		private static DynValue ParseJsonValue(Lexer L, Script script, bool emptyArray, JsonBigIntegerMode bigIntegers, int depth)
		{
			if (L.Current.Type == TokenType.Brk_Open_Curly)
			{
				return ParseJsonObject(L, script, emptyArray, bigIntegers, depth + 1);
			}
			else if (L.Current.Type == TokenType.Brk_Open_Square)
			{
				return ParseJsonArray(L, script, emptyArray, bigIntegers, depth + 1);
			}
			else if (L.Current.Type == TokenType.String)
			{
				return DynValue.NewString(L.Current.Text);
			}
			else if (L.Current.Type == TokenType.Number || L.Current.Type == TokenType.Op_MinusOrSub)
			{
				return ParseJsonNumberValue(L, script, bigIntegers);
			}
			else if (L.Current.Type == TokenType.True)
			{
				return DynValue.True;
			}
			else if (L.Current.Type == TokenType.False)
			{
				return DynValue.False;
			}
			else if (L.Current.Type == TokenType.Name && L.Current.Text == "null")
			{
				return JsonNull.Create();
			}
			else
			{
				throw new SyntaxErrorException(L.Current, "Unexpected token : '{0}'", L.Current.Text);
			}
		}

		private static DynValue ParseJsonNumberValue(Lexer L, Script script, JsonBigIntegerMode bigIntegers)
		{
			bool negative;
			if (L.Current.Type == TokenType.Op_MinusOrSub)
			{
				// Negative number consists of 2 tokens.
				L.Next();
				negative = true;
			}
			else
			{
				negative = false;
			}
			if (L.Current.Type != TokenType.Number)
			{
				throw new SyntaxErrorException(L.Current, "Unexpected token : '{0}'", L.Current.Text);
			}
			// In a Lua 5.5 script an integer is one, whatever the mode; what 64 bits do not hold is a float.
			bool lua55 = Script.HasIntegers(script);
			// Without a script the host says with the mode what it wants for an integer that no double holds.
			bool modeFirst = script == null && bigIntegers == JsonBigIntegerMode.Int64;
			long integer;

			if (lua55 && !modeFirst && IsDigits(L.Current.Text) && Execution.VM.LuaInteger.TryParse(negative ? "-" + L.Current.Text : L.Current.Text, out integer))
				return DynValue.NewInteger(integer).AsReadOnly();

			if ((lua55 && !modeFirst ? bigIntegers == JsonBigIntegerMode.String : bigIntegers != JsonBigIntegerMode.Number) && IsDigits(L.Current.Text))
			{
				DynValue big = ParseBigInteger(L.Current, negative, bigIntegers);
				if (big != null)
					return big;
			}
			if (modeFirst && IsDigits(L.Current.Text) && Execution.VM.LuaInteger.TryParse(negative ? "-" + L.Current.Text : L.Current.Text, out integer))
				return DynValue.NewInteger(integer).AsReadOnly();

			var numberValue = L.Current.GetNumberValue();
			if (negative)
			{
				numberValue = -numberValue;
			}
			return DynValue.NewNumber(numberValue).AsReadOnly();
		}

		private static bool IsDigits(string s)
		{
			if (string.IsNullOrEmpty(s))
				return false;
			foreach (char c in s)
				if (c < '0' || c > '9')
					return false;
			return true;
		}

		/// <summary>
		/// Returns an exact representation of an integer literal outside +/-(2^53-1), or null for
		/// one a number holds exactly (that one parses as before).
		/// </summary>
		private static DynValue ParseBigInteger(Token token, bool negative, JsonBigIntegerMode bigIntegers)
		{
			ulong magnitude;
			bool fits = ulong.TryParse(token.Text, NumberStyles.None, CultureInfo.InvariantCulture, out magnitude);

			if (fits && magnitude <= (ulong)ExactInteger.MaxSafeInteger)
				return null;

			if (bigIntegers == JsonBigIntegerMode.String)
			{
				string digits = fits ? magnitude.ToString(CultureInfo.InvariantCulture) : token.Text;
				return DynValue.NewString(negative ? "-" + digits : digits).AsReadOnly();
			}

			if (fits && !negative && magnitude <= long.MaxValue)
				return LuaInt64.NewDynValue((long)magnitude).AsReadOnly();

			if (fits && !negative)
				return LuaUInt64.NewDynValue(magnitude).AsReadOnly();

			// -2^63 is the most negative int64; its magnitude is long.MaxValue + 1.
			if (fits && negative && magnitude <= (ulong)long.MaxValue + 1)
				return LuaInt64.NewDynValue(unchecked((long)(0UL - magnitude))).AsReadOnly();

			throw new SyntaxErrorException(token, "integer {0}{1} does not fit in int64 or uint64",
				negative ? "-" : "", token.Text);
		}
	}
}
