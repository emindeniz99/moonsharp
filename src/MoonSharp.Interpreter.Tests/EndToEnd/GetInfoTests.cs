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

		[Lua52]
		[Test]
		public void GetInfo_DescribesTheRunningFunctions()
		{
			Assert.AreEqual("=c c Lua 8 11 9 f field 2 true function|=c c main 0 0 12 nil  0 true function|true", Run(Levels, "=c"));
		}

		[Lua52]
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

		[Lua52]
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
	}
}
