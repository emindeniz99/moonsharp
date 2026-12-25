#if !UNITY_5_3_OR_NEWER || UNITY_EDITOR || DEVELOPMENT_BUILD || MOONSHARP_HOT_RELOAD
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MoonSharp.Interpreter.Loaders;
using NUnit.Framework;

namespace MoonSharp.Interpreter.Tests.EndToEnd
{
	// The promises of docs/script-reload.md.
	[TestFixture]
	public class ScriptReloadTests
	{
		protected LuaVersion m_Version = LuaVersion.Lua55;

		sealed class Files : ScriptLoaderBase
		{
			public readonly Dictionary<string, object> Texts = new Dictionary<string, object>();

			public Files()
			{
				ModulePaths = new string[] { "?.lua" };
			}

			public override bool ScriptFileExists(string name)
			{
				return Texts.ContainsKey(name);
			}

			public override object LoadFile(string file, Table globalContext)
			{
				return Texts[file];
			}
		}

		Files m_Files;

		Script NewScript(string main = null)
		{
			Script script = new Script(CoreModules.Preset_Complete, m_Version);
			m_Files = new Files();
			script.Options.ScriptLoader = m_Files;
			script.Options.HotReload = true;

			if (main != null)
			{
				m_Files.Texts["main.lua"] = main;
				script.DoFile("main.lua");
			}

			return script;
		}

		ScriptReload Reload(Script script, string text)
		{
			m_Files.Texts["main.lua"] = text;
			return script.Reload("main.lua");
		}

		static string Eval(Script script, string expression)
		{
			return script.DoString("return tostring(" + expression + ")").String;
		}

		static void Kept(ScriptReload r, params string[] parts)
		{
			Assert.AreEqual(parts.Length, r.Kept.Count, r.ToString());

			for (int k = 0; k < parts.Length; k++)
				Assert.IsTrue(r.Kept[k].Contains(parts[k]), r.ToString());
		}

		[Test]
		public void FunctionsChangeWhereverTheyAreHeld()
		{
			Script script = NewScript(@"
				local hits = 0
				local Enemy = {}
				Enemy.__index = Enemy
				function Enemy:hit() hits = hits + 1; return 'old ' .. hits end
				enemy = setmetatable({}, Enemy)
				held = { Enemy.hit }
				callback = function() return 'old' end");
			Closure held = script.Globals.Get("callback").Function;
			Func<string> asDelegate = held.ToDelegate<Func<string>>();
			Assert.AreEqual("old 1", Eval(script, "enemy:hit()"));
			DynValue before = script.Globals.Get("held").Table.Get(1);

			ScriptReload r = Reload(script, @"
				local hits = 0
				local Enemy = {}
				Enemy.__index = Enemy
				function Enemy:hit() hits = hits + 10; return 'new ' .. hits end
				enemy = setmetatable({}, Enemy)
				held = { Enemy.hit }
				callback = function() return 'new' end");

			Assert.AreEqual("new 11", Eval(script, "enemy:hit()"));
			Assert.AreEqual("new 21", Eval(script, "held[1]()"));
			Assert.AreEqual("new", held.Call().String);
			Assert.AreEqual("new", asDelegate());
			Assert.AreEqual(before, script.Globals.Get("held").Table.Get(1));
			Assert.AreEqual(2, r.Functions);
			Assert.AreEqual(0, r.Statements);
			Assert.AreEqual("main.lua: 2 functions, 0 statements and 0 fields changed", r.ToString());
		}

		[Test]
		public void AStatementAsBeforeDoesNotRun()
		{
			Script script = NewScript(@"
				ran = (ran or 0) + 1
				local enemies = {}
				function add(e) enemies[#enemies + 1] = e; return #enemies end");
			Eval(script, "add(1)");
			ScriptReload r = Reload(script, @"-- a comment, and other lines

				ran = (ran or 0)   +   1
				local enemies = { }
				function add(e) enemies[#enemies + 1] = e; return 'now ' .. #enemies end");
			Assert.AreEqual("now 2", Eval(script, "add(2)"));
			Assert.AreEqual("1", Eval(script, "ran"));
			Assert.AreEqual(1, r.Functions);
			Kept(r);
		}

		[Test]
		public void AChangedOrNewStatementRuns()
		{
			Script script = NewScript(@"
				local speed = 5
				Enemy = { }
				Enemy.range = 1
				function get() return speed, Enemy.range end");
			ScriptReload r = Reload(script, @"
				local speed = 7
				Enemy = { }
				Enemy.range = 3
				spawned = 'boss'
				local lives = 9
				function get() return speed, Enemy.range, lives end");
			Assert.AreEqual("7, 3, 9", Eval(script, "table.concat({ get() }, ', ')"));
			Assert.AreEqual("boss", Eval(script, "spawned"));
			Assert.AreEqual(4, r.Statements);
		}

		[Test]
		public void ATableStaysAndGetsTheFieldsThatChanged()
		{
			Script script = NewScript(@"
				local Enemy = { speed = 5, hp = 100, old = 1, stats = { armor = 1, luck = 2 }, waves = { 1, 2, 3 }, [10] = 'a' }
				Enemy.self = Enemy
				enemy, stats = Enemy, Enemy.stats
				enemy.hp = 40
				stats.luck = 5");
			ScriptReload r = Reload(script, @"
				local Enemy = { speed = 7, hp = 100, stats = { armor = 3, luck = 2 }, waves = { 1, 4 }, [10] = 'b', new = true }
				Enemy.self = Enemy
				enemy, stats = Enemy, Enemy.stats
				enemy.hp = 40
				stats.luck = 5");
			Assert.AreEqual("7 40 nil true 3 5 4 2 b true", Eval(script,
				"table.concat({ enemy.speed, enemy.hp, tostring(enemy.old), tostring(enemy.self == enemy), stats.armor, stats.luck, enemy.waves[2], #enemy.waves, enemy[10], tostring(enemy.new) }, ' ')"));
			Assert.AreEqual(0, r.Statements);
			Assert.AreEqual(7, r.Fields);
			Kept(r);
		}

		[Test]
		public void AModuleIsFilledInPlace()
		{
			Script script = NewScript();
			m_Files.Texts["config.lua"] = "return { speed = 5, waves = { 'a' } }";
			m_Files.Texts["enemy.lua"] = "local M = {} function M.name() return 'old' end return M";
			m_Files.Texts["base.lua"] = "return setmetatable({ x = 1 }, { __index = { y = 1 } })";
			script.DoString("config, enemy, base = require 'config', require 'enemy', require 'base' waves = config.waves");
			m_Files.Texts["config.lua"] = "return { speed = 7, waves = { 'a', 'b' } }";
			m_Files.Texts["enemy.lua"] = "local M = {} function M.name() return 'new' end function M.more() return M.name() end return M";
			m_Files.Texts["base.lua"] = "return setmetatable({ x = 1 }, { __index = { y = 2 } })";
			script.Reload("config.lua");
			script.Reload("enemy");
			script.Reload("base");
			Assert.AreEqual("7 b new 2 true", Eval(script, "table.concat({ config.speed, waves[2], enemy.more(), base.y, tostring(require 'config' == config) }, ' ')"));
		}

		[Test]
		public void AModuleThatReturnsAnotherValueIsWhatRequireGives()
		{
			Script script = NewScript();
			m_Files.Texts["speed.lua"] = "return 5";
			script.DoString("speed = require 'speed'");
			m_Files.Texts["speed.lua"] = "return 7";
			Kept(script.Reload("speed"), "returns another value");
			Assert.AreEqual("7", Eval(script, "require 'speed'"));
			Assert.AreEqual("5", Eval(script, "speed"));
		}

		[Test]
		public void AValueComputedFromAChangedOneIsComputedAgain()
		{
			Script script = NewScript(@"
				local speed = 5
				local fast = speed * 2
				local score = speed
				local calls = tostring(speed)
				Enemy = { run = fast, hp = speed, walk = speed + 1 }
				Enemy.sum = fast + Enemy.walk
				function add() score = score + 1; Enemy.hp = 1 end
				function get() return table.concat({ fast, score, calls, Enemy.run, Enemy.hp, Enemy.walk, Enemy.sum }, ' ') end
				add()");
			Assert.AreEqual("10 6 5 10 1 6 16", Eval(script, "get()"));
			Reload(script, m_Files.Texts["main.lua"].ToString().Replace("speed = 5", "speed = 7"));
			Assert.AreEqual("14 6 5 14 1 8 22", Eval(script, "get()"));
		}

		[Test]
		public void AnotherObjectGetsWhatTheFileDoesWithIt()
		{
			Script script = NewScript(@"
				function class(base) return setmetatable({}, { __index = base }) end
				A, B = { name = 'a' }, { name = 'b' }
				local Enemy = class(A)
				Enemy.range = 3
				function Enemy.hit() return 'hit' end
				local other = class(A)
				other.x = 1
				function get() return Enemy, other end
				first, second = get()");
			ScriptReload r = Reload(script, m_Files.Texts["main.lua"].ToString().Replace("Enemy = class(A)", "Enemy = class(B)"));
			Assert.AreEqual("b 3 hit a true false", Eval(script,
				"(function() local e, o = get() return table.concat({ e.name, e.range, e.hit(), first.name, tostring(o == second), tostring(e == first) }, ' ') end)()"));
			Assert.AreEqual(3, r.Statements);
		}

		[Test]
		public void AFunctionThatIsGoneIsTakenOut()
		{
			Script script = NewScript("Enemy = {} function Enemy.a() end function Enemy.b() end function Enemy.c() end function g() end Enemy.c = 5");
			ScriptReload r = Reload(script, "Enemy = {} function Enemy.a() end Enemy.c = 5");
			Assert.AreEqual("function nil 5 nil", Eval(script, "type(Enemy.a) .. ' ' .. type(Enemy.b) .. ' ' .. Enemy.c .. ' ' .. type(g)"));
			Kept(r);
		}

		[Test]
		public void AStatementThatIsGoneIsNamed()
		{
			Script script = NewScript("function spawn(n) last = n end\nspawn(1)\nx = 1");
			ScriptReload r = Reload(script, "function spawn(n) last = n end\nspawn(2)");
			Assert.AreEqual("2 1", Eval(script, "last .. ' ' .. x"));
			Kept(r, "main.lua: line 2", "main.lua: line 3");
		}

		[Test]
		public void ACoroutineEndsWithItsOldBodyAndCallsTheNewOnes()
		{
			string text = @"
				local function step() return 'step 1' end
				function run()
					local n = 0
					while true do
						n = n + 1
						coroutine.yield('body 1 ' .. n .. ' ' .. step())
					end
				end
				co = coroutine.wrap(run)";
			Script script = NewScript(text);
			script.DoString("waiting = coroutine.wrap(run)");
			Assert.AreEqual("body 1 1 step 1", Eval(script, "co()"));
			Reload(script, text.Replace("body 1", "body 2").Replace("step 1", "step 2"));
			Assert.AreEqual("body 1 2 step 2", Eval(script, "co()"));
			Assert.AreEqual("body 2 1 step 2", Eval(script, "coroutine.wrap(run)()"));
			Assert.AreEqual("body 2 1 step 2", Eval(script, "waiting()"));
			Reload(script, text.Replace("body 1", "body 3").Replace("step 1", "step 3"));
			Assert.AreEqual("body 1 3 step 3", Eval(script, "co()"));
			Assert.AreEqual("body 2 2 step 3", Eval(script, "waiting()"));
		}

		[Test]
		public void AFunctionThatAnOldBodyMakesIsNew()
		{
			string text = "function run() coroutine.yield() return function() return 1 end end co = coroutine.wrap(run) co()";
			Script script = NewScript(text);
			Reload(script, text.Replace("return 1", "return 2"));
			Assert.AreEqual("2", Eval(script, "co()()"));
		}

		[Test]
		public void FunctionsInFunctionsKeepTheirVariables()
		{
			string text = @"
				local total = 0
				function counter(name)
					local n, unused = 0, 'x'
					return function() n = n + 1; return name .. n end
				end
				a, b = counter('a'), counter('b')";
			Script script = NewScript(text);
			Eval(script, "a()");
			Kept(Reload(script, text.Replace("return name .. n", "total = total + n; return name .. ':' .. n .. ':' .. total")));
			Assert.AreEqual("a:2:2 b:1:3", Eval(script, "a() .. ' ' .. b()"));
			ScriptReload r = Reload(script, text.Replace("return name .. n", "return name .. unused"));
			Kept(r, "main.lua:5: a function without a name keeps its old text: the new one uses 'unused', a variable around it that the old one did not use");
			Assert.AreEqual("a:3:6", Eval(script, "a()"));
			Assert.AreEqual("cx", Eval(script, "counter('c')()"));
			Reload(script, text);
			Assert.AreEqual("a4", Eval(script, "a()"));
		}

		[Test]
		public void AFunctionWhoseSuccessorIsNotClearKeepsItsBody()
		{
			Script script = NewScript("local t = {}\nfunction on(f) t[#t + 1] = f end\nfunction all() local s = '' for i = 1, #t do s = s .. t[i]() end return s end\ndo on(function() return 1 end) on(function() return 2 end) end");
			ScriptReload r = Reload(script, "local t = {}\nfunction on(f) t[#t + 1] = f end\nfunction all() local s = '' for i = 1, #t do s = s .. t[i]() end return s end\ndo on(function() return 3 end) on(function() return 4 end) on(function() return 5 end) end");
			Assert.AreEqual("12345", Eval(script, "all()"));
			Assert.IsTrue(r.Kept.Any(k => k.Contains("not clear")), r.ToString());
		}

		[Test]
		public void AfterASyntaxErrorTheOldTextGoesOn()
		{
			Script script = NewScript("local n = 1 function get() return n end");
			Assert.Throws<SyntaxErrorException>(() => Reload(script, "local n = 2 function get() return 'new' end end"));
			Assert.AreEqual("1", Eval(script, "get()"));
			Reload(script, "local n = 3 function get() return n end");
			Assert.AreEqual("3", Eval(script, "get()"));
		}

		// Found by the compiler, after the parser has read the whole text.
		[Test]
		public void AfterAFunctionWithTooManyRegistersTheOldTextGoesOn()
		{
			Script script = NewScript("local n = 1 function get() return n end");
			string many = string.Concat(Enumerable.Range(0, 17000).Select(k => "local a" + k + " "));
			SyntaxErrorException e = Assert.Throws<SyntaxErrorException>(() => Reload(script, "local n = 2 function get() return 'new' end function f() " + many + "end"));
			Assert.IsTrue(e.DecoratedMessage.Contains("function or expression needs too many registers"), e.DecoratedMessage);
			Assert.AreEqual("1", Eval(script, "get()"));
			Reload(script, "local n = 3 function get() return n end");
			Assert.AreEqual("3", Eval(script, "get()"));
		}

		[Test]
		public void AfterAnErrorOfAStatementTheOldTextGoesOn()
		{
			string text = "local n, t = 1, { v = 1 }\nlocal c = { v = 1 }\nEnemy = {}\nfunction Enemy.get() return n .. t.v .. c.v .. (g or '') end\n";
			Script script = NewScript(text);
			string wrong = "local n, t = 2, { v = 1 }\nlocal c = { v = 2 }\nEnemy = {}\nfunction Enemy.get() return 'new' .. n .. c.v .. g end\nfunction Enemy.more() end\ng = 5\nerror('oh')";
			ScriptRuntimeException e = Assert.Throws<ScriptRuntimeException>(() => Reload(script, wrong));
			Assert.IsTrue(e.DecoratedMessage.Contains("main.lua:(7,") && e.DecoratedMessage.Contains("oh"), e.DecoratedMessage);
			Assert.AreEqual("111", Eval(script, "Enemy.get()"));
			Assert.AreEqual("nil nil", Eval(script, "tostring(g) .. ' ' .. tostring(Enemy.more)"));
			Reload(script, wrong.Replace("error('oh')", ""));
			Assert.AreEqual("new225", Eval(script, "Enemy.get()"));
		}

		[Test]
		public void BytecodeIsRefused()
		{
			Script script = NewScript();
			MemoryStream dump = new MemoryStream();
			script.Dump(script.LoadString("return 1"), dump);
			m_Files.Texts["main.lua"] = dump.ToArray();
			script.DoFile("main.lua");
			Assert.AreEqual("main.lua was loaded from bytecode, which cannot be reloaded: load the source",
				Assert.Throws<InvalidOperationException>(() => script.Reload("main.lua")).Message);
			m_Files.Texts["other.lua"] = "return 1";
			script.DoFile("other.lua");
			m_Files.Texts["other.lua"] = dump.ToArray();
			Assert.IsTrue(Assert.Throws<InvalidOperationException>(() => script.Reload("other.lua")).Message.Contains("other.lua is bytecode now"));
		}

		[Test]
		public void AFileCanBeDumpedStill()
		{
			Script script = NewScript();
			DynValue chunk = script.LoadString("local n = 1 local function f() return n + 1 end return f()", null, "x.lua");
			MemoryStream dump = new MemoryStream();
			script.Dump(chunk, dump);
			dump.Position = 0;
			Assert.AreEqual(2, new Script(m_Version).DoStream(dump).Number);
		}

		[Test]
		public void WhatCannotBeReloadedIsRefused()
		{
			Script script = NewScript();
			script.Options.HotReload = false;
			script.DoString("return 1", null, "early.lua");
			script.Options.HotReload = true;
			script.DoString("reload = nil");
			script.Globals["reload"] = (Action)(() => script.Reload("main.lua", "x = 1"));
			m_Files.Texts["main.lua"] = "x = 0";
			script.DoFile("main.lua");
			Assert.IsTrue(Assert.Throws<InvalidOperationException>(() => script.Reload("early.lua")).Message.Contains("without ScriptOptions.HotReload"));
			Assert.IsTrue(Assert.Throws<InvalidOperationException>(() => script.Reload("no.lua")).Message.Contains("has loaded no file 'no.lua'"));
			Assert.IsTrue(Assert.Throws<InvalidOperationException>(() => script.DoString("reload()")).Message.Contains("the script is running"));
			Assert.AreEqual("0", Eval(script, "x"));
			script.DoString("local n = 0 ::again:: n = n + 1 if n < 3 then goto again end y = n", null, "label.lua");
			Assert.AreEqual("3", Eval(script, "y"));
			Assert.IsTrue(Assert.Throws<InvalidOperationException>(() => script.Reload("label.lua", "")).Message.Contains("a label at the top"));
			script.DoString("return 1", null, "text.lua");
			Assert.IsTrue(Assert.Throws<InvalidOperationException>(() => script.Reload("text.lua")).Message.Contains("give Reload the new text"));
		}

		[Test]
		public void EachRunOfAFileHasItsVariables()
		{
			string text = "local name = ... local n = 0 return { add = function() n = n + 1 return name .. n end }";
			Script script = NewScript();
			m_Files.Texts["main.lua"] = text;
			script.DoString("local make = loadfile 'main.lua' a, b, c = make('a'), make('b'), loadfile('main.lua')('c') again = make a.add()");
			Reload(script, text.Replace("n + 1", "n + 10"));
			Assert.AreEqual("a11 b10 c10 d10", Eval(script, "a.add() .. ' ' .. b.add() .. ' ' .. c.add() .. ' ' .. again('d').add()"));
			Reload(script, text.Replace("n = 0", "n = 100").Replace("n + 1", "n + 5"));
			Assert.AreEqual("a105 b105 c105 d105 e105", Eval(script, "a.add() .. ' ' .. b.add() .. ' ' .. c.add() .. ' d' .. (105) .. ' ' .. again('e').add()"));
		}

		[Test]
		public void AFileThatIsLoadedForEachEnemyDoesNotKeepThemAll()
		{
			Script script = NewScript();
			m_Files.Texts["main.lua"] = "local big = {} for i = 1, 100 do big[i] = i end return function() return big end";
			var alive = new List<WeakReference>();

			for (int k = 0; k < 200; k++)
				alive.Add(Load(script));

			GC.Collect();
			GC.WaitForPendingFinalizers();
			GC.Collect();
			Assert.IsTrue(alive.Count(w => w.IsAlive) < 100, alive.Count(w => w.IsAlive).ToString());
		}

		[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
		static WeakReference Load(Script script)
		{
			return new WeakReference(script.DoFile("main.lua").Function.Call().Table);
		}

		[Test]
		public void LocalsAtTheTopAreAsInLua()
		{
			string text = @"
				local x = 1
				local function first() return x end
				local x = x + 1
				local a, b, c = (function() return 1, 2 end)()
				local fact
				function fact(n) return n < 2 and 1 or n * fact(n - 1) end
				local function fib(n) return n < 2 and n or fib(n - 1) + fib(n - 2) end
				local t = {}
				for i = 1, 3 do local j = i t[i] = function() j = j + 1 return j end end
				do local x = 9 inner = function() x = x + 1 return x end end
				local d, d = 4, 5
				result = table.concat({ first(), x, a, b, tostring(c), fact(5), fib(10), t[1](), t[1](), t[2](), inner(), d, select('#', ...) }, ' ')
				return x, first()";
			Script script = NewScript();
			DynValue r = script.DoString(text, null, "top.lua");
			Assert.AreEqual("1 2 1 2 nil 120 55 2 3 3 10 5 0", Eval(script, "result"));
			Assert.AreEqual(2, r.Tuple.Length);
			script.Reload("top.lua", text.Replace("x = x + 1 return x", "x = x + 2 return x").Replace("local x = 1", "local x = 50"));
			// The second x is computed from the first.
			Assert.AreEqual("12", Eval(script, "inner()"));
		}

		[Test]
		public void GlobalDeclarationsOfLua55()
		{
			if (m_Version != LuaVersion.Lua55)
				return;

			Script script = NewScript("global print, x\nglobal y = 5\nglobal function get() return y end\nlocal k <const> = 1\nx = k");
			Reload(script, "global print, x\nglobal y = 7\nglobal function get() return y + 1 end\nlocal k <const> = 2\nx = k");
			Assert.AreEqual("8 2", Eval(script, "get() .. ' ' .. x"));
		}

		[Test]
		public void ErrorsHaveTheLinesOfTheNewText()
		{
			Script script = NewScript("function f() return 1 end");
			Reload(script, "\n\nfunction f()\n  error('x')\nend");
			ScriptRuntimeException e = Assert.Throws<ScriptRuntimeException>(() => script.DoString("f()"));
			Assert.IsTrue(e.DecoratedMessage.Contains("main.lua:(4,"), e.DecoratedMessage);
		}

		[Test]
		public void ManyReloads()
		{
			string text = "local n = 0 local step = 0 function add() n = n + step return n end";
			Script script = NewScript(text);
			double sum = 0;

			for (int k = 1; k <= 100; k++)
			{
				Reload(script, text.Replace("step = 0", "step = " + k));
				Assert.AreEqual(sum += k, script.Call(script.Globals.Get("add")).Number);
			}
		}

		[Test]
		public void AnOldTextIsLetGo()
		{
			string text = "local n = 1 function get() return n end function wait() local n = n coroutine.yield() return n end";
			Script script = NewScript(text);
			script.DoString("co = coroutine.wrap(wait) co()");
			WeakReference old = ReloadWithALongText(script, text);
			Reload(script, text);
			script.DoString("local x"); // the script holds the chunk that it ran last
			GC.Collect();
			GC.WaitForPendingFinalizers();
			GC.Collect();

			// Mono looks for references on the stack without knowing what one is.
			if (Type.GetType("Mono.Runtime") == null)
				Assert.IsFalse(old.IsAlive);

			Assert.AreEqual("1", Eval(script, "co()"));
		}

		[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
		WeakReference ReloadWithALongText(Script script, string text)
		{
			text += " -- " + new string('x', 100000);
			Reload(script, text);
			return new WeakReference(text);
		}

		[Test]
		public void AStatementInABlockAtTheTop()
		{
			string text = "local speed, log = 1, {}\nif speed > 0 then log[1] = 'if' end\nfor i = 1, 2 do log[#log + 1] = i end\ndo local n = 5 function get() return n .. speed .. #log end end\nwhile #log > 5 do log[#log] = nil end";
			Script script = NewScript(text);
			Reload(script, text.Replace("n .. speed", "'n' .. n .. speed"));
			Assert.AreEqual("n513", Eval(script, "get()"));
			Reload(script, text.Replace("for i = 1, 2", "for i = 1, 3"));
			Assert.AreEqual("516", Eval(script, "get()"));
		}

		[Test]
		public void AVariableThatWasGlobalBecomesLocal()
		{
			Script script = NewScript("n = 1 function add() n = n + 1 return n end");
			Eval(script, "add()");
			Reload(script, "local n = 10 function add() n = n + 1 return n end");
			Assert.AreEqual("11 2", Eval(script, "add() .. ' ' .. n"));
			Reload(script, "n = 20 function add() n = n + 1 return n end");
			Assert.AreEqual("21 21", Eval(script, "add() .. ' ' .. n"));
		}

		[Test]
		public void FunctionsThatChangePlaces()
		{
			Script script = NewScript("Enemy = {} function Enemy.a() return 'a' end function Enemy.b() return 'b' end list = { x = function() return 1 end, y = function() return 1 end } a, x = Enemy.a, list.x");
			Reload(script, "list = { y = function() return 'y' end, x = function() return 'x' end } Enemy = {} function Enemy.b() return 'B' end function Enemy.a() return 'A' end a, x = Enemy.a, list.x");
			Assert.AreEqual("A B x y A x", Eval(script, "table.concat({ Enemy.a(), Enemy.b(), list.x(), list.y(), a(), x() }, ' ')"));
		}

		[Test]
		public void TheOldTextInAFileThatWaitsAtItsTop()
		{
			string text = "local n = 1 function get() return n end coroutine.yield('first') n = n + 1 return function() return 'old' .. n end";
			Script script = NewScript();
			DynValue co = script.CreateCoroutine(script.LoadString(text, null, "main.lua"));
			co.Coroutine.Resume();
			script.Reload("main.lua", text.Replace("return n end", "return 'n' .. n end").Replace("old", "new"));
			Assert.AreEqual("n1", Eval(script, "get()"));
			script.Globals["last"] = co.Coroutine.Resume();
			Assert.AreEqual("new2 n2", Eval(script, "last() .. ' ' .. get()"));
		}

		[Test]
		public void PcallMetamethodsAndEventsCallTheNewBody()
		{
			string text = "local Mt = {} Mt.__index = function(t, k) return k .. 1 end Mt.__add = function(a, b) return 1 end t = setmetatable({}, Mt) table.sort({ 2, 1 }, function(a, b) return a < b end) function bad() error('one') end";
			Script script = NewScript(text);
			Assert.AreEqual("x1 1", Eval(script, "t.x .. ' ' .. t + t"));
			Reload(script, text.Replace("k .. 1", "k .. 2").Replace("return 1 end", "return 2 end").Replace("one", "two"));
			Assert.AreEqual("x2 2", Eval(script, "t.x .. ' ' .. t + t"));
			Assert.AreEqual("true", Eval(script, "select(2, pcall(bad)):find('two') ~= nil"));
		}

		[Test]
		public void AMetatableThatChanges()
		{
			Script script = NewScript("A, B = { x = 'a' }, { x = 'b' }\nlocal t = setmetatable({ n = 1 }, { __index = A })\nlocal u = setmetatable({}, A)\nfunction get() return t, u end");
			script.DoString("t = get()");
			ScriptReload r = Reload(script, "A, B = { x = 'a' }, { x = 'b' }\nlocal t = setmetatable({ n = 1 }, { __index = B })\nlocal u = setmetatable({}, B)\nfunction get() return t, u end");
			Assert.AreEqual("b true true", Eval(script, "t.x .. ' ' .. tostring(t == get()) .. ' ' .. tostring(getmetatable(select(2, get())) == B)"));
			Assert.AreEqual(2, r.Fields);
		}

		[Test]
		public void ACallInATableThatIsNotAsBefore()
		{
			Script script = NewScript("function many() return 1, 2 end calls = 0 function call() calls = calls + 1 return calls end list = { many() } t = { a = call(), b = 1, many() }");
			Reload(script, "function many() return 1, 2 end calls = 0 function call() calls = calls + 1 return calls end list = { 0, many() } t = { a = call(), b = 2, many() }");
			Assert.AreEqual("0 1 2 1 1 2 1 2", Eval(script, "table.concat({ list[1], list[2], list[3], calls, t.a, t.b, t[1], t[2] }, ' ')"));
		}

		[Test]
		public void AFileInAnEnvironment()
		{
			Script script = NewScript();
			Table environment = new Table(script);
			string text = "x = 1 function get() return x end local y = 2 function sum() return x + y end";
			script.DoString(text, environment, "env.lua");
			script.Reload("env.lua", text.Replace("x = 1", "x = 5"));
			Assert.AreEqual(7, script.Call(environment.Get("sum")).Number);
			Assert.IsTrue(script.Globals.Get("x").IsNil());
		}

		// The rule of the page: after a reload the file is as if the new text had been there from the start. For random files that keep no
		// state, as long as no reload has said that something stays.
		[Test]
		public void AReloadIsAsAFreshLoad()
		{
			int compared = 0;

			for (int seed = 0; seed < 150; seed++)
			{
				Random random = new Random(seed);
				var lines = new List<string[]>();

				for (int k = 0; k < 8; k++)
					AddLine(random, lines);

				string text = Text(lines);
				Script script = NewScript(text);

				for (int step = 0; step < 5; step++)
				{
					string[] line = lines[random.Next(lines.Count)];
					line[2] = random.Next(10).ToString();
					AddLine(random, lines);
					string next = Text(lines);

					if (Reload(script, next).Kept.Count > 0)
						break;

					Script fresh = new Script(m_Version);
					fresh.DoString(next);
					Assert.AreEqual(Eval(fresh, "all()"), Eval(script, "all()"), text + "\n---\n" + next);
					text = next;
					compared++;
				}
			}

			Assert.Greater(compared, 400);
		}

		// Its place, what it is and a number: a line reads the variables above it.
		static void AddLine(Random random, List<string[]> lines)
		{
			lines.Insert(random.Next(lines.Count + 1), new[] { "v" + lines.Count, random.Next(5).ToString(), random.Next(10).ToString(), random.Next(100).ToString() });
		}

		static string Text(List<string[]> lines)
		{
			var text = new System.Text.StringBuilder("local function show(v) if type(v) == 'function' then return 'f' .. show(v()) end if type(v) ~= 'table' then return tostring(v) end\n"
				+ "local o = {} for k, x in pairs(v) do o[#o + 1] = k .. '=' .. show(x) end table.sort(o) return '{' .. table.concat(o, ' ') .. (v.m or '') .. '}' end\n");
			var numbers = new List<string>() { "0" };
			var tables = new List<string>();

			foreach (string[] line in lines)
			{
				int pick = int.Parse(line[3]);
				string number = numbers[pick % numbers.Count], local = pick % 3 == 0 ? "" : "local ", name = line[0];

				if (line[1] == "0")
					text.Append(local + name + " = " + line[2] + " + " + number + "\n");
				else if (line[1] == "1")
					text.Append(local + name + " = { a = " + line[2] + ", b = { " + number + " }, " + number + " }\n");
				else if (line[1] == "2")
					text.Append(local + name + " = setmetatable({ a = " + number + " }, { __index = { m = " + line[2] + " } })\n");
				else if (line[1] == "3" && tables.Count > 0)
					text.Append("function " + tables[pick % tables.Count] + "." + name + "() local k = " + line[2] + " return function() return k + " + number + " end end\n");
				else if (tables.Count > 0)
					text.Append(tables[pick % tables.Count] + "." + name + " = " + number + "\n");

				if (line[1] == "0")
					numbers.Add(name);
				else if (line[1] == "1" || line[1] == "2")
					tables.Add(name);
			}

			return text + "function all() return table.concat({ " + string.Join(", ", numbers.Concat(tables).Select(n => "show(" + n + ")")) + " }, ' ') end\n";
		}

		[Test]
		public void ToolsFindTheScripts()
		{
			Script script = NewScript("x = 1");
			Assert.IsTrue(ScriptReload.GetScripts().Contains(script));
			Assert.AreEqual("main.lua", string.Join(" ", ScriptReload.GetFiles(script)));
			Assert.AreEqual(0, ScriptReload.GetFiles(new Script()).Length);
		}
	}

	[TestFixture]
	public class ScriptReloadLua52Tests : ScriptReloadTests
	{
		public ScriptReloadLua52Tests()
		{
			m_Version = LuaVersion.Lua52;
		}
	}
}
#endif
