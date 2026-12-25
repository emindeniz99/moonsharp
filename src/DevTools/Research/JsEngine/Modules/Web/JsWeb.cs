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
			return With("TextEncoder TextDecoder", text, GiveUtf8);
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

		/// <summary>
		/// fetch, Headers, Request, Response, Blob, File and FormData, with the text fetch.js. send gets each request and answers it now or later, with UnityWebRequest, HttpClient or from a file. An exception
		/// in it is a failed request. Needs <see cref="JsLibrary.TypedArrays"/>.
		/// </summary>
		public static JsLibrary Fetch(Func<string> text, Action<JsRequest> send)
		{
			if (send == null)
				throw new ArgumentNullException(nameof(send));

			return With("fetch Headers Request Response Blob File FormData", text, r =>
			{
				GiveUtf8(r);
				JsPackage.Give(r, "nativeFetch", (x, at, n, to) =>
				{
					byte[] body;
					int offset, count;
					string method, url, redirect;
					string[] headers;

					if (!TextAt(x, at, n, 0, out method) || !TextAt(x, at, n, 1, out url) || !TextAt(x, at, n, 2, out redirect) || !TextsAt(x, at, n, 3, out headers))
						return false;

					JsObject promise = x.NewPromise();
					var request = new JsRequest(x, promise) { Method = method, Url = url, Redirect = redirect, Headers = headers };

					if (Runtime.BytesOf(x.Argument(at, n, 4), out body, out offset, out count))
						request.Body = body;

					try { send(request); }
					catch (Exception e) { request.Fail(e.Message); }

					return x.Return(to, ListOf(x, Value.Of(promise), x.MakeFunction("abort", (y, a, m, t) =>
					{
						request.Abort();
						return y.Return(t, Value.Undefined);
					})));
				});
			});
		}

		/// <summary>
		/// WebSocket, MessageEvent and CloseEvent, with the text websocket.js. connect gets each one that a script makes. Needs <see cref="Events"/>, <see cref="Url"/> and
		/// <see cref="JsLibrary.TypedArrays"/>.
		/// </summary>
		public static JsLibrary WebSocket(Func<string> text, Action<JsSocket> connect)
		{
			if (connect == null)
				throw new ArgumentNullException(nameof(connect));

			return With("WebSocket MessageEvent CloseEvent", text, r =>
			{
				GiveUtf8(r);
				JsPackage.Give(r, "nativeSocket", (x, at, n, to) =>
				{
					string url;
					string[] protocols;

					if (!TextAt(x, at, n, 0, out url) || !TextsAt(x, at, n, 1, out protocols))
						return false;

					var socket = new JsSocket(x, (JsFunction)x.Argument(at, n, 2).Object) { Url = url, Protocols = protocols };

					try { connect(socket); }
					catch (Exception) { socket.Closed(); }

					return x.Return(to, x.MakeFunction("send", (y, a, m, t) => Send(y, socket, a, m, t)));
				});
			});
		}

		// send(text), send(bytes) or send(code, reason).
		static bool Send(Runtime r, JsSocket socket, int at, int n, int to)
		{
			byte[] bytes;
			int offset, count;
			Value v = r.Argument(at, n, 0);

			try
			{
				if (v.IsNumber)
					socket.Close?.Invoke((int)v.Number, Rope.TextOf(r.Argument(at, n, 1).Object));
				else if (v.IsText)
					socket.SendText?.Invoke(Rope.TextOf(v.Object));
				else if (Runtime.BytesOf(v, out bytes, out offset, out count))
					socket.SendBytes?.Invoke(bytes);
			}
			catch (Exception)
			{
				socket.Closed(); // what does not work any more
			}

			return r.Return(to, Value.Undefined);
		}

		// The parts give texts and lists of them, unless a script has put a URL.parse or an Array[Symbol.species] of its own there.
		static bool TextAt(Runtime r, int at, int n, int k, out string text) { return TextOf(r, r.Argument(at, n, k), out text); }

		static bool TextOf(Runtime r, Value v, out string text)
		{
			text = v.IsText ? Rope.TextOf(v.Object) : null;
			return text != null || r.FailType("What has to be a text is none");
		}

		static bool TextsAt(Runtime r, int at, int n, int k, out string[] texts)
		{
			var list = r.Argument(at, n, k).Object as JsArray;
			texts = null;

			if (list == null || list.Near != list.Length)
				return r.FailType("What has to be a list of texts is none");

			texts = new string[list.Length];

			for (int i = 0; i < texts.Length; i++)
				if (!TextOf(r, list.Items[i], out texts[i]))
					return false;

			return true;
		}

		internal static Value ListOf(Runtime r, params Value[] items) { return Value.Of(r.MakeArray(items, items.Length)); }

		internal static Value ListOf(Runtime r, string[] texts)
		{
			var items = new Value[texts.Length];

			for (int k = 0; k < texts.Length; k++)
				items[k] = Value.Of(texts[k] ?? "");

			return ListOf(r, items);
		}

		static void GiveUtf8(Runtime r)
		{
			JsPackage.Give(r, "nativeEncode", Encode);
			JsPackage.Give(r, "nativeDecode", Decode);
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
			return o.Kind == ObjectKind.Error ? "Error" : o.Kind == ObjectKind.RegExp ? "RegExp" : o.Kind == ObjectKind.Arguments ? "Other" : o.Data == null || o.Data is JsArray ? "Object" : o.Data is Runtime.DateData ? "Date"
				: table != null ? table.IsMap ? "Map" : "Set" : buffer != null ? buffer.IsDetached || o.Kind != ObjectKind.Plain ? "Other" : "ArrayBuffer"
				: array != null ? array.IsOut ? "Other" : array.Count < 0 ? "Tracking" : "View" : part != null ? part.IsOut ? "Other" : part.Count < 0 ? "Tracking" : "View" : "Other";
		}

		// A Uint8Array whose buffer has the bytes of this one: what comes in the place of a buffer that is transferred.
		static bool Twin(Runtime r, int at, int n, int to)
		{
			var buffer = (ByteBuffer)((PlainObject)r.Argument(at, n, 0).Object).Data;
			Value view;
			r.ViewBytes(buffer.Bytes, 0, buffer.Bytes.Length, out view);
			((TypedView)((PlainObject)view.Object).Data).Buffer.Most = buffer.Most;
			return r.Return(to, view);
		}

		static bool Fill(Runtime r, int at, int n, int to)
		{
			byte[] bytes;
			int offset, count;

			if (!Runtime.BytesOf(r.Argument(at, n, 0), out bytes, out offset, out count))
				return r.FailType("There are no bytes");

			using (RandomNumberGenerator random = RandomNumberGenerator.Create())
				random.GetBytes(bytes, offset, count);

			return r.Work(count >> 4) && r.Return(to, Value.Undefined);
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
			return r.ViewBytes(bytes, 0, count, out view) ? r.Return(to, view) : r.FailType("There are no typed arrays");
		}

		static bool IsPair(string s, int at) { return (s[at] & 0xFC00) == 0xD800 && at + 1 < s.Length && (s[at + 1] & 0xFC00) == 0xDC00; }

		// decode(bytes, count, fatal): the text of the first bytes, or undefined if there is a mistake and fatal. A mistake is one U+FFFD for as many bytes as could begin a character.
		static bool Decode(Runtime r, int at, int n, int to)
		{
			byte[] bytes;
			int k, count;

			if (!Runtime.BytesOf(r.Argument(at, n, 0), out bytes, out k, out count))
				return r.Return(to, "");

			int end = k + Math.Min(count, (int)r.Argument(at, n, 1).Number), length = 0;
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
