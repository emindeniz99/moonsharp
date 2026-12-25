using System;
using System.Globalization;
using System.Numerics;
using NUnit.Framework;

namespace MoonSharp.Interpreter.Tests.EndToEnd
{
	/// <summary>
	/// The digits of a double that need more than 128 bits, against System.Numerics.BigInteger.
	/// </summary>
	[TestFixture]
	public class ExactDigitsTests
	{
		// round(number * 10^decimals), halves to even
		private static string Expected(double number, int decimals)
		{
			long bits = BitConverter.DoubleToInt64Bits(number);
			int exponent = (int)(bits >> 52) & 0x7FF;
			BigInteger top = bits & 0xFFFFFFFFFFFFFL, bottom = BigInteger.One;
			top += exponent == 0 ? 0 : 1L << 52;
			exponent = Math.Max(exponent, 1) - 1075;
			top *= BigInteger.Pow(10, decimals);

			if (exponent > 0) top <<= exponent;
			else bottom <<= -exponent;

			BigInteger rest;
			BigInteger rounded = BigInteger.DivRem(top, bottom, out rest);
			int half = (rest * 2).CompareTo(bottom);

			if (half > 0 || (half == 0 && !rounded.IsEven))
				rounded += 1;

			string text = rounded.ToString(CultureInfo.InvariantCulture).PadLeft(decimals + 1, '0');
			return decimals == 0 ? text : text.Substring(0, text.Length - decimals) + "." + text.Substring(text.Length - decimals);
		}

		[Test]
		public void Digits_OfAnyDouble_AreExact()
		{
			Script s = new Script();
			DynValue format = s.DoString("return function(x, n) return string.format('%.' .. n .. 'f', x) end");
			Random random = new Random(7);
			double[] edges = { 0.5, 1.5, 2.5, double.Epsilon, 2.2250738585072014E-308, double.MaxValue, 1e22, 1e23, 18446744073709551616.0, 1e300,
				Math.Pow(2, -60), 3 * Math.Pow(2, -60), Math.Pow(2, 64) * 5, Math.Pow(2, 32), Math.Pow(2, 96), 9.5367431640625e-07 };

			for (int i = 0; i < 1500; i++)
			{
				double x;

				if (i >= edges.Length * 40)
				{
					x = BitConverter.Int64BitsToDouble((long)(random.NextDouble() * long.MaxValue));

					if (double.IsNaN(x) || double.IsInfinity(x))
						continue;
				}
				else
				{
					x = edges[i / 40];
				}

				int decimals = i < edges.Length * 40 ? i % 40 * 5 / 2 : random.Next(100);
				Assert.AreEqual(Expected(x, decimals), s.Call(format, x, decimals).String, x.ToString("R", CultureInfo.InvariantCulture) + " with " + decimals);
			}
		}

		// The last exact decimal of m * 2^-n is a 5, so one decimal less is always a half.
		[Test]
		public void Digits_OfAHalf_GoToTheEvenNumber()
		{
			Script s = new Script();
			DynValue format = s.DoString("return function(x, n) return string.format('%.' .. n .. 'f', x) end");

			for (int n = 40; n < 100; n++)
				for (int m = 1; m < 16; m += 2)
				{
					double x = m * Math.Pow(2, -n);
					Assert.AreEqual(Expected(x, n - 1), s.Call(format, x, n - 1).String);
				}
		}
	}
}
