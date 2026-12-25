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
	/// </summary>
	sealed class NameTable
	{
		struct Entry
		{
			public string Name;
			public int Hash;
			// next entry of the chain, -1 at the end
			public int Next;
			public TokenType Type;
			// the last load that used it
			public int Load;
		}

		// 1-based index of the first entry of each chain, 0 = empty
		int[] m_Buckets = new int[128];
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
				Add(word, Hash(word, 0, word.Length), Token.GetReservedTokenType(word).Value);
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
		/// that of a reserved word, or <see cref="TokenType.Name"/>. <paramref name="hash"/> is what
		/// <see cref="Hash"/> gives for the name; the lexer takes it while it reads the name.
		/// </summary>
		public string Get(string code, int start, int length, int hash, out TokenType type)
		{
			Entry[] entries = m_Entries;

			for (int i = m_Buckets[hash & (m_Buckets.Length - 1)] - 1; i >= 0; i = entries[i].Next)
			{
				string name = entries[i].Name;

				if (entries[i].Hash == hash && name.Length == length)
				{
					// One call for the name, not two reads for each of its characters.
					int k = string.CompareOrdinal(name, 0, code, start, length) == 0 ? length : 0;

					if (k == length)
					{
						type = entries[i].Type;

						if (entries[i].Load != m_Load)
						{
							entries[i].Load = m_Load;

							if (type == TokenType.Name && m_Used != null)
								m_Used.Add(name);
						}

						return name;
					}
				}
			}

			type = TokenType.Name;
			// It is not given back when the load fails or the chunk goes: the next measurement finds out. It can come now,
			// and make this table anew.
			m_Script.Charge(BytesOf(length));
			string added = Add(code.Substring(start, length), hash, TokenType.Name);

			if (m_Used != null)
				m_Used.Add(added);

			return added;
		}

		string Add(string name, int hash, TokenType type)
		{
			if (m_Count == m_Entries.Length)
				Resize(m_Count * 2);

			int bucket = hash & (m_Buckets.Length - 1);
			m_Entries[m_Count] = new Entry { Name = name, Hash = hash, Next = m_Buckets[bucket] - 1, Type = type, Load = m_Load };
			m_Buckets[bucket] = ++m_Count;
			m_Bytes += BytesOf(name.Length);
			return name;
		}

		void Resize(int size)
		{
			Array.Resize(ref m_Entries, size);
			m_Buckets = new int[size * 2];

			for (int i = 0; i < m_Count; i++)
			{
				int b = m_Entries[i].Hash & (m_Buckets.Length - 1);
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
				int hash = Hash(name, 0, name.Length);
				int i = m_Buckets[hash & (m_Buckets.Length - 1)] - 1;

				while (i >= 0 && !(m_Entries[i].Hash == hash && m_Entries[i].Name == name))
					i = m_Entries[i].Next;

				if (i >= 0)
					m_Entries[i].Load = m_Load;
				else
					Add(name, hash, TokenType.Name);
			}
		}
	}
}
