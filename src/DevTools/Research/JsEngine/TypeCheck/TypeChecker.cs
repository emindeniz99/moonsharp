using System;
using System.Collections.Generic;
using System.Threading;

namespace JsEngine.TypeCheck
{
	// Checks the types of scripts with the compiler of TypeScript, which runs in an engine of its own on a thread of its own. The thread begins with the first check.
	// Check, TryGet and Dispose are for one thread, that of the editor, and none of them waits.
	sealed class TypeChecker : IDisposable
	{
		readonly Func<CompilerPackage> m_Package;
		readonly Func<string, string> m_Read;
		readonly string m_Script, m_Config;
		readonly object m_Lock = new object(); // for these three
		readonly HashSet<string> m_Changed = new HashSet<string>();
		string m_Messages;
		Exception m_Failure;
		volatile bool m_IsStopped, m_IsDisposed;
		Thread m_Thread;
		Runtime m_Runtime; // of the engine while its thread works, for the lock: an Engine lets no other thread in

		// package: called on the other thread, since a .tgz takes time to read. script: the text of check.js. config: that of a tsconfig.json. read: the text of a file, or null if
		// it is gone; called on the other thread too.
		public TypeChecker(Func<CompilerPackage> package, string script, string config, Func<string, string> read)
		{
			m_Package = package;
			m_Script = script;
			m_Config = config;
			m_Read = read;
		}

		// These files are new, changed or gone. A check that runs ends early, and the next one looks at its files too.
		public void Check(IEnumerable<string> names)
		{
			lock (m_Lock)
			{
				m_Changed.UnionWith(names);

				if (m_Changed.Count == 0)
					return;

				m_IsStopped = true;
				Monitor.Pulse(m_Lock);
			}

			if (m_Thread == null)
			{
				m_Thread = new Thread(Work, 16 << 20) { IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = "TypeScript" };
				m_Thread.Start();
			}
		}

		// The messages of a check that ended since the last call, a line for each: "folder/file.ts(12,5): error TS2322: ..". A line that begins with a space belongs to the one before.
		// An error of the compiler itself, or of the package, is thrown here.
		public bool TryGet(out string messages)
		{
			lock (m_Lock)
			{
				Exception failure = m_Failure;
				messages = m_Messages;
				m_Messages = null;
				m_Failure = null;

				if (failure != null)
					throw new InvalidOperationException("The types are not checked: " + failure.Message, failure);

				return messages != null;
			}
		}

		// Its thread has not ended yet.
		public bool IsAlive { get { return m_Thread != null && m_Thread.IsAlive; } }

		public void Dispose()
		{
			lock (m_Lock)
			{
				m_IsDisposed = m_IsStopped = true;
				Monitor.Pulse(m_Lock);

				if (m_Runtime != null)
					m_Runtime.EndSoon();
			}
		}

		void Work()
		{
			try
			{
				CompilerPackage package = m_Package();

				if (m_IsDisposed)
					return;

				var options = new EngineOptions();
				options.Libraries.Add(JsLibrary.TypedArrays);

				using (var engine = new Engine(options))
				{
					lock (m_Lock)
						m_Runtime = engine.Used;

					try
					{
						if (!m_IsDisposed)
							Work(engine, package);
					}
					finally
					{
						lock (m_Lock)
							m_Runtime = null;
					}
				}
			}
			catch (Exception e) when (!(e is ThreadAbortException))
			{
				// Not after Dispose: nobody asks for it, and it holds the engine, 50 to 140 MB, for as long as Mono knows the thread.
				lock (m_Lock)
					m_Failure = m_IsDisposed ? null : e;
			}
		}

		void Work(Engine engine, CompilerPackage package)
		{
			JsValue readFile = engine.NewFunction("readFile", a =>
			{
				string name = a[0].AsString(), text = name.StartsWith("/lib/", StringComparison.Ordinal) ? package.Text(name.Substring(5)) : m_Read(name.Substring(1));
				return text ?? default(JsValue);
			});

			JsValue isStopped = engine.NewFunction("isStopped", a => m_IsStopped);
			CompiledScript compiler = engine.Compile(package.Text("typescript.js"), "typescript.js"); // the one part that nothing can end

			if (m_IsDisposed)
				return;

			compiler.Run();
			JsValue check = engine.Run(m_Script, "check.js").Call(engine.Global.Get("ts"), readFile, m_Config, default(JsValue), isStopped);

			while (true)
			{
				string names;

				lock (m_Lock)
				{
					while (m_Changed.Count == 0 && !m_IsDisposed)
						Monitor.Wait(m_Lock);

					if (m_IsDisposed)
						return;

					names = string.Join("\n", m_Changed);
					m_Changed.Clear();
					m_IsStopped = false;
				}

				JsValue said = check.Call(names);

				lock (m_Lock)
					if (said.Type == JsType.String && m_Changed.Count == 0)
						m_Messages = said.AsString();
			}
		}
	}
}
