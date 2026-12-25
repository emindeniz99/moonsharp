using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;

namespace DotNetCoreTestRunner.Dap
{
	/// <summary>
	/// A Debug Adapter Protocol client over TCP on loopback, as an editor would be. Every wait is for a
	/// message or for the end of the script, with a timeout; nothing sleeps. System.Text.Json parses
	/// what the server sends, so text that is not valid JSON fails the test.
	/// </summary>
	sealed class DapClient : IDisposable
	{
		static readonly TimeSpan s_Timeout = TimeSpan.FromSeconds(20);

		readonly TcpClient m_Tcp;
		readonly NetworkStream m_Stream;
		readonly object m_Lock = new object();
		readonly List<JsonObject> m_Responses = new List<JsonObject>();
		readonly List<JsonObject> m_Events = new List<JsonObject>();
		string m_ReadError;
		volatile bool m_Frozen;
		int m_Seq;

		public DapClient(int port)
		{
			m_Tcp = new TcpClient() { NoDelay = true };
			m_Tcp.Connect(IPAddress.Loopback, port);
			m_Stream = m_Tcp.GetStream();
			new Thread(ReadLoop) { IsBackground = true, Name = "DapClient" }.Start();
		}

		void ReadLoop()
		{
			string error = "the server closed the connection";
			int received = 0;

			try
			{
				while (true)
				{
					int length = -1;

					for (string line; (line = ReadHeaderLine()) != "";)
					{
						if (line == null)
							return;

						if (line.StartsWith("Content-Length: "))
							length = int.Parse(line.Substring("Content-Length: ".Length));
					}

					byte[] body = new byte[length];
					m_Stream.ReadExactly(body, 0, length);
					JsonObject message = JsonNode.Parse(body).AsObject();

					if ((int?)message["seq"] != ++received)
						throw new InvalidDataException("message " + received + " has the seq " + message["seq"]);

					lock (m_Lock)
					{
						((string)message["type"] == "response" ? m_Responses : m_Events).Add(message);
						Monitor.PulseAll(m_Lock);
					}

					if (m_Frozen)
						return;
				}
			}
			catch (Exception ex)
			{
				error = ex.Message;
			}
			finally
			{
				lock (m_Lock)
				{
					m_ReadError = error;
					Monitor.PulseAll(m_Lock);
				}
			}
		}

		string ReadHeaderLine()
		{
			var line = new StringBuilder();

			for (int b; (b = m_Stream.ReadByte()) != '\n'; line.Append((char)b))
			{
				if (b < 0)
					return null;
			}

			return line.ToString().TrimEnd('\r');
		}

		/// <summary>
		/// Waits until <paramref name="find"/> returns something. The lock is held while it runs.
		/// </summary>
		T WaitFor<T>(string what, Func<T> find) where T : class
		{
			DateTime deadline = DateTime.UtcNow + s_Timeout;

			lock (m_Lock)
			{
				while (true)
				{
					T found = find();

					if (found != null)
						return found;

					if (m_ReadError != null)
						throw new AssertionException($"waiting for {what}: {m_ReadError}");

					TimeSpan left = deadline - DateTime.UtcNow;

					if (left <= TimeSpan.Zero || !Monitor.Wait(m_Lock, left))
						throw new AssertionException($"no {what} within {s_Timeout.TotalSeconds} s; events received: "
							+ string.Join(", ", m_Events.Select(e => e.ToJsonString())));
				}
			}
		}

		static JsonObject Take(List<JsonObject> messages, Func<JsonObject, bool> match)
		{
			int i = messages.FindIndex(m => match(m));

			if (i < 0)
				return null;

			JsonObject message = messages[i];
			messages.RemoveAt(i);
			return message;
		}

		public int Send(string command, JsonObject arguments = null)
		{
			int seq = ++m_Seq;
			var request = new JsonObject { ["seq"] = seq, ["type"] = "request", ["command"] = command };

			if (arguments != null)
				request["arguments"] = arguments;

			SendRaw(request.ToJsonString());
			return seq;
		}

		public void SendRaw(string json)
		{
			byte[] body = Encoding.UTF8.GetBytes(json);
			byte[] header = Encoding.ASCII.GetBytes($"Content-Length: {body.Length}\r\n\r\n");
			m_Stream.Write(header.Concat(body).ToArray());
		}

		/// <summary>Sends bytes that are not a whole message.</summary>
		public void SendBytes(string text)
		{
			m_Stream.Write(Encoding.ASCII.GetBytes(text));
		}

		/// <summary>Sends a request and returns its response, whether it succeeded or not.</summary>
		public JsonObject Ask(string command, JsonObject arguments = null)
		{
			int seq = Send(command, arguments);
			JsonObject response = WaitFor("response to " + command, () => Take(m_Responses, m => (int)m["request_seq"] == seq));
			Assert.AreEqual(command, (string)response["command"]);
			return response;
		}

		/// <summary>Sends a request that must succeed and returns the body of its response.</summary>
		public JsonObject Request(string command, JsonObject arguments = null)
		{
			JsonObject response = Ask(command, arguments);
			Assert.IsTrue((bool)response["success"], $"{command} failed: {response["message"]}");
			return response["body"] as JsonObject;
		}

		public JsonObject Event(string name, Func<JsonObject, bool> match = null)
		{
			return WaitFor("event " + name, () => Take(m_Events, m => (string)m["event"] == name
				&& (match == null || match(m["body"] as JsonObject))))["body"] as JsonObject;
		}

		/// <summary>The text of the console output received so far that has not been taken yet.</summary>
		public string TakeOutput()
		{
			lock (m_Lock)
			{
				var text = new StringBuilder();

				while (Take(m_Events, m => (string)m["event"] == "output") is JsonObject output)
					text.Append((string)output["body"]["output"]);

				return text.ToString();
			}
		}

		/// <summary>Waits until the script stops, and fails when it ends instead.</summary>
		public JsonObject Stopped(Task script, string reason)
		{
			JsonObject stopped = StoppedOrEnded(script);
			Assert.IsNotNull(stopped, "the script ended without a stop");
			Assert.AreEqual(reason, (string)stopped["reason"], stopped.ToJsonString());
			return stopped;
		}

		/// <summary>Waits until the script ends, and fails when it stops instead.</summary>
		public void Ended(Task script)
		{
			JsonObject stopped = StoppedOrEnded(script);
			Assert.IsNull(stopped, "the script stopped again: " + stopped?.ToJsonString());
			script.GetAwaiter().GetResult();
		}

		/// <summary>The body of the next stopped event, or null when the script ends without one.</summary>
		public JsonObject StoppedOrEnded(Task script)
		{
			script.ContinueWith(_ => { lock (m_Lock) Monitor.PulseAll(m_Lock); }, TaskScheduler.Default);
			object result = WaitFor("stop or end of the script", () => TakeStopped() ?? (script.IsCompleted ? script : (object)null));

			// The response comes after every event sent before the script ended.
			if (result == script)
			{
				Request("threads");
				lock (m_Lock)
					result = TakeStopped();
			}

			return (result as JsonObject)?["body"] as JsonObject;
		}

		JsonObject TakeStopped()
		{
			return Take(m_Events, m => (string)m["event"] == "stopped");
		}

		/// <summary>Reads nothing after the next message, as an editor that hangs.</summary>
		public void Freeze()
		{
			m_Frozen = true;
		}

		/// <summary>Closes the connection without a disconnect request, as an editor that crashes does.</summary>
		public void Dispose()
		{
			m_Tcp.Dispose();
		}

		/// <summary>Waits until the server closes the connection.</summary>
		public void Closed()
		{
			DateTime deadline = DateTime.UtcNow + s_Timeout;

			lock (m_Lock)
			{
				while (m_ReadError == null)
				{
					TimeSpan left = deadline - DateTime.UtcNow;
					Assert.IsTrue(left > TimeSpan.Zero && Monitor.Wait(m_Lock, left), "the server kept the connection open");
				}
			}
		}
	}
}
