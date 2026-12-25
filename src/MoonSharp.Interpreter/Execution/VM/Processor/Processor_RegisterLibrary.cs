using System.Runtime.CompilerServices;
using MoonSharp.Interpreter.CoreLib;
using MoonSharp.Interpreter.CoreLib.StringLib;

namespace MoonSharp.Interpreter.Execution.VM
{
	// Functions of the string library, and tonumber, that register code calls with the types they expect: they read their arguments in the
	// registers and write their results to the registers that the call names, with no frame, no context and no list of
	// arguments or results. What is not of that shape, and every error, is for the general call. The fast calls of stack
	// code (TryFastCall) use those with one result too.
	sealed partial class Processor
	{
		/// <summary>
		/// Library function <paramref name="id"/> with the <paramref name="count"/> arguments from register
		/// <paramref name="from"/> on, for the <paramref name="wanted"/> registers from <paramref name="to"/> on. False with
		/// nothing changed when the general call has to do it. With -1 for <paramref name="wanted"/> also when it has not
		/// exactly one result.
		/// </summary>
		[MethodImpl(MethodImplOptions.NoInlining)]
		private bool RegisterLibrary(int id, int from, int count, int to, int wanted)
		{
			bool one = wanted < 0;

			if (count == 0)
				return false;

			if (one)
				wanted = 1;

			LuaValue[] items = m_ValueStack.Items;

			if (id == BuiltinToNumber)
			{
				if (count != 1)
					return false;

				LuaValue number = items[from];

				if (!IsNumber(number.Type) && !ParseNumber(number.Object as string, ref number))
					number = LuaValue.Nil;

				if (wanted > 0)
					items[to].Set(ref number);

				goto rest;
			}

			if (id == BuiltinToString || id == BuiltinChar)
			{
				string text = count != 1 ? null : id == BuiltinChar ? CharacterOf(ref items[from]) : NumberText(ref items[from]);

				if (text == null)
					return false;

				if (wanted > 0)
				{
					items[to].SetObject(DataType.String, text);
					ChargeText(ref items[to]);
				}

				goto rest;
			}

			if (items[from].Type != DataType.String)
				return false;

			string s = (string)items[from].Object;
			int i = 1, j;

			if (s == null)
				return false;

			switch (id)
			{
				case BuiltinLen:
					if (count != 1)
						return false;

					j = s.Length;
					break;

				case BuiltinByte:
					if (count > 3 || (count > 1 && !IsPosition(ref items[from + 1], out i)))
						return false;

					j = i;

					if (count == 3 && !IsPosition(ref items[from + 2], out j))
						return false;

					// As StringRange.Apply.
					if (i < 0) i += s.Length + 1;
					if (j < 0) j += s.Length + 1;
					if (i < 1) i = 1;
					if (j > s.Length) j = s.Length;

					if (i != j)
					{
						// The library asks for the memory of many values, and raises the error of too many, also when few are wanted.
						if (one || j - i >= 256)
							return false;

						RegisterStringWork(s.Length);
					}

					for (int k = 0; k < wanted; k++)
					{
						if (i + k <= j)
							SetWhole(ref items[to + k], m_Lua55 ? s[i + k - 1] : StringModule.Unicode2Ascii(s[i + k - 1]));
						else
							items[to + k].SetNil();
					}

					return true;

				case BuiltinSub:
					j = -1;

					if (count < 2 || count > 3 || !IsPosition(ref items[from + 1], out i) || (count == 3 && !IsPosition(ref items[from + 2], out j)))
						return false;

					string part = StringRange.Apply(s, i, j);

					if (m_Lua55 || !ReferenceEquals(part, s))
						m_Script.Charge(MemoryMeter.StringBytes(part.Length));

					RegisterStringWork(part.Length);

					if (wanted > 0)
						items[to].SetObject(DataType.String, part);

					goto rest;

				case BuiltinFind:
				case BuiltinMatch:
					if (count < 2 || items[from + 1].Type != DataType.String || items[from + 1].Object == null
						|| (count > 2 && items[from + 2].Type != DataType.Nil && !IsPosition(ref items[from + 2], out i)))
						return false;

					RegisterStringWork(s.Length);
					return LuaPatterns.FindInto(this, items, s, (string)items[from + 1].Object, i, id == BuiltinFind,
						id == BuiltinFind && count > 3 && items[from + 3].CastToBool(), to, wanted);

				case BuiltinUpper:
				case BuiltinLower:
				case BuiltinFormat:
					string made = id == BuiltinFormat ? LuaFormatter.FormatLine(m_Script, s, items, from + 1, count - 1)
						: count == 1 ? OtherCase(s, id == BuiltinUpper ? 'a' : 'A') : null;

					if (made == null)
						return false;

					if (wanted > 0)
					{
						items[to].SetObject(DataType.String, made);
						ChargeText(ref items[to]);
					}

					goto rest;

				default:
					return false;
			}

			if (wanted > 0)
				SetWhole(ref items[to], j);

			rest:
			for (int k = 1; k < wanted; k++)
				items[to + k].SetNil();

			return true;
		}

		// tostring of a number, unless numbers have a metatable. Null for anything else.
		private string NumberText(ref LuaValue v)
		{
			return IsNumber(v.Type) && m_Script.GetTypeMetatable(DataType.Number) == null ? RegisterText(ref v) : null;
		}

		private static string CharacterOf(ref LuaValue v)
		{
			long code = v.Type == LuaValue.IntegerType ? v.Integer : v.Type == DataType.Number && v.Number >= 0 && v.Number <= char.MaxValue ? (long)v.Number : -1;

			return code < 0 || code > char.MaxValue || (v.Type == DataType.Number && code != v.Number) ? null : LongText.OneCharacter((char)code);
		}

		/// <summary>
		/// A short text with its ASCII letters from <paramref name="first"/> ('a' or 'A') on in the other case: the same object
		/// when it has none. Null for a long one, and one with other letters, about which the versions of Lua differ here.
		/// </summary>
		private string OtherCase(string s, char first)
		{
			char[] buffer = m_Script.JoinBuffer();
			int length = s.Length;
			bool changed = false;

			if (length > buffer.Length)
				return null;

			// One call for the text, not one for each character.
			s.CopyTo(0, buffer, 0, length);

			for (int k = 0; k < length; k++)
			{
				char c = buffer[k];

				if (c >= 0x80)
					return null;

				if ((uint)(c - first) <= 25)
				{
					buffer[k] = (char)(c ^ 0x20);
					changed = true;
				}
			}

			return changed ? new string(buffer, 0, length) : s;
		}

		/// <summary>
		/// l &lt; r for two texts, or l &lt;= r.
		/// </summary>
		private bool CompareTexts(string l, string r, bool orEqual)
		{
			if (l != null && r != null)
				RegisterStringWork(System.Math.Min(l.Length, r.Length));

			int order = string.CompareOrdinal(l, r);
			return orEqual ? order <= 0 : order < 0;
		}

		private bool ParseNumber(string text, ref LuaValue number)
		{
			if (text == null)
				return false;

			RegisterStringWork(text.Length);

			if (m_Lua55)
				return LuaInteger.TryParseNumber(text, out number);

			double d;
			bool parsed = BasicModule.TryParseLuaNumber(text, out d);
			number = LuaValue.FromNumber(d);
			return parsed;
		}

		// A whole number that is no further out than a string can be long. The version of Lua decides about the others.
		private static bool IsPosition(ref LuaValue v, out int position)
		{
			if (v.Type == LuaValue.IntegerType)
			{
				position = (int)v.Integer;
				return !FarPosition(v.Integer);
			}

			position = v.Type == DataType.Number && v.Number > -int.MaxValue / 2 && v.Number < int.MaxValue / 2 ? (int)v.Number : 0;
			return v.Type == DataType.Number && position == v.Number;
		}

		/// <summary>
		/// A length or a position as the script's version of Lua gives it.
		/// </summary>
		internal void SetWhole(ref LuaValue result, int number)
		{
			if (m_Lua55)
				result.SetInteger(number);
			else
				result.SetNumber(number);
		}

		/// <summary>
		/// Counts a string that a library function put into a register, as the general call counts a result.
		/// </summary>
		internal void ChargeText(ref LuaValue value)
		{
			string s = value.Object as string;

			if (s == null)
				return;

			if (m_Script.MemoryLimit != 0)
				m_Script.ChargeString(s);

			RegisterStringWork(s.Length);
		}

		// The most values that one join takes: N of its first instruction and two.
		internal const int MaxJoin = 8;

		string[] m_JoinedTexts;

		private string RegisterText(ref LuaValue v)
		{
			return m_Lua55 && v.Type == DataType.Number ? NumberFormatting.ToLua55String(v.Number) : v.CastToString();
		}

		// Value k from the left of the chain that begins with the Concat before pc.
		private static ref LuaValue JoinedValue(RegisterProto p, LuaValue[] items, int pc, int bp, int k)
		{
			int more = p.Code[pc - 1].N;
			int from = k > more ? p.Code[pc - 1].C : p.Code[pc - 1 + more - k].B;
			return ref (from >= 0 ? ref items[bp + from] : ref p.K[~from]);
		}

		/// <summary>
		/// a .. b .. c: the Concat before <paramref name="pc"/> and the N after it, which only put their left operand before
		/// the result of the one before, as one string. False with nothing changed when a value is no string or number, and
		/// when the string would be one of the values or too long.
		/// </summary>
		[MethodImpl(MethodImplOptions.NoInlining)]
		private bool RegisterJoin(RegisterProto p, int pc, int bp)
		{
			LuaValue[] items = m_ValueStack.Items;
			int more = p.Code[pc - 1].N;

			// A short text, as most are, comes out of the buffer for numbers, and a number in it needs no string of its own.
			char[] buffer = m_Script.JoinBuffer();
			int end = 0;

			for (int k = 0; k < more + 2 && end >= 0; k++)
				end = NumberFormatting.Append(buffer, end, ref JoinedValue(p, items, pc, bp, k), m_Lua55);

			if (end >= 0)
			{
				m_Script.Charge(MemoryMeter.StringBytes(end));
				items[bp + p.Code[pc - 1 + more].A].SetObject(DataType.String, new string(buffer, 0, end));
				return true;
			}

			string[] texts = m_JoinedTexts ?? new string[MaxJoin];
			// An error of the memory limit leaves its texts in the array: that one is not used again.
			m_JoinedTexts = null;
			long length = 0;
			int longest = 0;
			bool joins = true;

			for (int k = more + 1; k >= 0 && joins; k--)
			{
				string text = RegisterText(ref JoinedValue(p, items, pc, bp, k));
				joins = text != null;

				if (joins)
				{
					texts[k] = text;
					length += text.Length;
					longest = System.Math.Max(longest, text.Length);
				}
			}

			if (joins && longest < length && length <= StringModule.MaxStringLength)
			{
				m_Script.Charge(MemoryMeter.StringBytes((int)length));
				RegisterStringWork((int)length);
				items[bp + p.Code[pc - 1 + more].A].SetObject(DataType.String,
					more <= 2 && length < LongText.Long ? string.Concat(texts[0], texts[1], texts[2], texts[3]) : LongText.Concat(texts, length));
			}
			else
				joins = false;

			System.Array.Clear(texts, 0, more + 2);
			m_JoinedTexts = texts;
			return joins;
		}

		// A step of a generic for over an iterator of gmatch, as RegisterForEach.
		private int RegisterMatchStep(int state, int first, int variables)
		{
			LuaValue[] items = m_ValueStack.Items;
			int step = LuaPatterns.StepInto((CallbackFunction)items[state].Object, this, items, first, variables);

			if (step > 0)
				items[state + 2].Set(ref items[first]);

			if (step > 0 && variables == RInstr.ManyVariables)
				ClearVariables(first, variables, variables);

			return step;
		}
	}
}
