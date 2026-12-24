using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using System.Threading;

namespace MoonSharp.CoreClrReloadCheck
{
	/// <summary>
	/// Loads assemblies from bytes, as Unity 7 does, so Assembly.Location is empty. Assemblies it does not
	/// have come from <paramref name="shared"/>, or from the default context.
	/// </summary>
	sealed class BytesLoadContext : AssemblyLoadContext
	{
		readonly string m_Folder;
		readonly HashSet<string> m_Names;
		readonly AssemblyLoadContext m_Shared;

		public BytesLoadContext(string name, string folder, IEnumerable<string> names, AssemblyLoadContext shared, bool collectible)
			: base(name, collectible)
		{
			m_Folder = folder;
			m_Names = new HashSet<string>(names);
			m_Shared = shared;
		}

		protected override Assembly Load(AssemblyName assemblyName)
		{
			if (m_Names.Contains(assemblyName.Name))
				return LoadFromStream(new MemoryStream(File.ReadAllBytes(Path.Combine(m_Folder, assemblyName.Name + ".dll"))));

			return m_Shared?.LoadFromAssemblyName(assemblyName);
		}
	}

	static class Program
	{
		const string GAME = "Game";
		static readonly string[] LIBRARY = { "MoonSharp.Interpreter", "MoonSharp.VsCodeDebugger" };

		static readonly string s_Folder = Path.Combine(AppContext.BaseDirectory, "game");
		static int s_Failures;

		static int Main()
		{
			Console.WriteLine("CoreClrReloadCheck on .NET {0}", Environment.Version);

			// 1. Everything reloads: the library and the game share one collectible context.
			string first = null;

			for (int round = 1; round <= 3; round++)
			{
				WeakReference context = PlayAndUnload(null, "debugger", round, ref first, "library and game reload");
				Check(Collected(context), "library and game reload, round " + round + ": the context is collected");
			}

			// 2. Only the game reloads: the library stays loaded and must let go of the game's types.
			var library = new BytesLoadContext("library", s_Folder, LIBRARY, null, false);
			first = null;

			for (int round = 1; round <= 3; round++)
			{
				WeakReference context = PlayAndUnload(library, "debugger", round, ref first, "game reloads");
				Check(Collected(context), "game reloads, round " + round + ": the context is collected");
			}

			// 3. Play mode twice without a reload: static fields keep their values, the results must not.
			var session = new BytesLoadContext("twice", s_Folder, LIBRARY.Append(GAME), null, true);
			string once = Play(session, "debugger");
			string twice = Play(session, "debugger");
			Check(once == twice, "play mode twice: the second run gives what the first gave", once, twice);

			// 4. A game that leaves the debug server running. Its threads keep the context until the server
			// is disposed, which a host does from its hook for code unloading.
			first = null;
			WeakReference left = PlayAndUnload(null, "debugger leave-server", 1, ref first, "server left running");
			Console.WriteLine("  note  server left running: the context is {0}", Collected(left) ? "collected" : "kept, as expected of a listening server");

			Console.WriteLine(s_Failures == 0 ? "OK" : "FAILED: " + s_Failures);
			return s_Failures == 0 ? 0 : 1;
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		static WeakReference PlayAndUnload(AssemblyLoadContext library, string options, int round, ref string first, string name)
		{
			var context = new BytesLoadContext(name + " " + round, s_Folder, library == null ? LIBRARY.Append(GAME) : new[] { GAME }, library, true);
			string output = Play(context, options);

			if (first == null)
			{
				first = output;
				Check(output.Contains("ada\t0\t3\tab\t6.5") && output.Contains("debugger: Content-Length"), name + ": the scripts and the debug server ran", "see below", output);
			}
			else
			{
				Check(output == first, name + ", round " + round + ": the same output as round 1", first, output);
			}

			context.Unload();
			return new WeakReference(context);
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		static string Play(AssemblyLoadContext context, string options)
		{
			Assembly game = context.LoadFromAssemblyName(new AssemblyName(GAME));

			if (game.Location != "")
				throw new InvalidOperationException("the game was not loaded from bytes");

			MethodInfo play = game.GetType("MoonSharp.CoreClrReloadCheck.Game.Entry").GetMethod("Play");
			return (string)play.Invoke(null, new object[] { options });
		}

		static bool Collected(WeakReference context)
		{
			for (int i = 0; i < 40 && context.IsAlive; i++)
			{
				GC.Collect();
				GC.WaitForPendingFinalizers();
				Thread.Sleep(25);
			}

			return !context.IsAlive;
		}

		static void Check(bool ok, string what, string expected = null, string actual = null)
		{
			Console.WriteLine("  {0}  {1}", ok ? "ok  " : "FAIL", what);

			if (!ok)
			{
				s_Failures++;

				if (expected != null)
					Console.WriteLine("--- expected\n{0}\n--- actual\n{1}\n---", expected, actual);
			}
		}
	}
}
