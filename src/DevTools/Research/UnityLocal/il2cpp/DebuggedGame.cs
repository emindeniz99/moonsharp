// A program with the debug server and one script, for debug-client.py: app [file for the port]. It calls the script's
// "frame" a hundred times a second, as a game does, until the script sets "over". Needs DEFINES=MOONSHARP_DEBUG_SERVER.
using System;
using System.IO;
using System.Threading;
using MoonSharp.Interpreter;
using MoonSharp.VsCodeDebugger;

static class Program
{
	const string Code = @"frames, free, over, wanted = 0, false, false, false

local function add(a, b)
	local sum = a + b
	return sum
end

function frame()
	local t = { x = 1, deep = { y = 'z' } }
	local r = add(frames, t.x)
	frames = r
	return r
end

function busy()
	local n = 0
	while not free do
		n = n + 1
	end
	return n
end

function fail()
	local reason = 'broken'
	error(reason)
end
";

	static int Main(string[] args)
	{
		var script = new Script(CoreModules.Preset_Complete);
		var server = new MoonSharpVsCodeDebugServer(0) { Logger = s => Console.WriteLine("server: " + s) };
		server.Start();
		server.AttachToScript(script, "game");
		script.DoString(Code, null, "/work/game.lua");
		File.WriteAllText(args[0], server.Port.ToString());
		int calls = 0;

		while (!script.Globals.Get("over").CastToBool())
		{
			// The client names a function here to have it called.
			DynValue wanted = script.Globals.Get("wanted");
			script.Globals["wanted"] = DynValue.False;

			try
			{
				script.Call(script.Globals[wanted.Type == DataType.String ? wanted.String : "frame"]);
			}
			catch (ScriptRuntimeException e)
			{
				Console.WriteLine("error: " + e.DecoratedMessage);
			}

			calls++;
			Thread.Sleep(10);
		}

		Console.WriteLine("calls: " + calls + ", frames: " + script.Globals.Get("frames"));
		server.Dispose();
		return 0;
	}
}
