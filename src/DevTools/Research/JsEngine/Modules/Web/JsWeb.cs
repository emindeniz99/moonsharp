using System;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;

namespace JsEngine
{
	/// <summary>
	/// Parts of the web that packages of npm ask for, each for itself: the text of a part, which is a .js file beside this one, and what JavaScript cannot do, in C#. A text without such a
	/// line here needs only <see cref="JsPackage.Global"/>; README.md has the list. Name them after the other <see cref="EngineOptions.Libraries"/>.
	/// </summary>
	public static class JsWeb
	{
		/// <summary>TextEncoder and TextDecoder, with the text encoding.js. Needs <see cref="JsLibrary.TypedArrays"/>.</summary>
		public static JsLibrary Encoding(Func<string> text)
		{
			JsLibrary part = JsPackage.Global("TextEncoder TextDecoder", text);
			return new JsLibrary(r =>
			{
				JsPackage.Give(r, "nativeEncode", Encode);
				JsPackage.Give(r, "nativeDecode", Decode);
				part.Install(r);
			});
		}

		/// <summary>performance.now and timeOrigin, with the text performance.js.</summary>
		public static JsLibrary Performance(Func<string> text)
		{
			JsLibrary part = JsPackage.Global("performance", text);
			return new JsLibrary(r =>
			{
				JsPackage.Give(r, "nativeClock", (x, at, n, to) => x.Return(to, x.Argument(at, n, 0).Truthy
					? (DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalMilliseconds
					: Stopwatch.GetTimestamp() * (1000.0 / Stopwatch.Frequency)));
				part.Install(r);
			});
		}

		/// <summary>crypto.getRandomValues and randomUUID, with the text crypto.js. Needs <see cref="JsLibrary.TypedArrays"/>.</summary>
		public static JsLibrary Crypto(Func<string> text)
		{
			JsLibrary part = JsPackage.Global("crypto", text);
			return new JsLibrary(r =>
			{
				JsPackage.Give(r, "nativeRandom", Fill);
				part.Install(r);
			});
		}

		static bool Fill(Runtime r, int at, int n, int to)
		{
			ArraySegment<byte> bytes;

			if (!Runtime.BytesOf(r.Argument(at, n, 0), out bytes))
				return r.FailType("There are no bytes");

			using (RandomNumberGenerator random = RandomNumberGenerator.Create())
				random.GetBytes(bytes.Array, bytes.Offset, bytes.Count);

			return r.Work(bytes.Count >> 4) && r.Return(to, Value.Undefined);
		}

		// ---- UTF-8 ----

		const char Replaced = '\uFFFD';

		// encode(text): a Uint8Array.
		static bool Encode(Runtime r, int at, int n, int to)
		{
			string s = Rope.TextOf(r.Argument(at, n, 0).Object);
			int count = 0, length = s.Length;

			for (int k = 0; k < length; k++)
				count += s[k] < 0x80 ? 1 : s[k] < 0x800 ? 2 : IsPair(s, k) ? 1 : 3; // 4 for both halves

			if (!r.Room(count) || !r.Work(length >> 3))
				return false;

			var bytes = new byte[count];

			for (int k = 0, at8 = 0; k < length; k++)
			{
				int c = s[k];

				if (c < 0x80)
				{
					bytes[at8++] = (byte)c;
					continue;
				}

				if (c < 0x800)
					bytes[at8++] = (byte)(0xC0 | c >> 6);
				else
				{
					if (IsPair(s, k))
					{
						c = char.ConvertToUtf32(s[k], s[++k]);
						bytes[at8++] = (byte)(0xF0 | c >> 18);
						bytes[at8++] = (byte)(0x80 | c >> 12 & 63);
					}
					else
					{
						if ((c & 0xF800) == 0xD800)
							c = Replaced;

						bytes[at8++] = (byte)(0xE0 | c >> 12);
					}

					bytes[at8++] = (byte)(0x80 | c >> 6 & 63);
				}

				bytes[at8++] = (byte)(0x80 | c & 63);
			}

			Value view;
			return r.ViewBytes(new ArraySegment<byte>(bytes), out view) ? r.Return(to, view) : r.FailType("There are no typed arrays");
		}

		static bool IsPair(string s, int at) { return (s[at] & 0xFC00) == 0xD800 && at + 1 < s.Length && (s[at + 1] & 0xFC00) == 0xDC00; }

		// decode(bytes, count, fatal): the text of the first bytes, or undefined if there is a mistake and fatal. A mistake is one U+FFFD for as many bytes as could begin a character.
		static bool Decode(Runtime r, int at, int n, int to)
		{
			ArraySegment<byte> all;

			if (!Runtime.BytesOf(r.Argument(at, n, 0), out all))
				return r.Return(to, "");

			byte[] bytes = all.Array;
			int k = all.Offset, end = k + Math.Min(all.Count, (int)r.Argument(at, n, 1).Number), length = 0;
			bool fatal = r.Argument(at, n, 2).Truthy;

			if (!r.RoomForText(end - k) || !r.Work(end - k >> 3))
				return false;

			var text = new char[end - k];

			while (k < end)
			{
				int c = bytes[k++];

				if (c >= 0x80)
				{
					int more = c < 0xC2 || c > 0xF4 ? 0 : c < 0xE0 ? 1 : c < 0xF0 ? 2 : 3, left = more;
					// The second byte has a smaller range after some of the first.
					int low = c == 0xE0 ? 0xA0 : c == 0xF0 ? 0x90 : 0x80, high = c == 0xED ? 0x9F : c == 0xF4 ? 0x8F : 0xBF;
					c &= 0x3F >> more;

					for (; left > 0 && k < end && bytes[k] >= low && bytes[k] <= high; left--, low = 0x80, high = 0xBF)
						c = c << 6 | bytes[k++] & 63;

					if (more == 0 || left > 0)
					{
						if (fatal)
							return r.Return(to, Value.Undefined);

						c = Replaced;
					}

					if (c > 0xFFFF)
					{
						text[length++] = (char)(0xD7C0 + (c >> 10));
						c = 0xDC00 | c & 0x3FF;
					}
				}

				text[length++] = (char)c;
			}

			return r.Return(to, new string(text, 0, length));
		}
	}
}
