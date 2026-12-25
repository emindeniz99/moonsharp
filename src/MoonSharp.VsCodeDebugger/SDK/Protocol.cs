#if !UNITY_5_3_OR_NEWER || UNITY_EDITOR || DEVELOPMENT_BUILD || MOONSHARP_DEBUG_SERVER // see ReleaseBuild.cs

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
using System.Text;
using System.IO;
using System.Text.RegularExpressions;
using MoonSharp.Interpreter;
using MoonSharp.Interpreter.Serialization.Json;

namespace MoonSharp.VsCodeDebugger.SDK
{
	/// <summary>
	/// A message, or a part of one, that is sent to the client. Each one names its fields itself: read by reflection, they need a
	/// list for every trimmer, or an IL2CPP player and a NativeAOT program send "{}".
	/// </summary>
	internal abstract class ProtocolObject
	{
		public abstract Table ToTable();

		/// <summary>Names and values by turns. The protocol leaves out what has no value.</summary>
		public static Table Object(params object[] fields)
		{
			var table = new Table(null);

			for (int i = 0; i < fields.Length; i += 2)
			{
				if (fields[i + 1] != null)
					table.Set((string)fields[i], Value(fields[i + 1]));
			}

			return table;
		}

		static DynValue Value(object value)
		{
			switch (value)
			{
				case string text: return DynValue.NewString(text);
				case int number: return DynValue.NewNumber(number);
				case bool boolean: return DynValue.NewBoolean(boolean);
				case Table table: return DynValue.NewTable(table);
				case ProtocolObject part: return DynValue.NewTable(part.ToTable());
			}

			var list = (Array)value;

			if (list.Length == 0)
				return JsonEmptyArray.Create();

			var items = new Table(null);

			foreach (object item in list)
				items.Append(Value(item));

			return DynValue.NewTable(items);
		}
	}

	internal abstract class ProtocolMessage : ProtocolObject
	{
		public int seq;
		public string type { get; private set; }

		public ProtocolMessage(string typ)
		{
			type = typ;
		}

		public ProtocolMessage(string typ, int sq)
		{
			type = typ;
			seq = sq;
		}
	}

	/// <summary>The body of a response. The names in ToTable are those of the protocol.</summary>
	internal abstract class ResponseBody : ProtocolObject
	{
	}

	internal class Response : ProtocolMessage
	{
		public bool success { get; private set; }
		public string message { get; private set; }
		public int request_seq { get; private set; }
		public string command { get; private set; }
		public ResponseBody body { get; private set; }

		public Response(Table req) : base("response")
		{
			success = true;
			request_seq = req.Get("seq").ToObject<int>();
			command = req.Get("command").ToObject<string>();
		}

		public void SetBody(ResponseBody bdy)
		{
			success = true;
			body = bdy;
		}

		public void SetErrorBody(string msg, ResponseBody bdy = null)
		{
			success = false;
			message = msg;
			body = bdy;
		}

		public override Table ToTable()
		{
			return Object("seq", seq, "success", success, "message", message, "request_seq", request_seq, "command", command, "body", body, "type", type);
		}
	}

	internal class Event : ProtocolMessage
	{
		public string @event { get; private set; }
		public Table body { get; private set; }

		public Event(string type, Table bdy = null) : base("event")
		{
			@event = type;
			body = bdy;
		}

		public override Table ToTable()
		{
			return Object("seq", seq, "event", @event, "body", body, "type", type);
		}
	}

	/*
     * The ProtocolServer can be used to implement a server that uses the VSCode debug protocol.
     */
	internal abstract class ProtocolServer
	{
		public bool ClientConnected => _outputStream != null;

		/// <summary>True when the client has disconnected or its connection is being ended.</summary>
		public bool StopRequested => _stopRequested;

		/// <summary>
		/// True while a thread of the server works on something that came from a client. A running script waits for it a
		/// little (AsyncDebugger.GiveWay).
		/// </summary>
		public bool IsWorking { get => _isWorking; set => _isWorking = value; }

		protected const int BUFFER_SIZE = 4096;
		protected const int MAX_HEADER_SIZE = 4096;
		protected const string TWO_CRLF = "\r\n\r\n";
		protected static readonly Regex CONTENT_LENGTH_MATCHER = new Regex(@"\AContent-Length: (\d+)");

		private static readonly Regex CONTROL_CHARACTERS = new Regex("[\0-\x1f]");

		protected static readonly Encoding Encoding = System.Text.Encoding.UTF8;

		private int _sequenceNumber;

		private volatile Stream _outputStream;

		private ByteBuffer _rawData;
		private int _bodyLength;

		private volatile bool _stopRequested;
		private volatile bool _isWorking;


		public ProtocolServer()
		{
			_sequenceNumber = 1;
			_bodyLength = -1;
			_rawData = new ByteBuffer();
		}

		/// <summary>
		/// Starts the session of a client: nothing is left from the one before. Call ProcessLoop after this.
		/// The stream is closed when a message cannot be written to it.
		/// </summary>
		public void Connect(Stream outputStream)
		{
			_sequenceNumber = 1;
			_bodyLength = -1;
			_rawData = new ByteBuffer();
			_stopRequested = false;
			OnConnected();
			_outputStream = outputStream;
		}

		/// <summary>
		/// Answers requests until the client disconnects or the connection breaks. <paramref name="wait"/> waits a while for
		/// something to read and says whether there is.
		/// </summary>
		public void ProcessLoop(Stream inputStream, Func<bool> wait)
		{
			try
			{
				byte[] buffer = new byte[BUFFER_SIZE];

				while (!_stopRequested)
				{
					IsWorking = false;

					while (!wait())
					{
						if (_stopRequested)
							return;
					}

					IsWorking = true;
					var read = inputStream.Read(buffer, 0, buffer.Length);

					if (read == 0)
					{
						// end of stream
						break;
					}

					_rawData.Append(buffer, read);
					ProcessData();
				}
			}
			finally
			{
				_outputStream = null;
				OnDisconnected();
				IsWorking = false;
			}
		}

		protected virtual void OnConnected()
		{
		}

		protected virtual void OnDisconnected()
		{
		}

		public void Stop()
		{
			_stopRequested = true;
		}

		public virtual void SendEvent(Event e)
		{
			SendMessage(e);
		}

		protected abstract void DispatchRequest(string command, Table args, Response response);

		// ---- private ------------------------------------------------------------------------

		private void ProcessData()
		{
			while (!_stopRequested)
			{
				if (_bodyLength >= 0)
				{
					if (_rawData.Length >= _bodyLength)
					{
						var buf = _rawData.RemoveFirst(_bodyLength);

						_bodyLength = -1;

						Dispatch(Encoding.GetString(buf));

						continue;   // there may be more complete messages to process
					}
				}
				else
				{
					string s = _rawData.GetStart(MAX_HEADER_SIZE);
					var idx = s.IndexOf(TWO_CRLF, StringComparison.Ordinal);
					if (idx != -1)
					{
						// The one header field of the protocol comes first. An HTTP request has it too, further
						// down: a web page can send one to this port, and its body must not be read as a request.
						Match m = CONTENT_LENGTH_MATCHER.Match(s);
						if (!m.Success)
							throw new InvalidDataException("the client does not speak the Debug Adapter Protocol");

						_bodyLength = Convert.ToInt32(m.Groups[1].ToString());

						_rawData.RemoveFirst(idx + TWO_CRLF.Length);

						continue;   // try to handle a complete message
					}

					if (_rawData.Length >= MAX_HEADER_SIZE)
						throw new InvalidDataException("the client does not speak the Debug Adapter Protocol");
				}
				break;
			}
		}

		private void Dispatch(string req)
		{
			try
			{
				Table request = JsonTableConverter.ParseString(req).Table;
				if (request != null && request["type"].ToString() == "request")
				{
					var response = new Response(request);
					DispatchRequest(request.Get("command").String, request.Get("arguments").Table, response);
				}
			}
			catch
			{
			}
		}

		protected virtual void SendMessage(ProtocolMessage message)
		{
			var outputStream = _outputStream;

			if (outputStream == null)
			{
				return;
			}

			message.seq = _sequenceNumber++;


			var data = ConvertToBytes(message);

			try
			{
				outputStream.Write(data, 0, data.Length);
				outputStream.Flush();
			}
			catch (Exception)
			{
				// The client has gone, or does not read: with a part of a message sent it cannot go on either way.
				// This also ends the read that ProcessLoop waits in.
				Stop();
				outputStream.Dispose();
			}
		}


		// The converter escapes only the control characters that have a short form. All others are in strings,
		// since it writes no white space.
		private static string EscapeControlCharacters(string json)
		{
			return CONTROL_CHARACTERS.Replace(json, m => "\\u" + ((int)m.Value[0]).ToString("x4"));
		}

		private static byte[] ConvertToBytes(ProtocolMessage request)
		{
			var asJson = EscapeControlCharacters(request.ToTable().TableToJson());
			byte[] jsonBytes = Encoding.GetBytes(asJson);

			string header = string.Format("Content-Length: {0}{1}", jsonBytes.Length, TWO_CRLF);
			byte[] headerBytes = Encoding.GetBytes(header);

			byte[] data = new byte[headerBytes.Length + jsonBytes.Length];
			System.Buffer.BlockCopy(headerBytes, 0, data, 0, headerBytes.Length);
			System.Buffer.BlockCopy(jsonBytes, 0, data, headerBytes.Length, jsonBytes.Length);

			return data;
		}
	}

	//--------------------------------------------------------------------------------------

	class ByteBuffer
	{
		private byte[] _buffer = new byte[0];

		public int Length { get; private set; }

		/// <summary>The first bytes, at most this many, as ASCII text.</summary>
		public string GetStart(int most)
		{
			return Encoding.ASCII.GetString(_buffer, 0, Math.Min(Length, most));
		}

		public void Append(byte[] b, int length)
		{
			if (Length + length > _buffer.Length)
				Array.Resize(ref _buffer, Math.Max(Length + length, _buffer.Length * 2));

			System.Buffer.BlockCopy(b, 0, _buffer, Length, length);
			Length += length;
		}

		public byte[] RemoveFirst(int n)
		{
			byte[] b = new byte[n];
			System.Buffer.BlockCopy(_buffer, 0, b, 0, n);
			Length -= n;
			System.Buffer.BlockCopy(_buffer, n, _buffer, 0, Length);
			return b;
		}
	}
}
#endif
