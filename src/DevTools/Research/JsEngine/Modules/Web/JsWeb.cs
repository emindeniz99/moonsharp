using System;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;

namespace JsEngine
{
	/// <summary>
	/// Parts of the web that packages of npm ask for, each for itself: the text of a part, which is a .js file beside this one, and what JavaScript cannot do, in C#. A text without such a
	/// line here works with <see cref="JsPackage.Global"/> as well; README.md has the list. Name them after the other <see cref="EngineOptions.Libraries"/>.
	/// </summary>
	public static class JsWeb
	{
		/// <summary>DOMException, the class of the errors of the other parts, with the text dom-exception.js.</summary>
		public static JsLibrary DOMException(Func<string> text)
		{
			return With("DOMException", text, r => JsPackage.Give(r, "nativeTitle", (x, at, n, to) =>
			{
				((Trace)((JsObject)x.Argument(at, n, 0).Object).Data).Header = Rope.TextOf(x.Argument(at, n, 1).Object);
				return x.Return(to, Value.Undefined);
			}));
		}

		/// <summary>Event, CustomEvent, EventTarget, AbortController and AbortSignal, with the text events.js.</summary>
		public static JsLibrary Events(Func<string> text) { return JsPackage.Global("Event CustomEvent EventTarget AbortController AbortSignal", text); }

		/// <summary>URL and URLSearchParams, with the text url.js.</summary>
		public static JsLibrary Url(Func<string> text) { return JsPackage.Global("URL URLSearchParams", text); }

		/// <summary>atob and btoa, with the text base64.js. Needs <see cref="JsLibrary.TypedArrays"/>.</summary>
		public static JsLibrary Base64(Func<string> text) { return JsPackage.Global("atob btoa", text); }

		/// <summary>TextEncoder and TextDecoder, with the text encoding.js. Needs <see cref="JsLibrary.TypedArrays"/>.</summary>
		public static JsLibrary Encoding(Func<string> text)
		{
			return With("TextEncoder TextDecoder", text, r =>
			{
				JsPackage.Give(r, "nativeEncode", Encode);
				JsPackage.Give(r, "nativeDecode", Decode);
			});
		}

		/// <summary>performance.now and timeOrigin, with the text performance.js.</summary>
		public static JsLibrary Performance(Func<string> text)
		{
			return With("performance", text, r => JsPackage.Give(r, "nativeClock", (x, at, n, to) => x.Return(to, x.Argument(at, n, 0).Truthy
				? (DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalMilliseconds
				: Stopwatch.GetTimestamp() * (1000.0 / Stopwatch.Frequency))));
		}

		/// <summary>crypto.getRandomValues and randomUUID, with the text crypto.js. Needs <see cref="JsLibrary.TypedArrays"/>.</summary>
		public static JsLibrary Crypto(Func<string> text) { return With("crypto", text, r => JsPackage.Give(r, "nativeRandom", Fill)); }

		/// <summary>structuredClone, with the text structured-clone.js. Needs <see cref="JsLibrary.TypedArrays"/>.</summary>
		public static JsLibrary StructuredClone(Func<string> text)
		{
			return With("structuredClone", text, r =>
			{
				JsPackage.Give(r, "nativeKind", (x, at, n, to) => x.Return(to, KindOf(x.Argument(at, n, 0))));
				JsPackage.Give(r, "nativeTwin", Twin);
			});
		}

		// The globals of a text, and what it needs in C#.
		static JsLibrary With(string names, Func<string> text, Action<Runtime> give)
		{
			JsLibrary part = JsPackage.Global(names, text);
			return new JsLibrary(r =>
			{
				give(r);
				part.Install(r);
			});
		}

		// What structured-clone.js has to do with v.
		static string KindOf(Value v)
		{
			if (v.IsArray)
			{
				var a = (JsArray)v.Object;
				bool isPlain = a.Data == null && a.Odd == null && a.Shape.Count == 0 && a.Length <= a.Items.Length;

				for (int k = 0; k < a.Length && isPlain; k++)
					isPlain = !a.Items[k].IsHole;

				return isPlain ? "Array" : "Holes";
			}

			if (!v.IsObject)
				return "Function";

			if (!Runtime.Unbox(v).HasProperties)
				return "Boxed";

			var o = (PlainObject)v.Object;
			var buffer = o.Data as ByteBuffer;
			var array = o.Data as TypedView;
			var part = o.Data as DataView;
			var table = o.Data as Table;
			return o.Kind == ObjectKind.Error ? "Error" : o.Kind == ObjectKind.RegExp ? "RegExp" : o.Data == null || o.Data is JsArray ? "Object" : o.Data is Runtime.DateData ? "Date"
				: table != null ? table.IsMap ? "Map" : "Set" : buffer != null ? buffer.IsDetached || o.Kind != ObjectKind.Plain ? "Other" : "ArrayBuffer"
				: array != null ? array.IsOut ? "Other" : array.Count < 0 ? "Tracking" : "View" : part != null ? part.IsOut ? "Other" : part.Count < 0 ? "Tracking" : "View" : "Other";
		}

		// A Uint8Array whose buffer has the bytes of this one: what comes in the place of a buffer that is transferred.
		static bool Twin(Runtime r, int at, int n, int to)
		{
			var buffer = (ByteBuffer)((PlainObject)r.Argument(at, n, 0).Object).Data;
			Value view;
			r.ViewBytes(new ArraySegment<byte>(buffer.Bytes), out view);
			((TypedView)((PlainObject)view.Object).Data).Buffer.Most = buffer.Most;
			return r.Return(to, view);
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
