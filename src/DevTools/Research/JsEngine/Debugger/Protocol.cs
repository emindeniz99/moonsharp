#if !UNITY_5_3_OR_NEWER || UNITY_EDITOR || DEVELOPMENT_BUILD || JSENGINE_DEBUGGER // not in a finished game: Engine.Debugger.cs
/*---------------------------------------------------------------------------------------------
Copyright (c) Microsoft Corporation

All rights reserved.

MIT License

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
 *--------------------------------------------------------------------------------------------*/
using System;
// ProtocolServer of src/MoonSharp.VsCodeDebugger/SDK/Protocol.cs, with another JSON.
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace JsEngine.Debugging
{
	// The messages of the Debug Adapter Protocol on a stream: a header with the length, then JSON.
	abstract class ProtocolServer
	{
		const int MostHeader = 4096, MostBody = 64 << 20;
		const string HeaderStart = "Content-Length: ";

		volatile Stream m_Output;
		volatile bool m_IsEnding;
		byte[] m_Data = new byte[4096];
		int m_Count, m_Sequence;

		public bool HasClient { get { return m_Output != null; } }

		// Answers a client until it goes. Raises an error when it does not speak the protocol. hasInput waits a while for something to read.
		public void Serve(Stream stream, Func<bool> hasInput)
		{
			m_Count = m_Sequence = 0;
			m_IsEnding = false;
			m_Output = stream;

			try
			{
				while (!m_IsEnding)
				{
					if (m_Count == m_Data.Length)
						Array.Resize(ref m_Data, 2 * m_Count);

					Works(false);

					while (!hasInput())
						if (m_IsEnding)
							return;

					int read = stream.Read(m_Data, m_Count, m_Data.Length - m_Count);
					Works(true);

					if (read == 0)
						return;

					m_Count += read;

					while (!m_IsEnding && TakeMessage(out string message))
						Dispatch(message);
				}
			}
			finally
			{
				m_Output = null;
				m_Data = new byte[4096];
				Disconnected();
				Works(false);
			}
		}

		protected void End() { m_IsEnding = true; }

		protected abstract void Request(string command, Fields arguments, Fields request);
		protected abstract void Disconnected();
		public abstract void Works(bool now); // something came, or it waits for the next message

		bool TakeMessage(out string message)
		{
			message = null;
			string start = Encoding.ASCII.GetString(m_Data, 0, Math.Min(m_Count, MostHeader));
			int end = start.IndexOf("\r\n\r\n", StringComparison.Ordinal), length, line;

			// The one field of the protocol comes first. An HTTP request has it too, further down: a web page can send one to this port, and its body must not be read as a request.
			if (string.CompareOrdinal(start, 0, HeaderStart, 0, Math.Min(start.Length, HeaderStart.Length)) != 0 || end < 0 && m_Count >= MostHeader)
				throw new InvalidDataException("the client does not speak the Debug Adapter Protocol");

			if (end < 0)
				return false;

			line = start.IndexOf("\r\n", StringComparison.Ordinal);

			if (!int.TryParse(start.Substring(HeaderStart.Length, line - HeaderStart.Length), NumberStyles.None, CultureInfo.InvariantCulture, out length) || length > MostBody)
				throw new InvalidDataException("a message of a wrong length");

			end += 4;

			if (m_Count < end + length)
				return false;

			message = Encoding.UTF8.GetString(m_Data, end, length);
			m_Count -= end + length;
			Buffer.BlockCopy(m_Data, end + length, m_Data, 0, m_Count);
			return true;
		}

		void Dispatch(string message)
		{
			Fields request;

			try { request = Json.Read(message) as Fields; }
			catch (FormatException) { return; }
			catch (OverflowException) { return; }

			if (request != null && request.Text("type") == "request" && request.Text("command") != null)
				Request(request.Text("command"), request.Object("arguments"), request);
		}

		// error: null when it went well. Call these two with the lock of the session held.
		protected void Respond(Fields request, object body, string error = null)
		{
			var m = new Fields { { "type", "response" }, { "request_seq", request.Int("seq") }, { "command", request.Text("command") }, { "success", error == null } };

			if (body != null)
				m["body"] = body;

			if (error != null)
			{
				m["message"] = error;
				m["body"] = new Fields { { "error", new Fields { { "id", 1 }, { "format", error.Replace("{", "(").Replace("}", ")") }, { "showUser", false } } } };
			}

			Send(m);
		}

		protected void Event(string name, Fields body)
		{
			Send(new Fields { { "type", "event" }, { "event", name }, { "body", body } });
		}

		void Send(Fields message)
		{
			Stream output = m_Output;

			if (output == null)
				return;

			message["seq"] = ++m_Sequence;
			byte[] body = Encoding.UTF8.GetBytes(Json.Write(message)), header = Encoding.ASCII.GetBytes(HeaderStart + body.Length.ToString(CultureInfo.InvariantCulture) + "\r\n\r\n");
			var all = new byte[header.Length + body.Length];
			Buffer.BlockCopy(header, 0, all, 0, header.Length);
			Buffer.BlockCopy(body, 0, all, header.Length, body.Length);

			try
			{
				output.Write(all, 0, all.Length);
				output.Flush();
			}
			catch (Exception)
			{
				// The client has gone, or does not read: with a part of a message sent it cannot go on either way. This also ends the read that Serve waits in.
				End();
				m_Output = null;
				output.Dispose();
			}
		}
	}
}
#endif
