using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using MoonSharp.Interpreter;

/// <summary>
/// reload [seed] [rounds]: a host that loads new versions of its modules while scripts and C# still hold parts of the old
/// ones: functions, closures, coroutines in every state, objects with metatables, delegates, exceptions. Each part has to
/// go on with the version it came from, and the code of a version has to go exactly when nothing needs it any more.
/// </summary>
static class Reload
{
	const string Module = @"
		local big = '@text' local version, count = @v, 0
		local M = {}
		function M.f(x) count = count + 1 return x + version end
		function M.closure() local n = 0 return function() n = n + 1 return n * 1000 + version end end
		function M.body(a) local b = coroutine.yield(version) return version, b end
		function M.dies(a) local t = { a } coroutine.yield(version) t.x.y = 1 end
		function M.fails() error('fails ' .. version) end
		function M.data() return { version, text = 'v' .. version } end
		function M.object() return setmetatable({}, { __index = function(t, k) return k .. version end, __call = function(self, x) return x + version end }) end
		function M.words() return big:gmatch('%d+') end
		function M.tail(f, ...) return f(...) end
		function M.closes() local z <close> = setmetatable({}, { __close = function() count = count + 1 end }) coroutine.yield(version) end
		return M";

	enum Needs { Code, Nothing, Unknown }

	sealed class Kind
	{
		public string Name, Make, Check;
		public Needs Needs;
		public bool Once; // the check uses it up
	}

	// Make gets the module as M; Check gets the part as p and the version as v and returns true.
	static readonly Kind[] s_Kinds =
	{
		new Kind { Name = "function", Make = "return M.f", Check = "return p(5) == 5 + v" },
		new Kind { Name = "module", Make = "return M", Check = "return p.f(5) == 5 + v and p.data()[1] == v" },
		new Kind { Name = "closure", Make = "return M.closure()", Check = "return p() % 1000 == v % 1000" },
		new Kind { Name = "suspended", Make = "local co = coroutine.create(M.body) coroutine.resume(co) return co", Check = "local ok, a, b = coroutine.resume(p, 7) return ok and a == v and b == 7", Once = true },
		new Kind { Name = "not started", Make = "return coroutine.create(M.body)", Check = "local ok, a = coroutine.resume(p) return ok and a == v", Once = true },
		new Kind { Name = "wrapped", Make = "local f = coroutine.wrap(M.body) f() return f", Check = "local a, b = p(3) return a == v and b == 3", Once = true },
		new Kind { Name = "finished", Make = "local co = coroutine.create(M.body) coroutine.resume(co) coroutine.resume(co) return co", Check = "return coroutine.status(p) == 'dead' and not coroutine.resume(p)", Needs = Needs.Nothing },
		new Kind { Name = "died", Make = "local co = coroutine.create(M.dies) coroutine.resume(co, 1) coroutine.resume(co) return co", Check = "return coroutine.status(p) == 'dead' and #debug.traceback(p) > 20", Needs = Needs.Unknown },
		new Kind { Name = "died, called by another chunk", Make = "local g = function() M.fails() end local co = coroutine.create(g) coroutine.resume(co) return co", Check = "return coroutine.status(p) == 'dead' and debug.traceback(p):find('fails') ~= nil", Needs = Needs.Unknown },
		new Kind { Name = "died in pcall", Make = "return { pcall(coroutine.wrap(M.fails)) }", Check = "return p[1] == false and p[2]:find('fails ' .. v) ~= nil", Needs = Needs.Nothing },
		new Kind { Name = "error text", Make = "return select(2, pcall(M.fails))", Check = "return p:find('fails ' .. v) ~= nil", Needs = Needs.Nothing },
		new Kind { Name = "traceback", Make = "return select(2, xpcall(M.fails, debug.traceback))", Check = "return p:find('fails ' .. v) ~= nil", Needs = Needs.Nothing },
		new Kind { Name = "data", Make = "return M.data()", Check = "return p[1] == v and p.text == 'v' .. v", Needs = Needs.Nothing },
		new Kind { Name = "object", Make = "return M.object()", Check = "return p.k == 'k' .. v and p(1) == 1 + v" },
		new Kind { Name = "iterator", Make = "local w = M.words() w() return w", Check = "return tonumber(p()) == v", Needs = Needs.Nothing, Once = true },
		new Kind { Name = "iterator in pcall", Make = "local w = M.words() pcall(w) return w", Check = "return tonumber(p()) == v", Needs = Needs.Nothing, Once = true },
		new Kind { Name = "getinfo", Make = "return debug.getinfo(M.f, 'Sl')", Check = "return p.what ~= nil", Needs = Needs.Nothing },
		new Kind { Name = "own function called by the module", Make = "local n = 0 local g = function(x) n = n + 1 return x + v end M.tail(g, 1) pcall(M.tail, g, 1) return g", Check = "return p(1) == 1 + v", Needs = Needs.Nothing },
		new Kind { Name = "wait in a loop", Make = "local co = coroutine.wrap(function() for a in coroutine.wrap(function() for i = 1, 3 do coroutine.yield(M.f(i)) end end) do coroutine.yield(a) end end) co() return co", Check = "return p() == 2 + v", Once = true },
		new Kind { Name = "closed", Make = "local co = coroutine.create(M.closes) coroutine.resume(co) coroutine.close(co) return co", Check = "return coroutine.status(p) == 'dead'", Needs = Needs.Nothing },
		new Kind { Name = "waits to be closed", Make = "local co = coroutine.create(M.closes) coroutine.resume(co) return co", Check = "return coroutine.close(p)", Once = true },
		new Kind { Name = "dumped", Make = "return string.dump(M.data and function() return 1 end)", Check = "return load(p)() == 1", Needs = Needs.Nothing },
	};

	// What C# holds: made from the module, checked, and whether it needs the code.
	static readonly string[] s_HostKinds = { "DynValue", "delegate", "Coroutine", "exception", "exception of a coroutine", "event", "call context" };

	sealed class Version
	{
		public int Number;
		public WeakReference Chunk;
	}

	sealed class Part
	{
		public Version Of;
		public Kind Kind;
		public int Slot;
		public object Held;
		public string HostKind;
	}

	static readonly BindingFlags s_Any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
	static int s_Found;

	static void Find(string what)
	{
		if (s_Found++ < 12)
			Console.WriteLine("== " + what);
	}

	static Script s_Script;
	static Random s_Random;
	static readonly Dictionary<string, DynValue> s_Makers = new Dictionary<string, DynValue>(), s_Checks = new Dictionary<string, DynValue>();
	static int s_Next;

	[MethodImpl(MethodImplOptions.NoInlining)]
	static Version Load(int number)
	{
		string text = string.Concat(Enumerable.Repeat(number + " ", 20000 / (number + " ").Length));
		string code = Module.Replace("@text", text).Replace("@v", number.ToString()).Replace(s_Lua55 ? "\0" : "local z <close> = ", s_Lua55 ? "\0" : "local z = ");
		DynValue module = s_Random.Next(2) == 0 ? s_Script.DoString(code, null, "module" + number) : s_Script.Call(s_Script.Globals.Get("load"), code, "module" + number).Function.Call();
		s_Script.Globals["M"] = module;
		return new Version { Number = number, Chunk = new WeakReference(typeof(Closure).GetField("Chunk", s_Any).GetValue(module.Table.Get("f").Function)) };
	}

	static bool s_Lua55;

	[MethodImpl(MethodImplOptions.NoInlining)]
	static Part Make(Version version)
	{
		var part = new Part { Of = version, Slot = ++s_Next };

		if (s_Random.Next(4) == 0)
		{
			part.HostKind = s_HostKinds[s_Random.Next(s_HostKinds.Length)];
			Table m = s_Script.Globals.Get("M").Table;

			switch (part.HostKind)
			{
				case "DynValue": part.Held = m.Get("f"); break;
				case "delegate": part.Held = m.Get("f").ToObject<Func<double, double>>(); break;
				case "Coroutine": Coroutine co = s_Script.CreateCoroutine(m.Get("body")).Coroutine; co.Resume(1); part.Held = co; break;
				case "exception": try { m.Get("fails").Function.Call(); } catch (ScriptRuntimeException e) { part.Held = e; } break;
				case "exception of a coroutine": Coroutine dying = s_Script.CreateCoroutine(m.Get("dies")).Coroutine; dying.Resume(1); try { dying.Resume(); } catch (ScriptRuntimeException e) { part.Held = e; } break;
				case "event": var source = new Source(); s_Script.Call(s_Add, UserData.Create(source), m.Get("f")); part.Held = source; break;
				default: m.Get("tail").Function.Call(DynValue.NewCallback((c, a) => { part.Held = c; return DynValue.Nil; })); break;
			}

			return part;
		}

		do part.Kind = s_Kinds[s_Random.Next(s_Kinds.Length)]; while (!s_Lua55 && part.Kind.Make.Contains("closes"));
		s_Script.Globals["v"] = version.Number;
		s_Script.Globals.Get("held").Table.Set(part.Slot, s_Makers[part.Kind.Name].Function.Call());
		return part;
	}

	public sealed class Source
	{
		public event Action<double> Said;
		public void Say(double x) { if (Said != null) Said(x); }
	}

	static DynValue s_Add;

	[MethodImpl(MethodImplOptions.NoInlining)]
	static void Check(Part part)
	{
		double v = part.Of.Number;
		string who = (part.HostKind ?? part.Kind.Name) + " of version " + v;

		try
		{
			switch (part.HostKind)
			{
				case null:
					DynValue p = s_Script.Globals.Get("held").Table.Get(part.Slot);

					if (!s_Checks[part.Kind.Name].Function.Call(p, part.Of.Number).CastToBool())
						Find(who + ": wrong result");

					break;
				case "DynValue": if (((DynValue)part.Held).Function.Call(5).Number != 5 + v) Find(who + ": wrong result"); break;
				case "delegate": if (((Func<double, double>)part.Held)(5) != 5 + v) Find(who + ": wrong result"); break;
				case "Coroutine": if (((Coroutine)part.Held).State == CoroutineState.Suspended && ((Coroutine)part.Held).Resume(9).Tuple[0].Number != v) Find(who + ": wrong result"); break;
				case "event": ((Source)part.Held).Say(1); break;
				case "exception":
				case "exception of a coroutine":
					var e = (ScriptRuntimeException)part.Held;
					if (!e.DecoratedMessage.Contains("module" + v)) Find(who + ": its message is " + e.DecoratedMessage);
					break;
			}
		}
		catch (Exception e)
		{
			Find(who + ": " + e.GetType().Name + ": " + e.Message);
		}
	}

	/// <summary>How the Script reaches an object, by its fields.</summary>
	static string Holder(object root, object wanted)
	{
		var seen = new HashSet<object>(ReferenceEqualityComparer.Instance) { root };
		var queue = new Queue<KeyValuePair<object, string>>();
		queue.Enqueue(new KeyValuePair<object, string>(root, "script"));

		while (queue.Count > 0)
		{
			KeyValuePair<object, string> at = queue.Dequeue();
			Type type = at.Key.GetType();
			IEnumerable<KeyValuePair<object, string>> next = at.Key is Array array && !type.GetElementType().IsPrimitive
				? array.Cast<object>().Select((x, k) => new KeyValuePair<object, string>(x, at.Value + "[" + k + "]"))
				: Bases(type).SelectMany(b => b.GetFields(s_Any | BindingFlags.DeclaredOnly)).Where(f => !f.FieldType.IsPrimitive && !f.FieldType.IsPointer).Select(f => new KeyValuePair<object, string>(f.GetValue(at.Key), at.Value + "." + f.Name));

			foreach (KeyValuePair<object, string> x in next)
			{
				if (x.Key == null || x.Key is string || x.Key is MemberInfo || x.Key is WeakReference || !seen.Add(x.Key))
					continue;

				if (ReferenceEquals(x.Key, wanted))
					return x.Value;

				queue.Enqueue(x);
			}
		}

		return "not by the Script";
	}

	static IEnumerable<Type> Bases(Type type)
	{
		for (; type != null && type != typeof(object); type = type.BaseType)
			yield return type;
	}

	static void Collect()
	{
		for (int k = 0; k < 3; k++)
		{
			GC.Collect();
			GC.WaitForPendingFinalizers();
		}
	}

	static int Main(string[] args)
	{
		Script.DefaultOptions.BinaryChunks = BinaryChunks.Allowed; // these programs load what string.dump and Script.Dump give
		int seed = args.Length > 0 ? int.Parse(args[0]) : 1, rounds = args.Length > 1 ? int.Parse(args[1]) : 300;

		if (typeof(Closure).GetField("Chunk", s_Any) == null)
		{
			Console.WriteLine("This interpreter keeps the code of every chunk: nothing to test.");
			return 0;
		}

		UserData.RegisterType<Source>();
		var holds = new SortedDictionary<string, int[]>(); // alive, gone when only this kind is left

		foreach (LuaVersion lua in new[] { LuaVersion.Lua52, LuaVersion.Lua55 })
		{
			Run(lua, new Random(seed), rounds, holds);
			Weigh(lua);
		}

		foreach (var x in holds)
			Console.WriteLine("  {0}: alone it kept the code {1} times, not {2} times", x.Key, x.Value[0], x.Value[1]);

		Console.WriteLine("{0} parts made, {1} findings", s_Next, s_Found);
		return s_Found == 0 ? 0 : 1;
	}

	static void Run(LuaVersion lua, Random random, int rounds, SortedDictionary<string, int[]> holds)
	{
		s_Random = random;
		s_Lua55 = lua == LuaVersion.Lua55;
		s_Script = new Script(CoreModules.Preset_Complete, lua);
		s_Script.Globals["held"] = new Table(s_Script);
		s_Add = s_Script.DoString("return function(o, f) o.Said.add(f) end");

		foreach (Kind kind in s_Kinds)
		{
			s_Makers[kind.Name] = s_Script.DoString("return function() local M, v = M, v " + kind.Make + " end");
			s_Checks[kind.Name] = s_Script.DoString("return function(p, v) " + kind.Check + " end");
		}

		var versions = new List<Version>();
		var parts = new List<Part>();
		long first = 0, held = 0;

		// Apart, so that no variable of this method holds a part at the end.
		for (int n = 1; n <= rounds; n++)
			Round(n, random, versions, parts, holds);

		CheckAll(parts);

		// Everything dropped: only the names of the chunks stay.
		parts.Clear();
		s_Script.Globals["held"] = DynValue.Nil;
		s_Script.Globals["M"] = DynValue.Nil;
		s_Script.DoString("return 1");
		held = s_Script.MeasureMemory();
		Collect();
		int left = versions.Count(v => v.Chunk.IsAlive);
		first = (long)typeof(Script).GetField("m_SourceBytes", s_Any).GetValue(s_Script);

		if (left > 0)
		{
			Find(left + " versions are still there when everything is dropped");
			Console.WriteLine("   " + Holder(s_Script, versions.First(v => v.Chunk.IsAlive).Chunk.Target));
		}

		Console.WriteLine("{0}: {1} versions, measured at the end {2:0} KB, of it {3:0} KB names and texts", lua, rounds, held / 1e3, first / 1e3);
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	static void CheckAll(List<Part> parts)
	{
		foreach (Part part in parts)
			Check(part);
	}

	/// <summary>
	/// Every kind of part, each of 40 versions of its own: what stays on the heap for them has to be measured too, or a
	/// script holds more than its limit. Parts that only C# holds do not count, as documented.
	/// </summary>
	static void Weigh(LuaVersion lua)
	{
		foreach (Kind kind in s_Kinds)
		{
			if (lua == LuaVersion.Lua52 && kind.Make.Contains("closes"))
				continue;

			s_Lua55 = lua == LuaVersion.Lua55;
			s_Script = new Script(CoreModules.Preset_Complete, lua);
			s_Script.Globals["held"] = new Table(s_Script);
			DynValue make = s_Script.DoString("return function() local M, v = M, v " + kind.Make + " end");
			Fill(make, 1000);
			long before = s_Script.MeasureMemory();
			Collect();
			long heap = GC.GetTotalMemory(true);

			for (int k = 0; k < 40; k++)
				Fill(make, 1001 + k);

			s_Script.DoString("return 1");
			long measured = s_Script.MeasureMemory() - before;
			Collect();
			heap = GC.GetTotalMemory(true) - heap;

			if (Math.Abs(heap - measured) > 100000 + measured / 4)
				Find(lua + ", 40 of '" + kind.Name + "': " + heap / 1000 + " KB on the heap, " + measured / 1000 + " KB measured");

			GC.KeepAlive(s_Script);
		}
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	static void Fill(DynValue make, int number)
	{
		Load(number);
		s_Script.Globals["v"] = number;
		s_Script.Globals.Get("held").Table.Set(number, make.Function.Call());
		s_Script.Globals["M"] = DynValue.Nil;
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	static void Round(int n, Random random, List<Version> versions, List<Part> parts, SortedDictionary<string, int[]> holds)
	{
		{
			Version now = Load(n);
			versions.Add(now);

			for (int k = random.Next(5); k > 0; k--)
				parts.Add(Make(now));

			foreach (Part part in parts.ToArray())
			{
				int what = random.Next(12);

				if (what == 0)
				{
					Check(part);

					if (part.Kind != null && part.Kind.Once)
						what = 1;
				}

				if (what <= 1 && (what == 1 || part.HostKind == "Coroutine"))
				{
					if (part.Kind != null)
						s_Script.Globals.Get("held").Table.Remove(part.Slot);

					parts.Remove(part);
				}
			}

			if (n % 10 != 0)
				return;

			// Whether the last function that ran is still there must not decide.
			s_Script.DoString("return 1");
			long measured = s_Script.MeasureMemory();
			Collect();

			foreach (Version version in versions.ToArray())
			{
				if (version == now)
					continue;

				bool alive = version.Chunk.IsAlive;
				Part[] of = parts.Where(p => p.Of == version).ToArray();
				string[] sure = of.Where(p => p.Kind != null ? p.Kind.Needs == Needs.Code : p.HostKind == "DynValue" || p.HostKind == "delegate" || p.HostKind == "Coroutine" || p.HostKind == "event").Select(p => p.HostKind ?? p.Kind.Name).ToArray();
				string[] unsure = of.Where(p => p.Kind != null ? p.Kind.Needs == Needs.Unknown : p.HostKind.StartsWith("exception") || p.HostKind == "call context").Select(p => p.HostKind ?? p.Kind.Name).Distinct().ToArray();

				if (sure.Length > 0 && !alive)
					Find("version " + version.Number + " is gone, but there is " + string.Join(", ", sure));
				else if (sure.Length == 0 && unsure.Length == 0 && alive)
					Find("version " + version.Number + " is still there for " + (of.Length == 0 ? "nothing" : string.Join(", ", of.Select(p => p.Kind == null ? p.HostKind : p.Kind.Name))));
				else if (sure.Length == 0 && unsure.Length == 1)
				{
					int[] c;

					if (!holds.TryGetValue(unsure[0], out c))
						holds[unsure[0]] = c = new int[2];

					c[alive ? 0 : 1]++;
				}

				if (!alive && of.Length == 0)
					versions.Remove(version);
			}
		}
	}
}
