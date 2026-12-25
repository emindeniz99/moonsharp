using System;
using System.IO;
using MoonSharp.Interpreter;

// listaccess <file in the form of ops.lua> <filter> <scale>: counts each case, as Lua 5.5
static class Program
{
	static void Main(string[] args)
	{
		Script script = new Script(CoreModules.Preset_Complete, LuaVersion.Lua55);
		Table arg = new Table(script);
		script.Globals["arg"] = arg;
		arg[1] = args[1];
		double scale = double.Parse(args[2], System.Globalization.CultureInfo.InvariantCulture);

		script.Globals["CASE"] = (Action<string, Closure, double>)((name, f, n) =>
		{
			ListAccess.Reset();
			f.Call(DynValue.NewInteger((long)Math.Max(1, Math.Floor(n * scale))));
			Console.Write(ListAccess.Text(name));
		});

		script.DoString(File.ReadAllText(args[0]));
	}
}
