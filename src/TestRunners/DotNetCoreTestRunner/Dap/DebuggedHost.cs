using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using MoonSharp.Interpreter;
using MoonSharp.VsCodeDebugger;
using NUnit.Framework;

namespace DotNetCoreTestRunner.Dap
{
	/// <summary>
	/// A host application with a debug server and one script, as an application that embeds MoonSharp has.
	/// </summary>
	sealed class DebuggedHost : IDisposable
	{
		public const string File = "/work/main.lua";

		public readonly MoonSharpVsCodeDebugServer Server = new MoonSharpVsCodeDebugServer(0);
		public readonly Script Script;
		public readonly int Port;

		/// <summary>
		/// Runs <paramref name="code"/>, line 1 of which is the first line of the literal after its opening
		/// quote, before a client connects.
		/// </summary>
		public DebuggedHost(string code = null, string name = File)
			: this(Script.DefaultOptions.LanguageVersion, code, name)
		{
		}

		/// <summary>The same for a test that is about one version of Lua.</summary>
		public DebuggedHost(LuaVersion version, string code, string name = File)
		{
			Script = new Script(CoreModules.Preset_Complete, version);
			Script.Options.RegisterVm = true; // the tests name the stops of register code, also in a run with REGISTER_VM=0
			Server.Start();
			Port = Server.Port;
			Server.AttachToScript(Script, "main");

			// A script that has run while no client was there does not stop on entry.
			Script.DoString(code ?? "", null, name);
		}

		/// <summary>Calls a global function on a thread of its own, as the host's main thread.</summary>
		public Task<DynValue> Call(string function, params object[] args)
		{
			return Run(() => Script.Call(Script.Globals[function], args));
		}

		public static Task<DynValue> Run(Func<DynValue> action)
		{
			return Task.Factory.StartNew(action, TaskCreationOptions.LongRunning);
		}

		/// <summary>A client that has attached, set breakpoints on these lines and finished its configuration.</summary>
		public DapClient Attach(params int[] lines)
		{
			return Attach(new JsonObject(), c => SetBreakpoints(c, lines));
		}

		public DapClient Attach(JsonObject arguments, Action<DapClient> configure = null)
		{
			var client = new DapClient(Port);
			client.Request("initialize", new JsonObject { ["adapterID"] = "moonsharp-lua", ["linesStartAt1"] = true, ["columnsStartAt1"] = true, ["pathFormat"] = "path" });
			client.Request("attach", arguments);
			client.Event("initialized");
			configure?.Invoke(client);
			client.Request("configurationDone");
			return client;
		}

		public static JsonArray SetBreakpoints(DapClient client, params int[] lines)
		{
			return SetBreakpoints(client, File, lines.Select(l => new JsonObject { ["line"] = l }).ToArray());
		}

		public static JsonArray SetBreakpoints(DapClient client, string path, params JsonObject[] breakpoints)
		{
			JsonArray result = client.Request("setBreakpoints", new JsonObject
			{
				["source"] = new JsonObject { ["name"] = path.Split('/').Last(), ["path"] = path },
				["breakpoints"] = new JsonArray(breakpoints),
			})["breakpoints"].AsArray();

			Assert.AreEqual(breakpoints.Length, result.Count, "one answer per breakpoint asked for");
			return result;
		}

		public void Dispose()
		{
			Server.Dispose();
		}
	}

	/// <summary>What an editor asks for while the script is stopped, in the form the tests compare.</summary>
	static class DapQueries
	{
		public static JsonArray Stack(this DapClient client, int thread = 1)
		{
			return client.Request("stackTrace", new JsonObject { ["threadId"] = thread })["stackFrames"].AsArray();
		}

		/// <summary>The line of the innermost frame.</summary>
		public static int Line(this DapClient client, int thread = 1)
		{
			return (int)client.Stack(thread)[0]["line"];
		}

		/// <summary>"name:line" of each frame that has a source.</summary>
		public static string Frames(this DapClient client, int thread = 1)
		{
			return string.Join(" ", client.Stack(thread).Where(f => f["source"] is JsonObject).Select(f => f["name"] + ":" + f["line"]));
		}

		public static int FrameId(this DapClient client, int index, int thread = 1)
		{
			return (int)client.Stack(thread).Where(f => f["source"] is JsonObject).ElementAt(index)["id"];
		}

		public static Dictionary<string, int> Scopes(this DapClient client, int frameId)
		{
			return client.Request("scopes", new JsonObject { ["frameId"] = frameId })["scopes"].AsArray()
				.ToDictionary(s => (string)s["name"], s => (int)s["variablesReference"]);
		}

		public static JsonArray Children(this DapClient client, int reference)
		{
			return client.Request("variables", new JsonObject { ["variablesReference"] = reference })["variables"].AsArray();
		}

		/// <summary>"name=value" of each variable, in order.</summary>
		public static string Show(this DapClient client, int reference)
		{
			return string.Join(" ", client.Children(reference).Select(v => v["name"] + "=" + v["value"]));
		}

		public static string Locals(this DapClient client, int frame = 0)
		{
			return client.Show(client.Scopes(client.FrameId(frame))["Local"]);
		}

		public static string Evaluate(this DapClient client, string expression, int frame = 0)
		{
			return (string)client.Request("evaluate", new JsonObject { ["expression"] = expression, ["frameId"] = client.FrameId(frame), ["context"] = "watch" })["result"];
		}

		/// <summary>next, stepIn, stepOut, continue or pause.</summary>
		public static void Go(this DapClient client, string command, int thread = 1)
		{
			client.Request(command, new JsonObject { ["threadId"] = thread });
		}

		/// <summary>Steps until the script ends and returns the lines it stopped at, starting with the current one.</summary>
		public static string Walk(this DapClient client, Task script, string command, int most = 100)
		{
			string lines = client.Line().ToString();

			while (true)
			{
				client.Go(command);

				if (client.StoppedOrEnded(script) == null)
					return lines;

				lines += "," + client.Line();
				Assert.Greater(most--, 0, "stepping does not end: " + lines);
			}
		}
	}
}
