using System;
using System.Collections.Generic;
using MoonSharp.Interpreter.DataStructs;
using MoonSharp.Interpreter.Execution.VM;

namespace MoonSharp.Interpreter.Tree
{
	/// <summary>
	/// The identifiers of the chunks that a Script holds, one string per name, and the reserved words with their
	/// token types. A name is looked up by its characters in the source, so one that was seen before, or a
	/// reserved word, costs no new string. The hash has the secret of the tables (<see cref="Table.Mix"/>):
	/// a source cannot be written so that its names share one chain.
	/// <para>
	/// The key of a name of up to sixteen ASCII characters is these characters, a byte each, in two numbers: equal keys are equal names, and
	/// no string is compared. Any other name has the key 0, and its characters are.
	/// </para>
	/// </summary>
	sealed class NameTable
	{
		internal const int KeyLength = 16;

		struct Entry
		{
			public ulong Key, Key2;
			public string Name;
			public int Hash;
			// next entry of the chain, -1 at the end
			public int Next;
			public TokenType Type;
			// the last load that used it
			public int Load;
		}

		// 1-based index of the first entry of each chain, 0 = empty. The place of a hash is in its upper bits: those of a product, as
		// Hash gives it, depend on every character of the key.
		int[] m_Buckets = new int[128];
		int m_Shift = 25;
		readonly ulong m_Factor = Table.HashSeed, m_Factor2 = Table.HashSeed2;
		Entry[] m_Entries = new Entry[64];
		int m_Count;
		int m_Load;
		// The names of the running load, each once; null for one that is not a chunk.
		List<string> m_Used;
		readonly Script m_Script;
		// What the names hold, and how much of it asks for Keep: nothing else drops the names of chunks that are gone
		// from a Script without a memory limit.
		long m_Bytes, m_FullAt = MinimumFull;
		const int MinimumFull = 1 << 17;

		static readonly string[] s_Reserved =
		{
			"and", "break", "do", "else", "elseif", "end", "false", "for", "function", "goto", "if", "in",
			"local", "nil", "not", "or", "repeat", "return", "then", "true", "until", "while"
		};

		public NameTable(Script script)
		{
			m_Script = script;

			foreach (string word in s_Reserved)
				Add(word, Token.GetReservedTokenType(word).Value);
		}

		// The key of a string that is a name, as Lexer.ReadNameToken takes it while it reads one. Returns the hash.
		int KeyOf(string name, out ulong key, out ulong key2)
		{
			key = key2 = 0;

			for (int k = 0; k < name.Length; k++)
			{
				if (name[k] > '~' || k == KeyLength)
				{
					key = key2 = 0;
					return Hash(name, 0, name.Length);
				}

				if (k < 8)
					key = key << 8 | name[k];
				else
					key2 = key2 << 8 | name[k];
			}

			return Hash(key, key2);
		}

		// A secret factor for each number: whatever two keys are, few pairs of factors bring them to one place.
		int Hash(ulong key, ulong key2)
		{
			return (int)((key * m_Factor + key2 * m_Factor2) >> 32);
		}

		static int Hash(string code, int start, int length)
		{
			uint p0 = (uint)Table.HashSeed, p1 = (uint)(Table.HashSeed >> 32);
			int last = start + length - 1, i = start;

			for (; i < last; i += 2)
			{
				p0 += code[i] | (uint)code[i + 1] << 16;
				Table.Mix(ref p0, ref p1);
			}

			if (i == last)
				p0 += code[i];

			Table.Mix(ref p0, ref p1);
			return (int)(p0 ^ p1);
		}

		/// <summary>
		/// The string of the name at <paramref name="start"/> of <paramref name="code"/>, and its token type:
		/// that of a reserved word, or <see cref="TokenType.Name"/>. The keys are those of the name, 0 for one that has none.
		/// </summary>
		public string Get(string code, int start, int length, ulong key, ulong key2, out TokenType type)
		{
			int hash = key != 0 ? Hash(key, key2) : Hash(code, start, length);
			Entry[] entries = m_Entries;

			for (int i = m_Buckets[(int)((uint)hash >> m_Shift)] - 1; i >= 0; i = entries[i].Next)
			{
				ref Entry e = ref entries[i];

				if (e.Key == key && e.Key2 == key2
					&& (key != 0 || (e.Hash == hash && e.Name.Length == length && string.CompareOrdinal(e.Name, 0, code, start, length) == 0)))
				{
					type = e.Type;

					if (e.Load != m_Load)
					{
						e.Load = m_Load;

						if (type == TokenType.Name && m_Used != null)
							m_Used.Add(e.Name);
					}

					return e.Name;
				}
			}

			type = TokenType.Name;
			// It is not given back when the load fails or the chunk goes: the next measurement finds out. It can come now,
			// and make this table anew.
			m_Script.Charge(BytesOf(length));
			string added = Add(code.Substring(start, length), TokenType.Name);

			if (m_Used != null)
				m_Used.Add(added);

			return added;
		}

		string Add(string name, TokenType type)
		{
			if (m_Count == m_Entries.Length)
				Resize(m_Count * 2);

			Entry e = new Entry { Name = name, Type = type, Load = m_Load };
			e.Hash = KeyOf(name, out e.Key, out e.Key2);
			int bucket = (int)((uint)e.Hash >> m_Shift);
			e.Next = m_Buckets[bucket] - 1;
			m_Entries[m_Count] = e;
			m_Buckets[bucket] = ++m_Count;
			m_Bytes += BytesOf(name.Length);
			return name;
		}

		void Resize(int size)
		{
			Array.Resize(ref m_Entries, size);
			m_Buckets = new int[size * 2];

			for (m_Shift = 32; 1L << 32 - m_Shift < m_Buckets.Length; m_Shift--) { }

			for (int i = 0; i < m_Count; i++)
			{
				int b = (int)((uint)m_Entries[i].Hash >> m_Shift);
				m_Entries[i].Next = m_Buckets[b] - 1;
				m_Buckets[b] = i + 1;
			}
		}

		static long BytesOf(int length)
		{
			return MemoryMeter.NameBytes + MemoryMeter.StringBytes(length);
		}

		/// <summary>
		/// The names of the load that runs go to <paramref name="used"/> from now on. Returns the list before.
		/// </summary>
		public List<string> Use(List<string> used)
		{
			List<string> before = m_Used;
			m_Used = used;
			m_Load++;
			return before;
		}

		public bool IsFull
		{
			get { return m_Bytes > m_FullAt; }
		}

		/// <summary>
		/// Keeps the names that <paramref name="chunks"/> and <paramref name="loading"/> use, and forgets the others. A
		/// chunk that is not among them can still have its strings; later chunks only do not share them. Returns the bytes
		/// of the names; the long ones go to <paramref name="meter"/>, because the script can hold them too.
		/// </summary>
		public long Keep(List<ByteCode> chunks, GrowingArray<ByteCode> loading, MemoryMeter meter = null)
		{
			m_Load++;

			foreach (ByteCode chunk in chunks)
				Mark(chunk.Names);

			for (int k = 0; k < loading.Count; k++)
				Mark(loading[k].Names);

			int count = s_Reserved.Length;
			long bytes = 0;

			for (int i = count; i < m_Count; i++)
			{
				if (m_Entries[i].Load != m_Load)
					continue;

				string name = m_Entries[i].Name;
				m_Entries[count++] = m_Entries[i];
				bytes += BytesOf(name.Length);

				if (meter != null && name.Length >= 64)
				{
					bytes -= MemoryMeter.StringBytes(name.Length);
					meter.Add(name);
				}
			}

			Array.Clear(m_Entries, count, m_Count - count);
			m_Count = count;
			int size = m_Entries.Length;

			while (size > 64 && count < size / 4)
				size /= 2;

			Resize(size);
			m_Bytes = 0;

			for (int i = 0; i < count; i++)
				m_Bytes += BytesOf(m_Entries[i].Name.Length);

			// Looking for the names costs as much as the chunks there are, and every load leaves an entry in the Script.
			m_FullAt = Math.Max(MinimumFull, 2 * m_Bytes + 32L * m_Script.SourceCodeCount);
			m_Load++;
			return bytes;
		}

		void Mark(List<string> names)
		{
			foreach (string name in names)
			{
				ulong key, key2;
				int hash = KeyOf(name, out key, out key2);
				int i = m_Buckets[(int)((uint)hash >> m_Shift)] - 1;

				while (i >= 0 && !(m_Entries[i].Hash == hash && m_Entries[i].Name == name))
					i = m_Entries[i].Next;

				if (i >= 0)
					m_Entries[i].Load = m_Load;
				else
					Add(name, TokenType.Name);
			}
		}
	}
}
