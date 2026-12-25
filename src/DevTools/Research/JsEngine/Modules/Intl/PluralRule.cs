using System;

namespace JsEngine
{
	// The numbers that the plural rules of a language ask about: https://unicode.org/reports/tr35/tr35-numbers.html#Operands
	struct Operands
	{
		public double N; // the size of the number
		public double I; // its whole part
		public int V, W; // decimals that can be seen, and without the zeros at the end
		public double F, T; // those decimals as whole numbers
		public int E; // the exponent of a compact number: 6 in 1M

		public double Of(char letter)
		{
			switch (letter)
			{
				case 'n': return N;
				case 'i': return I;
				case 'v': return V;
				case 'w': return W;
				case 'f': return F;
				case 't': return T;
				default: return E; // c and e are two names for one
			}
		}
	}

	static class PluralRule
	{
		public static readonly string[] Categories = { "zero", "one", "two", "few", "many", "other" };

		// Whether a rule holds: "n % 10 = 3..4 and n % 100 != 13,14 or v = 0", as CLDR writes it. "or" binds less than "and", and there are no brackets.
		public static bool Holds(string rule, ref Operands o)
		{
			int at = 0;

			while (true)
			{
				bool all = true;

				while (true)
				{
					all &= Relation(rule, ref at, ref o);

					if (!Word(rule, ref at, "and"))
						break;
				}

				if (all)
					return true;

				if (!Word(rule, ref at, "or"))
					return false;
			}
		}

		static bool Relation(string rule, ref int at, ref Operands o)
		{
			Space(rule, ref at);
			double value = o.Of(rule[at++]);
			Space(rule, ref at);

			if (rule[at] == '%')
			{
				at++;
				value %= Number(rule, ref at);
				Space(rule, ref at);
			}

			bool wanted = rule[at] != '!', found = false;
			at += wanted ? 1 : 2;

			do
			{
				double from = Number(rule, ref at), to = from;

				if (at + 1 < rule.Length && rule[at] == '.')
				{
					at += 2;
					to = Number(rule, ref at);
				}

				// 1.5 is in no range.
				found |= value >= from && value <= to && Math.Floor(value) == value;
			}
			while (at < rule.Length && rule[at++] == ',');

			return found == wanted;
		}

		static bool Word(string rule, ref int at, string word)
		{
			Space(rule, ref at);

			if (string.CompareOrdinal(rule, at, word, 0, word.Length) != 0)
				return false;

			at += word.Length;
			return true;
		}

		static void Space(string rule, ref int at)
		{
			while (at < rule.Length && rule[at] == ' ')
				at++;
		}

		static double Number(string rule, ref int at)
		{
			double n = 0;
			Space(rule, ref at);

			for (; at < rule.Length && rule[at] >= '0' && rule[at] <= '9'; at++)
				n = 10 * n + rule[at] - '0';

			return n;
		}
	}
}
