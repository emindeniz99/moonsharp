#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

// A code editor that has one breakpoint, notes where the game stops, and lets it go on at once.
sealed class CodeEditor : IDisposable
{
	readonly TcpClient m_Client;
	readonly Stream m_Stream;
	readonly ManualResetEventSlim m_IsReady = new ManualResetEventSlim();
	int m_Last;
	public readonly List<string> Stops = new List<string>();
	public string Output = "";
	public volatile bool IsClosed;

	public CodeEditor(int port, string file, int line)
	{
		m_Client = new TcpClient("127.0.0.1", port);
		m_Stream = m_Client.GetStream();
		new Thread(Read) { IsBackground = true }.Start();
		Send("initialize", "{}");
		Send("attach", "{}");
		Send("setBreakpoints", "{\"source\":{\"path\":\"" + Path.GetFullPath(file).Replace('\\', '/') + "\"},\"breakpoints\":[{\"line\":" + line + "}]}");
		Send("configurationDone", "{}");

		if (!m_IsReady.Wait(10000))
			throw new Exception("the debugger does not answer");
	}

	string m_Answer;
	public bool HasAnswer { get { lock (m_Stream) return m_Answer != null; } }
	public string TakeAnswer() { lock (m_Stream) { string a = m_Answer; m_Answer = null; return a ?? "none"; } }

	public void Send(string command, string arguments)
	{
		lock (m_Stream)
		{
			byte[] body = Encoding.UTF8.GetBytes("{\"type\":\"request\",\"seq\":" + ++m_Last + ",\"command\":\"" + command + "\",\"arguments\":" + arguments + "}");
			byte[] head = Encoding.ASCII.GetBytes("Content-Length: " + body.Length + "\r\n\r\n");
			m_Stream.Write(head, 0, head.Length);
			m_Stream.Write(body, 0, body.Length);
		}
	}

	void Read()
	{
		try
		{
			var reader = new BinaryReader(m_Stream);

			while (true)
			{
				string head = "";

				while (!head.EndsWith("\r\n\r\n"))
					head += (char)reader.ReadByte();

				string body = Encoding.UTF8.GetString(reader.ReadBytes(int.Parse(Regex.Match(head, "[0-9]+").Value)));

				if (body.Contains("\"command\":\"configurationDone\""))
					m_IsReady.Set();
				else if (body.Contains("\"command\":\"evaluate\"") || body.Contains("\"command\":\"completions\""))
					lock (m_Stream) m_Answer = body;
				else if (body.Contains("\"event\":\"stopped\""))
					Send("stackTrace", "{\"threadId\":1}");
				else if (body.Contains("\"event\":\"output\""))
					Output += Regex.Match(body, "\"output\":\"(.*?)\"").Groups[1].Value;
				else if (body.Contains("\"stackFrames\""))
				{
					Stops.Add(Regex.Match(body, "\"name\":\"(.*?)\"").Groups[1].Value + ":" + Regex.Match(body, "\"line\":([0-9]+)").Groups[1].Value);
					Send("continue", "{\"threadId\":1}");
				}
			}
		}
		catch (Exception) { IsClosed = true; }
	}

	public void Dispose() { m_Client.Close(); }
}
#endif
