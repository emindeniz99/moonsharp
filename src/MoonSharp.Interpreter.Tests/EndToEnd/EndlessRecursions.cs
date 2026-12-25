using System;
using System.Collections.Generic;
using System.Threading;
using MoonSharp.Interpreter.Interop;
using MoonSharp.Interpreter.Loaders;

namespace MoonSharp.Interpreter.Tests.EndToEnd
{
	/// <summary>
	/// Recursions that only the guard of the native stack ends, one for each way a level can be made, for
	/// <see cref="NativeStackGuardTests"/> and src/DevTools/Research/StackReserve.
	/// </summary>
	public static class EndlessRecursions
	{
		public static readonly Dictionary<string, string> Chunks = new Dictionary<string, string>
		{
			{ "gsub", "local function f(s) return (s:gsub('.', f)) end return f('a')" },
			{ "sort", "local t = { 3, 2, 1 } local function f(a, b) table.sort(t, f) return a < b end return f(1, 2)" },
			{ "coroutine.wrap", "local function f() return (coroutine.wrap(f)()) end return f()" },
			{ "coroutine.resume", "local function f() local ok, e = coroutine.resume(coroutine.create(f)) error(e, 0) end return f()" },
			{ "pcall and error", "local function f(s) local ok, e = pcall(string.gsub, s, '.', f) error(e, 0) end return f('a')" },
			{ "pcall of a C# function", "local a = setmetatable({}, { __call = pcall }) local t = table.pack(a()) return error(t[t.n], 0)" },
			{ "xpcall, handler recurses", "local function h(e) return (select(2, xpcall(error, h, e))) end return error(h('x'), 0)" },
			{ "xpcall, handler raises", "local function h(e) return (e:gsub('^.', function() local x = nil return x.y end)) end local function f(s) local ok, e = xpcall(string.gsub, h, s, '.', f) error(e, 0) end return f('a')" },
			{ "pcall in a handler", "local function h(e) pcall(error, e) return select(2, xpcall(error, h, e)) end return error(h('x'), 0)" },
			{ "tostring", "return tostring(setmetatable({}, { __tostring = tostring }))" },
			{ "format %s", "return string.format('%s', setmetatable({}, { __tostring = tostring }))" },
			{ "format in Lua", "return tostring(setmetatable({}, { __tostring = function(t) return string.format('%s', t) end }))" },
			{ "format in C#", "return tostring(setmetatable({}, { __tostring = format }))" },
			{ "print", "return print(setmetatable({}, { __tostring = print }))" },
			{ "error object", "error(setmetatable({}, { __tostring = tostring }))" },
			{ "pairs", "return pairs(setmetatable({}, { __pairs = pairs }))" },
			{ "5.2: ipairs", "return ipairs(setmetatable({}, { __ipairs = ipairs }))" },
			{ "unpack __len", "return table.unpack(setmetatable({}, { __len = function(t) return table.unpack(t) end }))" },
			{ "concat __len", "return table.concat(setmetatable({}, { __len = function(t) return table.concat(t) end }))" },
			{ "sort __len", "return table.sort(setmetatable({}, { __len = function(t) return table.sort(t) end }))" },
			{ "load reader", "local e local function f() local fn, m = load(f) e = m or e error(m, 0) end return f()" },
			{ "loaded chunk", "function again() return (('a'):gsub('.', function() return assert(load('return again()'))() end)) end return again()" },
			{ "require in require", "local n = 0 function again() n = n + 1 return (('a'):gsub('.', function() return require('m' .. n) end)) end return again()" },
			{ "require as searcher", "package.searchers = { require } return require('m')" },
			{ "searcher requires", "package.searchers = { function(n) return require(n .. 'x') end } return require('m')" },
			{ "json.serialize", "local d = {} for i = 1, 150 do d = { d } end local function f(m) json.serialize(d) return (m:gsub('.', f)) end return f('a')" },
			{ "json.parse", "local j = ('[ '):rep(150) .. (' ]'):rep(150) local function f(m) json.parse(j) return (m:gsub('.', f)) end return f('a')" },
			{ "load of nested source", "local s = 'return ' .. ('{ f('):rep(60) .. '1' .. (') }'):rep(60) local function f(m) assert(load(s)) return (m:gsub('.', f)) end return f('a')" },
			{ "load of nested operators", "local s = 'local x = 3 return ' .. ('x or x and x == x .. x + x * -x ^ ('):rep(25) .. 'x' .. (')'):rep(25) local function f(m) assert(load(s)) return (m:gsub('.', f)) end return f('a')" },
			{ "load of nested blocks", "local s = ('do '):rep(150) .. ('end '):rep(150) local function f(m) assert(load(s)) return (m:gsub('.', f)) end return f('a')" },
			{ "load of long chains", "local s = 'local x = 3 return x' .. (' or x + x'):rep(500) local function f(m) assert(load(s)) return (m:gsub('.', f)) end return f('a')" },
			{ "host delegate", "local function f() return call(f) end return f()" },
			{ "host callback", "local function f() return host(f) end return f()" },
			{ "host callback calls itself", "return host(host)" },
			{ "host callback pcalls itself", "return error(select(-1, host(pcall, host)), 0)" },
			{ "method", "n.F = function(n) return n.Method(1) end return n.Method(1)" },
			{ "method and pcall", "n.F = function(n) local ok, e = pcall(n.Method, n, 1) error(e, 0) end return n.Method(1)" },
			{ "method calls itself", "return n.Direct(n.Direct)" },
			{ "__call calls itself", "return n()" },
			{ "property get", "n.F = function(n) return n.Property end return n.Property" },
			{ "property set", "n.F = function(n) n.Property = 1 end n.Property = 1" },
			{ "indexer get", "n.F = function(n) return n[1] end return n[1]" },
			{ "indexer set", "n.F = function(n) n[1] = 1 end n[1] = 1" },
			{ "operator", "n.F = function(n) return n + n end return n + n" },
			{ "event", "n.Event.add(function() n.Fire() end) n.Fire()" },
			{ "constructor", "local function f(g) return Node.__new(g) end return f(f)" },
			{ "host exception, delegate", "local function f() if not pcall(call, f) then boom() end end f()" },
			{ "host exception, method", "n.F = function(n) if not pcall(n.Method, n, 1) then boom() end end n.Method(1)" },
			{ "host exception, property get", "n.F = function(n) if not pcall(function() return n.Property end) then boom() end end return n.Property" },
			{ "host exception, property set", "n.F = function(n) if not pcall(function() n.Property = 1 end) then boom() end end n.Property = 1" },
			{ "host exception, indexer", "n.F = function(n) if not pcall(function() return n[1] end) then boom() end end return n[1]" },
			{ "host exception, gsub", "local function f(s) if not pcall(string.gsub, s, '.', f) then boom() end end f('a')" },
			{ "interrupt", "local function f(s) if not pcall(string.gsub, s, '.', f) then while true do end end end f('a')" },
			{ "syntax error", "local function f(s) if not pcall(string.gsub, s, '.', f) then syntax() end end f('a')" },
			{ "5.5: close", "local function f() local c <close> = setmetatable({}, { __close = f }) end return f()" },
			{ "5.5: close after an error", "local function f() local c <close> = setmetatable({}, { __close = function() f() end }) error('x') end return f()" },
			{ "5.5: close of a loop", "local function f() for _ in next, { 1 }, nil, setmetatable({}, { __close = f }) do break end end return f()" },
			{ "5.5: close of a coroutine", "local function f() local co = coroutine.create(function() local c <close> = setmetatable({}, { __close = f }) coroutine.yield() end) coroutine.resume(co) local ok, e = coroutine.close(co) error(e, 0) end return f()" },
			// Every level has a close handler that would never end; the host's stop must be the last thing that happens.
			{ "5.5: interrupt with closes", "local function f(s) local c <close> = setmetatable({}, { __close = function() while true do end end }) if not pcall(string.gsub, s, '.', f) then while true do end end end f('a')" },
		};

		// A name that starts with a version is a case for scripts of that version only: __ipairs is Lua 5.2's, <close> Lua 5.5's.
		public static bool IsFor(string name, Script script)
		{
			return name[1] != '.' || name.StartsWith(script.Options.LanguageVersion == LuaVersion.Lua55 ? "5.5" : "5.2");
		}

		public class Node
		{
			public Closure F;

			public Node() { }
			public Node(Closure f) { f.Call(f); }
			public object Method(DynValue x) { return F.Call(this); }
			public object Property { get { return F.Call(this); } set { F.Call(this); } }
			public object this[int i] { get { return F.Call(this); } set { F.Call(this); } }
			public static object operator +(Node a, Node b) { return a.F.Call(a); }
			public event Action Event;
			public void Fire() { Event(); }

			// Only C#: no loop of the VM runs between two levels.
			public DynValue Direct(ScriptExecutionContext ctx, DynValue method) { return ctx.Call(method, UserData.Create(this), method); }
			[MoonSharpUserDataMetamethod("__call")]
			public DynValue Invoke(ScriptExecutionContext ctx) { return ctx.Call(UserData.Create(this)); }
		}

		sealed class Loader : ScriptLoaderBase
		{
			public Loader() { ModulePaths = new[] { "?" }; }
			public override object LoadFile(string file, Table globals) { return "return again()"; }
			public override bool ScriptFileExists(string name) { return true; }
		}

		public static Script NewScript(InteropAccessMode mode, bool luaErrorLocations)
		{
			UserData.UnregisterType<Node>();
			UserData.RegisterType<Node>(mode);
			Script s = new Script(CoreModules.Preset_Complete);
			s.Options.ScriptLoader = new Loader();
			s.Options.DebugPrint = _ => { };
			s.Options.InterruptHandler = n => n > 3000000;
			s.Options.UseLuaErrorLocations = luaErrorLocations;
			s.Globals["call"] = (Func<Closure, object>)(f => f.Call().ToObject());
			s.Globals["boom"] = (Action)(() => { throw new InvalidCastException("the host's own"); });
			s.Globals["syntax"] = (Action)(() => s.DoString("x x"));
			s.Globals["host"] = DynValue.NewCallback((ctx, a) => a.Count > 1 ? ctx.Call(a[0], a[1], a[0], a[1]) : ctx.Call(a[0], a[0]));
			s.Globals["format"] = DynValue.NewCallback((ctx, a) => ctx.Call(s.Globals.Get("string").Table.Get("format"), DynValue.NewString("%s"), a[0]));
			s.Globals["Node"] = typeof(Node);
			s.Globals["n"] = new Node();
			return s;
		}

		/// <summary>
		/// Runs them all on a thread with a stack of that size. Null, or what went wrong. <paramref name="starting"/> gets
		/// the name of each before it runs: when the stack does run out, the process ends there.
		/// </summary>
		public static string Run(int kilobytes, Action<string> starting)
		{
			string failure = null;

			var thread = new Thread(() =>
			{
				try
				{
					foreach (bool luaErrorLocations in new[] { false, true })
						foreach (InteropAccessMode mode in new[] { InteropAccessMode.Reflection, InteropAccessMode.LazyOptimized })
							foreach (KeyValuePair<string, string> chunk in Chunks)
							{
								string name = chunk.Key + (luaErrorLocations ? ", Lua's error locations, " : ", ") + mode;
								Script s = NewScript(mode, luaErrorLocations);

								if (!IsFor(name, s))
									continue;

								starting(name);

								try
								{
									s.DoString(chunk.Value);
									failure = failure ?? name + ": no error";
								}
								catch (InterpreterException)
								{
								}
								catch (InvalidCastException ex) when (ex.Message == "the host's own")
								{
								}

								if (s.DoString("return 1 + 2").Number != 3)
									failure = failure ?? name + ": the script does not work any more";
							}
				}
				catch (Exception ex)
				{
					failure = ex.ToString();
				}
			}, kilobytes * 1024);

			thread.Start();
			thread.Join();
			return failure;
		}
	}
}
