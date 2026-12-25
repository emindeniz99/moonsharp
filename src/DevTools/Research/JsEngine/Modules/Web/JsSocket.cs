using System;

namespace JsEngine
{
	/// <summary>
	/// A <c>WebSocket</c> of a script: <see cref="JsWeb.WebSocket"/>. The game sets the three functions, which the script calls, and calls the methods. Use it on the thread of the engine.
	/// The script hears of what happens in the next <see cref="Engine.Tick"/>.
	/// </summary>
	public sealed class JsSocket
	{
		readonly Runtime R;
		readonly JsFunction m_Hear;

		internal JsSocket(Runtime runtime, JsFunction hear)
		{
			R = runtime;
			m_Hear = hear;
		}

		/// <summary>The address, ws: or wss:. The scripts choose it: look at the host if they are not yours.</summary>
		public string Url { get; internal set; }

		/// <summary>The protocols that the script offers, mostly none.</summary>
		public string[] Protocols { get; internal set; }

		/// <summary>Sends a text.</summary>
		public Action<string> SendText { get; set; }

		/// <summary>Sends bytes, which are the game's from then on.</summary>
		public Action<byte[]> SendBytes { get; set; }

		/// <summary>Closes the connection with a code and a reason. 1005 is no code, as when nobody named one. Call <see cref="Closed"/> when it is closed.</summary>
		public Action<int, string> Close { get; set; }

		/// <summary>The connection is there, with this one of <see cref="Protocols"/>.</summary>
		public void Opened(string protocol = "") { Tell(Value.Of("open"), Value.Of(protocol ?? "")); }

		/// <summary>A text has come.</summary>
		public void Received(string text) { Tell(Value.Of("message"), Value.Of(text ?? throw new ArgumentNullException(nameof(text)))); }

		/// <summary>Bytes have come. They are not copied.</summary>
		public void Received(byte[] bytes)
		{
			Value view;

			if (bytes == null)
				throw new ArgumentNullException(nameof(bytes));

			R.ViewBytes(new ArraySegment<byte>(bytes), out view);
			Tell(Value.Of("message"), view);
		}

		/// <summary>The connection is closed, or there was none: 1006 and false. Not clean means an error event before.</summary>
		public void Closed(int code = 1006, string reason = "", bool wasClean = false) { Tell(Value.Of("close"), Value.Of((double)code), Value.Of(reason ?? ""), Value.Of(wasClean)); }

		void Tell(params Value[] what)
		{
			Entry entry = R.Open();
			R.AddJob(new Runtime.Job { Function = m_Hear, This = Value.Undefined, Value = JsWeb.ListOf(R, what), HasValue = true }); // as queueMicrotask does it
			R.Close(ref entry);
		}
	}
}
