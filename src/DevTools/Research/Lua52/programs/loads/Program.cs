using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using MoonSharp.Interpreter;

/// <summary>
/// loads PROGRAMS OUT: loads each program of a file and writes one line for it: "ok", or the message of the error. With
/// DUMP=1 the line of a program that loads is a hash of its bytecode, and the messages have MoonSharp's columns: that
/// compares two builds. Without it the output is that of loads.lua on Lua. Environment: LUA_VERSION, REGISTER_VM, LUAU.
/// </summary>
static class Loads
{
	static int Main(string[] args)
	{
		if (args.Length != 2)
		{
			Console.Error.WriteLine("usage: loads programs.txt out.txt");
			return 64;
		}

		Func<string, string> env = Environment.GetEnvironmentVariable;
		bool dump = env("DUMP") == "1";
		string[] programs = File.ReadAllText(args[0], Encoding.Latin1).Split("\n--@@@\n");
		var lines = new StringBuilder();
		int broken = 0, loaded = 0;
		Script script = null;

		for (int i = 0; i < programs.Length; i++)
		{
			if (i % 50 == 0)
			{
				script = new Script(CoreModules.Preset_Complete, env("LUA_VERSION") == "5.2" ? LuaVersion.Lua52 : LuaVersion.Lua55);
				script.Options.UseLuaErrorLocations = !dump;

				if (env("LUAU") == "1")
					script.Options.LuauFeatures = LuauFeatures.All;

				// Not in every build that this compares.
				if (env("REGISTER_VM") is string engine)
					typeof(ScriptOptions).GetProperty("RegisterVm")?.SetValue(script.Options, engine != "0");
			}

			string line;

			try
			{
				DynValue function = script.LoadString(programs[i], null, "c");
				line = "ok";
				loaded++;

				if (dump)
				{
					var stream = new MemoryStream();
					script.Dump(function, stream);
					line = "ok " + Convert.ToHexString(SHA256.HashData(stream.ToArray())).Substring(0, 24);
				}
			}
			catch (InterpreterException e)
			{
				line = e.DecoratedMessage ?? e.Message;
			}
			catch (Exception e)
			{
				line = "BROKEN " + e;
				broken++;
			}

			foreach (char c in (i + 1) + " " + line)
				lines.Append(c >= ' ' && c < 127 ? c.ToString() : "\\" + (int)c);

			lines.Append('\n');
		}

		File.WriteAllText(args[1], lines.ToString());
		Console.WriteLine("{0} programs, {1} load, {2} ended in another exception than a script error", programs.Length, loaded, broken);
		return broken > 0 ? 1 : 0;
	}
}
