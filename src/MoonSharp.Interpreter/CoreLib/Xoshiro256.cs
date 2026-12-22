namespace MoonSharp.Interpreter.CoreLib
{
	/// <summary>
	/// The generator behind math.random: xoshiro256** 1.0 by David Blackman and Sebastiano Vigna
	/// (https://prng.di.unimi.it/xoshiro256starstar.c), seeded and scaled as Lua 5.4 does (lmathlib.c), so a
	/// seed gives the sequence of Lua 5.4. It uses 64-bit integers only: every runtime computes the same
	/// numbers, which System.Random does not promise.
	/// </summary>
	internal sealed class Xoshiro256
	{
		private ulong m_S0, m_S1, m_S2, m_S3;

		public void Seed(ulong n1, ulong n2)
		{
			m_S0 = n1;
			m_S1 = 0xff; // the state must not be all zeros
			m_S2 = n2;
			m_S3 = 0;

			// The first numbers depend on few bits of the seed.
			for (int i = 0; i < 16; i++)
				Next();
		}

		public ulong Next()
		{
			ulong result = RotateLeft(m_S1 * 5, 7) * 9;
			ulong t = m_S1 << 17;

			m_S2 ^= m_S0;
			m_S3 ^= m_S1;
			m_S1 ^= m_S2;
			m_S0 ^= m_S3;
			m_S2 ^= t;
			m_S3 = RotateLeft(m_S3, 45);

			return result;
		}

		/// <summary>
		/// A multiple of 2^-53 in [0, 1).
		/// </summary>
		public double NextDouble()
		{
			return (long)(Next() >> 11) * (1.0 / (1L << 53));
		}

		/// <summary>
		/// A whole number in [0, max], each with the same probability. Numbers of max's bit length are drawn
		/// until one fits; more than half of them do unless they all do.
		/// </summary>
		public ulong NextUpTo(ulong max)
		{
			ulong mask = max;
			mask |= mask >> 1;
			mask |= mask >> 2;
			mask |= mask >> 4;
			mask |= mask >> 8;
			mask |= mask >> 16;
			mask |= mask >> 32;

			ulong n;

			do n = Next() & mask;
			while (n > max);

			return n;
		}

		private static ulong RotateLeft(ulong x, int bits)
		{
			return (x << bits) | (x >> (64 - bits));
		}
	}
}
