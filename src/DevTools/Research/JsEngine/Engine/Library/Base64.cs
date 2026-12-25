using System;

namespace JsEngine
{
	// Uint8Array.fromBase64, fromHex, and toBase64, toHex, setFromBase64, setFromHex of its objects.
	sealed partial class Runtime
	{
		internal sealed partial class BufferLibrary
		{
			const string Base64Letters = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+/";
			const string NoBase64 = "The string to be decoded is not correctly encoded";

			enum LastChunk : byte { Loose, Strict, StopBeforePartial }

			void SetupBase64(Runtime r)
			{
				JsObject type = r.PropertiesOf(m_Classes[(int)ElementType.Uint8]), proto = m_Shapes[(int)ElementType.Uint8].Proto;
				r.Method(type, "fromBase64", 1, (x, at, n, to) => FromText(x, at, n, to, true));
				r.Method(type, "fromHex", 1, (x, at, n, to) => FromText(x, at, n, to, false));
				r.Method(proto, "setFromBase64", 1, (x, at, n, to) => SetFromText(x, at, n, to, true));
				r.Method(proto, "setFromHex", 1, (x, at, n, to) => SetFromText(x, at, n, to, false));
				r.Method(proto, "toBase64", 0, ToBase64);
				r.Method(proto, "toHex", 0, (x, at, n, to) =>
				{
					TypedView view;

					if (!ThisBytes(x, at, out view) || !IsThere(x, view) || !x.RoomForText(2L * view.Length) || !x.Work(view.Length >> 4))
						return false;

					var text = new char[2 * view.Length];

					for (int k = 0; k < view.Length; k++)
					{
						int b = view.Buffer.Bytes[view.Offset + k];
						text[2 * k] = "0123456789abcdef"[b >> 4];
						text[2 * k + 1] = "0123456789abcdef"[b & 15];
					}

					return x.Return(to, new string(text));
				});
			}

			// It is a Uint8Array; whether its bytes are still there is asked after the options.
			static bool ThisBytes(Runtime r, int at, out TypedView view)
			{
				view = DataOf<TypedView>(r.Stack[at]);
				return view != null && view.Type == ElementType.Uint8 || r.FailType("this is not a Uint8Array");
			}

			static bool ReadOptions(Runtime r, Value options, bool decodes, out bool isUrl, out LastChunk last, out bool omits)
			{
				int c, which = 0;
				isUrl = omits = false;
				last = LastChunk.Loose;

				if (!r.IsOptions(options) || !r.Reserve(1, out c) || !r.StringOption(options, "alphabet", c, out which, "base64", "base64url"))
					return false;

				isUrl = which == 1;

				if (options.IsUndefined)
					return true;

				if (decodes)
				{
					bool ok = r.StringOption(options, "lastChunkHandling", c, out which, "loose", "strict", "stop-before-partial");
					last = (LastChunk)which;
					return ok;
				}

				if (!r.Get(ref options, r.NameOf("omitPadding", true), c))
					return false;

				omits = r.Stack[c].Truthy;
				return true;
			}

			static bool Decode(Runtime r, int at, int n, bool isBase64, double most, out byte[] bytes, out int count, out int read, out bool isWrong)
			{
				bool isUrl = false, omits;
				LastChunk last = LastChunk.Loose;
				Value text = r.Argument(at, n, 0);
				bytes = null;
				count = read = 0;
				isWrong = false;

				if (!text.IsText)
					return r.FailType("The argument is not a string");

				if (isBase64 && !ReadOptions(r, r.Argument(at, n, 1), true, out isUrl, out last, out omits))
					return false;

				// The options can have taken away the bytes that this writes to.
				if (most < 0)
				{
					TypedView view = DataOf<TypedView>(r.Stack[at]);

					if (!IsThere(r, view))
						return false;

					most = view.Length;
				}

				string s = Rope.TextOf(text.Object);
				int size = (int)Math.Min(most, isBase64 ? s.Length / 4 * 3L + 3 : s.Length / 2);

				if (!r.Room(24 + size) || !r.Work(s.Length >> 4))
					return false;

				bytes = new byte[size];
				isWrong = !(isBase64 ? ReadBase64(s, isUrl, last, bytes, most, out count, out read) : ReadHex(s, bytes, most, out count, out read));
				return true;
			}

			bool FromText(Runtime r, int at, int n, int to, bool isBase64)
			{
				byte[] bytes;
				int count, read;
				bool isWrong;

				if (!Decode(r, at, n, isBase64, MaxSafe, out bytes, out count, out read, out isWrong))
					return false;

				if (isWrong)
					return r.Fail("SyntaxError", NoBase64);

				Array.Resize(ref bytes, count);
				r.Charge(ByteBuffer.Size);
				return r.Return(to, Wrap(r, new TypedView(r, ElementType.Uint8, new ByteBuffer { Bytes = bytes }, 0, count)));
			}

			// What was right before a mistake is written all the same.
			static bool SetFromText(Runtime r, int at, int n, int to, bool isBase64)
			{
				TypedView view;
				byte[] bytes;
				int count, read;
				bool isWrong;

				if (!ThisBytes(r, at, out view) || !Decode(r, at, n, isBase64, -1, out bytes, out count, out read, out isWrong))
					return false;

				Buffer.BlockCopy(bytes, 0, view.Buffer.Bytes, view.Offset, count);

				if (isWrong)
					return r.Fail("SyntaxError", NoBase64);

				r.Charge(PlainObject.Bytes);
				var made = new PlainObject(r.ObjectShape);
				r.AddProperty(made, r.NameOf("read", true), Flags.All, Value.Of((double)read));
				r.AddProperty(made, r.NameOf("written", true), Flags.All, Value.Of((double)count));
				return r.Return(to, made);
			}

			static bool ToBase64(Runtime r, int at, int n, int to)
			{
				TypedView view;
				bool isUrl, omits;
				LastChunk last;

				if (!ThisBytes(r, at, out view) || !ReadOptions(r, r.Argument(at, n, 0), false, out isUrl, out last, out omits) || !IsThere(r, view))
					return false;

				int length = view.Length;

				if (!r.RoomForText((length + 2L) / 3 * 4) || !r.Work(length >> 4))
					return false;

				string text = Convert.ToBase64String(view.Buffer.Bytes, view.Offset, length);

				if (omits)
					text = text.TrimEnd('=');

				return r.Return(to, isUrl ? text.Replace('+', '-').Replace('/', '_') : text);
			}

			static bool ReadHex(string s, byte[] bytes, double most, out int count, out int read)
			{
				count = read = 0;

				if (s.Length % 2 != 0)
					return false;

				while (read < s.Length && count < most)
				{
					int high = Numerals.DigitOf(s[read]), low = Numerals.DigitOf(s[read + 1]);

					if (high > 15 || low > 15)
						return false;

					bytes[count++] = (byte)(high << 4 | low);
					read += 2;
				}

				return true;
			}

			static int SkipBlanks(string s, int at)
			{
				while (at < s.Length && (s[at] == ' ' || s[at] == '\t' || s[at] == '\n' || s[at] == '\f' || s[at] == '\r'))
					at++;

				return at;
			}

			static int SixBitsOf(char c, bool isUrl)
			{
				return c >= 'A' && c <= 'Z' ? c - 'A' : c >= 'a' && c <= 'z' ? c - 'a' + 26 : c >= '0' && c <= '9' ? c - '0' + 52 : c == (isUrl ? '-' : '+') ? 62 : c == (isUrl ? '_' : '/') ? 63 : -1;
			}

			// False: a mistake. count and read are those of the whole groups of four before it.
			static bool ReadBase64(string s, bool isUrl, LastChunk last, byte[] bytes, double most, out int count, out int read)
			{
				int at = 0, chunk = 0, length = 0;
				count = read = 0;

				if (most == 0)
					return true;

				while (true)
				{
					at = SkipBlanks(s, at);

					if (at == s.Length)
					{
						if (length > 0)
						{
							if (last == LastChunk.StopBeforePartial)
								return true;

							if (last == LastChunk.Strict || length == 1)
								return false;

							EndBase64(chunk, length, bytes, ref count);
						}

						read = s.Length;
						return true;
					}

					char c = s[at++];

					if (c == '=')
					{
						if (length < 2)
							return false;

						at = SkipBlanks(s, at);

						if (length == 2)
						{
							if (at == s.Length)
								return last == LastChunk.StopBeforePartial;

							if (s[at] != '=')
								return false;

							at = SkipBlanks(s, at + 1);
						}

						if (at < s.Length || last == LastChunk.Strict && (chunk & (length == 2 ? 15 : 3)) != 0)
							return false;

						EndBase64(chunk, length, bytes, ref count);
						read = s.Length;
						return true;
					}

					int six = SixBitsOf(c, isUrl);

					if (six < 0)
						return false;

					double left = most - count;

					if (left == 1 && length == 2 || left == 2 && length == 3)
						return true;

					chunk = chunk << 6 | six;

					if (++length == 4)
					{
						bytes[count++] = (byte)(chunk >> 16);
						bytes[count++] = (byte)(chunk >> 8);
						bytes[count++] = (byte)chunk;
						chunk = length = 0;
						read = at;

						if (count == most)
							return true;
					}
				}
			}

			static void EndBase64(int chunk, int length, byte[] bytes, ref int count)
			{
				if (length == 2)
					bytes[count++] = (byte)(chunk >> 4);
				else
				{
					bytes[count++] = (byte)(chunk >> 10);
					bytes[count++] = (byte)(chunk >> 2);
				}
			}
		}

		// ---- options, as newer functions of the library take them ----

		bool IsOptions(Value options) { return options.IsUndefined || options.HasProperties || FailType("The options are not an object"); }

		// which: the place among the allowed ones, 0 if there is none.
		bool StringOption(Value options, string name, int c, out int which, params string[] allowed)
		{
			which = 0;

			if (options.IsUndefined)
				return true;

			if (!Get(ref options, NameOf(name, true), c))
				return false;

			if (Stack[c].IsUndefined)
				return true;

			which = Stack[c].IsText ? Array.IndexOf(allowed, Rope.TextOf(Stack[c].Object)) : -1;
			return which >= 0 || FailType("The option " + name + " is not one of: " + string.Join(", ", allowed));
		}
	}
}
