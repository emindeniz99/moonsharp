extern alias real;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Sockets;
using System.Reflection;
using MoonSharp.Interpreter;
using MoonSharp.VsCodeDebugger;

namespace UnityEngine
{
	public static class Debug
	{
		public static readonly List<string> Logged = new List<string>();
		public static void Log(object message) { Logged.Add((string)message); }
	}
}

static class Program
{
	static int s_Failed;

	static int Main()
	{
		Equal("the public members", Members(typeof(real::MoonSharp.VsCodeDebugger.MoonSharpVsCodeDebugServer)), Members(typeof(MoonSharpVsCodeDebugServer)));

		var script = new Script();
		var server = new MoonSharpVsCodeDebugServer(0) { Logger = s => { } };
		server.AttachToScript(script, "game");
		server.Start();
		int port = server.Port;
		int attached = server.GetAttachedDebuggersByIdAndName().Count();
		int types = typeof(Program).Assembly.GetTypes().Count(t => (t.Namespace ?? "").StartsWith("MoonSharp.VsCodeDebugger"));
#if DEVELOPMENT_BUILD || UNITY_EDITOR || MOONSHARP_DEBUG_SERVER
		using (var client = new TcpClient("127.0.0.1", port))
			Equal("a client connects", true, client.Connected);
		Equal("attached", 1, attached);
		Equal("logged", 0, UnityEngine.Debug.Logged.Count);
#else
		Equal("the port", 0, port);
		Equal("attached", 0, attached);
		Equal("types of the package", 1, types);
		new MoonSharpVsCodeDebugServer().Start();
		Equal("logged once", 1, UnityEngine.Debug.Logged.Count);
		Equal("the log names the define", true, UnityEngine.Debug.Logged[0].Contains("MOONSHARP_DEBUG_SERVER"));
#endif
		server.RequestPause(script);
		server.ReplaceAttachedScript(script, script = new Script());
		Equal("the script runs", 3.0, script.DoString("return 1 + 2").Number);
		server.Detach(script);
		server.Dispose();

		Console.WriteLine(s_Failed == 0 ? "DEBUG_SERVER_PASS" : "DEBUG_SERVER_FAIL: " + s_Failed);
		return s_Failed;
	}

	// With the names and defaults of parameters, which a call can use too.
	static string Members(Type type)
	{
		return string.Join("\n", type.GetMembers(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly)
			.Select(m => m + (m is MethodBase b ? " " + string.Join(", ", b.GetParameters().Select(p => p.Name + "=" + p.DefaultValue)) : ""))
			.Concat(type.GetInterfaces().Select(i => i.ToString())).OrderBy(m => m, StringComparer.Ordinal)).Replace("real::", "");
	}

	static void Equal(string what, object expected, object actual)
	{
		if (Equals(expected, actual))
			return;

		s_Failed++;
		Console.WriteLine("WRONG " + what + ": expected\n" + expected + "\ngot\n" + actual);
	}
}
