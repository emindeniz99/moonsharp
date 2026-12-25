using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;

namespace MoonSharp.Interpreter.Tests.EndToEnd
{
	// A dump is checked when it is loaded (docs/research/2026-12-24-checked-register-code.md): code that the compiler
	// could not have written is refused before any of it runs. These are the ways in and what a host sees; the rules
	// themselves are in CheckedRegisterCodeTests.cs. Every Script names its version.
	[TestFixture]
	public partial class CheckedBytecodeTests
	{
		const string Program = @"
			local a, b = 1, 2
			local t = { a, x = b }
			if a < b then a = a + 1 end
			if a <= b then b = #t end
			local function f(x, ...) return type(x), ... end
			for i = 1, 3 do a = a + i end
			for k, v in pairs(t) do b = k end
			local o = { m = function(self) return a end }
			while b == 0 do b = o:m() end
			return f(a, b)";

		// What a host sees of a changed dump that its own script loads into a table of its own, with a local of the
		// host's function beside it: "refused: <message>", or "ran" and what the dump got hold of.
		static string InASandbox(byte[] dump, string then = "return f()")
		{
			Script script = RegisterScript(LuaVersion.Lua52, false).AllowingDumps();
			script.Globals["dump"] = DynValue.NewString("MoonSharp_dump_b64::" + Convert.ToBase64String(dump));

			return script.DoString(@"
				local secret = 'S3CRET'
				local env = {}
				local f, e = load(dump, 'd', 'b', env)
				if not f then return 'refused: ' .. e end

				local function found(...)
					for i = 1, select('#', ...) do
						local v = select(i, ...)
						if v == secret then return 'ran: it has a local of the host' end
						if v == _G then return 'ran: it has the globals of the host' end
					end
					return 'ran'
				end

				local function deep(g)
					local s1, s2, s3, s4, s5, s6, s7, s8, s9, s10, s11, s12 = secret, secret, secret, secret, secret, secret, secret, secret, secret, secret, secret, secret
					return found(g())
				end

				" + then).String;
		}

		// One way in has no check: Script.LoadVerifiedDump, for bytes that the host has proved to be its own (a signature, a
		// hash from a signed list). The host calls it by name for one stream; no option of a Script and nothing a script can
		// call turns the check off.
		[Test]
		public void Checked_OnlyTheHostsVerifiedBytesGoUnchecked()
		{
			foreach (LuaVersion version in new[] { LuaVersion.Lua52, LuaVersion.Lua55 })
			{
				const string source = "local t = {} for i = 1, 5 do t[#t + 1] = i * i end local function f(a, ...) return a .. select('#', ...) end return f(table.concat(t, ','), 1, 2)";
				Script script = new Script(CoreModules.Preset_Complete, version);
				MemoryStream dump = new MemoryStream();
				script.Dump(script.LoadString(source), dump);
				string expected = script.DoString(source).String;

				Assert.AreEqual(expected, script.Call(script.LoadVerifiedDump(new MemoryStream(dump.ToArray()))).String);
				Assert.AreEqual(expected, script.Call(script.LoadStream(new MemoryStream(dump.ToArray()))).String);

				// Source is not a dump, and a Script that takes no dumps takes none this way.
				var text = Assert.Throws<SyntaxErrorException>(() => script.LoadVerifiedDump(new MemoryStream(Encoding.UTF8.GetBytes("return 1"))));
				StringAssert.Contains("attempt to load a text chunk", text.Message);
				script.Options.BinaryChunks = BinaryChunks.Refused;
				Assert.Throws<SyntaxErrorException>(() => script.LoadVerifiedDump(new MemoryStream(dump.ToArray())));
				Assert.AreEqual(3.0, script.DoString("return 1 + 2").Number);
			}

			// What the check refuses loads here, which is the whole difference: a local that is read before its scope, which does no harm.
			// The same dump through every other way in is refused.
			RegisterDump early = new RegisterDump("local a = 7 return a", LuaVersion.Lua52, false);
			RScope scope = early.Functions[0].Scopes.Last();
			scope.From = scope.Written = early.Functions[0].At("Ret1") + 1;
			byte[] bytes = early.Write();

			Script host = RegisterScript(LuaVersion.Lua52, false);
			StringAssert.StartsWith("bad binary format (", Assert.Throws<SyntaxErrorException>(() => host.LoadStream(new MemoryStream(bytes))).Message);
			host.Options.BinaryChunks = BinaryChunks.Allowed;
			host.Globals["dump"] = DynValue.NewString("MoonSharp_dump_b64::" + Convert.ToBase64String(bytes));
			StringAssert.StartsWith("bad binary format (", host.DoString("return select(2, load(dump))").String);
			StringAssert.StartsWith("bad binary format (", Assert.Throws<SyntaxErrorException>(() => host.DoString("MoonSharp_dump_b64::" + Convert.ToBase64String(bytes))).Message);
			Assert.AreEqual(7.0, host.Call(host.LoadVerifiedDump(new MemoryStream(bytes))).Number);
		}

		// The reason for the check, first: one changed number, the place of a value. Without a check a dump read and wrote the locals of
		// the host's function that loaded it. Each operand of each instruction, a little below the frame and a little above it: the dump is
		// refused, or the operand is none of this instruction, or names a constant, and it runs without a value of the host.
		[Test]
		public void Checked_OneChangedNumberDoesNotLeaveTheSandbox()
		{
			const string source = "local a, t = 1, {} t.x = a local function f(b) a = b return a end return a, t.x, f(2)";
			Action<RIns, int>[] operands = { (x, by) => x.A += by, (x, by) => x.B += by, (x, by) => x.C += by };
			int refused = 0;

			for (int function = 0; function < 2; function++)
				for (int pc = 0; pc < new RegisterDump(source, LuaVersion.Lua52, false).Functions[function].Code.Count; pc++)
					foreach (Action<RIns, int> operand in operands)
						for (int by = -16; by <= 16; by++)
						{
							RegisterDump dump = new RegisterDump(source, LuaVersion.Lua52, false);
							RIns changed = dump.Functions[function].Code[pc];
							operand(changed, by);
							string seen;

							try { seen = InASandbox(dump.Write(), "return found(deep(f))"); }
							catch (ScriptRuntimeException) { seen = "ran"; } // an error of the dump: a name that is no table

							string what = "function " + function + ", instruction " + pc + ", " + by + ": " + changed;
							Assert.IsTrue(seen == "ran" || seen.StartsWith("refused: bad binary format ("), what + ": " + seen);
							refused += seen == "ran" ? 0 : 1;
						}

			Assert.Greater(refused, 500);
		}

		// The names of the locals are for errors and for a debugger: those that had a meaning once, on others, change nothing.
		[Test]
		public void Checked_NamesHaveNoMeaning()
		{
			string expected = new Script(CoreModules.Preset_Complete, LuaVersion.Lua52).DoString(Program).ToPrintString();

			foreach (string name in new[] { "...", "for..in", "_ENV", "x", "" })
			{
				RegisterDump dump = new RegisterDump(Program, LuaVersion.Lua52, false);

				foreach (RFunction f in dump.Functions)
					for (int k = 0; k < f.Locals; k++)
						f.LocalNames[k] = name;

				Script script = RegisterScript(LuaVersion.Lua52, false);
				Assert.AreEqual(expected, script.Call(script.LoadStream(new MemoryStream(dump.Write()))).ToPrintString(), name);
			}
		}

		// Lua 5.2 here lets parameters follow '...', which is one value then. The dump of such a function loads.
		[Test]
		public void Checked_AParameterAfterVarArgs()
		{
			const string code = "local function f(..., a) return ..., a end local function g(a, ..., b) return select('#', ...), ..., b end return f(1, 2, 3), g(4, 5, 6, 7)";
			Script script = new Script(CoreModules.Preset_Complete, LuaVersion.Lua52);
			string expected = script.DoString(code).ToPrintString();
			MemoryStream ms = new MemoryStream();
			script.Dump(script.LoadString(code), ms);
			ms.Position = 0;
			Assert.AreEqual(expected, script.Call(script.LoadStream(ms)).ToPrintString());
		}

		// A build compiles the scripts of a game with the options of the game (the .lua importer of the Unity
		// package): every such dump passes the check and gives what its source gives.
		[Test]
		public void Checked_TheDumpsOfABuildLoadAndRun()
		{
			const string code = @"
				local t, s = {}, 0
				for i = 1, 4 do t[#t + 1] = i * 2 end
				for _, v in ipairs(t) do if v > 2 then s = s + v end end
				local function f(a, ...) return a + select('#', ...) end
				return s .. ' ' .. f(1, 2, 3) .. ' ' .. tostring(pcall(error, 'e'))";

			foreach (LuaVersion version in new[] { LuaVersion.Lua52, LuaVersion.Lua55 })
			foreach (LuauFeatures luau in new[] { LuauFeatures.None, LuauFeatures.All })
			foreach (bool luaLines in new[] { false, true })
			foreach (bool locations in new[] { false, true })
			{
				Script compiler = new Script(CoreModules.None, version);
				compiler.Options.LuauFeatures = luau;
				compiler.Options.UseLuaErrorLocations = luaLines;
				MemoryStream dump = new MemoryStream();
				compiler.Dump(compiler.LoadString(code, null, "Assets/a.lua"), dump, locations);

				Script game = new Script(CoreModules.Preset_Complete, version).AllowingDumps();
				game.Options.LuauFeatures = luau;
				game.Options.UseLuaErrorLocations = luaLines;
				string text = "MoonSharp_dump_b64::" + Convert.ToBase64String(dump.ToArray());

				Assert.AreEqual(game.DoString(code).String, game.DoString(text).String, version + " " + luau + " " + luaLines + " " + locations);
				Assert.AreEqual("18 3 false", game.DoString(text).String);
			}
		}

		// 100,000 functions inside each other, more than any source has: the load, the check and a new dump of it take each once, and none
		// of them calls itself for the function inside.
		[Test]
		public void Checked_AFunctionInsideManyIsLookedAtOnce()
		{
			RegisterDump dump = new RegisterDump("return function() return function() return 7 end end", LuaVersion.Lua52, false);
			RFunction middle = dump.Functions[1];

			while (dump.Functions.Count < 100000)
				dump.Functions.Insert(1, middle);

			Script script = RegisterScript(LuaVersion.Lua52, false);
			var watch = System.Diagnostics.Stopwatch.StartNew();
			DynValue function = script.LoadStream(new MemoryStream(dump.Write()));
			Assert.Less(watch.ElapsedMilliseconds, 5000);

			MemoryStream again = new MemoryStream();
			script.Dump(function, again, false);
			script.LoadStream(new MemoryStream(again.ToArray()));
			script.Globals["f"] = function;
			Assert.AreEqual(7.0, script.DoString("for i = 1, 100000 do f = f() end return f").Number);
		}

		[Test]
		public void Checked_ALongConstructorWithACallLoads()
		{
			// With a call among its values and a field that is no constant, a constructor is evaluated as it is
			// written, and every value waits in a register of its own.
			string code = "local function f() return 1 end local x = 2 local t = { f(), "
				+ string.Join(", ", Enumerable.Range(0, 3000)) + ", z = x } return #t .. ' ' .. t[1] .. ' ' .. t[3001] .. ' ' .. t.z";

			foreach (LuaVersion version in new[] { LuaVersion.Lua52, LuaVersion.Lua55 })
			{
				Script script = new Script(CoreModules.Preset_Complete, version);
				MemoryStream ms = new MemoryStream();
				script.Dump(script.LoadString(code), ms);
				ms.Position = 0;
				Assert.AreEqual("3001 1 2999 2", script.Call(script.LoadStream(ms)).String);
			}
		}

		[Test]
		public void Checked_ADumpIsTheWholeStream()
		{
			byte[] dump = new RegisterDump(Program, LuaVersion.Lua52, false).Write();
			Script script = RegisterScript(LuaVersion.Lua52, false).AllowingDumps();

			// A string is one dump: bytes after it would be loaded without anybody having looked at them. A stream
			// of the host can hold the next thing to read (BinDump_ManyDumpsInOneStream).
			script.Globals["two"] = DynValue.NewString("MoonSharp_dump_b64::" + Convert.ToBase64String(dump.Concat(new byte[] { 0 }).ToArray()));
			Assert.AreEqual("bad binary format (Bytes after the end of the chunk)", script.DoString("return select(2, load(two))").String);

			// A stream that stands near its end is text, as every stream too short for a dump.
			MemoryStream ms = new MemoryStream(Encoding.UTF8.GetBytes("12345678 return 7"));
			ms.Position = 9;
			Assert.AreEqual(7.0, script.Call(script.LoadStream(ms)).Number);

			// A string that starts as a dump in text form is one: not text for mode 't', and not text inside.
			string text = "MoonSharp_dump_b64::" + Convert.ToBase64String(Encoding.UTF8.GetBytes("return 1"));
			script.Globals["text"] = DynValue.NewString(text);
			Assert.AreEqual("attempt to load a binary chunk (mode is 't')", script.DoString("return select(2, load(text, 'x', 't'))").String);
			Assert.AreEqual("bad binary format (Not a MoonSharp chunk)", script.DoString("return select(2, load(text, 'x', 'bt'))").String);
			Assert.Throws<SyntaxErrorException>(() => script.LoadString(text));
		}

		// With every byte of two dumps changed in three ways: a refusal at the load or an error of the script,
		// never another exception, and the Script runs the next program.
		[Test]
		public void Checked_AChangedByteIsALoadErrorAScriptErrorOrAProgram()
		{
			string[] programs =
			{
				Program,
				"local function f(...) local a, b = ... return select('#', ...), a, b, ... end local t = {f(1, 2, 3)} return #t, table.concat(t, ','), ('abc'):upper()",
			};

			int ran = 0, refused = 0, failed = 0;

			foreach (string program in programs)
			{
				byte[] dump;

				using (MemoryStream ms = new MemoryStream())
				{
					Script compiler = new Script(CoreModules.Preset_Complete, LuaVersion.Lua52);
					compiler.Dump(compiler.LoadString(program), ms);
					dump = ms.ToArray();
				}

				Script script = new Script(CoreModules.Preset_Complete, LuaVersion.Lua52);
				long limit = 0;
				script.Options.InterruptHandler = executed => executed > limit;

				for (int position = 8; position < dump.Length; position++)
				{
					foreach (byte change in new byte[] { 0x01, 0x80, 0x18, 0xD7 })
					{
						byte[] damaged = (byte[])dump.Clone();
						damaged[position] ^= change;
						limit = 20000;

						try
						{
							script.Call(script.LoadStream(new MemoryStream(damaged)));
							ran++;
						}
						catch (SyntaxErrorException)
						{
							refused++;
						}
						catch (ScriptRuntimeException)
						{
							failed++;
						}
						catch (ScriptInterruptedException)
						{
							failed++;
						}

						limit = long.MaxValue;
						Assert.AreEqual(15.0, script.DoString("local t = {} for i = 1, 10 do t[i] = i end return #t + (function(a) return a end)(5)").Number,
							"after byte " + position + " xor " + change);
					}
				}
			}

			Assert.Greater(ran, 100);
			Assert.Greater(refused, 100);
			Assert.Greater(failed, 10);
		}

		// The values of a dump that is loaded with a table of its own stay in that table.
		[Test]
		public void Checked_ADumpWithItsOwnEnvironmentSeesNoGlobals()
		{
			Script script = new Script(CoreModules.Preset_Complete, LuaVersion.Lua52).AllowingDumps();
			script.Globals["secret"] = "s3cret";

			using (MemoryStream ms = new MemoryStream())
			{
				script.Dump(script.LoadString("x = secret return secret, _ENV, x"), ms);
				script.Globals["dump"] = DynValue.NewString("MoonSharp_dump_b64::" + Convert.ToBase64String(ms.ToArray()));
			}

			// The checked dump and its source: nil for the global, and the table that was given.
			DynValue r = script.DoString(@"
				local env = {}
				local a, e, x = load(dump, 'd', 'b', env)()
				local b, e2 = load('x = secret return secret, _ENV, x', 's', 't', env)()
				return a == nil and b == nil and e == env and e2 == env and x == nil and rawget(_G, 'x') == nil");

			Assert.IsTrue(r.Boolean);
		}
	}
}
