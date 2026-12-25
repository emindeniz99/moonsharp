#if !UNITY_5_3_OR_NEWER || UNITY_EDITOR || DEVELOPMENT_BUILD || MOONSHARP_DEBUG_SERVER // see ReleaseBuild.cs
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using MoonSharp.Interpreter;
using MoonSharp.Interpreter.Debugging;
using MoonSharp.VsCodeDebugger.DebuggerLogic;

namespace MoonSharp.VsCodeDebugger
{
	/// <summary>
	/// Class implementing a debugger allowing attaching from a Visual Studio Code debugging session.
	/// </summary>
	public class MoonSharpVsCodeDebugServer : IDisposable
	{
		// A client that reads nothing for this long is dropped: until then, a script that sends it something waits.
		const int SEND_TIMEOUT = 10000;
		const int POLL_INTERVAL = 200000; // microseconds

		readonly int m_Port;
		readonly object m_Lock = new object();
		readonly List<AsyncDebugger> m_PendingDebuggerList = new List<AsyncDebugger>();

		TcpListener m_Listener;
		ScriptDebugSession m_Session;
		Socket m_Client;

		/// <summary>
		/// Initializes a new instance of the <see cref="MoonSharpVsCodeDebugServer" /> class.
		/// </summary>
		/// <param name="port">The port on which the debugger listens. It's recommended to use 41912.</param>
		public MoonSharpVsCodeDebugServer(int port = 41912)
		{
			m_Port = port;
		}

		/// <summary>
		/// Attaches the specified script to the debug server.
		/// </summary>
		public void AttachToScript(Script script, string name, Func<SourceCode, string> sourceFinder = null)
		{
			if (script == null)
			{
				throw new ArgumentException("Cannot attach to null");
			}

			lock (m_Lock)
			{
				if (m_Session?.HasScript(script) == true || m_PendingDebuggerList.Any(d => d.Script == script))
				{
					throw new ArgumentException("Script already attached to this debug server.");
				}

				var debugger = new AsyncDebugger(script, sourceFinder ?? FindSource, name);
				if (m_Session != null)
				{
					m_Session.AddDebugger(debugger);
				}
				else
				{
					m_PendingDebuggerList.Add(debugger);
				}
			}
		}

		// Lua's name for a chunk that comes from a file is '@' and the file.
		static string FindSource(SourceCode source)
		{
			return source.Name.StartsWith("@", StringComparison.Ordinal) ? source.Name.Substring(1) : source.Name;
		}

		/// <summary>
		/// Replaces a script attached to the debug server.
		/// </summary>
		public void ReplaceAttachedScript(Script previousScript, Script newScript, string name = null, Func<SourceCode, string> sourceFinder = null)
		{
			lock (m_Lock)
			{
				if (newScript == null)
				{
					Detach(previousScript);
					return;
				}

				if (m_Session != null)
				{
					AsyncDebugger previousDebugger = m_Session.FindDebugger(previousScript);
					if (previousDebugger == null)
					{
						throw new ArgumentException($"Cannot replace script \"{name}\" that is not attached to this debug server.");
					}

					var replacement = new AsyncDebugger(newScript, sourceFinder ?? previousDebugger.SourceFinder, name ?? previousDebugger.Name);
					m_Session.ReplaceDebugger(previousDebugger, replacement);
				}
				else
				{
					int index = m_PendingDebuggerList.FindIndex(d => d.Script == previousScript);
					if (index < 0)
					{
						throw new ArgumentException($"Cannot replace script \"{name}\" that is not attached to this pending debug server.");
					}

					AsyncDebugger previousDebugger = m_PendingDebuggerList[index];
					m_PendingDebuggerList[index] = new AsyncDebugger(newScript, sourceFinder ?? previousDebugger.SourceFinder, name ?? previousDebugger.Name);
				}
			}
		}

		/// <summary>
		/// Detaches the specified script.
		/// </summary>
		public void Detach(Script script)
		{
			if (script == null)
			{
				throw new ArgumentException("Cannot detach null.");
			}

			lock (m_Lock)
			{
				if (m_Session != null)
				{
					if (!m_Session.RemoveDebugger(script))
					{
						throw new ArgumentException("Cannot find script associated with debugger.");
					}
				}
				else
				{
					int removed = m_PendingDebuggerList.RemoveAll(d => d.Script == script);
					if (removed == 0)
					{
						throw new ArgumentException("Cannot find script associated with debugger.");
					}
				}
			}
		}

		/// <summary>
		/// Requests a pause for the specified attached script.
		/// </summary>
		public void RequestPause(Script script)
		{
			if (script == null)
			{
				throw new ArgumentException("Cannot pause null.");
			}

			lock (m_Lock)
			{
				if (m_Session != null)
				{
					if (!m_Session.RequestPause(script))
					{
						throw new ArgumentException("Cannot find script associated with debugger.");
					}
				}
				else
				{
					// Without a client there is nobody to pause for.
					if (!m_PendingDebuggerList.Any(d => d.Script == script))
					{
						throw new ArgumentException("Cannot find script associated with debugger.");
					}
				}
			}
		}

		/// <summary>
		/// Gets a list of the attached debuggers by id and name
		/// </summary>
		public IEnumerable<KeyValuePair<int, string>> GetAttachedDebuggersByIdAndName()
		{
			lock (m_Lock)
			{
				if (m_Session != null)
				{
					return m_Session.GetAttachedDebuggersByIdAndName();
				}

				int threadId = 1;
				return m_PendingDebuggerList.Select(d => new KeyValuePair<int, string>(threadId++, d.Name)).ToList();
			}
		}

		/// <summary>
		/// Gets the port on which the server listens, or 0 while it does not. With 0 as the port of the constructor, the
		/// system chooses a free one, and this is it.
		/// </summary>
		public int Port
		{
			get
			{
				lock (m_Lock)
				{
					return m_Listener != null ? ((IPEndPoint)m_Listener.LocalEndpoint).Port : 0;
				}
			}
		}

		/// <summary>
		/// Gets or sets a delegate which will be called when logging messages are generated
		/// </summary>
		public Action<string> Logger { get; set; }

		/// <summary>
		/// Stops listening.
		/// </summary>
		public void Dispose()
		{
			lock (m_Lock)
			{
				if (m_Session?.Terminate(1000) == false)
				{
					// A script waits for a client that does not read. Without the client it goes on.
					CloseClient();
					m_Session.Terminate(System.Threading.Timeout.Infinite);
				}

				m_Session = null;
				CloseClient();
				m_Listener?.Stop();
				m_Listener = null;
				m_PendingDebuggerList.Clear();
			}
		}

		/// <summary>
		/// Starts listening on localhost for incoming connections.
		/// </summary>
		public MoonSharpVsCodeDebugServer Start()
		{
			lock (m_Lock)
			{
				if (m_Session != null)
				{
					throw new InvalidOperationException("Cannot start; server has already been started.");
				}

				var listener = new TcpListener(IPAddress.Loopback, m_Port);
				listener.Start(); // raises an error when the port is taken
				m_Listener = listener;
				int port = ((IPEndPoint)m_Listener.LocalEndpoint).Port;
				m_Session = new ScriptDebugSession();

				foreach (AsyncDebugger debugger in m_PendingDebuggerList)
				{
					m_Session.AddDebugger(debugger);
				}

				m_PendingDebuggerList.Clear();

				SpawnThread("VsCodeDebugServer_" + port, ListenThread);
				return this;
			}
		}

		void ListenThread()
		{
			TcpListener listener;
			ScriptDebugSession session;

			lock (m_Lock)
			{
				listener = m_Listener;
				session = m_Session;
			}

			if (listener == null || session == null)
			{
				return;
			}

			int port = ((IPEndPoint)listener.LocalEndpoint).Port;
			Socket server = listener.Server;
			System.Threading.Thread clientThread = null;

			try
			{
				while (true)
				{
					while (!WaitForInput(server))
					{
						// again
					}

					session.IsWorking = true;
					Socket clientSocket = listener.AcceptSocket();

					try
					{
						Log("[{0}] : Accepted connection from client {1}", port, clientSocket.RemoteEndPoint);

						// A client that restarts connects again as soon as its disconnect request is answered.
						if (session.StopRequested)
						{
							clientThread?.Join();
						}

						if (session.ClientConnected)
						{
							Log("[{0}] : Rejecting connection because a debug client is already connected", port);
							Close(clientSocket);
							session.IsWorking = false;
							continue;
						}

						var stream = new NetworkStream(clientSocket, true);

						lock (m_Lock)
						{
							if (m_Session != session)
							{
								Close(clientSocket);
								return;
							}

							m_Client = clientSocket;
							clientSocket.NoDelay = true; // a response and the event after it are two small packets
							clientSocket.SendTimeout = SEND_TIMEOUT;
							session.Connect(stream);
						}

						clientThread = SpawnThread("VsCodeDebugSession_" + port, () =>
						{
							try
							{
								session.ProcessLoop(stream, () => WaitForInput(clientSocket));
							}
							catch (Exception ex)
							{
								Log("[{0}] : Error : {1}", port, ex.Message);
							}

							Close(clientSocket);
							Log("[{0}] : Client connection closed", port);
						});
					}
					catch (Exception ex) when (ex is SocketException || ex is IOException)
					{
						// This client has gone already: Mono raises for the address of its socket.
						Log("[{0}] : Client connection failed : {1}", port, ex.Message);
						Close(clientSocket);
						session.IsWorking = false;
					}
				}
			}
			catch (Exception ex) when (ex is SocketException || ex is ObjectDisposedException || ex is InvalidOperationException)
			{
				// expected when stopping listener
			}
			catch (Exception ex)
			{
				Log("Fatal error in listening thread : {0}", ex.Message);
			}
		}

		// A program that ends with this server still there: IL2CPP ends its threads first, and can do that only while they sleep or
		// wait for each other. A thread that waits for a socket would keep the program from ending.
		static bool WaitForInput(Socket socket)
		{
			if (socket.Poll(POLL_INTERVAL, SelectMode.SelectRead))
				return true;

			System.Threading.Thread.Sleep(1);
			return false;
		}

		void Log(string format, params object[] args)
		{
			Action<string> logger = Logger;
			if (logger != null)
			{
				logger(string.Format(format, args));
			}
		}

		// Ends the read that the client's thread waits in; the thread closes the socket.
		void CloseClient()
		{
			try
			{
				m_Client?.Shutdown(SocketShutdown.Both);
			}
			catch (Exception)
			{
				// the client has gone already
			}

			m_Client = null;
		}

		static void Close(Socket socket)
		{
			try
			{
				socket.Shutdown(SocketShutdown.Both);
			}
			catch (SocketException)
			{
				// ignore
			}
			catch (ObjectDisposedException)
			{
				// closed when a message could not be sent
			}
			finally
			{
				socket.Close();
			}
		}

		static System.Threading.Thread SpawnThread(string name, Action threadProc)
		{
			var thread = new System.Threading.Thread(() => threadProc())
			{
				IsBackground = true,
				Name = name
			};

			thread.Start();
			return thread;
		}
	}
}
#endif
