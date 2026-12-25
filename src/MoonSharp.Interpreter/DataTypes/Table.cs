using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using MoonSharp.Interpreter.DataStructs;
using MoonSharp.Interpreter.Execution.VM;

namespace MoonSharp.Interpreter
{
	/// <summary>
	/// A class representing a Lua table.
	/// </summary>
	/// <remarks>
	/// Storage: an array part for integer keys 1..capacity and one hash part for every other key.
	/// <list type="bullet">
	/// <item>Keys and values are kept as the VM's value struct, so storing a number allocates nothing. The
	/// public API returns a read-only <see cref="DynValue"/> for each value it reads (a shared one for nil,
	/// booleans and small integers); changing a <see cref="DynValue"/> after storing it does not change the
	/// table.</item>
	/// <item>A key goes to the array part when it is at most max(2 * capacity, 4) and at most 4096 past the
	/// capacity, and when at least half of the grown array would hold values; on growth, hash keys in the new
	/// range move into the array.</item>
	/// <item>The hash part is a compact dictionary: entries are appended in insertion order and chained from
	/// bucket heads. Tables that got the same keys in the same order keep each key in the same entry, which
	/// the VM's field caches use (<see cref="TryGetEntry"/>).</item>
	/// <item><c>next</c>, <c>pairs</c> and <see cref="Pairs"/> return keys in insertion order across both parts.
	/// Keys 1..m_Prefix, appended in order while the hash part was empty, come first; every other array key
	/// has a pointer entry in the hash part that marks its place, except the keys of the run: array keys
	/// stored one after the other share one entry, the last one, until another key follows them. A key of the prefix that was forgotten
	/// leaves a hole there; when it gets a value again it goes to the end of the order, and the keys from
	/// it on leave the prefix (<see cref="LeavePrefix"/>).</item>
	/// <item>Assigning nil keeps the key, dead, so <c>next</c> keeps working while a loop clears fields. Dead
	/// keys are forgotten when the next new key is stored (or by <see cref="CollectDeadKeys"/>), so a key that
	/// gets a value again after that goes to the end of the order.</item>
	/// <item><see cref="Length"/> is a border: the first one (the smallest n with t[n + 1] == nil), except in
	/// a table whose constructor listed a nil, which starts with the border Lua finds
	/// (<see cref="EndArrayKeys"/>). A store only moves a lower bound of it; the keys after the bound are
	/// looked at when the length is asked for, so a store next to a hole does not scan the table.</item>
	/// </list>
	/// </remarks>
	public sealed class Table : RefIdObject, IScriptPrivateResource
	{
		// A LuaValue as the key of an entry. The four bytes that a LuaValue leaves empty hold a bucket: an array of buckets of
		// their own is one more object for each table with a field, one in seven of a game's heap.
#if !MOONSHARP_COMPACT_VALUES
		[System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Explicit)]
#endif
		struct EntryKey
		{
#if MOONSHARP_COMPACT_VALUES
			public object Object;
			public double Number;
			public DataType Type;
			public int First;
#else
			[System.Runtime.InteropServices.FieldOffset(0)] public object Object;
			[System.Runtime.InteropServices.FieldOffset(8)] public double Number;
			// For copies: an x87 register can change the bits of an integer in a double.
			[System.Runtime.InteropServices.FieldOffset(8)] long Bits;
			[System.Runtime.InteropServices.FieldOffset(16)] public DataType Type;
			// Of the bucket with this entry's number, not of the entry: 1-based index of the first entry of its chain, 0 = empty
			[System.Runtime.InteropServices.FieldOffset(20)] public int First;
#endif

			public void Set(ref LuaValue key)
			{
				if (WriteBarrier.IsFree || !ReferenceEquals(Object, key.Object))
					Object = key.Object;

#if MOONSHARP_COMPACT_VALUES
				Number = key.Number;
#else
				Bits = key.Integer;
#endif
				Type = key.Type;
			}

			public void Get(ref LuaValue key)
			{
				key.StoreObject(Object);
#if MOONSHARP_COMPACT_VALUES
				key.Number = Number;
#else
				key.Integer = Bits;
#endif
				key.Type = Type;
			}
		}

		struct Entry
		{
			// Nil in a pointer entry and in a removed entry
			public EntryKey Key;
			// Nil: dead key (or removed entry); Void: pointer entry for array key Hash
			public LuaValue Value;
			public int Hash;
			// next entry in the same bucket chain, -1 at the end
			public int Next;
		}

		// An array slot whose key is placed in the order but has no value. It reads as nil: only Table tells
		// it from an absent slot (nil without an object).
		static readonly LuaValue s_DeadSlot = LuaValue.FromObject(DataType.Nil, new object());

		const int MinCapacity = 4;
		const int MaxArrayGap = 4096;

		// Entries visited by length scans, dead-key collection and array growth checks. Only the work-bound
		// tests read it (by reflection).
		[ThreadStatic] static long s_ScanSteps;

		// il2cpp lays the fields out in this order, behind the number of RefIdObject: one number, the references, the other
		// numbers. Any other order takes 16 bytes more for each table (Unity's collector gives memory in steps of 16).

		// Keys 1..m_Prefix were appended in order while the hash part was empty: they come first in the order
		// without pointer entries. An absent slot among them is a key that was forgotten.
		int m_Prefix;

		// m_Array[i] holds key i + 1: absent (nil, not placed in the order), s_DeadSlot, or the value.
		LuaValue[] m_Array;
		// A list that only ever got numbers of one kind, one after the other, and lost only its last one: the bits (LuaValue.Integer) of the values of
		// keys 1..m_Prefix, all floats or, with the IntegerListFlag, all integers. m_Array is null then, m_Length is
		// m_Prefix, and no key above it is in the hash part. A third of the memory, and nothing in it for the collector to look at.
		// Anything else moves the values to m_Array, once (LeaveList).
		long[] m_List;
		Entry[] m_Entries;
		// Keys that died since the last insert, collected by the next one: an entry index (>= 0), or ~key
		// for an array key.
		GrowingArray<int> m_Pending;
		readonly Script m_Owner;
		Table m_MetaTable;

		// For the VM's field caches (FieldCache). Shape changes whenever a key is added to the hash part or
		// its entries move, so while it stays the same a string key with no entry still has none and a dead
		// entry still holds the same key. Its high 32 bits are an id that StampedShape gives the table the
		// first time a cache records it, so a shape a cache holds also names the table, without a reference
		// that would keep the table alive.
		internal long Shape;

		// entries used, dead and removed ones included
		int m_Count;
		// a byte, so that it and m_Flags take the four bytes of one int and a table does not grow
		byte m_Shift;
		// ReadOnlyFlag, LengthOpenFlag, RunFlag, IntegersFlag, FloatsFlag, IntegerListFlag, WeakListedFlag
		byte m_Flags;
		// the last measurement that counted this table (MemoryMeter)
		ushort m_Measured;
		const byte ReadOnlyFlag = 1;
		// Key m_Length + 1 may have a value: the border is at m_Length or after it (FindBorder).
		const byte LengthOpenFlag = 2;
		// The last entry is a run: array keys Hash..Next, stored one after the other, follow in the order
		// without an entry each. It is in no bucket chain.
		const byte RunFlag = 4;
		// Of a table without a script: it may hold integers, or tables that do. A Lua 5.2 script gets it without them.
		const byte IntegersFlag = 8;
		// Of a table without a script: a Lua 5.2 script has it. From then on it is a table of Lua 5.2, which has floats only.
		const byte FloatsFlag = 32;
		// The numbers in m_List are integers. The bit in which LuaValue.IntegerType differs from DataType.Number (ListType).
		const byte IntegerListFlag = 16;
		// It is in the list of weak tables of its script (Script.AddWeakTable), for as long as it lives.
		const byte WeakListedFlag = 64;

		// 0 or a key with a value. It is the border, t[m_Length + 1] == nil, unless LengthOpenFlag is set.
		int m_Length;
		// array growth checks to skip after the array was found too sparse to grow; or, negative, the size that the array
		// part gets when it is made (ReserveArray). With m_List: the highest key that it has lost since the table got the last new one, or 0
		int m_GrowSkip;

		// The table of a Lua 5.5 script: next and pairs give a key with an integer value as an integer. The
		// table itself keeps such a key as before, as an array index or as a float; only an integer that no
		// double holds exactly (beyond 2^53) is a key of its own type.
		bool m_IntegerKeys { get { return m_Owner != null ? m_Owner.Lua55 : (m_Flags & IntegersFlag) != 0; } }

		int m_InitArray = 0;

		// Bits of metamethods this table, used as a metatable, is known not to have (Processor.Meta*).
		// Cleared by every store or removal of a string key.
		internal int MetaAbsent;

		// Negative for a table that still has the entries its constructor gave it: then it is the shape of the constructor
		// (ConstructorSites), and all its tables have it.

		internal long StampedShape
		{
			get
			{
				if ((Shape >> 32) == 0)
					Shape |= (long)ConstructorSites.NextId() << 32;

				return Shape;
			}
		}

		internal static int StringHash(string key)
		{
			return HashString(key);
		}

		/// <summary>
		/// The entry of string key <paramref name="key"/>, dead or live, or -1.
		/// </summary>
		internal int FindStringEntry(string key, int hash)
		{
			return FindString(key, hash);
		}

		/// <summary>
		/// Stores a string key with its hash already computed.
		/// </summary>
		internal void SetString(string key, int hash, LuaValue value)
		{
			CheckOwnership(ref value);
			SetString(key, hash, ref value);
		}

		/// <summary>
		/// The value of entry <paramref name="entry"/>: nil when its key is dead or was removed.
		/// </summary>
		internal ref LuaValue EntryValue(int entry)
		{
			return ref m_Entries[entry].Value;
		}

		/// <summary>
		/// The string that is the key of entry <paramref name="entry"/>, which <see cref="FindStringEntry(string, int)"/> gave.
		/// </summary>
		internal string KeyText(int entry)
		{
			return (string)m_Entries[entry].Key.Object;
		}

		/// <summary>
		/// Reads entry <paramref name="entry"/> into <paramref name="value"/> when it exists and holds string key
		/// <paramref name="key"/> with a value (not nil); else false, with <paramref name="value"/> unchanged.
		/// An entry index found in one table can be tried on any other: tables that got the same keys in the same
		/// order agree on it.
		/// </summary>
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		internal bool TryGetEntry(int entry, string key, ref LuaValue value)
		{
			Entry[] entries = m_Entries;

			if (entries == null || (uint)entry >= (uint)entries.Length)
				return false;

			ref Entry e = ref entries[entry];

			if (e.Value.Type == DataType.Nil || !(object.ReferenceEquals(e.Key.Object, key)
				|| (e.Key.Type == DataType.String && string.Equals((string)e.Key.Object, key))))
				return false;

			// Field by field: assigning the struct makes t.x 5 to 13% slower on .NET 8.
			value.StoreObject(e.Value.Object);
			value.Number = e.Value.Number;
			value.Type = e.Value.Type;
			return true;
		}

		/// <summary>
		/// As <see cref="TryGetEntry"/>, for the read of every field: what the entry does not answer goes to
		/// <see cref="FieldCache.Follow"/>, a key that is another object to <see cref="FieldCache.CompareText"/>. All calls are the last
		/// thing it does, so that it saves no registers for them.
		/// </summary>
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		internal bool ReadEntry(FieldCache cache, int entry, string key, ref LuaValue value)
		{
			Entry[] entries = m_Entries;

			if (entries == null || (uint)entry >= (uint)entries.Length)
				return cache.Follow(this, ref value);

			ref Entry e = ref entries[entry];

			if (e.Value.Type == DataType.Nil || !ReferenceEquals(e.Key.Object, key))
				return cache.CompareText(this, ref value);

			object o = e.Value.Object;
			value.Number = e.Value.Number;
			value.Type = e.Value.Type;

#pragma warning disable 162 // a constant: one of the two branches is never taken
			if (WriteBarrier.IsFree)
				value.Object = o;
			else if (!ReferenceEquals(value.Object, o))
				return value.Replace(o);
#pragma warning restore 162

			return true;
		}

		/// <summary>
		/// Reads the value of number key <paramref name="key"/> into <paramref name="value"/> when it is in the array
		/// part and not nil; else false, with <paramref name="value"/> unchanged.
		/// </summary>
#if ENABLE_IL2CPP // il2cpp compiles each file of C++ alone, so without this it is a call
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
#endif
		internal bool TryGetArrayValue(double key, ref LuaValue value)
		{
			LuaValue[] arr = m_Array;
			int k = (int)key;

			if (arr == null)
			{
				long[] list = m_List;

				if (list == null || k != key || (uint)(k - 1) >= (uint)m_Prefix)
					return false;

				value.StoreObject(null);
				value.Integer = list[k - 1];
				value.Type = ListType;
				return true;
			}

			if (k != key || (uint)(k - 1) >= (uint)arr.Length)
				return false;

			ref LuaValue slot = ref arr[k - 1];

			if (slot.Type == DataType.Nil)
				return false;

			value.Set(ref slot);
			return true;
		}

		/// <summary>
		/// The same for an integer, without the way over a float: nearly every t[i] of a Lua 5.5 script. Part of the instruction
		/// loop, because il2cpp puts Table into another C++ file, where clang cannot inline it from.
		/// </summary>
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		internal bool TryGetArrayValue(long key, ref LuaValue value)
		{
			LuaValue[] arr = m_Array;
			ulong k = unchecked((ulong)key - 1);

			if (arr == null)
				return TryGetListValue(k, ref value);

			if (k >= (ulong)arr.Length)
				return false;

			ref LuaValue slot = ref arr[(int)k];

			if (slot.Type == DataType.Nil)
				return false;

			value.Set(ref slot);
			return true;
		}

		bool TryGetListValue(ulong index, ref LuaValue value)
		{
			long[] list = m_List;

			if (list == null || index >= (ulong)m_Prefix)
				return false;

			value.StoreObject(null);
			value.Integer = list[(int)index];
			value.Type = ListType;
			return true;
		}

		/// <summary>
		/// <see cref="TryGetArrayValue(long, ref LuaValue)"/> for a table that is a list of numbers; else false. RawGetValue makes a copy, which
		/// waits until the number that was just written has arrived in memory.
		/// </summary>
		internal bool TryGetListValue(int key, ref LuaValue value)
		{
			return m_List != null && TryGetArrayValue(key, ref value);
		}

		/// <summary>
		/// Replaces the value of number key <paramref name="key"/> with <paramref name="value"/> (not nil) when it is in
		/// the array part and not nil; else false, also for a read-only table, whose error the general path raises, and for
		/// one with floats only, for which it converts.
		/// </summary>
#if ENABLE_IL2CPP // il2cpp compiles each file of C++ alone, so without this it is a call
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
#endif
		internal bool TrySetArrayValue(double key, ref LuaValue value)
		{
			LuaValue[] arr = m_Array;
			int k = (int)key;

			if (arr == null)
			{
				long[] list = m_List;

				if (list == null || k != key || (uint)(k - 1) >= (uint)m_Prefix || value.Type != ListType || (m_Flags & ReadOnlyFlag) != 0)
					return false;

				list[k - 1] = value.Integer;
				return true;
			}

			if (k != key || (uint)(k - 1) >= (uint)arr.Length)
				return false;

			ref LuaValue slot = ref arr[k - 1];

			if (slot.Type == DataType.Nil || (m_Flags & (ReadOnlyFlag | FloatsFlag)) != 0)
				return false;

			CheckOwnership(ref value);
			slot.Set(ref value);
			return true;
		}

		/// <summary>
		/// The same for an integer, as <see cref="TryGetArrayValue(long, ref LuaValue)"/>.
		/// </summary>
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		internal bool TrySetArrayValue(long key, ref LuaValue value)
		{
			LuaValue[] arr = m_Array;
			ulong k = unchecked((ulong)key - 1);

			if (arr == null)
				return TrySetListValue(k, ref value);

			if (k >= (ulong)arr.Length)
				return false;

			ref LuaValue slot = ref arr[(int)k];

			if (slot.Type == DataType.Nil || (m_Flags & (ReadOnlyFlag | FloatsFlag)) != 0)
				return false;

			if (value.Object != null)
				CheckOwnership(ref value);

			slot.Set(ref value);
			return true;
		}

		bool TrySetListValue(ulong index, ref LuaValue value)
		{
			long[] list = m_List;

			if (list == null || index >= (ulong)m_Prefix || value.Type != ListType || (m_Flags & ReadOnlyFlag) != 0)
				return false;

			list[(int)index] = value.Integer;
			return true;
		}

		/// <summary>
		/// Stores <paramref name="value"/> (not nil) under integer key <paramref name="key"/> when that is the next one of a table
		/// whose keys all came one after the other, and there is room or it is the first: t[#t + 1] = v. Else false, and nothing is changed.
		/// The caller has looked for __newindex.
		/// </summary>
		internal bool TryAppend(long key, ref LuaValue value)
		{
			if (key != (long)m_Prefix + 1 || m_Count != 0 || (m_Flags & (ReadOnlyFlag | FloatsFlag)) != 0 || (m_Pending != null && m_Pending.Count > 0))
				return false;

			LuaValue[] arr = m_Array;

			if (arr != null)
			{
				if (key > arr.Length)
					return false;

				ref LuaValue slot = ref arr[(int)key - 1];

				if (slot.Type != DataType.Nil || slot.Object != null)
					return false;

				CheckOwnership(ref value);
				slot.Set(ref value);
			}
			else
			{
				long[] list = m_List;

				if (list == null)
					AddFirst(ref value);
				else if (key > list.Length || value.Type != ListType)
					return false;
				else
				{
					list[(int)key - 1] = value.Integer;
					m_GrowSkip = 0;
				}
			}

			m_Prefix = (int)key;

			// m_Count is 0, so no key is above it: it is the border, and the next #t need not look.
			if (m_Length == (int)key - 1)
			{
				m_Length = (int)key;
				m_Flags = (byte)(m_Flags & ~LengthOpenFlag);
			}

			return true;
		}

		/// <summary>
		/// Replaces the value of entry <paramref name="entry"/> with <paramref name="value"/> (not nil) when the
		/// entry holds string key <paramref name="key"/> with a value; false otherwise, also for a read-only
		/// table, whose error the general path raises, and for one with floats only, for which it converts. A live key is never one of the metamethods MetaAbsent
		/// lists, so the bits stay.
		/// </summary>
		internal bool TrySetEntry(int entry, string key, ref LuaValue value)
		{
			Entry[] entries = m_Entries;

			if (entries == null || (uint)entry >= (uint)entries.Length)
				return false;

			ref Entry e = ref entries[entry];

			if (e.Value.Type == DataType.Nil || (m_Flags & (ReadOnlyFlag | FloatsFlag)) != 0)
				return false;

			if (!ReferenceEquals(e.Key.Object, key))
				return TryReplace(ref e, key, ref value);

			// A number over a number is most of what games write. Nothing is called for it: a method that calls saves registers first.
			if (value.Object == null && e.Value.Object == null)
			{
				e.Value.Number = value.Number;
				e.Value.Type = value.Type;
				return true;
			}

			return Replace(ref e.Value, ref value);
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		bool Replace(ref LuaValue slot, ref LuaValue value)
		{
			CheckOwnership(ref value);
			slot.Set(ref value);
			return true;
		}

		// The key can be another object with the same text.
		[MethodImpl(MethodImplOptions.NoInlining)]
		bool TryReplace(ref Entry e, string key, ref LuaValue value)
		{
			return e.Key.Type == DataType.String && string.Equals((string)e.Key.Object, key) && Replace(ref e.Value, ref value);
		}

		/// <summary>
		/// Sizes the hash part of an empty table for <paramref name="count"/> keys, so filling it does not
		/// grow it step by step (the standard library's module tables).
		/// </summary>
		internal void ReserveHash(int count)
		{
			if (m_Entries != null || count <= MinCapacity)
				return;

			int capacity = MinCapacity;

			while (capacity < count)
				capacity *= 2;

			Charge((long)MemoryMeter.EntryBytes * capacity);
			Allocate(capacity);
		}

		/// <summary>
		/// Sizes a new table for what its constructor lists. The named fields are stored first, so the
		/// positional values share one entry in the hash part, for their place in the order.
		/// </summary>
		internal void ReserveFields(int named, int positional)
		{
			ReserveArray(positional);

			if (named > 0)
				ReserveHash(positional > 0 ? named + 1 : named);
		}

		/// <summary>
		/// Stores the named fields of a constructor in this new table: <paramref name="keys"/>, which are different
		/// strings, with their hashes, and the values from <paramref name="first"/> on. <paramref name="positional"/>
		/// others follow. <paramref name="site"/> is the number of the constructor.
		/// </summary>
		internal void InitFields(string[] keys, int[] hashes, LuaValue[] values, int first, int positional, int site)
		{
			// Exactly: an entry takes 48 bytes, and most of these tables get no other key. Where one did, there is room.
			int capacity = Math.Max(keys.Length + (positional > 0 ? 1 : 0), 2);

			if (ConstructorSites.Grows(site))
			{
				int needed = keys.Length + 1;
				capacity = MinCapacity;

				while (capacity < needed)
					capacity *= 2;
			}

			ReserveArray(positional);
			Charge((long)MemoryMeter.EntryBytes * capacity);
			Allocate(capacity);
			Entry[] entries = m_Entries;
			int count = 0;

			for (int k = 0; k < keys.Length; k++)
			{
				ref LuaValue value = ref values[first + k];

				if (value.Type == DataType.Nil)
					continue;

				if (value.Object != null && value.Type != DataType.String)
					CheckOwnership(ref value);

				ref Entry e = ref entries[count];
				ref int bucket = ref entries[Bucket(hashes[k])].Key.First;
				e.Key.Object = keys[k];
				e.Key.Type = DataType.String;
				e.Value.StoreObject(value.Object);
				e.Value.Number = value.Number;
				e.Value.Type = value.Type;
				e.Hash = hashes[k];
				e.Next = bucket - 1;
				bucket = ++count;
			}

			m_Count = count;

			// With a nil among the values, or with others by position, the entries are not the same in each table.
			if (count == keys.Length && positional == 0)
				Shape = (long)site << 32;
		}

		/// <summary>
		/// Sizes the array part of a table for <paramref name="count"/> values, if it has no part yet.
		/// </summary>
		internal void ReserveArray(int count)
		{
			// Made with the first value, which tells of what kind (m_List).
			if (m_Array == null && m_List == null && m_Entries == null && count > MinCapacity)
				m_GrowSkip = -count;
		}

		/// <summary>
		/// Initializes a new instance of the <see cref="Table"/> class.
		/// </summary>
		/// <param name="owner">The owner script.</param>
		public Table(Script owner)
		{
			m_Owner = owner;

			if (owner != null)
				owner.Charge(MemoryMeter.TableBytes);
		}

		// Before anything changes: it can raise "not enough memory".
		void Charge(long bytes)
		{
			if (m_Owner != null)
				m_Owner.Charge(bytes);
		}

		// What a C# function that a script called stores: the script may not hold it yet. The library's functions that only
		// move values use SetValue, and what the host stores between two calls waits for the next measurement.
		// Short keys are not counted: most are the names that the host uses again and again.
		void ChargeGiven(ref LuaValue key, ref LuaValue value)
		{
			if (m_Owner == null || m_Owner.MemoryLimit == 0 || value.Type == DataType.Nil || !m_Owner.MainProcessor.IsInCall)
				return;

			if (key.Type == DataType.String && ((string)key.Object).Length >= 64)
				m_Owner.ChargeValue(ref key);

			m_Owner.ChargeValue(ref value);
		}

		/// <summary>
		/// Adds the table's own memory to <paramref name="meter"/>, and what its keys and values refer to.
		/// </summary>
		internal void Measure(MemoryMeter meter)
		{
			if (meter.Weak != null)
			{
				MeasureHeld(meter);
				return;
			}

			meter.Bytes += (m_Flags & WeakListedFlag) == 0 ? MemoryMeter.TableBytes : MemoryMeter.TableBytes + MemoryMeter.WeakTableBytes;
			meter.Add(m_MetaTable);

			if (m_List != null)
				meter.Bytes += MemoryMeter.ArrayBytes + (long)sizeof(long) * m_List.Length;

			if (m_Array != null)
			{
				meter.Bytes += MemoryMeter.ArrayBytes + (long)MemoryMeter.ValueBytes * m_Array.Length;
				meter.Add(m_Array, m_Array.Length);
			}

			if (m_Entries != null)
			{
				meter.Bytes += MemoryMeter.ArrayBytes + (long)MemoryMeter.EntryBytes * m_Entries.Length;
				LuaValue key = default(LuaValue);

				for (int i = 0; i < m_Count; i++)
				{
					m_Entries[i].Key.Get(ref key);
					meter.AddKey(ref key, i);
					meter.Add(ref m_Entries[i].Value);
				}
			}
		}

		#region Weak

		// The letters of __mode.
		const int WeakKeys = 1, WeakValues = 2;

		int WeakMode()
		{
			LuaValue mode;

			if (m_MetaTable == null || !Processor.RawGetMetamethod(m_MetaTable, "__mode", Processor.MetaMode, out mode) || mode.Type != DataType.String)
				return 0;

			string letters = (string)mode.Object;
			return (letters.IndexOf('k') >= 0 ? WeakKeys : 0) | (letters.IndexOf('v') >= 0 ? WeakValues : 0);
		}

		// The object whose end takes an entry with it, or null for a value that has none: strings and what else a script can
		// make again at any time, as in Lua. For a userdata the C# object: each time that comes to Lua it gets a new userdata.
		static object WeakOwner(DataType type, object value)
		{
			switch (type)
			{
				case DataType.Table:
				case DataType.Function:
				case DataType.Thread:
					return value;
				case DataType.UserData:
					UserData userData = (UserData)value;
					return userData != null && userData.IsComparedByReference ? userData.Object : null;
				default:
					return null;
			}
		}

		// The key of a field that is nil stays until the next new key, for next, and is weak in every table.
		static bool IsWeakKey(ref Entry e, int mode)
		{
			return ((mode & WeakKeys) != 0 || e.Value.Type == DataType.Nil) && WeakOwner(e.Key.Type, e.Key.Object) != null;
		}

		static bool IsWeakValue(ref LuaValue value, int mode)
		{
			return (mode & WeakValues) != 0 && WeakOwner(value.Type, value.Object) != null;
		}

		// The table has grown. A word that Mono or IL2CPP finds on the stack may still be the old place of its entries, and would keep all.
		void ForgetOld(Array old)
		{
			if (m_MetaTable != null && WeakMode() != 0)
				Array.Clear(old, 0, old.Length);
		}

		// Measure without the entries that are weak.
		void MeasureHeld(MemoryMeter meter)
		{
			int mode = WeakMode();
			bool isWeak = false;
			LuaValue key = default(LuaValue);
			meter.Add(m_MetaTable);

			for (int i = 0; m_Array != null && i < m_Array.Length; i++)
			{
				if (IsWeakValue(ref m_Array[i], mode))
					isWeak = true;
				else
					meter.Add(ref m_Array[i]);
			}

			for (int i = 0; i < m_Count; i++)
			{
				ref Entry e = ref m_Entries[i];
				bool weakKey = IsWeakKey(ref e, mode), weakValue = IsWeakValue(ref e.Value, mode);
				isWeak |= weakKey | weakValue;

				if (!weakKey)
				{
					e.Key.Get(ref key);
					meter.Add(ref key);
				}

				if (!weakKey && !weakValue)
					meter.Add(ref e.Value);
			}

			if (isWeak)
				meter.Weak.Add(this);
		}

		/// <summary>
		/// Lists the weak keys and values that the walk did not reach.
		/// </summary>
		/// <summary>
		/// Makes room for <paramref name="count"/> calls of <see cref="RemoveWeak"/>, which allocate nothing then.
		/// </summary>
		internal void ReserveRemovals(int count)
		{
			if (m_Pending == null)
				m_Pending = new GrowingArray<int>();

			m_Pending.Reserve(m_Pending.Count + count);
		}

		internal void FindWeakParts(WeakEntries weak)
		{
			int mode = WeakMode();

			for (int i = 0; m_Array != null && i < m_Array.Length; i++)
				if (IsWeakValue(ref m_Array[i], mode) && !weak.IsHeld(m_Array[i].Object))
					weak.Parts.Add(new WeakEntries.Part { Slot = ~i });

			for (int i = 0; i < m_Count; i++)
			{
				ref Entry e = ref m_Entries[i];

				if (IsWeakKey(ref e, mode) && !weak.IsHeld(e.Key.Object))
					weak.Parts.Add(new WeakEntries.Part { Slot = i, IsKey = true });

				if (IsWeakValue(ref e.Value, mode) && !weak.IsHeld(e.Value.Object))
					weak.Parts.Add(new WeakEntries.Part { Slot = i });
			}
		}

		/// <summary>
		/// Follows what <see cref="MeasureHeld"/> left out, one after the other: no list of all of it (<see cref="WeakEntries"/>).
		/// </summary>
		internal void FollowWeakParts(MemoryMeter meter)
		{
			for (int i = 0; m_Array != null && i < m_Array.Length; i++)
			{
				meter.Add(ref m_Array[i]);
				meter.Run();
			}

			LuaValue key = default(LuaValue);

			for (int i = 0; i < m_Count; i++)
			{
				m_Entries[i].Key.Get(ref key);
				meter.Add(ref key);
				meter.Add(ref m_Entries[i].Value);
				meter.Run();
			}
		}

		/// <summary>
		/// Reads what is in the place of <paramref name="part"/>, or writes it. The key of an entry whose value is not weak
		/// comes with the value, which lives as long as the key.
		/// </summary>
		internal void WeakPlace(ref WeakEntries.Part part, ref object o, ref object value, bool write)
		{
			if (part.Slot >= 0 && part.IsKey && (WeakMode() & WeakValues) == 0)
				WeakObject(ref m_Entries[part.Slot].Value.Object, ref value, write);

			WeakObject(ref part.Slot < 0 ? ref m_Array[~part.Slot].Object : ref part.IsKey ? ref m_Entries[part.Slot].Key.Object
				: ref m_Entries[part.Slot].Value.Object, ref o, write);
		}

		static void WeakObject(ref object slot, ref object o, bool write)
		{
			if (write)
				slot = o;
			else
				o = slot;
		}

		/// <summary>
		/// Makes the field at a place of <see cref="WeakPlace"/> nil. False when it was.
		/// </summary>
		internal bool RemoveWeak(int slot)
		{
			LuaValue nil = LuaValue.Nil;

			if ((slot < 0 ? m_Array[~slot] : m_Entries[slot].Value).Type == DataType.Nil)
				return false;

			if (slot < 0)
				SetArraySlot(~slot + 1, ref nil);
			else
				UpdateEntry(slot, ref nil, m_Entries[slot].Key.Type == DataType.Number ? GetIntegralKey(m_Entries[slot].Key.Number) : 0);

			return true;
		}

		#endregion

		/// <summary>
		/// Whether measurement <paramref name="number"/> has not counted this table yet; it has then.
		/// </summary>
		internal bool HasBeenMeasured(ushort number)
		{
			return m_Measured == number;
		}

		internal bool IsNewTo(ushort number)
		{
			if (m_Measured == number)
				return false;

			m_Measured = number;
			return true;
		}

		/// <summary>
		/// Initializes a new instance of the <see cref="Table"/> class.
		/// </summary>
		/// <param name="owner">The owner.</param>
		/// <param name="arrayValues">The values for the "array-like" part of the table.</param>
		public Table(Script owner, params DynValue[] arrayValues)
			: this(owner)
		{
			for (int i = 0; i < arrayValues.Length; i++)
			{
				this.Set(i + 1, arrayValues[i]);
			}
		}

		/// <summary>
		/// Gets the script owning this resource.
		/// </summary>
		public Script OwnerScript
		{
			get { return m_Owner; }
		}

		/// <summary>
		/// Gets or sets a value indicating whether the table is read-only, as Luau's table.freeze makes one.
		/// Every write to it then raises the error "attempt to modify a read-only table": by a script (an
		/// assignment, rawset, table.insert, setmetatable and so on) and by the host (<see cref="Set(string, DynValue)"/>,
		/// the indexers, <see cref="Remove(string)"/>, <see cref="Clear"/>, <see cref="MetaTable"/>), because the
		/// functions a script calls write through the same methods. Only the host can change this property, so it
		/// sets it to false, writes, and sets it back. The tables stored in a read-only table stay writable, and an
		/// assignment to a missing key still goes to the __newindex of its metatable.
		/// </summary>
		public bool ReadOnly
		{
			get { return (m_Flags & ReadOnlyFlag) != 0; }
			set { m_Flags = (byte)(value ? m_Flags | ReadOnlyFlag : m_Flags & ~ReadOnlyFlag); }
		}

		void CheckWritable()
		{
			if ((m_Flags & ReadOnlyFlag) != 0)
				throw ScriptRuntimeException.ReadOnlyTable();
		}

		/// <summary>
		/// Removes all items from the Table.
		/// </summary>
		public void Clear()
		{
			CheckWritable();
			MetaAbsent = 0;
			NewShape();
			m_Array = null;
			m_List = null;
			m_Prefix = 0;
			m_Entries = null;
			m_Count = 0;
			m_Length = 0;
			m_Flags &= unchecked((byte)~(LengthOpenFlag | RunFlag));
			m_Pending = null;
			m_GrowSkip = 0;
		}

		/// <summary>
		/// Gets the integral key from a double.
		/// </summary>
		private int GetIntegralKey(double d)
		{
			int v = ((int)d);

			if (d >= 1.0 && d == v)
				return v;

			return -1;
		}

		/// <summary>
		/// Gets or sets the
		/// <see cref="System.Object" /> with the specified key(s).
		/// This will marshall CLR and MoonSharp objects in the best possible way.
		/// Multiple keys can be used to access subtables.
		/// </summary>
		/// <value>
		/// The <see cref="System.Object" />.
		/// </value>
		/// <param name="keys">The keys to access the table and subtables</param>
		public object this[params object[] keys]
		{
			get
			{
				return Get(keys).ToObject();
			}
			set
			{
				Set(keys, DynValue.FromObject(OwnerScript, value));
			}
		}

		/// <summary>
		/// Gets or sets the <see cref="System.Object"/> with the specified key(s).
		/// This will marshall CLR and MoonSharp objects in the best possible way.
		/// </summary>
		/// <value>
		/// The <see cref="System.Object"/>.
		/// </value>
		/// <param name="key">The key.</param>
		/// <returns></returns>
		public object this[object key]
		{
			get
			{
				return Get(key).ToObject();
			}
			set
			{
				Set(key, DynValue.FromObject(OwnerScript, value));
			}
		}

		private Table ResolveMultipleKeys(object[] keys, out object key)
		{
			//Contract.Ensures(Contract.Result<Table>() != null);
			//Contract.Requires(keys != null);

			Table t = this;
			key = (keys.Length > 0) ? keys[0] : null;

			for (int i = 1; i < keys.Length; ++i)
			{
				DynValue vt = t.RawGet(key);

				if (vt == null)
					throw new ScriptRuntimeException("Key '{0}' did not point to anything", key);

				if (vt.Type != DataType.Table)
					throw new ScriptRuntimeException("Key '{0}' did not point to a table", key);

				t = vt.Table;
				key = keys[i];
			}

			return t;
		}

		/// <summary>
		/// Append the value to the table using the next available integer index.
		/// </summary>
		/// <param name="value">The value.</param>
		public void Append(DynValue value)
		{
			Set(Length + 1, value);
		}

		// The value a DynValue argument stands for: null is nil.
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		LuaValue In(DynValue value)
		{
			if (value == null)
				return LuaValue.Nil;

			// As DynValue.ToLuaValue(Script), which costs a script's table.insert a call. The check of the owner enters tables.
			return value.IsInteger ? InInteger(value.Integer) : value.ToLuaValue();
		}

		LuaValue InInteger(long integer)
		{
			if (m_Owner != null ? !m_Owner.Lua55 : (m_Flags & FloatsFlag) != 0)
				return LuaValue.FromNumber(integer);

			if (m_Owner == null)
				m_Flags |= IntegersFlag;

			return LuaValue.FromInteger(integer);
		}

		#region Tables without a script

		/// <summary>
		/// A table without a script gets another one, as a value, a key or its metatable.
		/// </summary>
		internal void Hold(Table table)
		{
			if ((m_Flags & FloatsFlag) != 0)
				table.BecomeFloats();
			else
				m_Flags |= IntegersFlag;
		}

		static readonly object s_EnterLock = new object();

		/// <summary>
		/// A script gets this table. If the table belongs to no script and the script runs Lua 5.2, its integers become floats,
		/// with those of the tables in it: the VM of Lua 5.2 has none. That happens once: what C# puts into such a table later
		/// becomes a float at once.
		/// </summary>
		internal void EnterScript(Script script)
		{
			if (m_Owner != null || script == null)
				return;

			if (!script.Lua55)
				BecomeFloats();
			// The script can put some into it. Not into one that a Lua 5.2 script has: that reads it without looking (CheckOwnership).
			else if ((m_Flags & (IntegersFlag | FloatsFlag)) == 0)
				m_Flags |= IntegersFlag;
		}

		void BecomeFloats()
		{
			byte flags = Volatile.Read(ref m_Flags);

			if (m_Owner != null || (flags & FloatsFlag) != 0)
				return;

			// Then there is no table in it either.
			if ((flags & IntegersFlag) == 0)
			{
				m_Flags |= FloatsFlag;
				return;
			}

			// Scripts on several threads can share a table that nobody writes into: the first one converts it.
			lock (s_EnterLock)
			{
				if ((m_Flags & FloatsFlag) != 0)
					return;

				var seen = new DataStructs.KeySet<Table>(this);
				var open = new Stack<Table>();
				open.Push(this);

				while (open.Count > 0)
					open.Pop().DropOwnIntegers(seen, open);

				foreach (Table t in seen.ToList())
					Volatile.Write(ref t.m_Flags, (byte)((t.m_Flags | FloatsFlag) & ~IntegersFlag));
			}
		}

		void DropOwnIntegers(DataStructs.KeySet<Table> seen, Stack<Table> open)
		{
			DataStructs.GrowingArray<LuaValue> integerKeys = null; // and their values
			AddSharedTable(m_MetaTable, seen, open);

			if ((m_Flags & IntegerListFlag) != 0 && m_List != null)
			{
				LuaValue number = default(LuaValue);

				for (int i = 0; i < m_Prefix; i++)
				{
					number.SetNumber(m_List[i]);
					m_List[i] = number.Integer;
				}

				m_Flags &= unchecked((byte)~IntegerListFlag);
			}

			for (int i = 0; m_Array != null && i < m_Array.Length; i++)
				DropInteger(ref m_Array[i], seen, open);

			for (int i = 0; i < m_Count; i++)
			{
				ref Entry e = ref m_Entries[i];
				DropInteger(ref e.Value, seen, open);
				AddSharedTable(e.Key.Object as Table, seen, open);

				if (e.Key.Type == LuaValue.IntegerType && e.Value.Type != DataType.Nil)
				{
					integerKeys = integerKeys ?? new DataStructs.GrowingArray<LuaValue>();
					LuaValue key = default(LuaValue);
					e.Key.Get(ref key);
					integerKeys.Add(key);
					integerKeys.Add(e.Value);
				}
			}

			if (integerKeys == null)
				return;

			// Only an integer beyond 2^53 is a key of its own type (FloatKey). The later of two that become one double wins.
			byte readOnly = (byte)(m_Flags & ReadOnlyFlag);
			m_Flags &= unchecked((byte)~ReadOnlyFlag);

			for (int i = 0; i < integerKeys.Count; i += 2)
			{
				LuaValue key = integerKeys[i];
				RemoveEntry(FindKey(ref key), 0);
				key.SetNumber(key.Integer);
				SetValue(ref key, integerKeys[i + 1]);
			}

			m_Flags |= readOnly;
		}

		static void DropInteger(ref LuaValue value, DataStructs.KeySet<Table> seen, Stack<Table> open)
		{
			if (value.Type == LuaValue.IntegerType)
				value.SetNumber(value.Integer);
			else if (value.Type == DataType.Table)
				AddSharedTable((Table)value.Object, seen, open);
		}

		static void AddSharedTable(Table table, DataStructs.KeySet<Table> seen, Stack<Table> open)
		{
			if (table != null && table.m_Owner == null && seen.Add(table))
				open.Push(table);
		}

		#endregion

		// A stored value for the public API: null when absent or nil.
		static DynValue Out(ref LuaValue value)
		{
			return (value.Type == DataType.Nil) ? null : value.ToDynValue();
		}

		// Of a value that is about to be stored, or of a key. value is a copy where the table can have the FloatsFlag: an
		// integer of a Lua 5.5 script becomes a float in a table that a Lua 5.2 script has.
		void CheckOwnership(ref LuaValue value)
		{
			if (value.Object == null)
			{
				if (value.Type == LuaValue.IntegerType && (m_Flags & FloatsFlag) != 0)
					value.SetNumber(value.Integer);

				return;
			}

			// The type and the usual owner first: il2cpp answers "as" of an interface with a search.
			if (!ScriptPrivateResource_Extension.IsPrivate(value.Type)
				|| (value.Type == DataType.Table && m_Owner != null && ((Table)value.Object).m_Owner == m_Owner)
				|| (value.Type == DataType.Function && m_Owner != null && ((Closure)value.Object).OwnerScript == m_Owner))
				return;

			this.CheckScriptOwnership((IScriptPrivateResource)value.Object);
		}

		#region Hash part

		// String.GetHashCode has a seed that is new in each process only where the core library is
		// System.Private.CoreLib (.NET 5 and later, NativeAOT). Mono's is the same in every process (6.8:
		// Marvin with a seed written in mscorlib) and the .NET Framework's has none, so a script can hold
		// strings with one hash, worked out elsewhere, and every store of such a key walks all the others.
		// There the table hashes strings itself, with Marvin's mixing and its own seed.
		static readonly bool s_OwnStringHash = !typeof(object).Assembly.FullName.StartsWith("System.Private.CoreLib,", StringComparison.Ordinal);

		internal static int HashString(string s)
		{
			if (!s_OwnStringHash)
				return (((int)DataType.String) << 27) ^ s.GetHashCode();

			uint p0 = (uint)s_NumberSeed, p1 = (uint)(s_NumberSeed >> 32);
			int last = s.Length - 1, i = 0;

			for (; i < last; i += 2)
			{
				p0 += s[i] | (uint)s[i + 1] << 16;
				Mix(ref p0, ref p1);
			}

			p0 += (i == last) ? 0x800000u | s[i] : 0x80u;
			Mix(ref p0, ref p1);
			Mix(ref p0, ref p1);
			return (int)(p0 ^ p1);
		}

		// Marvin's block (github.com/dotnet/runtime, Marvin.cs, MIT licence): eight operations for two
		// characters.
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		internal static void Mix(ref uint p0, ref uint p1)
		{
			p1 ^= p0;
			p0 = (p0 << 20 | p0 >> 12) + p1;
			p1 = (p1 << 9 | p1 >> 23) ^ p0;
			p0 = (p0 << 27 | p0 >> 5) + p1;
			p1 = p1 << 19 | p1 >> 13;
		}

		// Chosen when the process starts. The bucket of a number depends on them (and the hash of a string,
		// where the table makes it), so a script cannot work out
		// numbers that all share one bucket, which makes every store walk all the others. They do not
		// show in the order of pairs, which is the order of insertion. The multiplier keeps the high half
		// of 2^32 / phi, which spreads consecutive integers evenly.
		static readonly uint s_BucketMultiplier = 2654435769u & 0xFFFF0000u | (uint)Guid.NewGuid().GetHashCode() & 0xFFFFu | 1;
		static readonly ulong s_NumberSeed = NewSeed();
		static readonly ulong s_SecondSeed = NewSeed();

		static ulong NewSeed()
		{
			return ((ulong)(uint)Guid.NewGuid().GetHashCode() << 32 | (uint)Guid.NewGuid().GetHashCode()) | 1;
		}

		// For the other hashes of text that a script chooses (Tree.NameTable).
		internal static ulong HashSeed
		{
			get { return s_NumberSeed; }
		}

		internal static ulong HashSeed2
		{
			get { return s_SecondSeed; }
		}

		static int HashNumber(double d)
		{
			int i = (int)d;

			// Not double.GetHashCode: it is the same for every p * (2^32 + 1), with and without a fraction.
			return (i == d) ? i : (int)(((ulong)BitConverter.DoubleToInt64Bits(d) * s_NumberSeed) >> 32);
		}

		// The hash of a key that is neither a string nor a number, consistent with LuaValue.RawEquals.
		// The float that an integer key is kept as; false for an integer that no double holds exactly, except in a table with
		// floats only.
		bool FloatKey(ref LuaValue key, out LuaValue floatKey)
		{
			floatKey = LuaValue.FromNumber(key.Integer);
			return LuaInteger.FitsDouble(key.Integer) || (m_Flags & FloatsFlag) != 0;
		}

		/// <summary>
		/// Makes a key that <see cref="Next"/> gave what a Lua 5.5 script gets: an integer where it has the value of one.
		/// </summary>
		internal static void ToIntegerKey(ref LuaValue key)
		{
			long i;

			if (key.Type == DataType.Number && LuaInteger.TryFromDouble(key.Number, out i))
				key.SetInteger(i);
		}

		static int HashOther(ref LuaValue key)
		{
			switch (key.Type)
			{
				case LuaValue.IntegerType:
					return key.Integer.GetHashCode();
				case DataType.Boolean:
					return (key.Number != 0) ? 1 : 2;
				case DataType.UserData:
					{
						// int64 and uint64 values are immutable and equal by value, so they hash by value too
						UserData ud = (UserData)key.Object;
						object o = ud.Object;
						int h = (o is LuaInt64 || o is LuaUInt64) ? o.GetHashCode() : ud.GetHashCodeForEquals();
						return (((int)DataType.UserData) << 27) ^ h;
					}
				default:
					return (((int)key.Type) << 27) ^ RuntimeHelpers.GetHashCode(key.Object);
			}
		}

		int Bucket(int hash)
		{
			// Fibonacci hashing: integral keys hash to themselves, so mix before taking the top bits
			return (int)(((uint)hash * s_BucketMultiplier) >> m_Shift);
		}

		int FindString(string s, int hash)
		{
			Entry[] entries = m_Entries;

			if (entries == null)
				return -1;

			for (int i = entries[Bucket(hash)].Key.First - 1; i >= 0; i = entries[i].Next)
			{
				if (entries[i].Hash == hash && entries[i].Key.Type == DataType.String && string.Equals((string)entries[i].Key.Object, s))
					return i;
			}

			return -1;
		}

		int FindNumber(double d, int hash)
		{
			Entry[] entries = m_Entries;

			if (entries == null)
				return -1;

			for (int i = entries[Bucket(hash)].Key.First - 1; i >= 0; i = entries[i].Next)
			{
				if (entries[i].Hash == hash && entries[i].Key.Type == DataType.Number && entries[i].Key.Number == d)
					return i;
			}

			return -1;
		}

		int FindOther(ref LuaValue key, int hash)
		{
			Entry[] entries = m_Entries;

			if (entries == null)
				return -1;

			for (int i = entries[Bucket(hash)].Key.First - 1; i >= 0; i = entries[i].Next)
			{
				if (entries[i].Hash != hash || entries[i].Key.Type == DataType.Nil)
					continue;

				LuaValue other = default(LuaValue);
				entries[i].Key.Get(ref other);

				if (LuaValue.RawEquals(ref other, ref key))
					return i;
			}

			return -1;
		}

		int FindPointer(int arrayKey)
		{
			Entry[] entries = m_Entries;

			if (entries == null)
				return -1;

			for (int i = entries[Bucket(arrayKey)].Key.First - 1; i >= 0; i = entries[i].Next)
			{
				if (entries[i].Hash == arrayKey && entries[i].Value.Type == DataType.Void)
					return i;
			}

			return -1;
		}

		// The entry of a key that is not an array key in range, or -1.
		int FindKey(ref LuaValue key)
		{
			switch (key.Type)
			{
				case DataType.String:
					return FindString((string)key.Object, HashString((string)key.Object));
				case DataType.Number:
					return FindNumber(key.Number, HashNumber(key.Number));
				case LuaValue.IntegerType:
					{
						LuaValue floatKey;

						if (FloatKey(ref key, out floatKey))
							return FindNumber(floatKey.Number, HashNumber(floatKey.Number));

						return FindOther(ref key, HashOther(ref key));
					}
				default:
					return FindOther(ref key, HashOther(ref key));
			}
		}

		// The buckets are in the first entries: as many as the largest power of two that fits. The capacity is at least 2, since a
		// shift by 32 does nothing.
		void Allocate(int capacity)
		{
			int log2 = 1;
			while ((2 << log2) <= capacity) log2++;

			NewShape();
			m_Entries = new Entry[capacity];
			m_Shift = (byte)(32 - log2);
			m_Count = 0;
		}

		void NewShape()
		{
			Shape = Shape < 0 ? 0 : Shape + 1;
		}

		bool IsLive(ref Entry e)
		{
			DataType t = e.Value.Type;

			if (t == DataType.Void)
				return m_Array[e.Hash - 1].Type != DataType.Nil;

			return t != DataType.Nil;
		}

		void AppendEntry(ref LuaValue key, int hash, ref LuaValue value)
		{
			ref Entry e = ref m_Entries[m_Count++];
			e.Key.Set(ref key);
			e.Value.Set(ref value);
			e.Hash = hash;
			Link(m_Count - 1);
		}

		// Puts an entry into the chain of its bucket.
		void Link(int i)
		{
			ref int first = ref m_Entries[Bucket(m_Entries[i].Hash)].Key.First;
			m_Entries[i].Next = first - 1;
			first = i + 1;
		}

		// An entry of the array that Allocate has just replaced.
		void AppendOld(ref Entry old)
		{
			LuaValue key = default(LuaValue);
			old.Key.Get(ref key);
			AppendEntry(ref key, old.Hash, ref old.Value);
		}

		void AppendPointer(int arrayKey)
		{
			LuaValue key = LuaValue.Nil, value = LuaValue.Void;
			AppendEntry(ref key, arrayKey, ref value);
		}

		// Appends a key to the order. Callers run AfterInsert once the value is stored.
		void AddEntry(LuaValue key, int hash, ref LuaValue value)
		{
			if (Shape < 0)
				ConstructorSites.HasGrown((int)(Shape >> 32));

			NewShape();

			if (m_Entries == null)
			{
				Charge(MemoryMeter.EntryBytes * MinCapacity);
				Allocate(MinCapacity);
			}
			else
			{
				if ((m_Flags & RunFlag) != 0)
					CloseRun();

				if (m_Count == m_Entries.Length)
					Rebuild(1);
			}

			AppendEntry(ref key, hash, ref value);
		}

		// Array key key, new and not the next one of the prefix or of the run, starts a run at the end of the
		// order.
		void StartRun(int key)
		{
			LuaValue nil = LuaValue.Nil, pointer = LuaValue.Void;
			AddEntry(nil, key, ref pointer);
			// AppendEntry put it into a bucket chain as its first entry
			ref Entry e = ref m_Entries[m_Count - 1];
			m_Entries[Bucket(key)].Key.First = e.Next + 1;
			e.Next = key;
			m_Flags |= RunFlag;
		}

		bool IsAbsent(int key)
		{
			return m_Array[key - 1].Type == DataType.Nil && m_Array[key - 1].Object == null;
		}

		// Another key comes after the run: each of its keys gets a pointer entry, the first one in the run's
		// own entry. The work is in proportion to the keys the run got, and each is in one run only.
		void CloseRun()
		{
			int last = m_Count - 1;
			int first = m_Entries[last].Hash, end = m_Entries[last].Next;

			if (end > first)
			{
				int others = 0;

				for (int k = first + 1; k <= end; k++)
					if (!IsAbsent(k))
						others++;

				s_ScanSteps += end - first;

				// Before anything changes: it can raise "not enough memory".
				if (m_Count + others > m_Entries.Length)
				{
					Rebuild(others);
					last = m_Count - 1;
				}
			}

			m_Flags &= unchecked((byte)~RunFlag);

			if (IsAbsent(first))
			{
				m_Entries[last].Value = LuaValue.Nil;
			}
			else
			{
				Link(last);
			}

			for (int k = first + 1; k <= end; k++)
				if (!IsAbsent(k))
					AppendPointer(k);
		}

		// Drops dead and removed entries, keeping the order; doubles the capacity when more than half of it
		// would be live. With extra 0, when nothing is to be added, the capacity is only what the live ones need.
		void Rebuild(int extra)
		{
			if (m_Pending != null && m_Pending.Count > 0)
				Purge();

			Entry[] old = m_Entries;
			int oldCount = m_Count;
			// the entry of a run is kept as it is, last
			int live = (m_Flags & RunFlag) >> 2;
			oldCount -= live;

			for (int i = 0; i < oldCount; i++)
				if (IsLive(ref old[i]))
					live++;

			int capacity = extra == 0 ? MinCapacity : old.Length;

			if (extra != 0 && live + extra > capacity / 2)
				capacity *= 2;

			while (capacity < live + extra)
				capacity *= 2;

			// The old array goes, so one of the same size takes no more.
			if (capacity > old.Length)
				Charge((long)MemoryMeter.EntryBytes * capacity);

			Allocate(capacity);

			for (int i = 0; i < oldCount; i++)
			{
				if (IsLive(ref old[i]))
					AppendOld(ref old[i]);
				else if (old[i].Value.Type == DataType.Void)
					m_Array[old[i].Hash - 1] = LuaValue.Nil;
			}

			if ((m_Flags & RunFlag) != 0)
			{
				// all but the bucket in it
				ref Entry e = ref m_Entries[m_Count++];
				e.Value = LuaValue.Void;
				e.Hash = old[oldCount].Hash;
				e.Next = old[oldCount].Next;
			}

			ForgetOld(old);
		}

		// Takes an entry out of its bucket chain; it stays in the entry list as a hole until the next Rebuild.
		void Unlink(int i)
		{
			ref int first = ref m_Entries[Bucket(m_Entries[i].Hash)].Key.First;
			int j = first - 1;

			if (j == i)
			{
				first = m_Entries[i].Next + 1;
			}
			else
			{
				while (m_Entries[j].Next != i)
					j = m_Entries[j].Next;

				m_Entries[j].Next = m_Entries[i].Next;
			}

			ClearKey(i);
			m_Entries[i].Value = LuaValue.Nil;

			// The other tables of the constructor still have the key. For a shape of one table a removed entry is a dead one.
			if (Shape < 0)
				Shape = 0;
		}

		void ClearKey(int i)
		{
			LuaValue nil = LuaValue.Nil;
			m_Entries[i].Key.Set(ref nil);
		}

		void UpdateEntry(int i, ref LuaValue value, int intKey)
		{
			bool wasLive = m_Entries[i].Value.Type != DataType.Nil;

			if (value.IsNil())
			{
				if (wasLive)
				{
					m_Entries[i].Value = LuaValue.Nil;

					if (intKey > 0 && intKey <= m_Length)
						CutLength(intKey);

					AddPending(i);
				}
			}
			else
			{
				m_Entries[i].Value.Set(ref value);

				if (!wasLive)
				{
					if (intKey > 0 && intKey == m_Length + 1)
						OpenLength(intKey);

					AfterInsert();
				}
			}
		}

		#endregion

		#region Dead keys

		void AddPending(int code)
		{
			if (m_Pending == null)
				m_Pending = new GrowingArray<int>();

			m_Pending.Add(code);
		}

		// A key got a value it did not have: forget the keys that died since the last insert.
		void AfterInsert()
		{
			if (m_List != null)
				m_GrowSkip = 0;

			if (m_Pending != null && m_Pending.Count > 0)
				Purge();
		}

		// Forgets the keys that are still dead, so a later store of the same key goes to the end of the order.
		void Purge()
		{
			GrowingArray<int> pending = m_Pending;
			s_ScanSteps += pending.Count;

			for (int n = 0; n < pending.Count; n++)
			{
				int code = pending[n];

				if (code >= 0)
				{
					DataType t = m_Entries[code].Value.Type;

					if (t == DataType.Nil)
					{
						if (m_Entries[code].Key.Type != DataType.Nil)
							Unlink(code);
					}
					else if (t == DataType.Void)
					{
						// a dead hash key that moved into the array part
						int k = m_Entries[code].Hash;

						if (m_Array[k - 1].Type == DataType.Nil)
						{
							Unlink(code);
							m_Array[k - 1] = LuaValue.Nil;
						}
					}
				}
				else
				{
					int k = ~code;

					// absent (removed since) or live again
					if (m_Array[k - 1].Type != DataType.Nil || m_Array[k - 1].Object == null)
						continue;

					if (k > m_Prefix)
					{
						int p = FindPointer(k);

						if (p >= 0)
							Unlink(p);
					}

					m_Array[k - 1] = LuaValue.Nil;
				}
			}

			pending.Clear();
		}

		// A forgotten key of the prefix gets a value again and has to go to the end of the order: the keys
		// from it on leave the prefix and become pointer entries, placed before every other entry. That
		// moves every entry, so at least as many keys leave as there are entries: a table that brings back
		// one key after the other, from the end, then does work in proportion to the keys that left, and a
		// key leaves once. Entry indices move by the number of new entries; pending entry indices follow.
		void LeavePrefix(int key)
		{
			if ((m_Flags & RunFlag) != 0)
				CloseRun();

			int oldPrefix = m_Prefix;
			int first = Math.Max(1, Math.Min(key, oldPrefix - m_Count + 1));
			int moved = 0;

			for (int j = first; j <= oldPrefix; j++)
				if (m_Array[j - 1].Type != DataType.Nil || m_Array[j - 1].Object != null)
					moved++;

			s_ScanSteps += oldPrefix - first + 1 + m_Count;

			if (moved == 0)
			{
				m_Prefix = first - 1;
				return;
			}

			Entry[] old = m_Entries;
			int oldCount = m_Count;
			int capacity = MinCapacity;

			while (capacity < 2 * (moved + oldCount))
				capacity *= 2;

			// Before anything changes: it can raise "not enough memory".
			Charge((long)MemoryMeter.EntryBytes * capacity);
			m_Prefix = first - 1;
			Allocate(capacity);

			for (int j = first; j <= oldPrefix; j++)
				if (m_Array[j - 1].Type != DataType.Nil || m_Array[j - 1].Object != null)
					AppendPointer(j);

			for (int i = 0; i < oldCount; i++)
			{
				if (old[i].Key.Type != DataType.Nil || old[i].Value.Type != DataType.Nil)
				{
					AppendOld(ref old[i]);
				}
				else
				{
					// a removed entry: keep it as a hole so the indices stay in step
					m_Count++;
				}
			}

			if (m_Pending != null)
				for (int n = 0; n < m_Pending.Count; n++)
					if (m_Pending[n] >= 0)
						m_Pending[n] += moved;
		}

		/// <summary>
		/// Collects the dead keys. This frees up memory but invalidates pending iterators.
		/// It's called automatically internally when the semantics of Lua tables allow, but can be forced
		/// externally if it's known that no iterators are pending.
		/// </summary>
		public void CollectDeadKeys()
		{
			if (m_List != null)
				m_GrowSkip = 0;

			if (m_Pending != null && m_Pending.Count > 0)
				Purge();

			if (m_Entries != null)
				Rebuild(0);
		}

		#endregion

		#region Array part

		DataType ListType
		{
			[MethodImpl(MethodImplOptions.AggressiveInlining)]
			get { return (DataType)((int)DataType.Number | (m_Flags & IntegerListFlag)); }
		}

		static bool IsNumber(ref LuaValue value)
		{
			return value.Type == DataType.Number || value.Type == LuaValue.IntegerType;
		}

		// Gives a table without an array and without a list its first value, with key 1. The caller sets the prefix.
		void AddFirst(ref LuaValue value)
		{
			if (IsNumber(ref value))
			{
				StartList(value.Type, 0);
				m_List[0] = value.Integer;
				return;
			}

			CheckOwnership(ref value);
			TryGrowArrayFor(1);
			m_Array[0].Set(ref value);
		}

		// The first value of the table is a number, with key 1.
		void StartList(DataType type, int count)
		{
			count = Math.Max(Math.Max(count, -m_GrowSkip), MinCapacity);
			Charge((long)sizeof(long) * count);
			m_List = new long[count];
			m_GrowSkip = 0;
			m_Flags = (byte)(m_Flags & ~IntegerListFlag | ((int)type & IntegerListFlag));
		}

		// Stores a value in m_List, where key is one of it or the next one, and value a number of its kind. Else false, and
		// it is m_List no more, unless nothing is to be done.
		bool SetInList(int key, ref LuaValue value)
		{
			if (value.Type == ListType && key <= m_Prefix)
			{
				m_List[key - 1] = value.Integer;
				return true;
			}

			// Any other key goes behind the entries, in the order.
			if (value.Type == ListType && key == m_Prefix + 1 && m_Count == 0)
			{
				if (key > m_List.Length)
				{
					Charge(2L * sizeof(long) * m_List.Length);
					Array.Resize(ref m_List, 2 * m_List.Length);
				}

				m_List[key - 1] = value.Integer;
				m_Prefix = m_Length = key;
				m_GrowSkip = 0;
				return true;
			}

			if (value.IsNil())
			{
				if (key > m_Prefix)
					return true;

				// The last one is gone. With other keys in the table it is dead in its place in the order instead.
				if (CanLose(key))
				{
					m_GrowSkip = Math.Max(m_GrowSkip, key);
					m_Prefix = m_Length = key - 1;
					return true;
				}
			}

			LeaveList();
			return false;
		}

		/// <summary>
		/// For a library function that moves values of the list and stores <paramref name="last"/> after that. When that store ends
		/// m_List, it ends here: it needs memory, and a refusal after the move would leave one value twice and another one lost.
		/// Returns whether there is no m_List (any more).
		/// </summary>
		internal bool LeaveListFor(ref LuaValue last)
		{
			if (m_List == null)
				return true;

			if (last.Type == ListType)
				return false;

			CheckWritable();
			LeaveList();
			return true;
		}

		/// <summary>
		/// Whether a nil for <paramref name="key"/> makes m_List shorter by one, which needs no memory.
		/// </summary>
		internal bool CanLose(long key)
		{
			return m_List != null && key == m_Prefix && m_Count == 0;
		}

		/// <summary>
		/// Whether there is no m_List that a store of these values of <paramref name="source"/> could end, because they are of its kind.
		/// </summary>
		internal bool KeepsListFor(Table source, long first, long last)
		{
			return m_List == null || (source.m_List != null && source.ListType == ListType && first >= 1 && last <= source.m_Prefix);
		}

		void LeaveList()
		{
			long[] list = m_List;
			Charge((long)MemoryMeter.ValueBytes * list.Length);
			LuaValue[] array = new LuaValue[list.Length];
			DataType type = ListType;

			for (int i = 0; i < m_Prefix; i++)
			{
				array[i].Integer = list[i];
				array[i].Type = type;
			}

			m_Array = array;
			m_List = null;

			// The keys that it has lost are dead ones of the array: a loop over the table can be at one.
			int lost = m_GrowSkip;
			m_GrowSkip = 0;

			while (m_Prefix < lost)
			{
				array[m_Prefix++] = s_DeadSlot;
				AddPending(~m_Prefix);
			}
		}

		bool TryGrowArrayFor(int key)
		{
			int len = (m_Array == null) ? 0 : m_Array.Length;
			int newLen = Math.Max(len * 2, MinCapacity);

			if (m_GrowSkip < 0)
			{
				newLen = Math.Max(newLen, -m_GrowSkip);
				m_GrowSkip = 0;
			}

			if (key > newLen || key - len > MaxArrayGap)
				return false;

			// Lua's rule, with "at least" for its "more than": grow only when half of the new size would hold
			// values. So a table filled from key 2 on grows like one filled from 1; Lua finds room for it
			// when its hash part is full, which here would cost an entry for each key. A queue over ever
			// growing integer keys would otherwise grow the array without bound while few slots are live.
			// A full sequence (the keys known to have values cover the array) needs no count; after a refusal
			// the next len checks are skipped, so the count stays amortised O(1) per insert.
			if (len > 0 && m_Length < len)
			{
				if (m_GrowSkip > 0)
				{
					m_GrowSkip--;
					return false;
				}

				int live = 0;
				s_ScanSteps += len;

				for (int i = 0; i < len; i++)
				{
					if (m_Array[i].Type != DataType.Nil)
						live++;
				}

				if (live + 1 < newLen / 2)
				{
					m_GrowSkip = len;
					return false;
				}
			}

			Charge((long)MemoryMeter.ValueBytes * newLen);
			LuaValue[] old = m_Array, grown = new LuaValue[newLen];

			if (len > 0)
				Array.Copy(old, grown, len);

			m_Array = grown;

			// hash keys in (len, newLen] move into the array; their entries keep their place in the order
			for (int i = 0; i < m_Count; i++)
			{
				int h = m_Entries[i].Hash;

				if (m_Entries[i].Key.Type != DataType.Number || h <= len || h > newLen || m_Entries[i].Key.Number != h)
					continue;

				grown[h - 1] = (m_Entries[i].Value.Type == DataType.Nil) ? s_DeadSlot : m_Entries[i].Value;
				ClearKey(i);
				m_Entries[i].Value = LuaValue.Void;
			}

			if (old != null)
				ForgetOld(old);

			return true;
		}

		void SetArraySlot(int key, ref LuaValue value)
		{
			ref LuaValue slot = ref m_Array[key - 1];
			bool wasLive = slot.Type != DataType.Nil;

			if (value.IsNil())
			{
				if (wasLive)
				{
					slot = s_DeadSlot;

					if (key <= m_Length)
						CutLength(key);

					AddPending(~key);
				}

				return;
			}

			if (!wasLive && slot.Object == null)
			{
				// a new key: place it in the order
				if (key <= m_Prefix)
					LeavePrefix(key);

				if (m_Count == 0 && key == m_Prefix + 1)
					m_Prefix = key;
				else if ((m_Flags & RunFlag) != 0 && m_Entries[m_Count - 1].Next == key - 1)
					m_Entries[m_Count - 1].Next = key;
				else
					StartRun(key);
			}

			// AddEntry may rebuild the hash part, which writes m_Array but never moves it
			m_Array[key - 1].Set(ref value);

			if (!wasLive)
			{
				if (key == m_Length + 1)
					OpenLength(key);

				AfterInsert();
			}
		}

		// Key key <= m_Length lost its value: the border moves to the last value before it, which is at key - 1
		// unless the constructor left a nil there.
		void CutLength(int key)
		{
			int n = key - 1;

			while (n > 0 && RawGetValue(n).Type == DataType.Nil)
			{
				n--;
				s_ScanSteps++;
			}

			m_Length = n;
			m_Flags &= unchecked((byte)~LengthOpenFlag);
		}

		// Key m_Length + 1 got a value. The run that starts there is not followed now: a table that gets and
		// loses a value next to a long run would walk the run on every store.
		void OpenLength(int key)
		{
			m_Length = key;
			m_Flags |= LengthOpenFlag;
		}

		// Moves m_Length past the run of values after it, to the border.
		int FindBorder()
		{
			int n = m_Length;
			int steps = 0;

			while (true)
			{
				steps++;

				if (RawGetValue(n + 1).Type == DataType.Nil)
					break;

				n++;
			}

			m_Length = n;
			m_Flags &= unchecked((byte)~LengthOpenFlag);
			s_ScanSteps += steps;

			if (steps >= 64 && m_Owner != null)
				m_Owner.TableWork(steps);

			return n;
		}

		#endregion

		#region Set

		// keyNumber: the key as the caller gave it, kept for a new hash key (it may be -0, which prints
		// differently from 0).
		void SetInt(int key, ref LuaValue value, double keyNumber)
		{
			CheckWritable();

			if (key >= 1)
			{
				LuaValue[] arr = m_Array;

				if (arr == null)
				{
					if (m_List == null && key == 1 && m_Count == 0 && IsNumber(ref value))
						StartList(value.Type, 0);

					if (m_List != null)
					{
						if (SetInList(key, ref value))
							return;

						arr = m_Array;
					}
				}

				if (arr != null && key <= arr.Length)
				{
					SetArraySlot(key, ref value);
					return;
				}

				if (!value.IsNil() && TryGrowArrayFor(key))
				{
					SetArraySlot(key, ref value);
					return;
				}
			}

			int i = FindNumber(key, key);

			if (i >= 0)
			{
				UpdateEntry(i, ref value, key);
				return;
			}

			if (value.IsNil())
				return;

			AddEntry(LuaValue.FromNumber(keyNumber), key, ref value);

			if (key >= 1 && key == m_Length + 1)
				OpenLength(key);

			AfterInsert();
		}

		void SetString(string s, int hash, ref LuaValue value)
		{
			CheckWritable();
			MetaAbsent = 0;
			int i = FindString(s, hash);

			if (i >= 0)
			{
				UpdateEntry(i, ref value, 0);
				return;
			}

			if (value.IsNil())
				return;

			AddEntry(LuaValue.Nil, hash, ref value);
			// In its place, not in a LuaValue on the way there (LuaValue.StoreObject).
			ref EntryKey key = ref m_Entries[m_Count - 1].Key;
			key.Object = s;
			key.Type = DataType.String;
			AfterInsert();
		}

		/// <summary>
		/// t[key] = value without metamethods (rawset). Raises Lua's errors for a nil or NaN key.
		/// </summary>
		internal void SetValue(ref LuaValue key, LuaValue value)
		{
			switch (key.Type)
			{
				case DataType.String:
					{
						CheckOwnership(ref value);
						string s = (string)key.Object;
						SetString(s, HashString(s), ref value);
						return;
					}
				case DataType.Number:
					{
						double d = key.Number;
						int k = (int)d;

						if (k == d)
						{
							CheckOwnership(ref value);
							SetInt(k, ref value, d);
							return;
						}

						if (double.IsNaN(d))
							throw ScriptRuntimeException.TableIndexIsNaN();

						CheckWritable();
						CheckOwnership(ref value);
						int hash = HashNumber(d);
						int i = FindNumber(d, hash);

						if (i >= 0)
						{
							UpdateEntry(i, ref value, 0);
						}
						else if (!value.IsNil())
						{
							AddEntry(key, hash, ref value);
							AfterInsert();
						}

						return;
					}
				case DataType.Nil:
				case DataType.Void:
					throw ScriptRuntimeException.TableIndexIsNil();
				case LuaValue.IntegerType:
					{
						LuaValue floatKey;
						int k = (int)key.Integer;

						if (k == key.Integer)
						{
							CheckOwnership(ref value);
							SetInt(k, ref value, k);
							return;
						}

						if (FloatKey(ref key, out floatKey))
						{
							SetValue(ref floatKey, value);
							return;
						}

						break;
					}
			}

			CheckWritable();
			CheckOwnership(ref key);
			CheckOwnership(ref value);

			int h = HashOther(ref key);
			int j = FindOther(ref key, h);

			if (j >= 0)
			{
				UpdateEntry(j, ref value, 0);
			}
			else if (!value.IsNil())
			{
				LuaValue kept = key;

				if (key.Type == DataType.UserData)
				{
					UserData copy = ((UserData)key.Object).ToKey();

					if (!ReferenceEquals(copy, key.Object) && m_Owner != null && m_Owner.MemoryLimit != 0)
						Charge(MemoryMeter.UserDataBytes + copy.StructBytes);

					kept.Object = copy;
				}

				AddEntry(kept, h, ref value);
				AfterInsert();
			}
		}

		/// <summary>
		/// t[key] = value without metamethods, for an integer key.
		/// </summary>
		internal void SetValue(int key, LuaValue value)
		{
			CheckOwnership(ref value);
			SetInt(key, ref value, key);
		}

		/// <summary>
		/// Sets the value associated to the specified key.
		/// </summary>
		/// <param name="key">The key.</param>
		/// <param name="value">The value; null is the same as nil.</param>
		public void Set(string key, DynValue value)
		{
			if (key == null)
				throw ScriptRuntimeException.TableIndexIsNil();

			LuaValue k = LuaValue.FromString(key), v = In(value);
			CheckOwnership(ref v);
			ChargeGiven(ref k, ref v);
			SetString(key, HashString(key), ref v);
		}

		/// <summary>
		/// Sets the value associated to the specified key.
		/// </summary>
		/// <param name="key">The key.</param>
		/// <param name="value">The value; null is the same as nil.</param>
		public void Set(int key, DynValue value)
		{
			LuaValue k = LuaValue.Nil, v = In(value);
			ChargeGiven(ref k, ref v);
			SetValue(key, v);
		}

		/// <summary>
		/// Sets the value associated to the specified key.
		/// </summary>
		/// <param name="key">The key.</param>
		/// <param name="value">The value; null is the same as nil.</param>
		public void Set(DynValue key, DynValue value)
		{
			LuaValue k = In(key), v = In(value);
			ChargeGiven(ref k, ref v);
			SetValue(ref k, v);
		}

		/// <summary>
		/// Sets the value associated with the specified key.
		/// </summary>
		/// <param name="key">The key.</param>
		/// <param name="value">The value.</param>
		public void Set(object key, DynValue value)
		{
			if (key == null)
				throw ScriptRuntimeException.TableIndexIsNil();

			if (key is string)
				Set((string)key, value);
			else if (key is int)
				Set((int)key, value);
			else
				Set(DynValue.FromObject(OwnerScript, key), value);
		}

		/// <summary>
		/// Sets the value associated with the specified keys.
		/// Multiple keys can be used to access subtables.
		/// </summary>
		/// <param name="key">The keys.</param>
		/// <param name="value">The value.</param>
		public void Set(object[] keys, DynValue value)
		{
			if (keys == null || keys.Length <= 0)
				throw ScriptRuntimeException.TableIndexIsNil();

			object key;
			ResolveMultipleKeys(keys, out key).Set(key, value);
		}

		#endregion

		#region Get

		/// <summary>
		/// Gets the value associated with the specified key.
		/// </summary>
		/// <param name="key">The key.</param>
		public DynValue Get(string key)
		{
			//Contract.Ensures(Contract.Result<DynValue>() != null);
			return RawGet(key) ?? DynValue.Nil;
		}

		/// <summary>
		/// Gets the value associated with the specified key.
		/// </summary>
		/// <param name="key">The key.</param>
		public DynValue Get(int key)
		{
			//Contract.Ensures(Contract.Result<DynValue>() != null);
			return RawGet(key) ?? DynValue.Nil;
		}

		/// <summary>
		/// Gets the value associated with the specified key.
		/// </summary>
		/// <param name="key">The key.</param>
		public DynValue Get(DynValue key)
		{
			//Contract.Ensures(Contract.Result<DynValue>() != null);
			return RawGet(key) ?? DynValue.Nil;
		}

		/// <summary>
		/// Gets the value associated with the specified key.
		/// (expressed as a <see cref="System.Object"/>).
		/// </summary>
		/// <param name="key">The key.</param>
		public DynValue Get(object key)
		{
			//Contract.Ensures(Contract.Result<DynValue>() != null);
			return RawGet(key) ?? DynValue.Nil;
		}

		/// <summary>
		/// Gets the value associated with the specified keys (expressed as an
		/// array of <see cref="System.Object"/>).
		/// This will marshall CLR and MoonSharp objects in the best possible way.
		/// Multiple keys can be used to access subtables.
		/// </summary>
		/// <param name="keys">The keys to access the table and subtables</param>
		public DynValue Get(params object[] keys)
		{
			//Contract.Ensures(Contract.Result<DynValue>() != null);
			return RawGet(keys) ?? DynValue.Nil;
		}

		#endregion

		#region RawGet

		/// <summary>
		/// t[key] without metamethods: nil when the table has no value for the key.
		/// </summary>
		internal LuaValue RawGetValue(string key)
		{
			int i = FindString(key, HashString(key));
			return (i >= 0) ? m_Entries[i].Value : LuaValue.Nil;
		}

		/// <summary>
		/// t[key] without metamethods: nil when the table has no value for the key.
		/// </summary>
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		internal LuaValue RawGetValue(int key)
		{
			LuaValue[] arr = m_Array;

			if (arr != null && (uint)(key - 1) < (uint)arr.Length)
				return arr[key - 1];

			return RawGetHashInt(key);
		}

		LuaValue RawGetHashInt(int key)
		{
			long[] list = m_List;

			if (list != null && (uint)(key - 1) < (uint)m_Prefix)
			{
				LuaValue value = default(LuaValue);
				value.Integer = list[key - 1];
				value.Type = ListType;
				return value;
			}

			int i = FindNumber(key, key);
			return (i >= 0) ? m_Entries[i].Value : LuaValue.Nil;
		}

		/// <summary>
		/// t[key] without metamethods: nil when the table has no value for the key.
		/// </summary>
		internal LuaValue RawGetValue(ref LuaValue key)
		{
			int i;

			switch (key.Type)
			{
				case DataType.String:
					return RawGetValue((string)key.Object);
				case DataType.Number:
					{
						double d = key.Number;
						int k = (int)d;

						if (k == d)
							return RawGetValue(k);

						i = FindNumber(d, HashNumber(d));
						break;
					}
				case DataType.Nil:
				case DataType.Void:
					return LuaValue.Nil;
				case LuaValue.IntegerType:
					{
						LuaValue floatKey;
						int k = (int)key.Integer;

						if (k == key.Integer)
							return RawGetValue(k);

						if (FloatKey(ref key, out floatKey))
							return RawGetValue(ref floatKey);

						i = FindOther(ref key, HashOther(ref key));
						break;
					}
				default:
					i = FindOther(ref key, HashOther(ref key));
					break;
			}

			return (i >= 0) ? m_Entries[i].Value : LuaValue.Nil;
		}

		/// <summary>
		/// Gets the value associated with the specified key,
		/// without bringing to Nil the non-existant values.
		/// </summary>
		/// <param name="key">The key.</param>
		public DynValue RawGet(string key)
		{
			LuaValue v = RawGetValue(key);
			return Out(ref v);
		}

		/// <summary>
		/// Gets the value associated with the specified key,
		/// without bringing to Nil the non-existant values.
		/// </summary>
		/// <param name="key">The key.</param>
		public DynValue RawGet(int key)
		{
			LuaValue v = RawGetValue(key);
			return Out(ref v);
		}

		/// <summary>
		/// Gets the value associated with the specified key,
		/// without bringing to Nil the non-existant values.
		/// </summary>
		/// <param name="key">The key.</param>
		public DynValue RawGet(DynValue key)
		{
			LuaValue k = key.ToLuaValue(m_Owner);
			LuaValue v = RawGetValue(ref k);
			return Out(ref v);
		}

		/// <summary>
		/// Gets the value associated with the specified key,
		/// without bringing to Nil the non-existant values.
		/// </summary>
		/// <param name="key">The key.</param>
		public DynValue RawGet(object key)
		{
			if (key == null)
				return null;

			if (key is string)
				return RawGet((string)key);

			if (key is int)
				return RawGet((int)key);

			return RawGet(DynValue.FromObject(OwnerScript, key));
		}

		/// <summary>
		/// Gets the value associated with the specified keys (expressed as an
		/// array of <see cref="System.Object"/>).
		/// This will marshall CLR and MoonSharp objects in the best possible way.
		/// Multiple keys can be used to access subtables.
		/// </summary>
		/// <param name="keys">The keys to access the table and subtables</param>
		public DynValue RawGet(params object[] keys)
		{
			if (keys == null || keys.Length <= 0)
				return null;

			object key;
			return ResolveMultipleKeys(keys, out key).RawGet(key);
		}

		#endregion

		#region Remove

		// Removes a key at once, dead or not, so it goes to the end of the order if it is set again; the
		// other dead keys stay until the next insert. True when the key had a value.
		bool RemoveEntry(int i, int intKey)
		{
			if (i < 0)
				return false;

			bool wasLive = m_Entries[i].Value.Type != DataType.Nil;
			Unlink(i);

			if (wasLive && intKey > 0 && intKey <= m_Length)
				CutLength(intKey);

			return wasLive;
		}

		/// <summary>
		/// Remove the value associated with the specified key from the table.
		/// </summary>
		/// <param name="key">The key.</param>
		/// <returns><c>true</c> if values was successfully removed; otherwise, <c>false</c>.</returns>
		public bool Remove(string key)
		{
			CheckWritable();
			MetaAbsent = 0;
			return RemoveEntry(FindString(key, HashString(key)), 0);
		}

		/// <summary>
		/// Remove the value associated with the specified key from the table.
		/// </summary>
		/// <param name="key">The key.</param>
		/// <returns><c>true</c> if values was successfully removed; otherwise, <c>false</c>.</returns>
		public bool Remove(int key)
		{
			CheckWritable();

			// Also for a key that the list has lost: it is a dead one of the array then, and goes.
			if (m_List != null && (uint)(key - 1) < (uint)Math.Max(m_Prefix, m_GrowSkip))
				LeaveList();

			LuaValue[] arr = m_Array;

			if (arr == null || (uint)(key - 1) >= (uint)arr.Length)
				return RemoveEntry(FindNumber(key, key), key);

			if (arr[key - 1].Type == DataType.Nil && arr[key - 1].Object == null)
				return false;

			bool wasLive = arr[key - 1].Type != DataType.Nil;

			if (key > m_Prefix)
			{
				// a key of the run has no entry
				int p = FindPointer(key);

				if (p >= 0)
					Unlink(p);
			}

			arr[key - 1].SetNil();

			if (wasLive && key <= m_Length)
				CutLength(key);

			return wasLive;
		}

		/// <summary>
		/// Remove the value associated with the specified key from the table.
		/// </summary>
		/// <param name="key">The key.</param>
		/// <returns><c>true</c> if values was successfully removed; otherwise, <c>false</c>.</returns>
		public bool Remove(DynValue key)
		{
			if (key.Type == DataType.Number)
			{
				double d = key.Number;
				int k = (int)d;

				if (k == d)
					return Remove(k);
			}

			if (key.Type == DataType.String)
				return Remove(key.String);

			CheckWritable();
			LuaValue lk = key.ToLuaValue(m_Owner);
			return RemoveEntry(FindKey(ref lk), 0);
		}

		/// <summary>
		/// Remove the value associated with the specified key from the table.
		/// </summary>
		/// <param name="key">The key.</param>
		/// <returns><c>true</c> if values was successfully removed; otherwise, <c>false</c>.</returns>
		public bool Remove(object key)
		{
			if (key is string)
				return Remove((string)key);

			if (key is int)
				return Remove((int)key);

			return Remove(DynValue.FromObject(OwnerScript, key));
		}

		/// <summary>
		/// Remove the value associated with the specified keys from the table.
		/// Multiple keys can be used to access subtables.
		/// </summary>
		/// <param name="key">The key.</param>
		/// <returns><c>true</c> if values was successfully removed; otherwise, <c>false</c>.</returns>
		public bool Remove(params object[] keys)
		{
			if (keys == null || keys.Length <= 0)
				return false;

			object key;
			return ResolveMultipleKeys(keys, out key).Remove(key);
		}

		#endregion

		#region Iteration

		// Finds the first live key at a position >= pos. Positions [0, m_Prefix) are the prefix keys, the
		// rest are entries and, from the entry of the run on, its keys.
		// The places that Advance looks at for all pairs: also those of keys that are gone.
		internal int Places { get { return m_Prefix + m_Count; } }

		bool Advance(ref int pos, ref LuaValue key, ref LuaValue value)
		{
			int head = m_Prefix;
			LuaValue[] arr = m_Array;

			if (arr == null && pos < head)
			{
				value.StoreObject(null);
				value.Integer = m_List[pos++];
				value.Type = ListType;
				key.SetNumber(pos);
				return true;
			}

			for (; pos < head; pos++)
			{
				if (arr[pos].Type != DataType.Nil)
				{
					key.SetNumber(pos + 1);
					value.Set(ref arr[pos]);
					pos++;
					return true;
				}
			}

			Entry[] entries = m_Entries;
			int run = (m_Flags & RunFlag) >> 2;
			int count = m_Count - run;

			for (int i = pos - head; i < count; i++)
			{
				DataType t = entries[i].Value.Type;

				if (t == DataType.Nil)
					continue;

				if (t == DataType.Void)
				{
					int k = entries[i].Hash;

					if (arr[k - 1].Type == DataType.Nil)
						continue;

					key.SetNumber(k);
					value.Set(ref arr[k - 1]);
				}
				else
				{
					entries[i].Key.Get(ref key);
					value.Set(ref entries[i].Value);
				}

				pos = head + i + 1;
				return true;
			}

			if (run != 0)
			{
				// the keys of the run take the positions from its entry's on
				int first = entries[count].Hash, end = entries[count].Next;

				for (int k = first + Math.Max(0, pos - head - count); k <= end; k++)
				{
					if (arr[k - 1].Type != DataType.Nil)
					{
						key.SetNumber(k);
						value.Set(ref arr[k - 1]);
						pos = head + count + k - first + 1;
						return true;
					}
				}
			}

			key.SetNil();
			value.SetNil();
			pos = int.MaxValue;
			return false;
		}

		// The position of a key for next(), or -1 when the key is not in the table. A long string adds what its
		// hash costs to steps: a place for 16 characters, as Processor.StringWork counts.
		// position is where Next said its caller is. A string that is the same object as the key there needs no hash
		// and no search; an entry that was removed or that moved, or of another table, holds another key.
		int PositionOf(ref LuaValue key, ref int steps, int position)
		{
			if (key.Type == DataType.String)
			{
				string s = (string)key.Object;
				int entry = position - 1 - m_Prefix;

				if ((uint)entry >= (uint)m_Count || !ReferenceEquals(m_Entries[entry].Key.Object, s))
				{
					if (s.Length >= 1024)
						steps = s.Length >> 4;

					entry = FindString(s, HashString(s));
				}

				return (entry >= 0) ? m_Prefix + entry : -1;
			}
			LuaValue floatKey;

			if (key.Type == LuaValue.IntegerType && FloatKey(ref key, out floatKey))
				key = floatKey;

			if (key.Type == DataType.Number && m_List != null)
			{
				int idx = GetIntegralKey(key.Number);

				// The keys that it has lost are known until a new one comes, as dead keys are.
				if (idx > 0 && (idx <= m_Prefix || idx <= m_GrowSkip))
					return idx - 1;
			}
			else if (key.Type == DataType.Number && m_Array != null)
			{
				int idx = GetIntegralKey(key.Number);

				if (idx > 0 && idx <= m_Array.Length)
				{
					if (idx <= m_Prefix)
						return (m_Array[idx - 1].Type != DataType.Nil || m_Array[idx - 1].Object != null) ? idx - 1 : -1;

					if ((m_Flags & RunFlag) != 0)
					{
						int first = m_Entries[m_Count - 1].Hash;

						if (idx >= first && idx <= m_Entries[m_Count - 1].Next)
							return IsAbsent(idx) ? -1 : m_Prefix + m_Count - 1 + idx - first;
					}

					int p = FindPointer(idx);
					return (p >= 0) ? m_Prefix + p : -1;
				}
			}

			int i = FindKey(ref key);

			// A loop can change the struct that is its key: the hash is another one, the object is the same.
			for (int k = position - 1 - m_Prefix, left = m_Count; i < 0 && key.Type == DataType.UserData && left > 0; left--, k++)
			{
				if ((uint)k >= (uint)m_Count)
					k = 0;

				if (ReferenceEquals(m_Entries[k].Key.Object, key.Object))
					i = k;

				steps++;
			}

			return (i >= 0) ? m_Prefix + i : -1;
		}

		/// <summary>
		/// The pair after <paramref name="key"/> (the first pair for nil); a nil <paramref name="nextKey"/> at
		/// the end of the table. False when the key is not in the table. <paramref name="steps"/> is how many
		/// places it looked at: many where a table held keys that are gone. <paramref name="position"/> is the
		/// caller's, of any table and 0 at first: where the last call was, which is where a loop goes on.
		/// </summary>
		internal bool Next(LuaValue key, ref LuaValue nextKey, ref LuaValue value, out int steps, ref int position)
		{
			int pos = 0;
			steps = 0;

			if (key.Type != DataType.Nil && key.Type != DataType.Void)
			{
				pos = PositionOf(ref key, ref steps, position);

				if (pos < 0)
				{
					nextKey.SetNil();
					value.SetNil();
					return false;
				}

				pos++;
			}

			int start = pos;
			Advance(ref pos, ref nextKey, ref value);
			position = pos;
			steps += Steps(start, pos);
			return true;
		}

		// How many places Advance looked at.
		int Steps(int start, int pos)
		{
			if (pos == int.MaxValue)
			{
				// the end: every place that was left
				pos = Math.Max(start, m_Prefix + m_Count);

				if ((m_Flags & RunFlag) != 0)
					pos += m_Entries[m_Count - 1].Next - m_Entries[m_Count - 1].Hash;
			}

			return pos - start;
		}

		/// <summary>
		/// <see cref="Next"/> in Luau's order: 1, 2 and so on up to the first key without a value, then the others in
		/// this table's order. <paramref name="sequence"/> is the loop's: 0 at the start, then how many keys of the
		/// first kind it had, complemented once those are done; ~0 when <see cref="Next"/> gives none of them again.
		/// </summary>
		internal bool NextInOrder(LuaValue key, ref int sequence, ref LuaValue nextKey, ref LuaValue value, out int steps, ref int position)
		{
			int pos;
			steps = 0;

			if (sequence >= 0)
			{
				value.Set(RawGetValue(sequence + 1));

				if (value.Type != DataType.Nil)
				{
					nextKey.SetNumber(++sequence);
					return true;
				}

				pos = Math.Min(sequence, m_Prefix);
				sequence = sequence <= m_Prefix ? ~0 : ~sequence;
			}
			else
			{
				pos = PositionOf(ref key, ref steps, position) + 1;

				if (pos == 0)
				{
					nextKey.SetNil();
					value.SetNil();
					return false;
				}
			}

			int start = pos;

			while (Advance(ref pos, ref nextKey, ref value) && nextKey.Type == DataType.Number
				&& nextKey.Number >= 1 && nextKey.Number <= ~sequence && nextKey.Number == (int)nextKey.Number)
			{
			}

			position = pos;
			steps += Steps(start, pos);
			return true;
		}

		/// <summary>
		/// Returns the next pair from a value
		/// </summary>
		public TablePair? NextKey(DynValue v)
		{
			LuaValue key = default(LuaValue), value = default(LuaValue);
			int steps, position = 0;

			if (!Next(v.ToLuaValue(m_Owner), ref key, ref value, out steps, ref position))
				return null;

			if (m_IntegerKeys)
				ToIntegerKey(ref key);

			return key.Type == DataType.Nil ? TablePair.Nil : new TablePair(key.ToDynValue(), value.ToDynValue());
		}

		IEnumerable<TablePair> EnumeratePairs()
		{
			int pos = 0;
			LuaValue key = default(LuaValue), value = default(LuaValue);

			while (Advance(ref pos, ref key, ref value))
			{
				if (m_IntegerKeys)
					ToIntegerKey(ref key);

				yield return new TablePair(key.ToDynValue(), value.ToDynValue());
			}
		}

		#endregion

		/// <summary>
		/// Gets the length of the "array part".
		/// </summary>
		public int Length
		{
			get { return (m_Flags & LengthOpenFlag) == 0 ? m_Length : FindBorder(); }
		}

		internal void InitNextArrayKeys(LuaValue val, bool lastpos)
		{
			if (val.Type == DataType.Tuple && lastpos)
			{
				DynValue tuple = val.TupleValue;

				if (tuple != null)
				{
					ReserveArray(tuple.Tuple.Length);

					foreach (DynValue v in tuple.Tuple)
						InitNextArrayKeys(v.ToLuaValue(), true);

					return;
				}
			}

			SetValue(++m_InitArray, val.ToScalar());
		}

		/// <summary>
		/// <see cref="InitNextArrayKeys"/> for the last positional values of a constructor, <paramref name="count"/> of
		/// them from <paramref name="first"/> on.
		/// </summary>
		internal void InitLastArrayKeys(LuaValue[] values, int first, int count)
		{
			ReserveArray(count);
			int k = 0;

			// Into a table without any: {...}.
			if (m_InitArray == 0 && m_Array == null && m_Entries == null && m_Prefix == 0 && count > 0 && IsNumber(ref values[first]))
			{
				DataType type = values[first].Type;

				if (type == LuaValue.IntegerType && (m_Flags & FloatsFlag) != 0)
					type = DataType.Nil; // they become floats, one by one

				while (k < count && values[first + k].Type == type)
					k++;

				if (k == count)
				{
					StartList(type, count);

					for (k = 0; k < count; k++)
						m_List[k] = values[first + k].Integer;

					m_InitArray = m_Prefix = m_Length = k;
					return;
				}

				k = 0;
			}

			if (m_InitArray == 0 && m_List == null && m_Entries == null && m_Prefix == 0 && count > 0 && values[first].Type != DataType.Nil
				&& (m_Array != null || TryGrowArrayFor(1)) && m_Array.Length >= count)
			{
				LuaValue[] array = m_Array;

				for (; k < count && values[first + k].Type != DataType.Nil && values[first + k].IsSingle; k++)
				{
					if (values[first + k].Object != null)
						CheckOwnership(ref values[first + k]);

					array[k].Set(ref values[first + k]);
				}

				m_InitArray = m_Prefix = m_Length = k;
			}

			for (; k < count; k++)
				InitNextArrayKeys(values[first + k], true);
		}

		/// <summary>
		/// Ends the positional values of a constructor. When one of them is nil, the length is the one Lua 5.2
		/// gives (luaH_getn on an array of that size): all of them if the last one has a value, else a border
		/// found by binary search. So #{f()} counts the values of an f that returns nil and a message. Lua
		/// rounds the size up from 17 values on and can then give another border; the rule here does not.
		/// </summary>
		internal void EndArrayKeys()
		{
			if (m_Length >= m_InitArray)
				return;

			int i = 0, j = m_InitArray;

			if (RawGetValue(j).Type != DataType.Nil)
			{
				OpenLength(j);
				return;
			}

			while (j - i > 1)
			{
				int m = (i + j) / 2;

				if (RawGetValue(m).Type == DataType.Nil)
					j = m;
				else
					i = m;
			}

			m_Length = i;
			m_Flags &= unchecked((byte)~LengthOpenFlag);
		}

		/// <summary>
		/// Gets the meta-table associated with this instance.
		/// </summary>
		public Table MetaTable
		{
			get { return m_MetaTable; }
			set
			{
				CheckWritable();

				// Two tables of one script, the usual case, need no check.
				if (value != null && (m_Owner == null || value.m_Owner != m_Owner))
					this.CheckScriptOwnership(value);

				if (value != null && (value.MetaAbsent & Processor.MetaMode) == 0 && (m_Flags & WeakListedFlag) == 0)
					NewMode(value);

				m_MetaTable = value;
			}
		}

		void NewMode(Table metatable)
		{
			LuaValue mode;

			if (Processor.RawGetMetamethod(metatable, "__mode", Processor.MetaMode, out mode) && m_Owner != null)
			{
				m_Owner.AddWeakTable(this);
				m_Flags |= WeakListedFlag;
			}
		}



		/// <summary>
		/// Enumerates the key/value pairs.
		/// </summary>
		/// <returns></returns>
		public IEnumerable<TablePair> Pairs
		{
			get
			{
				return EnumeratePairs();
			}
		}

		/// <summary>
		/// Enumerates the keys.
		/// </summary>
		/// <returns></returns>
		public IEnumerable<DynValue> Keys
		{
			get
			{
				foreach (TablePair p in EnumeratePairs())
					yield return p.Key;
			}
		}

		/// <summary>
		/// Enumerates the values
		/// </summary>
		/// <returns></returns>
		public IEnumerable<DynValue> Values
		{
			get
			{
				foreach (TablePair p in EnumeratePairs())
					yield return p.Value;
			}
		}
	}
}
