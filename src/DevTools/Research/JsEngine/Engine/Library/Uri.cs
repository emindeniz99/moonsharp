using System.Text;

namespace JsEngine
{
	// encodeURI, decodeURI, both with Component, escape and unescape. Not with System.Uri, which is 90 KB of a player.
	sealed partial class Runtime
	{
		const string UriMarks = "-_.!~*'()", UriReserved = ";/?:@&=+$,#", Hex = "0123456789ABCDEF";

		void SetupUri()
		{
			Method(Global, "encodeURI", 1, (r, at, n, to) => r.Encode(at, n, to, UriMarks + UriReserved, true));
			Method(Global, "encodeURIComponent", 1, (r, at, n, to) => r.Encode(at, n, to, UriMarks, true));
			Method(Global, "escape", 1, (r, at, n, to) => r.Encode(at, n, to, "@*_+-./", false));
			Method(Global, "decodeURI", 1, (r, at, n, to) => r.Decode(at, n, to, UriReserved, true));
			Method(Global, "decodeURIComponent", 1, (r, at, n, to) => r.Decode(at, n, to, "", true));
			Method(Global, "unescape", 1, (r, at, n, to) => r.Decode(at, n, to, "", false));
		}

		static int HexDigit(char c)
		{
			int letter = c | 0x20;
			return c >= '0' && c <= '9' ? c - '0' : letter >= 'a' && letter <= 'f' ? letter - 'a' + 10 : -1;
		}

		// The number that so many digits at `at` are, or -1.
		static int HexAt(string s, int at, int digits)
		{
			if (at + digits > s.Length)
				return -1;

			int number = 0;

			for (int k = 0; k < digits; k++)
			{
				int digit = HexDigit(s[at + k]);

				if (digit < 0)
					return -1;

				number = 16 * number + digit;
			}

			return number;
		}

		static void AddByte(StringBuilder b, int value) { b.Append('%').Append(Hex[value >> 4]).Append(Hex[value & 15]); }

		bool FailUri() { return Fail("URIError", "URI malformed"); }

		// isUri: bytes of UTF-8, otherwise escape's %uXXXX. Plain letters, digits and what is in `plain` stay.
		bool Encode(int at, int count, int to, string plain, bool isUri)
		{
			string s;
			Value v = Argument(at, count, 0);

			if (!ToText(ref v, out s))
				return false;

			StringBuilder b = null;
			int from = 0;

			for (int k = 0; k < s.Length; k++)
			{
				int c = s[k];

				if ((k & 255) == 255 && !(Work(256) && Room(1024)))
					return false;

				if (c >= '0' && c <= '9' || (c | 0x20) >= 'a' && (c | 0x20) <= 'z' || c < 128 && plain.IndexOf((char)c) >= 0)
					continue;

				b = b ?? TakeBuilder();
				b.Append(s, from, k - from);

				if (!isUri)
				{
					if (c > 255)
					{
						b.Append("%u").Append(Hex[c >> 12]).Append(Hex[c >> 8 & 15]).Append(Hex[c >> 4 & 15]).Append(Hex[c & 15]);
					}
					else
						AddByte(b, c);
				}
				else if (c < 0x80)
					AddByte(b, c);
				else
				{
					if (char.IsSurrogate((char)c))
					{
						if (!char.IsHighSurrogate((char)c) || k + 1 == s.Length || !char.IsLowSurrogate(s[k + 1]))
							return FailUri();

						c = char.ConvertToUtf32((char)c, s[++k]);
						AddByte(b, 0xF0 | c >> 18);
						AddByte(b, 0x80 | c >> 12 & 63);
					}
					else if (c >= 0x800)
						AddByte(b, 0xE0 | c >> 12);

					AddByte(b, c >= 0x800 ? 0x80 | c >> 6 & 63 : 0xC0 | c >> 6);
					AddByte(b, 0x80 | c & 63);
				}

				from = k + 1;
			}

			if (b == null)
				return Return(to, Value.Of(s));

			b.Append(s, from, s.Length - from);
			return ReturnBuilt(b, to);
		}

		// What is in `stays` is left as it is written.
		bool Decode(int at, int count, int to, string stays, bool isUri)
		{
			string s;
			Value v = Argument(at, count, 0);

			if (!ToText(ref v, out s) || !Work(s.Length >> 2))
				return false;

			StringBuilder b = null;
			int from = 0;

			for (int k = s.IndexOf('%'); k >= 0 && k < s.Length; k = s.IndexOf('%', k))
			{
				int c, end = k + 3;

				if (!isUri)
				{
					bool isLong = k + 1 < s.Length && s[k + 1] == 'u';
					c = isLong ? HexAt(s, k + 2, 4) : HexAt(s, k + 1, 2);

					if (c < 0)
					{
						k++;
						continue;
					}

					end = isLong ? k + 6 : k + 3;
				}
				else
				{
					c = HexAt(s, k + 1, 2);

					if (c < 0 || c >= 0x80 && c < 0xC2 || c > 0xF4)
						return FailUri();

					int more = c < 0x80 ? 0 : c < 0xE0 ? 1 : c < 0xF0 ? 2 : 3, first = c;
					c &= more == 0 ? 0x7F : 0x3F >> more;

					for (int j = 0; j < more; j++, end += 3)
					{
						int next = end < s.Length && s[end] == '%' ? HexAt(s, end + 1, 2) : -1;

						if (next < 0 || (next & 0xC0) != 0x80)
							return FailUri();

						c = c << 6 | next & 63;
					}

					// Longer than it had to be, half of a pair, or after the last one.
					if (first == 0xE0 && c < 0x800 || first == 0xF0 && c < 0x10000 || c >= 0xD800 && c < 0xE000 || c > 0x10FFFF)
						return FailUri();

					if (c < 0x80 && stays.IndexOf((char)c) >= 0)
					{
						k = end;
						continue;
					}
				}

				b = b ?? TakeBuilder();
				b.Append(s, from, k - from);

				if (c > 0xFFFF)
				{
					b.Append((char)(0xD800 + (c - 0x10000 >> 10)));
					c = 0xDC00 + (c & 0x3FF);
				}

				b.Append((char)c);
				from = k = end;
			}

			if (b == null)
				return Return(to, Value.Of(s));

			b.Append(s, from, s.Length - from);
			return ReturnBuilt(b, to);
		}
	}
}
