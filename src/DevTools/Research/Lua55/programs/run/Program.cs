using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using MoonSharp.Interpreter;
using MoonSharp.Interpreter.Debugging;

/// <summary>
/// Runs each program in a Lua 5.5 script in four ways: as usual, without fused instructions, in a coroutine that yields
/// every seven instructions, and once more in a script that the host has just stopped in the middle of it. Writes the output of the first, to compare with Lua 5.5, and reports where another differs.
/// </summary>
static class Run
{
	static readonly Encoding Bytes = Encoding.GetEncoding("iso-8859-1");

	// A debugger that lets everything run: the VM then uses no fused instruction.
	sealed class Unfused : IDebugger
	{
		static readonly DebuggerAction s_Run = new DebuggerAction { Action = DebuggerAction.ActionType.Run };
		public DebuggerCaps GetDebuggerCaps() { return 0; }
		public void SetDebugService(DebugService debugService) { }
		public void SetSourceCode(SourceCode sourceCode) { }
		public void SetByteCode(string[] byteCode) { }
		public bool IsPauseRequested() { return false; }
		public bool SignalRuntimeException(ScriptRuntimeException ex) { return false; }
		public DebuggerAction GetAction(int ip, SourceRef sourceref) { return s_Run; }
		public void SignalExecutionEnded() { }
		public void Update(WatchType watchType, IEnumerable<WatchItem> items, int stackFrameIndex) { }
		public List<DynamicExpression> GetWatchItems() { return new List<DynamicExpression>(); }
		public void RefreshBreakpoints(IEnumerable<SourceRef> refs) { }
	}

	static Func<string, string> Host(string harness, bool unfused, int yields, Random stops = null)
	{
		var script = new Script(CoreModules.Preset_Complete, LuaVersion.Lua55);
		script.Options.UseLuaErrorLocations = true;
		script.Globals["HOST"] = true;
		DynValue run = script.DoString(harness, null, "harness.lua");
		long end = 0;
		bool stop = false;
		script.Options.InterruptHandler = n => stop || Environment.TickCount >= end;

		// The handler is asked every 10,000 instructions, and most programs have fewer.
		const BindingFlags any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
		object processor = typeof(Script).GetField("m_MainProcessor", any).GetValue(script);
		object debug = processor.GetType().GetField("m_Debug", any).GetValue(processor);
		FieldInfo next = debug.GetType().GetField("NextInterruptCheck", any), executed = debug.GetType().GetField("Executed", any);
		MethodInfo rearm = debug.GetType().GetMethod("Rearm", any);

		if (unfused)
			script.AttachDebugger(new Unfused());

		return source =>
		{
			end = Environment.TickCount + 5000;

			if (stops != null)
			{
				stop = true;
				next.SetValue(debug, (long)executed.GetValue(debug) + stops.Next(1, 1 << stops.Next(4, 13)));
				rearm.Invoke(debug, new object[] { 0 });
				try { script.Call(run, source); }
				catch (ScriptInterruptedException) { s_Stopped++; }
				finally { stop = false; }
			}

			try
			{
				if (yields == 0)
					return script.Call(run, source).String;

				Coroutine co = script.CreateCoroutine(run).Coroutine;
				co.AutoYieldCounter = yields;
				DynValue result = co.Resume(source);

				while (co.State == CoroutineState.ForceSuspended)
					result = co.Resume();

				return result.String;
			}
			catch (Exception e)
			{
				return "HOST " + e + "\n";
			}
		};
	}

	static int s_Stopped;

	static int Main(string[] args)
	{
		Script.DefaultOptions.RegisterVm = Environment.GetEnvironmentVariable("REGISTER_VM") != "0";

		if (args.Length != 3)
		{
			Console.Error.WriteLine("usage: run harness.lua programs.txt output.txt");
			return 64;
		}

		string harness = File.ReadAllText(args[0], Bytes);
		string[] programs = File.ReadAllText(args[1], Bytes).TrimEnd('\n').Split(new[] { "\n--@@@\n" }, StringSplitOptions.None);
		Func<string, string> usual = Host(harness, false, 0), unfused = Host(harness, true, 0), yields = Host(harness, false, 7), stopped = Host(harness, false, 0, new Random(programs.Length));
		int differences = 0;

		using (var output = new StreamWriter(args[2], false, Bytes))
		{
			for (int n = 0; n < programs.Length; n++)
			{
				string expected = usual(programs[n]);
				output.Write("#" + (n + 1) + "\n" + expected);

				foreach (KeyValuePair<string, string> other in new Dictionary<string, string> { { "unfused", unfused(programs[n]) }, { "yields", yields(programs[n]) }, { "after a stop", stopped(programs[n]) } })
				{
					if (other.Value != expected && ++differences <= 5)
						Console.WriteLine("--- #{0} {1}\n{2}  usual:\n{3}  {1}:\n{4}", n + 1, other.Key, programs[n], expected, other.Value);
				}
			}
		}

		Console.WriteLine("{0} programs, {2} stopped halfway, {1} differences between ways to run them", programs.Length, differences, s_Stopped);
		return differences == 0 ? 0 : 1;
	}
}
