using System.Runtime.CompilerServices;
using MoonSharp.Interpreter.Interop.BasicDescriptors;

namespace MoonSharp.Interpreter.Execution.VM
{
	// How an access names its key: t[k] and t["name"], t.name, or t[a, b], which only an object takes. A type with an indexer of
	// strings tells the first two apart.
	internal enum IndexKind : byte { Value, Name, Several }

	/// <summary>
	/// The inline cache of one instruction that reads or writes a field or global with a constant string
	/// key: the path the last lookup took, so the next one skips the hash lookups. It is keyed by layout,
	/// not by table: the holder of the key is checked by trying the cached entry index, which every table
	/// that got the same keys in the same order shares (Luau's slot prediction, stage B of T1 in
	/// docs/research/luau.md), so one site over many objects of one shape hits. The tables passed on the
	/// way through __index are checked by identity (<see cref="Table.StampedShape"/>: the same table, no
	/// key added, no entries moved) or, for another table, by looking the key up in it; their metatables by
	/// identity or by their "__index" entry. Every check reads the tables themselves, so no change to a
	/// table can leave a stale hit, and the cache keeps no table alive.
	/// </summary>
	internal sealed class FieldCache
	{
		internal const int MaxDepth = 4;

		const string IndexKey = "__index";
		static readonly int s_IndexHash = Table.StringHash(IndexKey);

		// A table that did not hold the key: the lookup went on to the table its metatable's __index names.
		internal struct Level
		{
			internal long Shape;
			// the key's dead entry in that table, or -1 when it had none
			internal int DeadEntry;
			// the shape of its metatable, and the entry of "__index" there
			internal long MetaShape;
			internal int IndexEntry;
		}

		readonly string m_Key;
		readonly int m_Hash;

		// Levels passed before the holder; null until a lookup goes through __index.
		Level[] m_Levels;
		// -1: nothing cached
		int m_Depth = -1;
		// the entry of the key in the holder, and the string that is the key there: a name that C# registered is not the
		// object of the chunk's constant, and comparing the characters of the two costs more than the rest of the read
		int m_Entry;
		string m_EntryKey;

		// For obj:Method() on a userdata: the callback that serves the method for every object, and what the
		// name was looked up in: the descriptor, the version of its members and the fuzzy matching flags.
		CallbackFunction m_Method;
		// The same for obj.Property and obj.Field, and a store in one: the member.
		IValueMemberDescriptor m_Value;
		DispatchingUserDataDescriptor m_MethodDescriptor;
		int m_MethodVersion;
		FuzzySymbolMatchingBehavior m_MethodFuzzy;

		/// <summary>
		/// The callback of the method called on <paramref name="ud"/>, when the last call here was of an object with
		/// the same descriptor; else null.
		/// </summary>
		internal CallbackFunction MethodOf(UserData ud)
		{
			DispatchingUserDataDescriptor d = m_MethodDescriptor;
			return d != null && d == ud.Descriptor && d.MembersVersion == m_MethodVersion
				&& Script.GlobalOptions.FuzzySymbolMatching == m_MethodFuzzy ? m_Method : null;
		}

		/// <summary>
		/// Caches the callback of the method <paramref name="descriptor"/> has under the key, and returns it; null
		/// when it has none.
		/// </summary>
		internal CallbackFunction LookupMethod(DispatchingUserDataDescriptor descriptor)
		{
			m_MethodVersion = descriptor.MembersVersion;
			m_MethodFuzzy = Script.GlobalOptions.FuzzySymbolMatching;
			m_Value = null;
			m_Method = descriptor.FindMethodForCall(m_Key);
			m_MethodDescriptor = (m_Method != null) ? descriptor : null;
			return m_Method;
		}

		/// <summary>
		/// The field or property that is read or written on <paramref name="ud"/>, as <see cref="MethodOf"/>.
		/// </summary>
		internal IValueMemberDescriptor ValueOf(UserData ud)
		{
			DispatchingUserDataDescriptor d = m_MethodDescriptor;
			return d != null && d == ud.Descriptor && d.MembersVersion == m_MethodVersion
				&& Script.GlobalOptions.FuzzySymbolMatching == m_MethodFuzzy ? m_Value : null;
		}

		/// <summary>
		/// Caches the field or property that a descriptor has under the key, and returns it; null when it has none.
		/// </summary>
		internal IValueMemberDescriptor LookupValue(DispatchingUserDataDescriptor descriptor, bool store)
		{
			m_MethodVersion = descriptor.MembersVersion;
			m_MethodFuzzy = Script.GlobalOptions.FuzzySymbolMatching;
			m_Method = null;
			m_Value = descriptor.FindValueMember(m_Key, store);
			m_MethodDescriptor = (m_Value != null) ? descriptor : null;
			return m_Value;
		}

		internal FieldCache(string key)
		{
			m_Key = m_EntryKey = key;
			m_Hash = Table.StringHash(key);
		}

		internal string Key
		{
			get { return m_Key; }
		}

		DynValue m_KeyValue;

		// The key as a C# object gets it, made when the first one does.
		internal DynValue KeyValue
		{
			get { return m_KeyValue ?? (m_KeyValue = DynValue.NewString(m_Key)); }
		}

		/// <summary>
		/// Whether <paramref name="key"/> is the string this cache was made for, the same object.
		/// </summary>
		internal bool IsFor(object key)
		{
			return ReferenceEquals(m_Key, key);
		}

		/// <summary>
		/// The value of a lookup of the key starting at <paramref name="t"/>, through tables only: raw reads and
		/// __index tables. It follows the cached path; where the path does not fit, the lookup goes on from the
		/// table it reached and caches what it finds. False, with <paramref name="value"/> unchanged, when it meets
		/// something the cache does not cover: the caller then runs the general lookup.
		/// </summary>
		internal bool TryGet(Table t, ref LuaValue value)
		{
			// With nothing cached (depth -1) the entry is tried on t itself: the check is exact anyway.
			return m_Depth <= 0 ? t.ReadEntry(this, m_Entry, m_EntryKey, ref value) : Follow(t, ref value);
		}

		/// <summary>
		/// The entry has another key object, which can have the same text: tables that a script fills with strings it cut out of
		/// a text, or that JSON filled, have keys of their own.
		/// </summary>
		[MethodImpl(MethodImplOptions.NoInlining)]
		internal bool CompareText(Table t, ref LuaValue value)
		{
			return t.TryGetEntry(m_Entry, m_EntryKey, ref value) || Follow(t, ref value);
		}

		internal bool Follow(Table t, ref LuaValue value)
		{
			int depth = m_Depth;
			int k = 0;

			for (; k < depth; k++)
			{
				ref Level l = ref m_Levels[k];

				// The same table, unchanged, still has its dead entry for the key, or none.
				int e = (t.Shape == l.Shape) ? l.DeadEntry : t.FindStringEntry(m_Key, m_Hash);

				if (e >= 0)
				{
					ref LuaValue v = ref t.EntryValue(e);

					if (v.Type != DataType.Nil)
					{
						value.Set(ref v);
						SetHolder(t, k, e);
						return true;
					}
				}

				Table m = t.MetaTable;
				LuaValue h = default(LuaValue);

				if (m == null)
					goto miss;

				// The same metatable, unchanged, still has "__index" in that entry; another one is checked.
				if (m.Shape == l.MetaShape)
					h = m.EntryValue(l.IndexEntry);
				else if (!m.TryGetEntry(l.IndexEntry, IndexKey, ref h))
					goto miss;

				if (h.Type != DataType.Table)
					goto miss;

				t = (Table)h.Object;
			}

			if (depth > 0 && t.TryGetEntry(m_Entry, m_EntryKey, ref value))
				return true;

			miss:
			return Lookup(t, k, ref value);
		}

		/// <summary>
		/// The part of <see cref="TrySet"/> without a hash lookup: the cached entry only.
		/// </summary>
		internal bool TrySetCached(Table t, ref LuaValue value)
		{
			return t.TrySetEntry(m_Entry, m_EntryKey, ref value);
		}

		/// <summary>
		/// Stores <paramref name="value"/> (not nil) when <paramref name="t"/> has a value for the key in the
		/// cached entry, or else anywhere (which is cached then); false when it has none.
		/// </summary>
		internal bool TrySet(Table t, ref LuaValue value)
		{
			if (t.TrySetEntry(m_Entry, m_EntryKey, ref value))
				return true;

			int e = t.FindStringEntry(m_Key, m_Hash);

			if (e < 0 || !t.TrySetEntry(e, m_Key, ref value))
				return false;

			SetHolder(t, 0, e);
			return true;
		}

		/// <summary>
		/// Stores the key, which <paramref name="t"/> has no value for, with <paramref name="value"/> (not nil).
		/// </summary>
		internal void Add(Table t, ref LuaValue value)
		{
			t.SetString(m_Key, m_Hash, value);
		}

		internal void Add(Table t, LuaValue value)
		{
			t.SetString(m_Key, m_Hash, value);
		}

		/// <summary>
		/// Set once a lookup reached something the cache does not cover (an __index that is not a table, or
		/// more than <see cref="MaxDepth"/> levels): the instruction then stops trying the cache.
		/// </summary>
		internal bool Disabled;

		// The rest of a lookup that reached t after `depth` levels: hash lookups, and caches the path. True with
		// the value (nil when no table has it and the last has no __index).
		bool Lookup(Table t, int depth, ref LuaValue value)
		{
			for (; !Disabled; depth++)
			{
				int e = t.FindStringEntry(m_Key, m_Hash);

				if (e >= 0)
				{
					ref LuaValue v = ref t.EntryValue(e);

					if (v.Type != DataType.Nil)
					{
						value.Set(ref v);
						SetHolder(t, depth, e);
						return true;
					}
				}

				Table m = t.MetaTable;
				int ie = (m != null) ? m.FindStringEntry(IndexKey, s_IndexHash) : -1;
				LuaValue h = (ie >= 0) ? m.EntryValue(ie) : LuaValue.Nil;

				if (h.Type == DataType.Nil)
				{
					m_Depth = -1;
					value.SetNil();
					return true;
				}

				if (h.Type != DataType.Table || depth == MaxDepth)
				{
					// The entry that the last table left would be tried first from now on, and never be changed.
					m_Depth = -1;
					m_Entry = 0;
					Disabled = true;
					break;
				}

				if (m_Levels == null)
					m_Levels = new Level[MaxDepth];

				ref Level l = ref m_Levels[depth];
				l.Shape = t.StampedShape;
				l.DeadEntry = e;
				l.MetaShape = m.StampedShape;
				l.IndexEntry = ie;

				t = (Table)h.Object;
			}

			return false;
		}

		void SetHolder(Table t, int depth, int entry)
		{
			m_Depth = depth;
			m_Entry = entry;
			string key = t.KeyText(entry);

			if (WriteBarrier.IsFree || !ReferenceEquals(m_EntryKey, key))
				m_EntryKey = key;
		}
	}
}
