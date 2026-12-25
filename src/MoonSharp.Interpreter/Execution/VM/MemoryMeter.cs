using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using MoonSharp.Interpreter.CoreLib;
using MoonSharp.Interpreter.CoreLib.StringLib;

namespace MoonSharp.Interpreter.Execution.VM
{
	/// <summary>
	/// Adds up the memory of the values a script can reach (<see cref="Script.MeasureMemory"/>): a walk over
	/// tables, strings, functions, coroutines and stacks that counts each object once. The sizes are those of
	/// the objects on 64-bit .NET, as constants, so one script measures almost the same on every runtime.
	/// </summary>
	internal sealed class MemoryMeter
	{
		// An object with its header and fields, and one element of an array of structs.
		internal const int TableBytes = 104, ClosureBytes = 72, CallbackBytes = 136, UpvalueBytes = 64, CoroutineBytes = 800, UserDataBytes = 56,
			TupleItemBytes = 48, ArrayBytes = 24, ValueBytes = 24, FrameBytes = 72, EntryBytes = 56, InstructionBytes = 36,
			FieldSiteBytes = 96, FieldCacheBytes = 96, SymbolBytes = 56, SourceRefBytes = 56, SourceBytes = 88, ChunkBytes = 500, NameBytes = 40,
			WeakTableBytes = 64, // in the list of a Script: a WeakReference with its handle, and its place
			TokenBytes = 128; // of the syntax tree while a chunk is compiled, measured: 100 to 170

		// The chunks that the script can reach.
		internal readonly List<ByteCode> Chunks = new List<ByteCode>();

		internal static long StringBytes(int length)
		{
			return 24 + 2L * length;
		}

		/// <summary>
		/// What <see cref="Visit"/> counts for a function of C# or a userdata by itself: what a script is charged
		/// when a C# function returns one. Whether it is new is not known, as for a string (Script.ChargeString).
		/// </summary>
		internal static long ObjectBytes(DataType type, object o)
		{
			if (type == DataType.UserData)
				return UserDataBytes + DynamicModule.BytesOf(o as UserData);

			return CallbackBytes + LuaPatterns.IteratorBytes(o as CallbackFunction);
		}

		// The measurement's number, 1 to 65535: a table keeps the last one that counted it, which is faster than a
		// lookup below. A table last counted 65535 measurements ago is missed once.
		static int s_LastNumber;
		readonly ushort m_Number = (ushort)(1 + (uint)System.Threading.Interlocked.Increment(ref s_LastNumber) % 65535);

		// The last key seen at each of the first positions: tables with the same fields share the key strings.
		readonly object[] m_LastKeys = new object[16];

		// The other objects seen, as an open-addressing hash set by reference: a HashSet would cost two interface
		// calls per lookup on Mono and more memory.
		object[] m_Seen;
		int m_Count;
		int m_Shift = 22;
		readonly Stack<object> m_Pending = new Stack<object>();

		internal long Bytes;

		// Set for a walk that is not a measurement: it leaves out what is weak.
		internal WeakEntries Weak;

		// Another walk, whose objects this one passes by.
		internal MemoryMeter Before;

		// Objects visited, for the interrupt handler (Script.CheckMemory).
		internal int Steps;

		/// <summary>
		/// How many objects the set holds.
		/// </summary>
		internal int Seen
		{
			get { return m_Count; }
		}

		/// <summary>
		/// A meter whose set has room for <paramref name="seen"/> objects, as many as the last measurement found.
		/// </summary>
		internal MemoryMeter(int seen)
		{
			int size = 1024;

			while (size / 2 < seen)
			{
				size *= 2;
				m_Shift--;
			}

			m_Seen = new object[size];
		}

		/// <summary>
		/// Counts an object the script can reach, and what it refers to, unless it was counted already.
		/// </summary>
		internal void Add(object o)
		{
			if (Before != null && o != null && Before.HasSeen(o))
				return;

			Table table = o as Table;

			if (table != null ? table.IsNewTo(m_Number) : o != null && IsNew(o))
				m_Pending.Push(o);
		}

		internal void Add(ref LuaValue value)
		{
			if (value.Object == null)
				return;

			if (value.Type == DataType.String)
				Add((string)value.Object);
			else
				Add(value.Object);
		}

		internal void Add(string s)
		{
			if (IsNew(s))
				Bytes += StringBytes(s.Length);
		}

		/// <summary>
		/// Counts an object of the library of <paramref name="bytes"/> bytes, once.
		/// </summary>
		internal void Add(object o, long bytes)
		{
			if (IsNew(o))
				Bytes += bytes;
		}

		/// <summary>
		/// <see cref="Add(ref LuaValue)"/> for the key of a table's entry <paramref name="entry"/>.
		/// </summary>
		internal void AddKey(ref LuaValue key, int entry)
		{
			object o = key.Object;

			if (o == null || ReferenceEquals(o, m_LastKeys[entry & 15]))
				return;

			m_LastKeys[entry & 15] = o;
			Add(ref key);
		}

		internal void Add(LuaValue[] values, int count)
		{
			Add(values, 0, count);
		}

		void Add(LuaValue[] values, int from, int to)
		{
			for (int i = from; i < to; i++)
				Add(ref values[i]);
		}

		/// <summary>
		/// Whether the script can reach <paramref name="s"/>, after <see cref="Run"/>.
		/// </summary>
		internal bool Has(string s)
		{
			return !IsNew(s);
		}

		/// <summary>
		/// Whether the walk reached <paramref name="o"/>.
		/// </summary>
		internal bool HasSeen(object o)
		{
			Table table = o as Table;

			if (table != null)
				return table.HasBeenMeasured(m_Number);

			int i = (int)((uint)RuntimeHelpers.GetHashCode(o) * 2654435769u >> m_Shift);

			while (m_Seen[i] != null && !ReferenceEquals(m_Seen[i], o))
				i = (i + 1) & (m_Seen.Length - 1);

			return m_Seen[i] != null;
		}

		bool IsNew(object o)
		{
			object[] seen = m_Seen;
			int i = (int)((uint)RuntimeHelpers.GetHashCode(o) * 2654435769u >> m_Shift);

			while (seen[i] != null)
			{
				if (ReferenceEquals(seen[i], o))
					return false;

				i = (i + 1) & (seen.Length - 1);
			}

			seen[i] = o;

			if (++m_Count > seen.Length / 2)
			{
				m_Seen = new object[seen.Length * 2];
				m_Shift--;
				m_Count = 0;

				foreach (object other in seen)
					if (other != null)
						IsNew(other);

				if (Weak != null)
					Array.Clear(seen, 0, seen.Length);
			}

			return true;
		}

		/// <summary>
		/// Clears what the walk saw.
		/// </summary>
		internal void Forget()
		{
			Array.Clear(m_Seen, 0, m_Seen.Length);
			Array.Clear(m_LastKeys, 0, m_LastKeys.Length);
		}

		/// <summary>
		/// Counts what the added objects refer to.
		/// </summary>
		internal void Run()
		{
			while (m_Pending.Count > 0)
			{
				Steps++;
				Visit(m_Pending.Pop());
			}

			Steps += m_Count;
		}

		void Visit(object o)
		{
			switch (o)
			{
				case Table table:
					table.Measure(this);
					break;
				case ByteCode chunk:
					Bytes += chunk.Bytes;
					Chunks.Add(chunk);

					foreach (string s in chunk.LongStrings)
						Add(s);

					if (!chunk.Text.IsHeldBySource)
						Bytes += chunk.Text.ChargedBytes;

					break;
				case Closure closure:
					Bytes += ClosureBytes + 8L * closure.Upvalues.Length;
					Add(closure.Chunk);

					foreach (Upvalue upvalue in closure.Upvalues)
						Add(upvalue);

					break;
				case Upvalue upvalue:
					Bytes += UpvalueBytes;
					upvalue.Measure(this);
					break;
				case ValueStack stack:
					Bytes += (long)ValueBytes * stack.CountedLength;
					Add(stack.Items, 0, Math.Min(stack.DeadFrom, stack.Count));
					Add(stack.Items, stack.DeadTo, stack.Count);
					break;
				case Coroutine coroutine:
					Bytes += CoroutineBytes;
					coroutine.Processor.Measure(this);
					break;
				case DynValue value: // a tuple, a tail call or a yield
					Add(value);
					break;
				case CallbackFunction callback:
					Bytes += ObjectBytes(DataType.ClrFunction, callback);
					Add(callback.AdditionalData as DynValue);
					LuaPatterns.MeasureIterator(callback, this);
					break;
				case UserData userData:
					Bytes += ObjectBytes(DataType.UserData, userData) + userData.StructBytes;
					Add(userData.UserValue);
					break;
			}
		}

		internal void Add(DynValue value)
		{
			if (value == null)
				return;

			DynValue[] values = value.Type == DataType.Tuple ? value.Tuple
				: value.Type == DataType.TailCallRequest ? value.TailCallData.Args
				: value.Type == DataType.YieldRequest ? value.YieldRequest.ReturnValues : null;

			if (values == null)
			{
				LuaValue v = value.ToLuaValue();
				Add(ref v);
				return;
			}

			Bytes += (long)TupleItemBytes * values.Length;

			foreach (DynValue item in values)
				Add(item);
		}
	}
}
