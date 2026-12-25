using System;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;
using MoonSharp.Interpreter;
using MoonSharp.RemoteDebugger;
using MoonSharp.RemoteDebugger.Network;
using NUnit.Framework;

namespace DotNetCoreTestRunner.Dap
{
	/// <summary>
	/// The older debugger, MoonSharp.RemoteDebugger, over TCP: messages are XML and end with a zero byte.
	/// </summary>
	[TestFixture]
	public class RemoteDebuggerTests
	{
		const string Handshake = "<Command cmd=\"handshake\" arg=\"\" />";

		sealed class Client : IDisposable
		{
			readonly TcpClient m_Tcp = new TcpClient() { NoDelay = true, ReceiveTimeout = 20000 };

			public Client(int port)
			{
				m_Tcp.Connect(IPAddress.Loopback, port);
			}

			public void Send(string message)
			{
				m_Tcp.GetStream().Write(Encoding.UTF8.GetBytes(message + "\0"));
			}

			/// <summary>The next message, or null when the server has closed the connection.</summary>
			public string Read()
			{
				var bytes = new System.IO.MemoryStream();

				try
				{
					for (int b; (b = m_Tcp.GetStream().ReadByte()) > 0; bytes.WriteByte((byte)b)) { }
				}
				catch (System.IO.IOException ex) when ((ex.InnerException as SocketException)?.SocketErrorCode == SocketError.ConnectionReset)
				{
				}

				return bytes.Length > 0 ? Encoding.UTF8.GetString(bytes.ToArray()) : null;
			}

			public string ReadUntil(string text)
			{
				for (string message; (message = Read()) != null;)
				{
					if (message.Contains(text))
						return message;
				}

				throw new AssertionException("the connection ended before " + text);
			}

			public void Dispose()
			{
				m_Tcp.Dispose();
			}
		}

		/// <summary>Attaches scripts at ports that are free, the first at the returned one.</summary>
		static RemoteDebuggerService Attach(out int port, params Script[] scripts)
		{
			return Attach(out port, false, scripts);
		}

		static RemoteDebuggerService Attach(out int port, bool http, params Script[] scripts)
		{
			for (int attempt = 0; ; attempt++)
			{
				port = 20000 + Random.Shared.Next(30000);
				RemoteDebuggerService service = null;

				try
				{
					service = new RemoteDebuggerService(new RemoteDebuggerOptions()
					{
						NetworkOptions = Utf8TcpServerOptions.LocalHostOnly | Utf8TcpServerOptions.SingleClientOnly,
						HttpPort = http ? port + 1000 : (int?)null,
						RpcPortBase = port,
					});

					foreach (Script script in scripts)
						service.Attach(script, "script");

					return service;
				}
				catch (SocketException) when (attempt < 20)
				{
					service?.Dispose();
				}
			}
		}

		static void Finish(Task task)
		{
			Assert.IsTrue(task.Wait(TimeSpan.FromSeconds(20)), "not done in time");
		}

		[Test]
		public void Remote_RunsAScriptStepByStep()
		{
			var script = new Script(CoreModules.Preset_Complete);
			using RemoteDebuggerService service = Attach(out int port, script);
			using var client = new Client(port);
			client.Send(Handshake);
			client.ReadUntil("<welcome");
			Task<DynValue> run = DebuggedHost.Run(() => script.DoString("local a = 1\na = a + 1\nreturn a"));
			StringAssert.Contains("lf=\"1\"", client.ReadUntil("<source-loc"));
			client.Send("<Command cmd=\"stepover\" arg=\"\" />");
			StringAssert.Contains("lf=\"2\"", client.ReadUntil("<source-loc"));
			client.Send("<Command cmd=\"run\" arg=\"\" />");
			client.ReadUntil("<execution-completed");
			Finish(run);
			Assert.AreEqual(2, run.Result.Number);
		}

		[Test]
		public void Remote_AMessageThatMakesNoSenseDoesNotEndTheHost()
		{
			using RemoteDebuggerService service = Attach(out int port, new Script());

			// The error was raised on a thread of the pool. A web page can make a browser send such messages.
			foreach (string message in new[] { "POST / HTTP/1.1", "<Command", "<Command cmd=\"error_rx\" arg=\"(\" />",
				"<Command cmd=\"breakpoint\" src=\"x\" line=\"\" col=\"\" />", "<Command cmd=\"breakpoint\" src=\"99\" line=\"1\" col=\"1\" />" })
			{
				using var other = new Client(port);
				other.Send(message);
				Assert.IsNull(other.Read(), message);
			}

			using var client = new Client(port);
			client.Send(Handshake);
			client.ReadUntil("<welcome");
		}

		[Test]
		public void Remote_DisposeLetsAStoppedScriptGoOn()
		{
			var script = new Script(CoreModules.Preset_Complete);
			RemoteDebuggerService service = Attach(out int port, script);
			using var client = new Client(port);
			client.Send(Handshake);
			client.ReadUntil("<welcome");
			Task<DynValue> run = DebuggedHost.Run(() => script.DoString("local a = 1\nreturn a"));
			client.ReadUntil("<source-loc");
			service.Dispose();
			Finish(run);

			while (client.Read() != null) { } // the connection ends too

			Finish(DebuggedHost.Run(() => script.DoString("return 2")));
		}

		[Test]
		public void Remote_EachScriptHasAPortOfItsOwn()
		{
			using RemoteDebuggerService service = Attach(out int port, new Script(), new Script());

			for (int i = 0; i < 2; i++)
			{
				using var client = new Client(port + i);
				client.Send(Handshake);
				client.ReadUntil("<welcome");
			}
		}

		[Test]
		public void Remote_ServesItsPages()
		{
			// The files were not in the assembly: the constructor raised a NullReferenceException.
			using RemoteDebuggerService service = Attach(out int port, true, new Script(), new Script());
			using var http = new System.Net.Http.HttpClient() { BaseAddress = new Uri(service.HttpUrlStringLocalHost) };
			string list = http.GetStringAsync("").Result;
			StringAssert.Contains($"Debugger?port={port}\"", list);
			StringAssert.Contains($"Debugger?port={port + 1}\"", list);
			StringAssert.Contains("Main.swf", http.GetStringAsync("Debugger").Result);
			Assert.Greater(http.GetByteArrayAsync("jquery.min.js").Result.Length, 1000);
		}

		[Test]
		public void Remote_CharactersThatXmlDoesNotHave()
		{
			var script = new Script(CoreModules.Preset_Complete);
			using RemoteDebuggerService service = Attach(out int port, script);
			using var client = new Client(port);
			client.Send(Handshake);
			client.ReadUntil("<welcome");
			client.Send("<Command cmd=\"addwatch\" arg=\"s\" />");

			// The writer refused them, which raised an error in the host's call.
			Task<DynValue> run = DebuggedHost.Run(() => script.DoString("local s = '\u001b' .. '\\0\U0001F600'\nreturn pcall(error, s)"));
			client.ReadUntil("local s = '?'");
			client.ReadUntil("lf=\"1\"");
			client.Send("<Command cmd=\"stepover\" arg=\"\" />");
			client.ReadUntil("value=\"&quot;??\U0001F600&quot;\"");
			client.Send("<Command cmd=\"run\" arg=\"\" />");
			client.ReadUntil("<execution-completed");
			Finish(run);
		}

		[Test]
		public void Remote_CommandsSentWhileNothingWasStopped()
		{
			var script = new Script(CoreModules.Preset_Complete);
			using RemoteDebuggerService service = Attach(out int port, script);
			DynValue chunk = script.LoadString("local a = 1\na = a + 1\na = a + 1\nreturn a");
			using var client = new Client(port);
			client.Send(Handshake);
			client.ReadUntil("<welcome");

			// A breakpoint stays wanted however long it waits; "run" was meant for a stop that is over.
			client.Send($"<Command cmd=\"breakpoint\" arg=\"set\" src=\"{script.SourceCodeCount - 1}\" line=\"3\" col=\"1\" />");
			client.Send("<Command cmd=\"run\" arg=\"\" />");
			client.Send("<Command cmd=\"error_rx\" arg=\"done\" />");
			client.ReadUntil("<error_rx"); // the server has read all three
			System.Threading.Thread.Sleep(200);

			Task<DynValue> run = DebuggedHost.Run(() => script.Call(chunk));
			StringAssert.Contains("lf=\"1\"", client.ReadUntil("<source-loc"));
			client.ReadUntil("<breakpoints");
			client.Send("<Command cmd=\"stepover\" arg=\"\" />");
			string location;

			// The place of a stop is sent again after a breakpoint has changed.
			while ((location = client.ReadUntil("<source-loc")).Contains("lf=\"1\"")) { }

			StringAssert.Contains("lf=\"2\"", location);
			client.Send("<Command cmd=\"run\" arg=\"\" />");
			client.ReadUntil("lf=\"3\"");
			client.Send("<Command cmd=\"run\" arg=\"\" />");
			client.ReadUntil("<execution-completed");
			Finish(run);
			Assert.AreEqual(3, run.Result.Number);
		}

		[Test]
		public void Remote_ShowsWatchesThatFailAndSendsThemAgainWhenAsked()
		{
			var script = new Script(CoreModules.Preset_Complete);
			using RemoteDebuggerService service = Attach(out int port, true, script);
			using var http = new System.Net.Http.HttpClient() { BaseAddress = new Uri(service.HttpUrlStringLocalHost) };
			StringAssert.Contains("Unknown", http.GetStringAsync("").Result);
			using var client = new Client(port);
			client.Send(Handshake);
			client.ReadUntil("<welcome");
			Task<DynValue> run = DebuggedHost.Run(() => script.DoString("local a = 5\nreturn a"));
			client.ReadUntil("<source-loc");
			client.Send("<Command cmd=\"addwatch\" arg=\"none.field,1 + 1\" />");

			// The second time only because of the refresh: what has not changed is not sent again.
			for (int i = 0; i < 2; i++)
			{
				string watches = client.ReadUntil("none.field");
				StringAssert.Contains("type=\"error\"", watches);
				StringAssert.Contains("type=\"number\"", watches);
				// The server sends the watches a moment before it waits.
				Assert.IsTrue(System.Threading.SpinWait.SpinUntil(() => http.GetStringAsync("").Result.Contains("Waiting debugger"), 10000));
				client.Send("<Command cmd=\"refresh\" arg=\"\" />");
			}

			client.ReadUntil("none.field");
			client.Send("<Command cmd=\"run\" arg=\"\" />");
			client.ReadUntil("<execution-completed");
			Finish(run);
		}
	}
}
