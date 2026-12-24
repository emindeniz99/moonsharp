using System;

namespace MoonSharp.Interpreter.Tree
{
	/// <summary>
	/// The identifiers of the code a Script compiled, one string per name, and the reserved words with their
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
		}

		// 1-based index of the first entry of each chain, 0 = empty
		int[] m_Buckets = new int[128];
		Entry[] m_Entries = new Entry[64];
		int m_Count;

		static readonly string[] s_Reserved =
		{
			"and", "break", "do", "else", "elseif", "end", "false", "for", "function", "goto", "if", "in",
			"local", "nil", "not", "or", "repeat", "return", "then", "true", "until", "while"
		};

		public NameTable()
		{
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
						return name;
					}
				}
			}

			type = TokenType.Name;
			return Add(code.Substring(start, length), hash, TokenType.Name);
		}

		string Add(string name, int hash, TokenType type)
		{
			if (m_Count == m_Entries.Length)
				Resize(m_Count * 2);

			int bucket = hash & (m_Buckets.Length - 1);
			m_Entries[m_Count] = new Entry { Name = name, Hash = hash, Next = m_Buckets[bucket] - 1, Type = type };
			m_Buckets[bucket] = ++m_Count;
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

		public int Count
		{
			get { return m_Count; }
		}

		/// <summary>
		/// Removes the names from number <paramref name="first"/> on, of a load that failed: nothing uses them, and a
		/// script could fill the memory with them.
		/// </summary>
		public void RemoveFrom(int first)
		{
			while (m_Count > first)
			{
				Entry last = m_Entries[--m_Count];
				m_Entries[m_Count] = default(Entry);
				m_Buckets[last.Hash & (m_Buckets.Length - 1)] = last.Next + 1; // the newest name leads its chain
			}

			if (m_Entries.Length >= 1024 && m_Count < m_Entries.Length / 16)
				Resize(m_Entries.Length / 8);
		}

		public string this[int number]
		{
			get { return m_Entries[number].Name; }
		}
	}
}
