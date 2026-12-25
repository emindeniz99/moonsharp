using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using MoonSharp.Interpreter;

/// <summary>
/// Two Scripts, and a pool of functions, coroutines and tables of both that C# hands to either. Random snippets use them
/// in every way a script can. Whatever is refused has to be a script error, and after each program both scripts have to
/// work as before: the canary gives the same, and C# calls nest as deep.
/// </summary>
static class Scripts
{
	const string Canary = @"
		local function deep(n) local r = n string.gsub('a', 'a', function() local ok, v = pcall(deep, n + 1) if ok then r = v end end) return r end
		local co = coroutine.wrap(function(a) local b = coroutine.yield(a + 1) for i = 1, 3 do b = b + coroutine.yield(b) end return 'end' end)
		local t = setmetatable({3, 1, 2}, {__call = function(self, x) return x, #self end, __index = function(_, k) return k end})
		table.sort(t, function(a, b) return a > b end)
		return table.concat({deep(1), co(1), co(5), co(1), co(1), co(1), t[1], t[3], t.x, select('#', t(9)), select(2, coroutine.running()) and 'main' or 'co'}, ' ')";

	static readonly string[] Pool = {
		"return function(...) return ... end", "return function(a, b) return (tonumber(a) or 0) < (tonumber(b) or 0) end", "local n = 0 return function() n = n + 1 return n < 4 and n or nil end",
		"return function() error('mine') end", "return function(...) return coroutine.yield(...) end", "return coroutine.create(function(...) local x = coroutine.yield(...) error(x) end)",
		"return coroutine.wrap(function(...) while true do coroutine.yield(...) end end)", "return {1, 2, x = 3}", "return setmetatable({}, {__call = function(self, a) return a end, __index = function(t, k) return k end, __add = function() return 1 end, __len = function() return 2 end})",
		"local co co = coroutine.create(function() return coroutine.resume(co) end) coroutine.resume(co) return co", "return function(f, ...) return pcall(f, ...) end", "return {f = function(s, x) return x end, co = coroutine.create(function() end)}", "return print", "return string.gsub" };

	static readonly string[] Uses = {
		"return G(@)(1, 2)", "return pcall(G(@), G(@), 2)", "return xpcall(function() error('e') end, G(@))", "return xpcall(G(@), G(@), 1)", "local t = setmetatable({}, {__index = G(@), __newindex = G(@), __add = G(@), __call = G(@), __lt = G(@), __len = G(@), __concat = G(@), __tostring = G(@), __eq = G(@)}) return pcall(function() return t.x end), pcall(function() t.y = 1 end), pcall(function() return t + 1 end), pcall(function() return t(1) end), pcall(function() return t < t end), pcall(function() return #t end), pcall(tostring, t), pcall(function() return t .. 'x' end)",
		"local n = 0 for a, b in G(@) do n = n + 1 if n > 5 then break end end return n", "local t = {3, 1, 2} table.sort(t, G(@)) return t[1]", "return ('abc'):gsub('%w', G(@))", "return coroutine.resume(coroutine.create(G(@)), G(@), 2)", "return coroutine.wrap(G(@))(G(@))", "return coroutine.resume(G(@), G(@))", "return coroutine.status(G(@))",
		"return string.dump(G(@))", "return load(G(@))", "return debug.getinfo(G(@), 'nSlu')", "return tostring(G(@)), type(G(@))", "local t = {G(@), x = G(@), [G(@)] = 1} return t.x(2)", "local t = G(@) t.z = G(@) return t.z", "local t = G(@) return t.f(t, 1)", "local t = G(@) return t:f(G(@))", "return G(@) == G(@), G(@) ~= G(@)", "return rawequal(G(@), G(@))",
		"return next(G(@))", "for k, v in pairs(G(@)) do v() end", "return setmetatable(G(@), {__index = G(@)}).q", "return getmetatable(G(@))", "local f = G(@) local co = coroutine.create(function() return f(1) end) return coroutine.resume(co), coroutine.resume(co), coroutine.status(co)", "S(@, function(x) return x end) return 1", "S(@, coroutine.create(function() coroutine.yield(1) end)) return 1", "return CS(G(@), 3)", "return select('#', G(@)(CS))",
		"return debug.traceback(G(@))", "return debug.getupvalue(G(@), 1)", "return debug.sethook and 1 or debug.setmetatable(G(@), {})", "return G(@) .. 'x'", "return -G(@)", "return #G(@)", "return coroutine.wrap(function() return G(@)(coroutine.running()) end)()", "return require(G(@))", "return table.concat({G(@)})", "return string.format('%s', G(@))", "return CT(G(@))", "return CC(G(@), G(@))" };

	static int s_Calls;

	static DynValue Run(Script script, string code)
	{
		s_Calls = 0;
		return script.DoString(code);
	}

	static int Main(string[] args)
	{
		Script.DefaultOptions.BinaryChunks = BinaryChunks.Allowed; // these programs load what string.dump and Script.Dump give
		MoonSharp.Interpreter.Script.DefaultOptions.RegisterVm = System.Environment.GetEnvironmentVariable("REGISTER_VM") != "0";

		// These programs are compared with the real Lua 5.2.4.
		Script.DefaultOptions.LanguageVersion = LuaVersion.Lua52;
		if (args.Length < 2)
		{
			Console.Error.WriteLine("usage: scripts seed programs [show each, to find one that hangs]");
			return 64;
		}

		var random = new Random(int.Parse(args[0]));
		var findings = new Dictionary<string, string>();
		int programs = int.Parse(args[1]), snippets = 0, errors = 0, refused = 0;

		for (int n = 0; n < programs; n++)
		{
			var pool = new List<DynValue>();
			var log = new List<string>();
			Script[] both = { NewScript(pool), NewScript(pool) };
			string[] canary = both.Select(s => Run(s, Canary).String).ToArray();

			for (int k = 0; k < 8; k++)
			{
				int owner = random.Next(2);
				string code = Pool[random.Next(Pool.Length)];
				pool.Add(both[owner].DoString(code));
				log.Add("pool " + k + " of " + owner + ": " + code);
			}

			for (int k = 0; k < 12; k++)
			{
				int where = random.Next(2);
				string code = Regex.Replace(Uses[random.Next(Uses.Length)], "@", m => random.Next(pool.Count).ToString());

				if (random.Next(3) == 0)
					code = "return pcall(function() " + code + " end)";
				else if (random.Next(4) == 0)
					code = "return coroutine.resume(coroutine.create(function() " + code + " end))";

				log.Add("in " + where + ": " + code);
				snippets++;

				if (args.Length > 2)
					Console.Error.WriteLine(string.Join("\n", log) + "\n==");

				try
				{
					string text = Run(both[where], code).ToString();
					refused += text.Contains("another script") ? 1 : 0;
				}
				catch (InterpreterException e) when (!(e is InternalErrorException))
				{
					errors++;
					refused += e.Message.Contains("another script") ? 1 : 0;
				}
				catch (Exception e)
				{
					Add(findings, e.GetType().Name + ": " + e.Message + " " + string.Join(" < ", (e.StackTrace ?? "").Split('\n').Take(3).Select(l => Regex.Replace(l.Trim(), @"\(.*", ""))), log);
				}

				for (int s = 0; s < 2; s++)
				{
					string now;

					try { now = Run(both[s], Canary).String; }
					catch (Exception e) { now = e.GetType().Name + ": " + e.Message; }

					if (now != canary[s])
					{
						Add(findings, "the canary gives " + now + " instead of " + canary[s], log);
						k = 99;
					}
				}
			}
		}

		Console.WriteLine("{0} snippets, {1} errors, {2} for another script, {3} findings", snippets, errors, refused, findings.Count);

		foreach (var f in findings.OrderBy(f => f.Value.Length).Take(8))
			Console.WriteLine("--- " + f.Key + "\n" + f.Value);

		return findings.Count == 0 ? 0 : 1;
	}

	static void Add(Dictionary<string, string> findings, string key, List<string> log)
	{
		string old, text = string.Join("\n", log);
		key = Regex.Replace(key, @"[0-9A-F]{8}", "ADDR");

		if (!findings.TryGetValue(key, out old) || old.Length > text.Length)
			findings[key] = text;
	}

	static Script NewScript(List<DynValue> pool)
	{
		var script = new Script(CoreModules.Preset_Complete);
		script.Options.DebugPrint = s => { };
		// Work inside a library function, such as a load whose reader never ends, does not count as instructions: the calls
		// of the handler do.
		script.Options.InterruptHandler = n => ++s_Calls > 300;
		script.Globals["G"] = DynValue.NewCallback((c, a) => pool[(int)a[0].Number]);
		script.Globals["S"] = DynValue.NewCallback((c, a) => { pool[(int)a[0].Number] = a[1]; return DynValue.Void; });
		script.Globals["CS"] = DynValue.NewCallback((c, a) => c.Call(a[0], a[1]));
		script.Globals["CT"] = DynValue.NewCallback((c, a) => DynValue.NewTailCallReq(a[0], a[0]));
		script.Globals["CC"] = DynValue.NewCallback((c, a) => a[0].Type == DataType.Function ? a[0].Function.Call(a[1]) : a[0].Type == DataType.Thread ? a[0].Coroutine.Resume(a[1]) : DynValue.Nil);
		return script;
	}
}
