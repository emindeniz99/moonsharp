using System.IO;
using MoonSharp.Interpreter.Loaders;
using NUnit.Framework;

namespace MoonSharp.Interpreter.Tests.EndToEnd
{
	/// <summary>
	/// debug.getinfo as Lua 5.2 answers it. Lua52Differential/cases/getinfo.lua compares it with lua 5.2.4 case
	/// by case; these tests pin the fields and what a host sees that Lua has no counterpart for.
	/// </summary>
	[TestFixture]
	public class GetInfoTests
	{
		const string Show = @"
			local function show(i)
				return table.concat({ i.source, i.short_src, i.what, i.linedefined, i.lastlinedefined, i.currentline,
					tostring(i.name), i.namewhat, i.nparams, tostring(i.isvararg), type(i.func) }, ' ')
			end
			";

		const string Levels = Show + @"
			local t = {}
			function t.f(a, b, ...)
				local here = debug.getinfo(1)
				return show(here), show(debug.getinfo(2)), here.func == t.f
			end
			local a, b, c = t.f()
			return a .. '|' .. b .. '|' .. tostring(c)";

		static string Run(string code, string name = null)
		{
			return new Script(CoreModules.Preset_Complete).DoString(code, null, name).ToPrintString();
		}

		[Test]
		public void GetInfo_DescribesTheRunningFunctions()
		{
			Assert.AreEqual("=c c Lua 8 11 9 f field 2 true function|=c c main 0 0 12 nil  0 true function|true", Run(Levels, "=c"));
		}

		[Test]
		public void GetInfo_TheSourceOfAFileStartsWithAnAt()
		{
			// Lua's mark for a file. busted and luaunit read it to leave their own frames out of what a failed test shows.
			// With Lua's locations only: without them load names its chunk as a file is named, and nothing tells the two apart.
			const string code = "local i = debug.getinfo(1, 'S') return i.source .. ' ' .. i.short_src";

			foreach (LuaVersion version in new[] { LuaVersion.Lua55, LuaVersion.Lua52 })
			{
				var script = new Script(CoreModules.Preset_Complete, version);
				script.Options.UseLuaErrorLocations = true;

				Assert.AreEqual("@mods/a.lua mods/a.lua", script.DoString(code, null, "mods/a.lua").String);
				Assert.AreEqual("@mods/a.lua mods/a.lua", script.DoString(code, null, "@mods/a.lua").String);
				Assert.AreEqual("=console console", script.DoString(code, null, "=console").String);
				Assert.AreEqual("=[string \"x\"] [string \"x\"]", script.DoString("return load(\"" + code + "\", 'x')()").String);
			}

			Assert.AreEqual("mods/a.lua mods/a.lua", Run(code, "mods/a.lua"));
		}

		[Test]
		public void GetInfo_FromBytecode()
		{
			var script = new Script(CoreModules.Preset_Complete);

			foreach (bool locations in new[] { true, false })
			{
				using (var dump = new MemoryStream())
				{
					script.Dump(script.LoadString(Levels, null, "source"), dump, locations);
					dump.Position = 0;

					// The host names the chunk again when it loads it; without locations no line is known.
					Assert.AreEqual(locations
						? "d d Lua 8 11 9 f field 2 true function|d d main 0 0 12 nil  0 true function|true"
						: "d d Lua -1 -1 -1 f field 2 true function|d d main 0 0 -1 nil  0 true function|true",
						script.Call(script.LoadStream(dump, null, "d")).String);
				}
			}
		}

		[Test]
		public void GetInfo_FunctionsAHostCompiles()
		{
			// Script.LoadFunction gives a function whose entry point is not its Meta instruction, and which loads
			// _ENV before it takes its arguments.
			var script = new Script(CoreModules.Preset_Complete);
			script.Globals["with"] = script.LoadFunction("function(a, b)\nreturn debug.getinfo(1, 'l').currentline\nend", null, "with");
			script.Globals["without"] = script.LoadFunction("function() return function(x) end end", null, "without");

			Assert.AreEqual("libfunc_with libfunc_with Lua 1 3 -1 nil  2 false function", script.DoString(Show + "return show(debug.getinfo(with))").String);
			Assert.AreEqual("libfunc_without libfunc_without Lua 1 1 -1 nil  0 false function", script.DoString(Show + "return show(debug.getinfo(without))").String);
			Assert.AreEqual(2, script.DoString("return (with())").Number);
		}

		[Test]
		public void GetInfo_NamesMetamethodsOnFusedAndPlainInstructions()
		{
			Assert.AreEqual("__add metamethod;__add metamethod;__lt metamethod;__lt metamethod;__le metamethod;__eq metamethod;__index metamethod;", Run(@"
				local out = ''
				local function f() local i = debug.getinfo(1, 'n') out = out .. i.name .. ' ' .. i.namewhat .. ';' return 1 end
				local m = { __add = f, __lt = f, __le = f, __eq = f, __index = f }
				local a, b, x = setmetatable({}, m), setmetatable({}, m)
				local t = { a = rawget(a, 1), b = b }
				x = a + 1
				x = (a) + (b)
				if a < b then end
				if t.b < t.b then end
				if t.b <= t.b then end
				if t.b == a then end
				x = a.foo
				return out"));
		}

		// dofile's C# function has returned when the file runs, so the call instruction does not name the chunk.
		[Test]
		public void GetInfo_AFileRunByDofileHasNoName()
		{
			var script = new Script(CoreModules.Preset_Complete);
			script.Options.ScriptLoader = new OneFile();

			Assert.AreEqual("main nil  true", script.DoString("return dofile('file.lua')").String);
		}

		class OneFile : ScriptLoaderBase
		{
			public override bool ScriptFileExists(string name)
			{
				return true;
			}

			public override object LoadFile(string file, Table globalContext)
			{
				return "local i = debug.getinfo(1, 'nSt') return i.what .. ' ' .. tostring(i.name) .. ' ' .. i.namewhat .. ' ' .. tostring(i.istailcall)";
			}
		}

		[Test]
		public void GetInfo_IsNotInSandboxes()
		{
			foreach (CoreModules modules in new[] { CoreModules.Preset_HardSandbox, CoreModules.Preset_SoftSandbox, CoreModules.Preset_Default })
				Assert.AreEqual(DataType.Nil, new Script(modules).DoString("return debug").Type, modules.ToString());
		}

		// Register code finds the event from the instruction: each operator, with a constant on either side and without one.
		[Test]
		public void GetInfo_NamesTheMetamethodOfEachOperator()
		{
			const string Arithmetic = "add sub mul div mod pow idiv ";

			Assert.AreEqual(Arithmetic + Arithmetic + Arithmetic + "band bor bxor shl shr bnot unm concat len eq lt le", new Script(CoreModules.Preset_Complete, LuaVersion.Lua55).DoString(@"
				local out, m = {}, {}
				local function f() local i = debug.getinfo(1, 'n') out[#out + 1] = i.name:gsub('^__', '') return 1 end
				for n in ('add sub mul div mod pow idiv band bor bxor shl shr bnot unm concat len eq lt le'):gmatch('%a+') do m['__' .. n] = f end
				local a, b, x = setmetatable({}, m), setmetatable({}, m)
				x = a + 1 x = a - 1 x = a * 1 x = a / 1 x = a % 1 x = a ^ 1 x = a // 1
				x = 1 + a x = 1 - a x = 1 * a x = 1 / a x = 1 % a x = 1 ^ a x = 1 // a
				x = a + b x = a - b x = a * b x = a / b x = a % b x = a ^ b x = a // b
				x = a & b x = a | 1 x = 1 ~ a x = a << 1 x = a >> b x = ~a x = -a x = a .. 'x' x = #a
				x = a == b x = a < b x = a <= b
				return table.concat(out, ' ')").String);
		}

		// return pcall(f) keeps its frame, as each tail call of a C function does, and return f() inside pcall does not.
		[EveryLuaVersion]
		[Test]
		public void GetInfo_LevelsAroundPcallAndATailCall()
		{
			Assert.AreEqual("Lua 4 | C -1 | Lua 6 | main 7 || C -1 | main 11", Run(@"local out = {}
local function levels(from)
  for i = from, 9 do local d = debug.getinfo(i, 'Sl') if not d then break end out[#out + 1] = d.what .. ' ' .. d.currentline end end
local function inner() levels(2) out[#out + 1] = '|' end
local function outer()
  return pcall(inner) end
local r = outer()
-- the function that pcall called has ended in a tail call: level 3 is pcall itself
local trace
local function last() levels(3) trace = debug.traceback('', 2) end
pcall(function() return last() end)
assert(trace:find('^%s*stack traceback:%s*%[C%]: in function .pcall'), trace)
return (table.concat(out, ' | '):gsub('| | |', '||'))", "c"));
		}

		class Caller
		{
			public int Sum = 0;
			public DynValue Add(int n, Closure f) { Sum += n; return f != null ? f.Call() : DynValue.NewNumber(Sum); }
		}

		class Another
		{
			public int Sum = 100;
		}

		// The function that the VM calls for obj:Add() takes the object as it is. A script that got it calls it with anything.
		[Test]
		public void GetInfo_TheFunctionOfAMethodTakesItsOwnObjectsOnly()
		{
			using (new RegistrySnapshot(typeof(Caller), typeof(Another)))
			{
				UserData.RegisterType<Caller>(InteropAccessMode.Reflection);
				UserData.RegisterType<Another>(InteropAccessMode.Reflection);

				foreach (bool registers in new[] { true, false })
				{
					var script = new Script(CoreModules.Preset_Complete);
					script.Options.RegisterVm = registers;
					script.Globals["obj"] = new Caller();
					script.Globals["other"] = new Another();
					Assert.AreEqual("calling 'Add' on bad self|calling 'Add' on bad self|calling 'Add' on bad self|calling 'Add' on bad self|true|5", script.DoString(@"
						local function who() return debug.getinfo(2, 'f').func end
						local F, G = obj:Add(1, who), obj:Add(1, who)
						local out = {}
						for _, args in ipairs{ {}, {1, 2}, {{}, 2}, {other, 2} } do
							local ok, e = pcall(F, (table.unpack or unpack)(args))
							out[#out + 1] = tostring(e):match(""calling 'Add' on bad self$"") or tostring(e)
						end
						out[#out + 1] = tostring(F == G)
						out[#out + 1] = tostring(F(obj, 3))
						return table.concat(out, '|')").String.Replace("5.0", "5"), "registers " + registers);
				}
			}
		}
	}
}
