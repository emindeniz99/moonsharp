using System;
using System.IO;
using System.Text;
using MoonSharp.Interpreter;

/// <summary>
/// weak PROGRAMS OUT: runs the programs of weak_steps.py. Between two steps the host asks for a collection of the weak tables, so
/// what is left has to be exactly what weak_steps.lua prints on Lua. Environment: LUA_VERSION, REGISTER_VM, and OWN=1 lets
/// the script collect instead: then a few entries may stay, but none may go that Lua keeps.
/// </summary>
static class Weak
{
	static int Main(string[] args)
	{
		string[] programs = File.ReadAllText(args[0]).Split("\n--@@@\n");
		var output = new StringBuilder();
		bool own = Environment.GetEnvironmentVariable("OWN") == "1";

		for (int i = 0; i < programs.Length; i++)
		{
			output.Append('#').Append(i + 1).Append('\n');
			var script = new Script(CoreModules.Preset_Complete, Environment.GetEnvironmentVariable("LUA_VERSION") == "5.2" ? LuaVersion.Lua52 : LuaVersion.Lua55);
			script.Options.RegisterVm = Environment.GetEnvironmentVariable("REGISTER_VM") != "0";
			script.Globals["P"] = (Action<string>)(s => output.Append(s).Append('\n'));

			// Every fourth program under a memory limit that it does not reach: it measures now and then.
			if (i % 4 == 3)
				script.MemoryLimit = 4 << 20;

			foreach (string step in programs[i].Split("\n--@@\n"))
			{
				try
				{
					script.DoString(step);

					if (own)
						script.DoString("collectgarbage() collectgarbage()");
					else
						for (int k = 0; k < 2; k++) // as weak_steps.lua: what the key of an entry held can go after the entry has gone
							script.CollectWeakTablesBlocking();
				}
				catch (InterpreterException e)
				{
					output.Append("ERROR ").Append(e.DecoratedMessage).Append('\n');
				}
			}
		}

		File.WriteAllText(args[1], output.ToString());
		return 0;
	}
}
