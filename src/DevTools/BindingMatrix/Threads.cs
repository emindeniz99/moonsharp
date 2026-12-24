// "BindingMatrix threads <seconds> <threads>": scripts on several threads, of every language version the interpreter
// has in turn, call one shared set of registered types at the same instant. Before every wave the types are
// registered afresh, so the first use of each member happens on all threads at once. Every thread must get the text
// its language version gets alone on one thread.
#if !GENERATE
using System; using System.Collections.Generic; using System.Linq; using System.Reflection; using System.Threading; using MoonSharp.Interpreter;
static class Threads
{
	const string Code = @"
local c, C, Shade, Pt, rounds = ...
local mt = math.type or function() return 'number' end
local function sh(v) local t = type(v) if t == 'number' then return mt(v) .. ':' .. string.format('%.17g', v) elseif t == 'string' or t == 'boolean' or t == 'nil' then return tostring(v) else return t end end
local function try(f, ...) local r = table.pack(pcall(f, ...)) if not r[1] then return 'ERR ' .. tostring(r[2]):gsub('^[^:]*:%([%d,%-]+%): ', '') end local s = {} for i = 2, r.n do s[#s + 1] = sh(r[i]) end return table.concat(s, ';') end
local vals = { 0, 1, 2.5, 3.0, 255, 256, 2147483648, 9007199254740993, '5', '5.5', true, {}, { 1, 2.5 }, Shade.Light }
local first
for round = 1, rounds do
  local r = {}
  for i = 1, #vals do local v = vals[i]
    r[#r + 1] = try(function() return c:TInt(v) end) r[#r + 1] = try(function() return c:TByte(v) end) r[#r + 1] = try(function() return c:TLong(v) end) r[#r + 1] = try(function() return c:TDouble(v) end) r[#r + 1] = try(function() return c:TObject(v) end) r[#r + 1] = try(function() return c:TNInt(v) end)
    r[#r + 1] = try(function() return c:Ov(v) end) r[#r + 1] = try(function() return c:Ov4(v) end) r[#r + 1] = try(function() return c:Ov5(v) end) r[#r + 1] = try(function() return c:Ov9(v) end) r[#r + 1] = try(function() return c:TShade(v) end) r[#r + 1] = try(function() return c:TIntArr(v) end)
    r[#r + 1] = try(function() c.PInt = v return c.PInt end) r[#r + 1] = try(function() c.PObject = v return c.PObject end) r[#r + 1] = try(function() c.FLong = v return c.FLong end) r[#r + 1] = try(function() c.PDouble = v return c.PDouble end)
    r[#r + 1] = try(function() local x = c + v return x.PString end) r[#r + 1] = try(function() return C.__new(v).PString end) r[#r + 1] = try(function() return c[v] end) r[#r + 1] = try(function() local p = Pt.__new(1.5, 2) p.I = v return p:Show() end)
    r[#r + 1] = try(function() return c:Fn(function(x) return v end) end) r[#r + 1] = try(function() return c:ParO(v, v) end) r[#r + 1] = try(function() return c:Def(v) end)
  end
  r[#r + 1] = try(function() return c:GLong(), c:GObjInt(), c:GObjDouble(), c:GFloatInt(), c:GDecimal(), c:GNInt(), c:GShade(), C.KLong, C.KInt end)
  r[#r + 1] = try(function() local t = c:GIntArr() local d = c:GDict() return t[1], t[2], d.k end)
  local s = table.concat(r, '|') if first == nil then first = s elseif first ~= s then return 'round ' .. round .. ' differs from round 1: ' .. s end
end
return first";

	static Script NewScript(object version)
	{
		if (version == null) return new Script(CoreModules.Preset_Default);
		return (Script)typeof(Script).GetConstructor(new[] { typeof(CoreModules), version.GetType() }).Invoke(new[] { CoreModules.Preset_Default, version });
	}

	static string RunOne(object version)
	{
		Script s = NewScript(version);
		return s.Call(s.LoadString(Code), UserData.Create(new C()), UserData.CreateStatic<C>(), UserData.CreateStatic<Shade>(), UserData.CreateStatic<Pt>(), 3).String;
	}

	public static int Run(int seconds, int threadCount, Type[] types, Action register)
	{
		PropertyInfo property = typeof(ScriptOptions).GetProperty("LanguageVersion");
		object[] versions = property == null ? new object[] { null } : Enum.GetValues(property.PropertyType).Cast<object>().ToArray();
		var expected = new string[versions.Length]; var clock = System.Diagnostics.Stopwatch.StartNew(); int wrong = 0, waves = 0;

		Action registerAfresh = () => { foreach (Type t in types) UserData.UnregisterType(t); register(); };

		while (clock.Elapsed.TotalSeconds < seconds)
		{
			registerAfresh();
			var results = new string[threadCount]; var start = new ManualResetEventSlim(); var threads = new List<Thread>();

			for (int i = 0; i < threadCount; i++)
			{
				int id = i;
				var thread = new Thread(() => { start.Wait(); try { results[id] = RunOne(versions[id % versions.Length]); } catch (Exception e) { results[id] = "EXCEPTION " + e.GetType().Name + ": " + e.Message; } });
				thread.Start(); threads.Add(thread);
			}

			start.Set();
			foreach (Thread thread in threads) if (!thread.Join(60000)) { Console.WriteLine("a thread hangs in wave " + waves); return 2; }

			for (int i = 0; i < threadCount; i++)
			{
				int v = i % versions.Length;
				if (expected[v] == null) expected[v] = results[i];
				else if (results[i] != expected[v] && ++wrong <= 5)
				{
					int at = 0; while (at < Math.Min(expected[v].Length, results[i].Length) && expected[v][at] == results[i][at]) at++;
					int from = Math.Max(0, at - 80);
					Console.WriteLine("wave " + waves + ", thread " + i + " (" + (versions[v] ?? "default") + ") differs at " + at + "\n  first  " + expected[v].Substring(from, Math.Min(200, expected[v].Length - from)) + "\n  now    " + results[i].Substring(from, Math.Min(200, results[i].Length - from)));
				}
			}

			waves++;
		}

		// Each version alone, on one thread, with fresh descriptors.
		for (int v = 0; v < versions.Length; v++)
		{
			registerAfresh();
			string alone = RunOne(versions[v]);
			if (alone != expected[v] || alone.StartsWith("round ")) { wrong++; Console.WriteLine((versions[v] ?? "default") + ": the threads' text differs from the text of one thread alone"); }
		}

		Console.WriteLine(waves + " waves of " + threadCount + " threads (" + string.Join(", ", versions.Select(v => v ?? "default")) + ") in " + (int)clock.Elapsed.TotalSeconds + " s, descriptor " + UserData.GetDescriptorForType(typeof(C), false).GetType().Name + ": " + (wrong == 0 ? "every result equals one thread alone" : wrong + " WRONG"));
		return wrong == 0 ? 0 : 1;
	}
}
#endif
