using System;
using System.IO;
using MoonSharp.Interpreter;

// known <file in the form of ops.lua> <filter> <scale> <5.2|5.5> <strict|generous|kinds>
static class Program
{
	static void Main(string[] args)
	{
		Script.DefaultOptions.LanguageVersion = args[3] == "5.5" ? LuaVersion.Lua55 : LuaVersion.Lua52;
		Script script = new Script(CoreModules.Preset_Complete);
		Table arg = new Table(script);
		script.Globals["arg"] = arg;
		arg[1] = args[1];
		double scale = double.Parse(args[2], System.Globalization.CultureInfo.InvariantCulture);

		script.Globals["CASE"] = (Action<string, Closure, double>)((name, f, n) =>
		{
			KnownNumbers.Reset();
			f.Call(DynValue.NewInteger((long)Math.Max(1, Math.Floor(n * scale))));

			if (args[4] == "kinds")
				Console.Write(KnownNumbers.KindsText(name));
			else
				KnownNumbers.Report(name, args[4] == "generous");
		});

		script.DoString(File.ReadAllText(args[0]));
	}
}
