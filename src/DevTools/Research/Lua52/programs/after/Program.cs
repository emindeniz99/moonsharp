using System;
using System.IO;
using System.Linq;
using MoonSharp.Interpreter;

/// <summary>
/// after PROGRAMS SEED: a script under a memory limit runs programs of limits.py with pcall or xpcall, many of which fail with
/// "not enough memory", lets go of what they made and goes on, all in one call of the host. After each it has to be able to do
/// what a new script can do under the same limit: a deep recursion, a long string, a large table, a coroutine, a load, a sort.
/// Environment: LUA_VERSION, REGISTER_VM.
/// </summary>
static class After
{
	const string Code = @"
		local LIMIT, base, load, pcall, xpcall, real, type, next, getmt = ...
		local function environment()
			local e = {}
			for k, v in next, base do e[k] = v end
			for _, n in ipairs{'string', 'table', 'math', 'coroutine', 'bit32', 'json', 'dynamic', 'os', 'debug'} do if base[n] then local t = {} for k, v in next, base[n] do t[k] = v end e[n] = t end end
			e._G, e.env, e.P, e.keep = e, e, function(...) if FUEL() then return ... end end, {}
			return e
		end
		local char, rep, wrap, yield, sort, gsub, format = string.char, string.rep, coroutine.wrap, coroutine.yield, table.sort, string.gsub, string.format
		local function down(n) if n == 0 then return 0 end return 1 + down(n - 1) end
		local parts = {
			function() return down(LIMIT // 1200) end,
			function() return #rep('x', LIMIT // 8) end,
			function() local t = {} for i = 1, LIMIT // 200 do t[i] = i end return #t end,
			function() local t = {} for i = 1, LIMIT // 1500 do t['k' .. i] = {i} end local n = 0 for k, v in next, t do n = n + v[1] end return n end,
			function() local n = 0 for i in wrap(function() for i = 1, 20 do yield(i) end end) do n = n + i end return n end,
			function() return wrap(function() return down(LIMIT // 2500) end)() end,
			function() return load('local a, b = 1, 2 return a + b')() end,
			function() local t = {} for i = 1, 50 do t[i] = i * 7919 % 101 end sort(t, function(a, b) return a > b end) return t[1] * 1000 + t[50] end,
			function() return (gsub('abc', '%w', function(c) return c .. c end)) end,
			function() local ok, e = pcall(rep, 'x', 1e12) return real(ok) .. e end,
			function() local ok, e = xpcall(function() local z = nil + 1 end, function(m) return 'h' .. m end) return real(ok) .. e end,
			function() return format('%5.2f %q', 1.5, 'x') end,
		}
		local function probe() -- each alone: they need not fit together
			pcall(rep, 'x', 1e12) -- a recursion that ended well keeps its stack, which counts, until the script catches an error
			for i = 1, #parts do local ok, v = pcall(parts[i]) RESULT(i, ok, v) end
		end
		RESULT(0) probe()
		for n = 1, COUNT do
			do
				local e = environment()
				REFILL()
				local how = HOW(n)
				local ok, f = pcall(load, PROGRAM(n), 'c', 't', e) if not ok then CAUGHT(ok, f) f = nil end
				if f then
					if how == 0 then CAUGHT(pcall(f, 'A', 2, nil, 'z'))
					elseif how == 1 then CAUGHT(xpcall(f, function(m) return m end, 'A', 2, nil, 'z'))
					elseif how == 2 then CAUGHT(xpcall(f, function(m) local t = {} for i = 1, 1e7 do t[i] = {} end end, 'A', 2, nil, 'z'))
					elseif how == 3 then CAUGHT(pcall(wrap(f), 'A', 2, nil, 'z'))
					else CAUGHT(pcall(function(...) local x = f(...) return x end, 'A', 2, nil, 'z')) end
				end
			end
			RESULT(n) probe()
		end";

	static int Main(string[] args)
	{
		string[] programs = File.ReadAllText(args[0]).Split("\n--@@@\n");
		int seed = int.Parse(args[1]), findings = 0, scripts = 0, refused = 0, caught = 0, parts = 0;
		LuaVersion version = Environment.GetEnvironmentVariable("LUA_VERSION") == "5.2" ? LuaVersion.Lua52 : LuaVersion.Lua55;
		var random = new Random(seed);

		for (int from = 0; from < programs.Length; from += 4)
		{
			string[] some = programs.Skip(from).Take(4).ToArray();
			var script = new Script(CoreModules.Preset_Complete, version);
			script.Options.RegisterVm = Environment.GetEnvironmentVariable("REGISTER_VM") != "0";
			Table g = script.Globals;
			int fuel = 0, now = 0;
			string[] want = null, got = new string[13];
			long held = 0, end = long.MaxValue, limit = 1L << random.Next(20, 25);
			var hows = some.Select(x => random.Next(5)).ToArray();
			Func<double, DynValue> none = x => DynValue.Nil;

			g["FUEL"] = DynValue.NewCallback((c, a) => { if (--fuel < 0) throw new ScriptRuntimeException("fuel"); return DynValue.True; });
			g["REFILL"] = DynValue.NewCallback((c, a) => { fuel = 300; end = Environment.TickCount64 + 700; return DynValue.Nil; });
			g["COUNT"] = some.Length;
			g["HOW"] = DynValue.NewCallback((c, a) => DynValue.NewNumber(hows[(int)a[0].Number - 1]));
			g["PROGRAM"] = DynValue.NewCallback((c, a) => DynValue.NewString(some[(int)a[0].Number - 1]));
			g["CAUGHT"] = DynValue.NewCallback((c, a) => { end = long.MaxValue; if (!a[0].Boolean) { caught++; if (a[1].ToPrintString().Contains("not enough memory")) refused++; } return DynValue.Nil; });
			g["RESULT"] = DynValue.NewCallback((c, a) =>
			{
				int i = (int)a[0].Number;
				if (a.Count == 1) { now = i; end = long.MaxValue; return DynValue.Nil; }
				string text = a[1].ToPrintString() + " " + a[2].ToPrintString();
				if (now == 0) got[i] = text;
				else
				{
					parts++;
					if (text != got[i] && got[i].StartsWith("true"))
					{
						findings++;
						Console.WriteLine("program {0} (seed {1}, limit {2}, way {3}): part {4} gives {5}, before {6}; holds {7}", from + now, seed, limit, hows[now - 1], i, text, got[i], script.MeasureMemory() - held);
					}
				}
				return DynValue.Nil;
			});
			// The host's functions of limits.py, in short.
			g["obj"] = DynValue.NewCallback((c, a) => DynValue.NewTable(c.GetScript(), a[0]));
			g["callback"] = DynValue.NewCallback((c, a) => { DynValue v = a[0]; return DynValue.NewCallback((c2, a2) => v); });
			g["text"] = DynValue.NewCallback((c, a) => DynValue.NewString(new string('h', (int)a[0].Number) + a[1].ToPrintString()));
			g["two"] = DynValue.NewCallback((c, a) => DynValue.NewTuple(a[0], a[0]));
			g["list"] = DynValue.NewCallback((c, a) => DynValue.NewTable(c.GetScript(), Enumerable.Range(1, (int)a[0].Number).Select(i => DynValue.NewString("item " + i)).ToArray()));
			g["call"] = DynValue.NewCallback((c, a) => c.Call(a[0], a.GetArray(1)));
			g["call2"] = DynValue.NewCallback((c, a) => a[0].Type == DataType.Function ? a[0].Function.Call(a.GetArray(1)) : c.Call(a[0], a.GetArray(1)));
			g["range"] = DynValue.NewTable(script, Enumerable.Range(1, 6000).Select(i => DynValue.NewNumber(i)).ToArray());
			// Ends a program that goes on for long, by errors that it can catch, one each 50 ms.
			script.Options.InterruptHandler = n => { if (Environment.TickCount64 > end) { end = Environment.TickCount64 + 50; throw new ScriptRuntimeException("time"); } return false; };

			DynValue chunk = script.LoadString(version == LuaVersion.Lua52 ? System.Text.RegularExpressions.Regex.Replace(Code, @"LIMIT // (\d+)", "math.floor(LIMIT / $1)") : Code, null, "after");
			held = script.MeasureMemory();
			script.MemoryLimit = held + limit;
			scripts++;

			try
			{
				script.Call(chunk, limit, g, g["load"], g["pcall"], g["xpcall"], g["tostring"], g["type"], g["next"], g["getmetatable"]);
			}
			catch (Exception e)
			{
				// Between the end of a program and CAUGHT.
				if (e is ScriptRuntimeException && e.Message == "time")
					continue;

				findings++;
				Console.WriteLine("program {0} (seed {1}, limit {2}, ways {3}): ends with {4}: {5}", from + now + 1, seed, limit, string.Join(",", hows), e.GetType().Name, (e is InterpreterException ? ((InterpreterException)e).DecoratedMessage : e.ToString()));
			}
		}

		Console.WriteLine("{0} scripts, {1} programs, {2} ended by an error, {3} for memory, {4} parts after them, {5} findings", scripts, programs.Length, caught, refused, parts, findings);
		return findings == 0 ? 0 : 1;
	}
}
