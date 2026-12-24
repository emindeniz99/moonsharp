using System;
using System.IO;
using MoonSharp.Interpreter;

// loops <file.lua> <n> [luau]: loads the file, which returns a function, and calls it with n.
static class Program
{
	static void Main(string[] args)
	{
		Script script = new Script();

		if (args.Length > 2 && args[2] == "luau")
			script.Options.LuauFeatures = LuauFeatures.All;

		DynValue function = script.DoString(File.ReadAllText(args[0]));
		Console.WriteLine(script.Call(function, DynValue.NewNumber(double.Parse(args[1]))).Number);
	}
}
