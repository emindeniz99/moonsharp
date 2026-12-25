// The program that size.sh measures. It puts the parts in the place of LIBRARIES.
using System;
using JsEngine;

static class Program
{
	static void Main()
	{
		try
		{
			var engine = new Engine(new EngineOptions { Libraries = { LIBRARIES }, ModuleLoader = (name, from) => null, TimeLimitMs = 2000 });
			Console.WriteLine(engine.Run("typeof Temporal").AsString());
			engine.Import("a");
		}
		catch (Exception e)
		{
			Console.WriteLine(e.GetType().Name);
		}
	}
}
