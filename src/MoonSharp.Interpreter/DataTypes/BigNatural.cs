using System;

namespace MoonSharp.Interpreter
{
	/// <summary>
	/// A whole number of any size, for the exact digits of a double. It changes in place, and divides only by powers of 2
	/// and 10. System.Numerics.BigInteger does as much and brings 34 KB of code into a player.
	/// </summary>
	internal sealed class BigNatural
	{
		const uint BILLION = 1000000000; // the largest power of ten in 32 bits

		private uint[] m_Words = new uint[40]; // from the lowest
		private int m_Count; // without zeros at the top

		public BigNatural(ulong value)
		{
			m_Words[0] = (uint)value;
			m_Words[1] = (uint)(value >> 32);
			m_Count = 2;
			Trim();
		}

		/// <summary>
		/// The lowest 64 bits.
		/// </summary>
		public ulong Low
		{
			get { return (m_Count > 1 ? (ulong)m_Words[1] << 32 : 0) | (m_Count > 0 ? m_Words[0] : 0); }
		}

		private void Trim()
		{
			while (m_Count > 0 && m_Words[m_Count - 1] == 0)
				m_Count--;
		}

		private void Append(uint word)
		{
			if (m_Count == m_Words.Length)
				Array.Resize(ref m_Words, m_Count * 2);

			m_Words[m_Count++] = word;
		}

		private void Multiply(uint factor)
		{
			ulong carry = 0;

			for (int i = 0; i < m_Count; i++)
			{
				carry += (ulong)m_Words[i] * factor;
				m_Words[i] = (uint)carry;
				carry >>= 32;
			}

			if (carry != 0)
				Append((uint)carry);
		}

		/// <summary>
		/// Leaves the quotient and returns the remainder.
		/// </summary>
		private uint Divide(uint divisor)
		{
			ulong rest = 0;

			for (int i = m_Count - 1; i >= 0; i--)
			{
				rest = rest << 32 | m_Words[i];
				ulong quotient = rest / divisor;
				m_Words[i] = (uint)quotient;
				rest -= quotient * divisor;
			}

			Trim();
			return (uint)rest;
		}

		private static uint SmallPowerOf10(int exponent)
		{
			uint power = 1;

			for (; exponent > 0; exponent--)
				power *= 10;

			return power;
		}

		public void MultiplyByPowerOf10(int exponent)
		{
			for (; exponent >= 9; exponent -= 9)
				Multiply(BILLION);

			Multiply(SmallPowerOf10(exponent));
		}

		/// <summary>
		/// Returns whether there was a remainder.
		/// </summary>
		public bool DivideByPowerOf10(int exponent)
		{
			bool lost = false;

			for (; exponent >= 9 && m_Count > 0; exponent -= 9)
				lost |= Divide(BILLION) != 0;

			return m_Count > 0 && Divide(SmallPowerOf10(exponent)) != 0 || lost;
		}

		public void ShiftLeft(int bits)
		{
			Multiply(1u << (bits & 31));
			int words = bits >> 5;

			if (words == 0 || m_Count == 0)
				return;

			int count = m_Count;

			for (int i = 0; i < words; i++)
				Append(0);

			Array.Copy(m_Words, 0, m_Words, words, count);
			Array.Clear(m_Words, 0, words);
		}

		/// <summary>
		/// Returns whether a bit that was not 0 fell out.
		/// </summary>
		public bool ShiftRight(int bits)
		{
			int words = Math.Min(bits >> 5, m_Count);
			bool lost = false;

			for (int i = 0; i < words; i++)
				lost |= m_Words[i] != 0;

			m_Count -= words;
			Array.Copy(m_Words, words, m_Words, 0, m_Count);
			return m_Count > 0 && Divide(1u << (bits & 31)) != 0 || lost;
		}

		public void AddOne()
		{
			for (int i = 0; i < m_Count; i++)
				if (++m_Words[i] != 0)
					return;

			Append(1);
		}

		/// <summary>
		/// Takes away a number that is not larger.
		/// </summary>
		public void Subtract(BigNatural other)
		{
			long borrow = 0;

			for (int i = 0; i < m_Count; i++)
			{
				borrow += (long)m_Words[i] - (i < other.m_Count ? other.m_Words[i] : 0);
				m_Words[i] = (uint)borrow;
				borrow >>= 32;
			}

			Trim();
		}

		public int CompareTo(BigNatural other)
		{
			if (m_Count != other.m_Count)
				return m_Count < other.m_Count ? -1 : 1;

			for (int i = m_Count - 1; i >= 0; i--)
				if (m_Words[i] != other.m_Words[i])
					return m_Words[i] < other.m_Words[i] ? -1 : 1;

			return 0;
		}

		/// <summary>
		/// More characters than the digits need.
		/// </summary>
		public int DigitsAtMost
		{
			get { return m_Count * 10 + 9; }
		}

		/// <summary>
		/// Writes the digits to the start of the buffer and returns their number. The number itself is 0 then.
		/// </summary>
		public int TakeDigits(char[] buffer)
		{
			int end = DigitsAtMost, at = end;

			do
			{
				uint nine = Divide(BILLION);

				for (int i = 0; i < 9; i++, nine /= 10)
					buffer[--at] = (char)('0' + nine % 10);
			}
			while (m_Count > 0);

			while (at < end - 1 && buffer[at] == '0')
				at++;

			Array.Copy(buffer, at, buffer, 0, end - at);
			return end - at;
		}
	}
}
