using System;
using System.Runtime.CompilerServices;

namespace MoonSharp.Interpreter.Execution.VM
{
	/// <summary>
	/// The value stack of a processor: arguments, the locals of every running script function and
	/// temporaries, as <see cref="LuaValue"/> structs. It starts small and doubles on demand up to a
	/// maximum. A ref into it is valid only until the next push, which may move the array.
	/// </summary>
	internal sealed class ValueStack
	{
		internal LuaValue[] Items;
		internal int Count;

		// A measurement for the memory limit does not count these slots, registers that the running instruction is
		// done with (Processor.ForgetDeadRegisters).
		internal int DeadFrom, DeadTo;
		int m_MaxCapacity;
		// While an error is handled (Processor.BeginRecovery): the slots before it, and those that the memory limit gives anyway.
		int m_BeforeReserve, m_Reserve;
		readonly Script m_Script; // counts what the stack takes, or null for one that never grows

		public ValueStack(int initialCapacity, int maxCapacity, Script script = null)
		{
			m_Script = script;
			Items = new LuaValue[initialCapacity];
			m_MaxCapacity = maxCapacity;
		}

		/// <summary>
		/// The number of slots past which a push is a "stack overflow". A message handler runs with a higher
		/// one; lowering it again gives back the slots it grew into, so that the next overflow is found.
		/// </summary>
		public int Limit
		{
			get { return m_MaxCapacity; }
			set
			{
				m_MaxCapacity = value;

				if (Items.Length > value && Count <= value)
					Array.Resize(ref Items, value);
			}
		}

		public ref LuaValue this[int index]
		{
			get { return ref Items[index]; }
		}

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public void Push(LuaValue item)
		{
			int head = Count;

			if (head == Items.Length)
				Grow(head + 1);

			Items[head].Set(item);
			Count = head + 1;
		}

		/// <summary>
		/// Adds a slot and returns it. It holds the remains of a popped value: the caller writes all of it.
		/// </summary>
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public ref LuaValue PushSlot()
		{
			int head = Count;

			if (head == Items.Length)
				Grow(head + 1);

			Count = head + 1;
			return ref Items[head];
		}

		/// <summary>
		/// <see cref="Push(LuaValue)"/> for a caller that must not hold a copy (Processor.RegisterLoop). The value can
		/// be one of this stack: it is read before the stack grows, which clears the old array.
		/// </summary>
		[MethodImpl(MethodImplOptions.NoInlining)]
		public void PushCopy(ref LuaValue item)
		{
			int head = Count;

			if (head < Items.Length)
			{
				Items[head].Set(ref item);
				Count = head + 1;
			}
			else
			{
				LuaValue copy = item;
				Push(copy);
			}
		}

		/// <summary>
		/// <see cref="PushCopy"/> for two values. After the first push a reference to the second would be into the old array.
		/// </summary>
		[MethodImpl(MethodImplOptions.NoInlining)]
		public void PushCopies(ref LuaValue first, ref LuaValue second)
		{
			int head = Count;

			if (head + 1 < Items.Length)
			{
				Items[head].Set(ref first);
				Items[head + 1].Set(ref second);
				Count = head + 2;
			}
			else
			{
				LuaValue copy1 = first, copy2 = second;
				Push(copy1);
				Push(copy2);
			}
		}

		/// <summary>
		/// Pushes an object, as <see cref="LuaValue.SetObject"/> says.
		/// </summary>
		public void PushObject(DataType type, object value)
		{
			PushSlot().SetObject(type, value);
		}

		public void Push(DynValue item)
		{
			Push(item.ToLuaValue());
		}

		/// <summary>
		/// Adds <paramref name="size"/> undeclared slots, the locals of a function.
		/// </summary>
		public void PushUndeclared(int size)
		{
			int head = Count;

			if (size > Items.Length - head)
				Grow(head + size);

			LuaValue[] items = Items;

			for (int i = head; i < head + size; i++)
				items[i].SetUndeclared();

			Count = head + size;
		}

		/// <summary>
		/// Makes <paramref name="count"/> the number of values. New slots hold the remains of popped values: the
		/// caller writes all of them.
		/// </summary>
		public void Resize(int count)
		{
			if (count < Count)
				RemoveLast(Count - count);
			else if (count > Items.Length)
			{
				int before = Count;
				Count = Items.Length; // the values above the count are in use too, when Grow measures the memory

				try
				{
					Grow(count);
					before = count;
				}
				finally
				{
					Count = before;
				}
			}

			Count = count;
		}

		private void Grow(int requiredCapacity)
		{
			if (requiredCapacity > m_MaxCapacity)
				throw new ScriptRuntimeException("stack overflow");

			int newCapacity = Math.Max(requiredCapacity, Math.Min(Items.Length * 2, m_MaxCapacity));

			if (m_Script != null)
			{
				long bytes = (long)MemoryMeter.ValueBytes * newCapacity;

				if (requiredCapacity <= m_Reserve && bytes > m_Script.MemoryLeft)
					newCapacity = m_Reserve;
				else
					m_Script.Charge(bytes);
			}

			Move(newCapacity);
		}

		private void Move(int capacity)
		{
			LuaValue[] old = Items;
			LuaValue[] items = new LuaValue[capacity];
			Array.Copy(old, items, Math.Min(old.Length, capacity));
			Items = items;

			// Nobody reads it any more (src/DevTools/Research/StackStress), but a reference to it can be left in a frame of the
			// processor's native stack, and the collectors of Mono and IL2CPP keep all that they find there.
			Array.Clear(old, 0, old.Length);
		}

		/// <summary>
		/// Lets the stack grow by <paramref name="slots"/> although the memory limit refuses it, until <see cref="EndReserve"/>.
		/// </summary>
		public void BeginReserve(int slots)
		{
			m_BeforeReserve = Items.Length;
			m_Reserve = Items.Length + slots;
		}

		public void EndReserve()
		{
			if (Items.Length == m_Reserve && Count <= m_BeforeReserve)
				Move(m_BeforeReserve);

			m_Reserve = 0;
		}

		/// <summary>
		/// The slots that the memory limit counts.
		/// </summary>
		public int CountedLength
		{
			get { return Items.Length == m_Reserve ? m_BeforeReserve : Items.Length; }
		}

		/// <summary>
		/// Goes back to <paramref name="items"/>, the array before the stack grew, which has room for all values.
		/// </summary>
		public void MoveBack(LuaValue[] items)
		{
			Array.Copy(Items, items, Count); // a closure can have written to a local
			Array.Clear(items, Count, items.Length - Count);
			Items = items;
		}

		/// <summary>
		/// Goes back to <paramref name="capacity"/> slots when the stack is empty and has grown to many times that.
		/// </summary>
		public void Shrink(int capacity)
		{
			if (Count == 0 && Items.Length > 16 * capacity)
				Items = new LuaValue[capacity];
		}

		/// <summary>
		/// Goes back to <paramref name="capacity"/> slots, with the values in them.
		/// </summary>
		public void ShrinkTo(int capacity)
		{
			LuaValue[] old = Items;
			LuaValue[] items = new LuaValue[capacity];
			Array.Copy(old, items, capacity);
			Items = items;
			Array.Clear(old, 0, old.Length); // see Grow
		}

		/// <summary>
		/// The value <paramref name="idxofs"/> slots below the top (0 is the top).
		/// </summary>
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public ref LuaValue Peek(int idxofs = 0)
		{
			return ref Items[Count - 1 - idxofs];
		}

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public LuaValue Pop()
		{
			ref LuaValue slot = ref Items[--Count];
			LuaValue v = slot;

			if (WriteBarrier.IsFree || v.Object != null)
				slot.Object = null;

			return v;
		}

		public void RemoveLast(int cnt = 1)
		{
			int oldTop = Count;
			int newTop = oldTop - cnt;

			LuaValue[] items = Items;

			// Cleared so the stack does not keep popped objects alive.
			for (int i = newTop; i < oldTop; i++)
				if (WriteBarrier.IsFree || items[i].Object != null)
					items[i].Object = null;

			Count = newTop;
		}

		public void CropAtCount(int p)
		{
			if (Count > p)
				RemoveLast(Count - p);
		}

		/// <summary>
		/// <see cref="CropAtCount"/> for a count that cannot be trusted: after code from a damaged binary chunk
		/// it can lie below <paramref name="p"/> or past the array.
		/// </summary>
		public void RestoreCount(int p)
		{
			int used = Math.Min(Count, Items.Length);

			if (used > p)
				Array.Clear(Items, p, used - p);

			Count = p;
		}

		public void ClearUsed()
		{
			Array.Clear(Items, 0, Count);
			Count = 0;
		}

		// '...' of a running vararg function: its values stay where the caller pushed them, below the
		// function's locals, and the '...' local holds a Tuple pointing at them (start and count packed in
		// Number, exact in a double), so a call allocates nothing for them. Such a value is valid only while
		// that function's frame is on this stack: the VM resolves it before the frame goes (a call expands it
		// in place, return turns it into a DynValue, a store reads one of its values), and DynValue.FromLuaValue
		// copies it into a DynValue tuple.
		const double VARARGS_SCALE = MaxSize;

		/// <summary>
		/// More than any stack can hold: Processor.STACKS_FIT.
		/// </summary>
		internal const int MaxSize = 1 << 21;

		/// <summary>
		/// A Tuple holding the <paramref name="count"/> values from <paramref name="start"/>.
		/// </summary>
		public LuaValue VarArgs(int start, int count)
		{
			LuaValue v = default(LuaValue);
			v.Object = this;
			v.Number = start * VARARGS_SCALE + count;
			v.Type = DataType.Tuple;
			return v;
		}

		// These take the Tuple's Number, so callers pass a field instead of a reference to a local LuaValue,
		// which would keep the JIT from holding that local in registers.
		public static int VarArgsStart(double packed)
		{
			return (int)(packed / VARARGS_SCALE);
		}

		public static int VarArgsCount(double packed)
		{
			return (int)(packed % VARARGS_SCALE);
		}

		static LuaValue s_Void = LuaValue.Void;

		/// <summary>
		/// The value at <paramref name="index"/> of a '...' Tuple from this stack (its Number is
		/// <paramref name="packed"/>), void past its end, by reference; callers only read it. A reference, not
		/// a LuaValue: a struct returned by a call that is not inlined, inside ToScalar or GetStoreValue,
		/// made the JIT keep their results in memory at every site the instruction loop inlines them, which
		/// slowed the whole loop by about 10% (TableInsertLookup1K in the A/B run, which calls nothing).
		/// </summary>
		[MethodImpl(MethodImplOptions.NoInlining)]
		public ref LuaValue VarArg(double packed, int index)
		{
			if (index >= VarArgsCount(packed))
				return ref s_Void;

			return ref Items[VarArgsStart(packed) + index];
		}

		/// <summary>
		/// The values of a '...' Tuple from this stack as a DynValue, as the '...' local held them before:
		/// an empty tuple, the value itself, or a tuple.
		/// </summary>
		public DynValue VarArgsToDynValue(double packed)
		{
			int start = VarArgsStart(packed);
			int count = VarArgsCount(packed);

			if (count == 0)
				return DynValue.EmptyTuple;

			if (count == 1)
				return Items[start].ToDynValue();

			DynValue[] values = new DynValue[count];

			for (int i = 0; i < count; i++)
				values[i] = Items[start + i].ToDynValue();

			return DynValue.NewTuple(values);
		}
	}
}
