using System;
using MoonSharp.Interpreter;

// app KIND LEVELS: a script that nests LEVELS calls into C#, or LEVELS brackets, and prints how many it reached.
// For stack.sh.
public class Host
{
	public object Run(Closure f) { return f.Call(); }
}

static class Stack
{
	static int Main(string[] args)
	{
		var script = new Script(CoreModules.Preset_Complete);
		UserData.RegisterType<Host>();
		script.Globals["host"] = new Host();
		script.Globals["N"] = int.Parse(args[1]);
		script.Globals["cscall"] = (Func<ScriptExecutionContext, CallbackArguments, DynValue>)((c, a) => c.Call(a[0]));
		script.Globals["del"] = (Func<Func<double, double>, double>)(f => f(1));

		try
		{
			Console.WriteLine(script.DoString(Code(args[0])).ToPrintString());
			return 0;
		}
		catch (InterpreterException e)
		{
			Console.WriteLine(e.Message);
			return 3;
		}
	}

	static string Code(string kind)
	{
		switch (kind)
		{
			case "none": return "return N";
			case "gsub": return "local d = 0 local function f() d = d + 1 if d < N then ('x'):gsub('x', f) end end f() return d";
			case "sort": return "local d = 0 local function f(a, b) d = d + 1 if d < N then table.sort({2,1}, f) end return a < b end f(1, 2) return d";
			case "wrap": return "local d = 0 local function f() d = d + 1 if d < N then coroutine.wrap(f)() end end f() return d";
			case "context": return "local d = 0 local function f() d = d + 1 if d < N then cscall(f) end end f() return d";
			case "method": return "local d = 0 local function f() d = d + 1 if d < N then host:Run(f) end end f() return d";
			case "delegate": return "local d = 0 local function f(x) d = d + 1 if d < N then del(f) end return x end f(1) return d";
			case "pcallgsub": return "local d = 0 local function f() d = d + 1 if d < N then pcall(string.gsub, 'x', 'x', f) end end f() return d";
			case "paren": return "return load('return ' .. ('('):rep(N) .. '1' .. (')'):rep(N)) and N";
			case "func": return "return load(('return function() '):rep(N) .. (' end'):rep(N)) and N";
			case "brace": return "return load('return ' .. ('{'):rep(N) .. ('}'):rep(N)) and N";
			case "json": return "local t = {} for i = 2, N do t = {t} end return json.serialize(t) and N";
			case "jsonp": return "return json.parse(('['):rep(N) .. (']'):rep(N)) and N";
			default: throw new ArgumentException(kind);
		}
	}
}
