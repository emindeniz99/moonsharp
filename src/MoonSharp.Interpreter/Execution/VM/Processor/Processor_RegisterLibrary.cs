using System.Runtime.CompilerServices;
using MoonSharp.Interpreter.CoreLib;
using MoonSharp.Interpreter.CoreLib.StringLib;

namespace MoonSharp.Interpreter.Execution.VM
{
	// Functions of the string library that register code calls with the types they expect: they read their arguments in the
	// registers and write their results to the registers that the call names, with no frame, no context and no list of
	// arguments or results. What is not of that shape, and every error, is for the general call. The fast calls of stack
	// code (TryFastCall) use those with one result too.
	sealed partial class Processor
	{
		/// <summary>
		/// Library function <paramref name="id"/> with the <paramref name="count"/> arguments from register
		/// <paramref name="from"/> on, for the <paramref name="wanted"/> registers from <paramref name="to"/> on. False with
		/// nothing changed when the general call has to do it.
		/// </summary>
		[MethodImpl(MethodImplOptions.NoInlining)]
		private bool RegisterLibrary(int id, int from, int count, int to, int wanted)
		{
			if (id < BuiltinLen || id > BuiltinMatch || count == 0)
				return false;

			LuaValue[] items = m_ValueStack.Items;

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
					if (count > 1 && !IsPosition(ref items[from + 1], out i))
						return false;

					j = i;

					// One character; a range or none goes the ordinary way.
					if (count > 3 || (count == 3 && (!IsPosition(ref items[from + 2], out j) || i != j)))
						return false;

					if (i < 0)
						i += s.Length + 1;

					if (i < 1 || i > s.Length)
						return false;

					j = StringModule.Unicode2Ascii(s[i - 1]);
					break;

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

		// A step of a generic for over an iterator of gmatch, as RegisterForEach.
		private int RegisterMatchStep(int state, int first, int variables)
		{
			LuaValue[] items = m_ValueStack.Items;
			int step = LuaPatterns.StepInto((CallbackFunction)items[state].Object, this, items, first, variables);

			if (step > 0)
				items[state + 2].Set(ref items[first]);

			return step;
		}
	}
}
