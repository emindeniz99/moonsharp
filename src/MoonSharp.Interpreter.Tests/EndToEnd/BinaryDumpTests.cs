using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;

namespace MoonSharp.Interpreter.Tests.EndToEnd
{
	[TestFixture]
	public class BinaryDumpTests
	{
		private DynValue Script_RunString(string script)
		{
			Script s1 = new Script();
			DynValue v1 = s1.LoadString(script);

			using (MemoryStream ms = new MemoryStream())
			{
				s1.Dump(v1, ms);
				ms.Seek(0, SeekOrigin.Begin);

				Script s2 = new Script();
				DynValue func = s2.LoadStream(ms);
				return func.Function.Call();
			}
		}

		// A dump that is cut, corrupt or of another version ended the host of a script that loads it: load gives
		// nil and a message, as Lua does for "truncated precompiled chunk", and the code of the Script is as before.
		[Test]
		public void BinDump_BadDumpIsALoadError()
		{
			Script s = new Script(CoreModules.Preset_Complete).AllowingDumps();
			s.DoString("good = string.dump(load('local t = { a = 1 } for i = 1, 3 do t[i] = t.a + i end return t[3]'))");

			DynValue r = s.DoString(@"
				local prefix = 'MoonSharp_dump_b64::'
				local out = {}
				for _, dump in ipairs{ prefix .. '!!', prefix .. 'AAA', good:sub(1, 48), good:sub(1, 180), good:sub(1, 20 + 11) .. 'AAAA' .. good:sub(20 + 16) } do
					local ok, f, e = pcall(load, dump)
					out[#out + 1] = tostring(ok) .. ' ' .. tostring(f) .. ' ' .. tostring(e and e:match('^bad binary format'))
				end
				return table.concat(out, ',')");

			Assert.AreEqual("true nil bad binary format,true nil bad binary format,true nil bad binary format,"
				+ "true nil bad binary format,true nil bad binary format", r.String);
			Assert.AreEqual(4, s.DoString("return load(good)()").Number);
			Assert.Throws<SyntaxErrorException>(() => s.LoadString("MoonSharp_dump_b64::!!"));
		}

		// The function of the dump was made after the part that turns a failure into a load error: a wrong value in one
		// byte raised a NullReferenceException, which no pcall catches.
		[Test]
		public void BinDump_AnyWrongByteIsALoadErrorOrLoads()
		{
			Script s = new Script();
			var stream = new MemoryStream();
			s.Dump(s.LoadString("local a = 1 return a"), stream);
			byte[] dump = stream.ToArray();
			int refused = 0;

			for (int p = 0; p < dump.Length; p++)
			{
				byte original = dump[p];

				foreach (byte v in new byte[] { 0, 1, 2, 60, 255 })
				{
					dump[p] = v;

					try { s.LoadStream(new MemoryStream(dump)); }
					catch (SyntaxErrorException) { refused++; }
				}

				dump[p] = original;
			}

			Assert.Greater(refused, 0);
			Assert.AreEqual(3, s.DoString("return 1 + 2").Number);
		}

		private DynValue Script_LoadFunc(string script, string funcname)
		{
			Script s1 = new Script();
			DynValue v1 = s1.DoString(script);
			DynValue func = s1.Globals.Get(funcname);

			using (MemoryStream ms = new MemoryStream())
			{
				s1.Dump(func, ms);
				ms.Seek(0, SeekOrigin.Begin);

				Script s2 = new Script();
				return s2.LoadStream(ms);
			}
		}


		[Test]
		public void BinDump_ChunkDump()
		{
			string script = @"
				local chunk = load('return 81;');
				local str = string.dump(chunk);
				local fn = load(str);
				return fn(9);
			";

			DynValue res = new Script().AllowingDumps().DoString(script);

			Assert.AreEqual(DataType.Number, res.Type);
			Assert.AreEqual(81, res.Number);
		}

		[Test]
		public void BinDump_StringDump()
		{
			string script = @"
				local str = string.dump(function(n) return n * n; end);
				local fn = load(str);
				return fn(9);
			";

			DynValue res = new Script().AllowingDumps().DoString(script);

			Assert.AreEqual(DataType.Number, res.Type);
			Assert.AreEqual(81, res.Number);
		}

		[Test]
		public void BinDump_StandardDumpFunc()
		{
			string script = @"
				function fact(n)
					return n * 24;
				end

				local str = string.dump(fact);
				
			";

			DynValue fact = Script_LoadFunc(script, "fact");
			DynValue res = fact.Function.Call(5);

			Assert.AreEqual(DataType.Number, res.Type);
			Assert.AreEqual(120, res.Number);
		}



		[Test]
		public void BinDump_FactorialDumpFunc()
		{
			string script = @"
				function fact(n)
					if (n == 0) then return 1; end
					return fact(n - 1) * n;
				end
			";

			DynValue fact = Script_LoadFunc(script, "fact");
			fact.Function.OwnerScript.Globals.Set("fact", fact);
			DynValue res = fact.Function.Call(5);

			Assert.AreEqual(DataType.Number, res.Type);
			Assert.AreEqual(120, res.Number);
		}

		[Test]
		public void BinDump_FactorialDumpFuncGlobal()
		{
			string script = @"
				x = 0

				function fact(n)
					if (n == x) then return 1; end
					return fact(n - 1) * n;
				end
			";

			DynValue fact = Script_LoadFunc(script, "fact");
			fact.Function.OwnerScript.Globals.Set("fact", fact);
			fact.Function.OwnerScript.Globals.Set("x", DynValue.NewNumber(0));
			DynValue res = fact.Function.Call(5);

			Assert.AreEqual(DataType.Number, res.Type);
			Assert.AreEqual(120, res.Number);
		}


		[Test]
		[ExpectedException(typeof(ArgumentException))]
		public void BinDump_FactorialDumpFuncUpvalue()
		{
			string script = @"
				local x = 0

				function fact(n)
					if (n == x) then return 1; end
					return fact(n - 1) * n;
				end
			";

			DynValue fact = Script_LoadFunc(script, "fact");
			fact.Function.OwnerScript.Globals.Set("fact", fact);
			fact.Function.OwnerScript.Globals.Set("x", DynValue.NewNumber(0));
			DynValue res = fact.Function.Call(5);

			Assert.AreEqual(DataType.Number, res.Type);
			Assert.AreEqual(120, res.Number);
		}























		[Test]
		public void BinDump_FactorialClosure()
		{
			string script = @"
local x = 5;

function fact(n)
	if (n == x) then return 1; end
	return fact(n - 1) * n;
end

x = 0;

y = fact(5);

x = 3;

y = y + fact(5);

return y;
";

			DynValue res = Script_RunString(script);

			Assert.AreEqual(DataType.Number, res.Type);
			Assert.AreEqual(140, res.Number);
		}

		[Test]
		public void BinDump_ClosureOnParam()
		{
			string script = @"
				local function g (z)
				  local function f(a)
					return a + z;
				  end
				  return f;
				end

				return (g(3)(2));";

			DynValue res = Script_RunString(script);

			Assert.AreEqual(DataType.Number, res.Type);
			Assert.AreEqual(5, res.Number);
		}

		[Test]
		public void BinDump_NestedUpvalues()
		{
			string script = @"
	local y = y;

	local x = 0;
	local m = { };

	function m:a()
		self.t = {
			dojob = function() 
				if (x == 0) then return 1; else return 0; end
			end,
		};
	end

	m:a();

	return 10 * m.t.dojob();
								";

			DynValue res = Script_RunString(script);

			Assert.AreEqual(DataType.Number, res.Type);
			Assert.AreEqual(10, res.Number);
		}


		[Test]
		public void BinDump_NestedOutOfScopeUpvalues()
		{
			string script = @"

	function X()
		local y = y;

		local x = 0;
		local m = { };

		function m:a()
			self.t = {
				dojob = function() 
					if (x == 0) then return 1; else return 0; end
				end,
			};
		end

		return m;
	end

	Q = X();

	Q:a();

	return 10 * Q.t.dojob();
								";

			DynValue res = Script_RunString(script);

			Assert.AreEqual(DataType.Number, res.Type);
			Assert.AreEqual(10, res.Number);
		}


		[Test]
		public void Load_ChangeEnvWithDebugSetUpvalue()
		{
			List<Table> list = new List<Table>();

			string script = @"
				function print_env()
				  print(_ENV)
				end

				function sandbox()
				  print(_ENV) -- prints: 'table: 0x100100610'
				  -- need to keep access to a few globals:
				  _ENV = { print = print, print_env = print_env, debug = debug, load = load }
				  print(_ENV) -- prints: 'table: 0x100105140'
				  print_env() -- prints: 'table: 0x100105140'
				  local code1 = load('print(_ENV)')
				  code1()     -- prints: 'table: 0x100100610'
				  debug.setupvalue(code1, 0, _ENV) -- set our modified env
				  debug.setupvalue(code1, 1, _ENV) -- set our modified env
				  code1()     -- prints: 'table: 0x100105140'
				  local code2 = load('print(_ENV)', nil, nil, _ENV) -- pass 'env' arg
				  code2()     -- prints: 'table: 0x100105140'
				end

				sandbox()";

			Script S = new Script(CoreModules.Preset_Complete);

			S.Globals["print"] = (Action<Table>)(t => list.Add(t));

			S.DoString(script);

			Assert.AreEqual(6, list.Count);

			int[] eqs = new int[] { 0, 1, 1, 0, 1, 1 };

			for (int i = 0; i < 6; i++)
				Assert.AreEqual(list[eqs[i]], list[i]);
		}

		const string DivideSource = "return function(a, b)\n  if b == 0 then\n    error('division by zero')\n  end\n  return a / b\nend";

		// The same function dumped by MoonSharp before dumps carried source locations (format 0x151). It does not load any more.
		const string DivideDump0x151 = "HU1PT04jDRp/UQEBFAMAAAABYgABAQFhAQACBF9FTlb///8VFAEDCzxjaHVua18xOjE+ABYCAQIAARcCAQALAAUBAwAAAAAAAAAAJDMcEBQCAQ0CDwEEBAVlcnJvcgUBBAUQZGl2aXNpb24gYnkgemVybxgBBgACARQCARsQCwELACgaARoA";

		static DynValue DumpAndLoad(string source, string chunkName)
		{
			Script s1 = new Script();
			DynValue func = s1.DoString(source);

			using (MemoryStream ms = new MemoryStream())
			{
				s1.Dump(func, ms);
				ms.Seek(0, SeekOrigin.Begin);
				return new Script().LoadStream(ms, null, chunkName);
			}
		}

		// Servers compile once, dump, and load the bytecode into many scripts. Errors in that
		// bytecode must still point at the source line (upstream issue #348).
		[Test]
		public void BinDump_RuntimeErrorKeepsSourceLine()
		{
			DynValue divide = DumpAndLoad(DivideSource, "divide.lua");

			var ex = Assert.Throws<ScriptRuntimeException>(() => divide.Function.Call(1, 0));
			StringAssert.StartsWith("divide.lua:(3,", ex.DecoratedMessage);
			Assert.AreEqual(3, ex.CallStack[0].Location.FromLine);
		}

		[Test]
		public void BinDump_LoadedFunctionStillRuns()
		{
			DynValue divide = DumpAndLoad(DivideSource, "divide.lua");
			Assert.AreEqual(2.5, divide.Function.Call(5, 2).Number);
		}

		// A dump without locations, for size-sensitive assets, is the dump with locations without the
		// location table at its end and without the flag that names it.
		[Lua52]
		[Test]
		public void BinDump_WithoutLocationsLeavesOutTheLocationTable()
		{
			Script s1 = new Script();
			s1.Options.RegisterVm = false; // the bytes of the stack code
			DynValue func = s1.DoString(DivideSource);

			using (MemoryStream withLocations = new MemoryStream())
			using (MemoryStream without = new MemoryStream())
			{
				s1.Dump(func, withLocations);
				s1.Dump(func, without, false);

				byte[] w = withLocations.ToArray();
				byte[] wo = without.ToArray();

				// The version follows the 8-byte magic as a marker byte (0x7F) and a 16-bit value, and the flags follow it.
				Assert.AreEqual(0x172, (int)BitConverter.ToInt16(w, 9));
				Assert.AreEqual(0x172, (int)BitConverter.ToInt16(wo, 9));
				Assert.AreEqual(1, w[11], "source locations");
				Assert.AreEqual(0, wo[11]);
				Assert.Greater(w.Length, wo.Length);

				for (int i = 12; i < wo.Length; i++)
					Assert.AreEqual(w[i], wo[i], "byte " + i);

				Assert.AreEqual(2.5, WithoutRegisterCode().LoadStream(new MemoryStream(wo)).Function.Call(5, 2).Number);
			}
		}

		// DivideSource dumped in format 0x154 by 8a3cd0a, which held fused opcodes.
		const string DivideDump0x154 = "HU1PT04jDRp/VAEBFAMAAAABYgABAQFhAQACBF9FTlb///8VFAEDCzw9KGxvYWQpOjE+ABYCAQIAARcCAQA8BAMAAQMAAAAAAAAAAAA8AwEAAQMAAAAAAAAAAP88AgAAAP8zHBAUAgENAg8BBAQFZXJyb3IFAQQFEGRpdmlzaW9uIGJ5IHplcm8YAQYAAgEUAgEbEEEABP8AAUEAAv8AACgaARoABgEADwYBAQYBAAIOAQEBAQEGAQAJFAEBAQEGAQACAwEGAQACDAEBAQYBAAAD";

		// A dump belongs to the version of MoonSharp that wrote it. One of any other format is refused, whatever it
		// holds, with a message that says what to do: the dumps that older versions wrote, the dump of today under
		// each of their numbers, and a number that no version has yet.
		[Test]
		public void BinDump_RefusesTheDumpsOfOtherVersions()
		{
			const string message = "bad binary format (the chunk was made by another version of MoonSharp: make this bytecode again with this version)";

			foreach (string old in new[] { DivideDump0x151, DivideDump0x154 })
			{
				var ex = Assert.Throws<SyntaxErrorException>(() => new Script().LoadStream(new MemoryStream(Convert.FromBase64String(old))));
				Assert.AreEqual(message, ex.Message);
			}

			Script s = new Script();
			var stream = new MemoryStream();
			s.Dump(s.DoString(DivideSource), stream);
			byte[] dump = stream.ToArray();
			Assert.AreEqual(0x172, (int)BitConverter.ToInt16(dump, 9), "the version of today");
			Assert.AreEqual(2.5, new Script().LoadStream(new MemoryStream(dump)).Function.Call(5, 2).Number);

			for (int version = 0x151; version <= 0x173; version++)
			{
				if (version == 0x172)
					continue;

				dump[9] = (byte)version;
				var ex = Assert.Throws<SyntaxErrorException>(() => new Script().LoadStream(new MemoryStream(dump)), version.ToString("X"));
				Assert.AreEqual(message, ex.Message);
			}
		}

		// A game compiles a downloaded source once and keeps the dump. After an update of the game it must see, without an error, that the
		// dump is of no use any more.
		[Test]
		public void BinDump_AHostAsksWhetherADumpIsOfThisVersion()
		{
			Script s = new Script(CoreModules.Preset_Complete, LuaVersion.Lua55);
			var stream = new MemoryStream();
			s.Dump(s.LoadString("return 7"), stream);
			byte[] dump = stream.ToArray();

			stream.Position = 0;
			Assert.IsTrue(s.CanLoadDump(stream));
			Assert.AreEqual(0, stream.Position);
			Assert.AreEqual(7, s.LoadStream(stream).Function.Call().Number);
			Assert.IsFalse(new Script(CoreModules.Preset_Complete, LuaVersion.Lua52).CanLoadDump(new MemoryStream(dump)), "of Lua 5.5");

			// Another release with the same format
			int version = 12;
			while (System.Text.Encoding.ASCII.GetString(dump, version, Script.VERSION.Length) != Script.VERSION)
				version++;

			byte[] other = (byte[])dump.Clone();
			other[version]++;
			Assert.IsFalse(s.CanLoadDump(new MemoryStream(other)));
			var ex = Assert.Throws<SyntaxErrorException>(() => s.LoadStream(new MemoryStream(other)));
			Assert.AreEqual("bad binary format (the chunk was made by another version of MoonSharp: make this bytecode again with this version)", ex.Message);

			for (int length = 0; length < version + Script.VERSION.Length; length++)
				Assert.IsFalse(s.CanLoadDump(new MemoryStream(dump, 0, length)), "cut at " + length);

			Assert.IsFalse(s.CanLoadDump(new MemoryStream(System.Text.Encoding.UTF8.GetBytes("return 'a source is no dump'"))));
		}

		// A dump holds instructions as numbers. Whoever adds, removes or moves one has to change the number of the format too
		// (DUMP_CHUNK_VERSION), and then the line here. Trap is the last of each list and never in a dump: it came without a
		// new number.
		[Test]
		public void BinDump_TheFormatHasANewNumberWhenTheInstructionsChange()
		{
			AssertFormat("OpCode", "370 B8C0E2D7");
			AssertFormat("ROp", "370 CB0A0E65");
		}

		private static void AssertFormat(string type, string expected)
		{
			System.Type processor = typeof(Script).Assembly.GetType("MoonSharp.Interpreter.Execution.VM.Processor");
			const string constant = "DUMP_CHUNK_VERSION";
			System.Reflection.FieldInfo field = processor.GetField(constant, System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);

			// Nothing reads a constant at run time, so Unity's linker removes it at the level High.
			if (field == null && Script.GlobalOptions.Platform.IsRunningOnAOT())
				Assert.Ignore("the constant is stripped");

			object format = field.GetRawConstantValue();
			uint hash = 2166136261;

			foreach (char c in string.Join(",", Enum.GetNames(typeof(Script).Assembly.GetType("MoonSharp.Interpreter.Execution.VM." + type))))
				hash = unchecked((hash ^ c) * 16777619);

			Assert.AreEqual(expected, format + " " + hash.ToString("X8"), "change " + constant + ", then this");
		}

		// The byte after the version says what the dump holds. A flag that this version does not know is refused. Register code
		// runs in every Script; stack code only in one that has it, and the other says what to do.
		[Test]
		public void BinDump_TheFlagsSayWhatADumpHolds()
		{
			Script s = WithoutRegisterCode();
			var stream = new MemoryStream();
			s.Dump(s.DoString(DivideSource), stream);
			byte[] dump = stream.ToArray();
			Assert.AreEqual(1, dump[11], "source locations and nothing else");

			foreach (byte unknown in new byte[] { 0x11, 0x21, 0x41, 0x81 })
			{
				byte[] changed = (byte[])dump.Clone();
				changed[11] = unknown;
				var ex = Assert.Throws<SyntaxErrorException>(() => WithoutRegisterCode().LoadStream(new MemoryStream(changed)));
				Assert.AreEqual("bad binary format (Invalid flags)", ex.Message);
			}

			Script registers = new Script(CoreModules.Preset_Complete, LuaVersion.Lua52);
			registers.Options.RegisterVm = true;
			var refused = Assert.Throws<SyntaxErrorException>(() => registers.LoadStream(new MemoryStream(dump)));
			Assert.AreEqual("bad binary format (the chunk has no register code: make this bytecode again with this version)", refused.Message);
			Assert.IsFalse(registers.CanLoadDump(new MemoryStream(dump)));
			Assert.IsTrue(s.CanLoadDump(new MemoryStream(dump)));

			foreach (bool locations in new[] { true, false })
			{
				stream = new MemoryStream();
				registers.Dump(registers.DoString(DivideSource), stream, locations);
				byte[] code = stream.ToArray();
				Assert.AreEqual(locations ? 9 : 8, code[11], "register code");

				foreach (Script loader in new[] { registers, s })
				{
					Assert.IsTrue(loader.CanLoadDump(new MemoryStream(code)));
					Assert.AreEqual(2.5, loader.LoadStream(new MemoryStream(code)).Function.Call(5, 2).Number);
				}

				// The one for the other.
				code[11] ^= 8;
				StringAssert.StartsWith("bad binary format (", Assert.Throws<SyntaxErrorException>(() => s.LoadStream(new MemoryStream(code))).Message);
			}

			dump[11] |= 8;
			StringAssert.StartsWith("bad binary format (", Assert.Throws<SyntaxErrorException>(() => registers.LoadStream(new MemoryStream(dump))).Message);
		}

		private static Script WithoutRegisterCode()
		{
			Script s = new Script(CoreModules.Preset_Complete, LuaVersion.Lua52);
			s.Options.RegisterVm = false;
			return s;
		}

		[Test]
		public void BinDump_DamagedJumpsEndTheLoadAndLeaveTheScriptUsable()
		{
			// Fusing follows the jumps of a dump. One that goes back to itself or out of the code must end with
			// an error or a chunk, and what the script loads next must not run what is left of it.
			Script s = WithoutRegisterCode();
			var stream = new MemoryStream();
			s.Dump(s.LoadString("local a, b, c = 1, 2 while a and b or c do if not (a and b) then goto out end a = nil end ::out:: return a"), stream);
			byte[] dump = stream.ToArray();
			int refused = 0, loaded = 0;

			for (int p = 0; p + 4 <= dump.Length; p++)
			{
				byte original = dump[p];

				// The low byte of a small number: an operand or a length.
				if (original > 60 || dump[p + 1] != 0 || dump[p + 2] != 0 || dump[p + 3] != 0)
					continue;

				for (int v = 0; v <= 60; v++)
				{
					dump[p] = (byte)v;

					try
					{
						s.LoadStream(new MemoryStream(dump));
						loaded++;
					}
					catch (SyntaxErrorException)
					{
						refused++;
					}
				}

				// A negative number.
				dump[p] = dump[p + 1] = dump[p + 2] = dump[p + 3] = 255;
				Exception ignored = null;

				try { s.LoadStream(new MemoryStream(dump)); }
				catch (SyntaxErrorException ex) { ignored = ex; refused++; }

				dump[p] = original;
				dump[p + 1] = dump[p + 2] = dump[p + 3] = 0;
				Assert.AreEqual(3, s.DoString("local t = { 1, 2 } return t[1] + t[2]").Number, "after damage at " + p + " " + ignored);
			}

			Assert.Greater(refused, 100);
			Assert.Greater(loaded, 100);
		}

		// Gives every file name the same dump.
		sealed class DumpLoader : Loaders.ScriptLoaderBase
		{
			readonly string m_Dump;

			public DumpLoader(string dump) { m_Dump = dump; ModulePaths = new[] { "?" }; }
			public override object LoadFile(string file, Table globalContext) { return m_Dump; }
			public override bool ScriptFileExists(string name) { return true; }
		}

		// MoonSharp does not check the code of a dump, so one that a script builds or changes can end the process.
		// A new Script takes a dump from where the host keeps its files, and never from a text: the text can be a player's.
		[Test]
		public void BinDump_ATextIsNoBytecodeByDefault()
		{
			Script s = new Script();
			DynValue r = s.DoString("local d = string.dump(function() return 7 end) local f, m = load(d) return d, f == nil, m");
			Assert.IsTrue(r.Tuple[1].Boolean);
			StringAssert.Contains("attempt to load a binary chunk (mode is 't')", r.Tuple[2].String);

			string text = r.Tuple[0].String;
			StringAssert.Contains("attempt to load a binary chunk", Assert.Throws<SyntaxErrorException>(() => s.DoString(text)).Message);
			StringAssert.Contains("attempt to load a binary chunk", Assert.Throws<SyntaxErrorException>(() => Script.RunString(text)).Message);
			Assert.AreEqual(7, s.DoStream(new MemoryStream(System.Text.Encoding.UTF8.GetBytes(text))).Number);

			MemoryStream bytes = new MemoryStream();
			s.Dump(s.LoadString("return 8"), bytes);
			Assert.AreEqual(8, new Script().DoStream(new MemoryStream(bytes.ToArray())).Number);
		}

		[Lua52]
		[Test]
		public void BinDump_HostCanRefuseTheDumpsOfScripts()
		{
			string dump = new Script().DoString("return string.dump(load('return 7'))").String;
			string code = @"
				local dump = ...
				local out = {}
				local function try(name, f, ...)
					local r = { pcall(f, ...) }
					if r[1] and type(r[2]) == 'function' then r[2] = r[2]() end
					out[#out + 1] = name .. ' ' .. tostring(r[2] or r[3]):gsub('^.-:%(.-%): ', '')
				end
				try('load', load, dump)
				try('reader', load, (function() local n = 0 return function() n = n + 1 return dump:sub(n, n) end end)())
				try('mode', load, dump, 'x', 'b')
				try('loadstring', loadstring, dump)
				try('loadsafe', loadsafe, dump)
				try('loadfile', loadfile, 'f')
				try('loadfilesafe', loadfilesafe, 'f')
				try('dofile', dofile, 'f')
				try('require', require, 'f')
				try('text', load, 'return 8')
				return table.concat(out, '; ')";

			const string Refused = " attempt to load a binary chunk (mode is 't'); ";
			const string Loads = " 7; ";

			foreach (BinaryChunks option in new[] { BinaryChunks.Allowed, BinaryChunks.FromScriptLoader, BinaryChunks.Refused })
			{
				Script s = new Script();
				Assert.AreEqual(BinaryChunks.FromScriptLoader, s.Options.BinaryChunks);
				s.Options.BinaryChunks = option;
				s.Options.ScriptLoader = new DumpLoader(dump);

				string load = option == BinaryChunks.Allowed ? Loads : Refused;
				string file = option == BinaryChunks.Refused ? Refused : Loads;
				string mode = option == BinaryChunks.Allowed ? Loads : " attempt to load a binary chunk (mode is ''); ";
				// require names the module that does not load, as Lua does.
				string module = option == BinaryChunks.Refused ? " error loading module 'f' from file 'f':\n\t" + Refused.TrimStart() : Loads;

				Assert.AreEqual("load" + load + "reader" + load + "mode" + mode + "loadstring" + load + "loadsafe" + load
					+ "loadfile" + file + "loadfilesafe" + file + "dofile" + file + "require" + module + "text 8",
					s.Call(s.LoadString(code), dump).String);

				// The host's own streams and files load dumps too, but for Refused.
				byte[] bytes = Convert.FromBase64String(dump.Substring("MoonSharp_dump_b64::".Length));
				byte[] text = System.Text.Encoding.ASCII.GetBytes(dump);
				var ways = new Dictionary<string, Func<DynValue>>
				{
					{ "LoadStream", () => s.Call(s.LoadStream(new MemoryStream(bytes))) },
					{ "LoadStream, text", () => s.Call(s.LoadStream(new MemoryStream(text))) },
					{ "DoStream", () => s.DoStream(new MemoryStream(bytes)) },
					{ "CheckStream", () => { s.CheckStream(new MemoryStream(bytes)); return DynValue.NewNumber(7); } },
					{ "LoadFile", () => s.Call(s.LoadFile("f")) },
					{ "DoFile", () => s.DoFile("f") },
					{ "RequireModule", () => s.Call(s.RequireModule("f")) },
				};

				foreach (var way in ways)
				{
					if (option != BinaryChunks.Refused)
					{
						Assert.AreEqual(7, way.Value().Number, way.Key + " with " + option);
						continue;
					}

					var e = Assert.Throws<SyntaxErrorException>(() => way.Value(), way.Key);
					Assert.AreEqual("attempt to load a binary chunk (ScriptOptions.BinaryChunks is Refused)", e.Message, way.Key);
				}

				Assert.AreEqual(9, s.DoStream(new MemoryStream(System.Text.Encoding.ASCII.GetBytes("return 9"))).Number, "source");
			}
		}

		// A text that the host gives to DoString can be a player's: it is source, never bytecode, unless the host
		// allows the dumps of scripts too.
		[Test]
		public void BinDump_ATextFromTheHostIsADumpOnlyWhereDumpsAreAllowed()
		{
			string dump = new Script().DoString("return string.dump(load('return 7'))").String;
			const string Refused = "attempt to load a binary chunk (mode is 't')";

			foreach (BinaryChunks option in new[] { BinaryChunks.Allowed, BinaryChunks.FromScriptLoader, BinaryChunks.Refused })
			{
				Script s = new Script();
				s.Options.BinaryChunks = option;

				var ways = new Dictionary<string, Func<DynValue>>
				{
					{ "LoadString", () => s.Call(s.LoadString(dump)) },
					{ "DoString", () => s.DoString(dump) },
#if !UNITY_5_3_OR_NEWER // the Unity package has no AsyncExtensions
					{ "LoadStringAsync", () => s.Call(s.LoadStringAsync(dump).GetAwaiter().GetResult()) },
					{ "DoStringAsync", () => s.DoStringAsync(dump).GetAwaiter().GetResult() },
#endif
				};

				foreach (var way in ways)
				{
					if (option == BinaryChunks.Allowed)
					{
						Assert.AreEqual(7, way.Value().Number, way.Key);
					}
					else
					{
						var e = Assert.Throws<SyntaxErrorException>(() => way.Value(), way.Key + " with " + option);
						StringAssert.Contains(Refused, e.Message);
					}
				}

				// Source is source under every value. A text that starts as a dump is one, whatever its base64 holds:
				// source in that wrapping is no dump, and no text either.
				Assert.AreEqual(8, s.DoString("return 8").Number);
				var wrapped = Assert.Throws<SyntaxErrorException>(() => s.DoString("MoonSharp_dump_b64::" + Convert.ToBase64String(System.Text.Encoding.ASCII.GetBytes("return 9"))));
				StringAssert.Contains(option == BinaryChunks.Allowed ? "bad binary format (Not a MoonSharp chunk)" : Refused, wrapped.Message);
			}
		}

		static Script WithStackCode(bool stackCode = true)
		{
			Script s = new Script();
			s.Options.RegisterVm = !stackCode;
			return s;
		}

		static byte[] DumpOf(string source, bool locations = true, bool stackCode = true)
		{
			Script s = WithStackCode(stackCode);
			var stream = new MemoryStream();
			s.Dump(s.LoadString(source), stream, locations);
			return stream.ToArray();
		}

		static string LoadError(Script s, byte[] dump, int position, byte value)
		{
			byte[] damaged = (byte[])dump.Clone();
			damaged[position] = value;

			try
			{
				s.LoadStream(new MemoryStream(damaged));
				return "loaded";
			}
			catch (SyntaxErrorException ex)
			{
				return ex.Message;
			}
		}

		// The only position where two dumps of the same length differ.
		static int Difference(byte[] a, byte[] b)
		{
			Assert.AreEqual(a.Length, b.Length);
			return Enumerable.Range(0, a.Length).Single(i => a[i] != b[i]);
		}

		// The reader checks everything that the VM later uses without looking: a dump built for the purpose must not
		// get in with a null or a wrong value there. Each check has its own damage, as another one can hide it.
		[Test]
		public void BinDump_EachCheckOfTheReaderRefusesItsDamage()
		{
			Script s = WithStackCode();

			// The number of the local that is read, counted from the start of the symbol table.
			byte[] dump = DumpOf("local a, b = 1, 2 return a", false);
			int symbol = Difference(dump, DumpOf("local a, b = 1, 2 return b", false));
			Assert.AreEqual("loaded", LoadError(s, dump, symbol, dump[symbol]));

			foreach (byte index in new byte[] { 40, 100, 0x7D })
				Assert.AreEqual("bad binary format (the chunk is damaged)", LoadError(s, dump, symbol, index), "symbol " + index);

			// A constant: its type, then the number of its string and, the first time, the string.
			dump = DumpOf("return 'qqq'", false);
			int text = Enumerable.Range(0, dump.Length - 3).Single(i => dump[i] == 3 && dump[i + 1] == 'q' && dump[i + 2] == 'q' && dump[i + 3] == 'q');
			Assert.AreEqual((byte)DataType.String, dump[text - 2]);

			foreach (DataType type in new[] { DataType.Function, DataType.ClrFunction, DataType.UserData, DataType.Thread, (DataType)99 })
				Assert.AreEqual("bad binary format (Unsupported type in chunk dump : " + type + ")", LoadError(s, dump, text - 2, (byte)type));

			Assert.AreEqual("bad binary format (string map failure)", LoadError(s, dump, text - 1, 90));

			// The location of the first instruction follows the last instruction.
			int locations = dump.Length;
			dump = DumpOf("return 'qqq'");

			foreach (byte marker in new byte[] { 20, 29, 0xF4 }) // more instructions have it than there are
				Assert.AreEqual("bad binary format (Invalid source location in dump)", LoadError(s, dump, locations, marker), "marker " + marker);
		}

		// Mono, IL2CPP and .NET have other texts for the exceptions of their readers: a refusal has the library's own.
		[TestCase(true)]
		[TestCase(false)]
		public void BinDump_ADumpThatIsCutSaysSo(bool registers)
		{
			Script s = new Script();
			s.Options.RegisterVm = registers;
			var stream = new MemoryStream();
			s.Dump(s.LoadString("local a, t = 1, { x = 'text' } return function(b) return a + b + t.x end"), stream);
			byte[] dump = stream.ToArray();
			var refusals = new HashSet<string>();

			for (int length = 8; length < dump.Length; length++)
				refusals.Add(Assert.Throws<SyntaxErrorException>(() => s.LoadStream(new MemoryStream(dump, 0, length)), length + " bytes").Message);

			refusals.ExceptWith(new[] { "bad binary format (the chunk ends too early)", "bad binary format (Invalid register code)",
				"bad binary format (Invalid instruction count)", "bad binary format (Invalid symbol count)" });
			Assert.AreEqual("", string.Join("\n", refusals.ToArray()));
			Assert.AreEqual("bad binary format (the chunk ends too early)",
				Assert.Throws<SyntaxErrorException>(() => s.LoadStream(new MemoryStream(dump, 0, dump.Length - 1))).Message);

			// The length of the first string, in more bytes than a number has.
			int name = Enumerable.Range(0, dump.Length).First(i => dump[i] == 4 && dump[i + 1] == '_' && dump[i + 2] == 'E');
			dump = dump.Take(name).Concat(Enumerable.Repeat((byte)255, 6)).Concat(dump.Skip(name + 1)).ToArray();
			Assert.AreEqual("bad binary format (the chunk is damaged)", Assert.Throws<SyntaxErrorException>(() => s.LoadStream(new MemoryStream(dump))).Message);
			Assert.AreEqual("bad binary format (the chunk is damaged)", Assert.Throws<SyntaxErrorException>(() => s.AllowingDumps().LoadString("MoonSharp_dump_b64::!!")).Message);
		}

		// A dump with a wrong number of instructions loaded, and then the call or Script.Dump raised IndexOutOfRangeException.
		[Test]
		public void BinDump_AWrongInstructionCountIsRefused()
		{
			Script s = WithStackCode();

			foreach (bool locations in new[] { true, false })
			{
				byte[] dump = DumpOf("local a = 1 return a", locations);
				// After the mark (8 bytes), the format (3), the flags, the version of the library and hasUpvalues.
				int count = Enumerable.Range(12 + Script.VERSION.Length + 1, 6).First(i => LoadError(s, dump, i, (byte)(dump[i] - 1)) == "bad binary format (Invalid instruction count)");
				Assert.AreEqual("loaded", LoadError(s, dump, count, dump[count]));

				foreach (sbyte wrong in new sbyte[] { 0, 1, (sbyte)(dump[count] - 2), (sbyte)(dump[count] - 1), -1, -100 })
					Assert.AreEqual("bad binary format (Invalid instruction count)", LoadError(s, dump, count, (byte)wrong), "count " + wrong);

				StringAssert.StartsWith("bad binary format (", LoadError(s, dump, count, (byte)(dump[count] + 1)));

				// What follows a dump in its stream is not part of it.
				var stream = new MemoryStream(dump.Concat(dump).ToArray());
				Assert.AreEqual(1, s.Call(s.LoadStream(stream)).Number);
				Assert.AreEqual(dump.Length, stream.Position);
				Assert.AreEqual(1, s.Call(s.LoadStream(stream)).Number);
			}
		}

		sealed class ForwardStream : MemoryStream
		{
			public ForwardStream(byte[] bytes) : base(bytes) { }
			public override bool CanSeek { get { return false; } }
			public override long Length { get { throw new NotSupportedException(); } }
			public override long Position { get { throw new NotSupportedException(); } set { throw new NotSupportedException(); } }
			public override long Seek(long offset, SeekOrigin origin) { throw new NotSupportedException(); }
		}

		[Test]
		public void LoadStream_AStreamThatCannotSeek()
		{
			Script s = WithStackCode();
			Assert.AreEqual(1, s.Call(s.LoadStream(new ForwardStream(DumpOf("return 1")))).Number);
			Assert.AreEqual(1, s.Call(s.LoadStream(new ForwardStream(DumpOf("return 1", stackCode: false)))).Number);
			Assert.AreEqual(2, s.Call(s.LoadStream(new ForwardStream(System.Text.Encoding.UTF8.GetBytes("return 2")))).Number);
			Assert.AreEqual(DataType.Void, s.Call(s.LoadStream(new ForwardStream(new byte[0]))).Type);
		}

		// A script that loads damaged dumps in a loop must not fill the memory with the code read before the damage.
		[Test]
		public void BinDump_ADamagedDumpLeavesNoCode()
		{
			foreach (bool stackCode in new[] { true, false })
			{
				Script s = WithStackCode(stackCode);
				byte[] dump = DumpOf("local t = {} " + string.Concat(Enumerable.Repeat("t.x = 1 ", 1000)), false, stackCode);
				byte[] cut = dump.Take(dump.Length - 1).ToArray();
				Assert.IsTrue(s.CanLoadDump(new MemoryStream(cut)), "the start is not what is wrong");
				Assert.Throws<SyntaxErrorException>(() => s.LoadStream(new MemoryStream(cut)));
				long before = s.MeasureMemory();

				for (int i = 0; i < 20; i++)
					Assert.Throws<SyntaxErrorException>(() => s.LoadStream(new MemoryStream(cut)));

				Assert.Less(s.MeasureMemory() - before, 20 * 1000);
			}
		}

		// Bytecode is no slower way to run a script: it gets the fused instructions that its source would.
		[Test]
		public void BinDump_RunsAsManyInstructionsAsItsSource()
		{
			const string source = "local t = { x = 1 } local s = 0 for i = 1, 20000 do s = s + t.x if s > i then break end t.x = 1 end return s";
			var counts = new List<long>();

			foreach (bool dumped in new[] { false, true })
			{
				Script s = WithStackCode();
				long last = 0;
				s.Options.InterruptHandler = n => { last = n; return false; };
				DynValue chunk = dumped ? s.LoadStream(new MemoryStream(DumpOf(source))) : s.LoadString(source);
				Assert.AreEqual(20000, s.Call(chunk).Number);
				counts.Add(last);
			}

			Assert.Greater(counts[0], 0);
			Assert.AreEqual(counts[0], counts[1]);
		}

		// A damaged dump is refused, or runs and fails as a script fails; either way the Script must run the next
		// program. Before dumps were checked, a failed call left the stack count where the damaged code had moved it.
		[Test]
		public void BinaryDump_AScriptStaysUsableAfterADamagedChunk()
		{
			string[] programs =
			{
				"local a = {x = {y = {z = 1}}} a.x.y.z = a.x.y.z + 1 local s = '' for k, v in pairs({10, 20, 30}) do s = s .. k .. '=' .. v end return s .. a.x.y.z",
				"local function f(...) local a, b = ... return select('#', ...), a, b, ... end local t = {f(1, 2, 3)} return #t, table.concat(t, ','), ('abc'):upper()",
			};

			int ran = 0, failed = 0;

			foreach (string program in programs)
			{
				byte[] dump;

				using (MemoryStream ms = new MemoryStream())
				{
					Script compiler = new Script(CoreModules.Preset_Complete);
					compiler.Dump(compiler.LoadString(program), ms);
					dump = ms.ToArray();
				}

				for (int position = 13; position < dump.Length; position++)
				{
					foreach (byte change in new byte[] { 0x80, 0x18, 0xD7 })
					{
						byte[] damaged = (byte[])dump.Clone();
						damaged[position] ^= change;

						Script script = new Script(CoreModules.Preset_Complete);
						script.Options.InterruptHandler = executed => executed > 20000;

						try
						{
							script.Call(script.LoadStream(new MemoryStream(damaged)));
							ran++;
						}
						catch (Exception)
						{
							failed++;
						}

						script.Options.InterruptHandler = null;

						Assert.AreEqual(15.0, script.DoString("local t = {} for i = 1, 10 do t[i] = i end return #t + (function(a) return a end)(5)").Number,
							"after byte " + position + " xor " + change);
					}
				}
			}

			Assert.Greater(ran, 100);
			Assert.Greater(failed, 100);
		}

		// A dump stores strings as UTF-8, which cannot hold half of a surrogate pair: "a\u{D800}b" came back as
		// "a\u{FFFD}b", and two keys that differed only there became one. Such a function is refused instead.
		[Test]
		public void BinaryDump_RefusesAStringItCannotStore()
		{
			Script script = new Script(CoreModules.Preset_Complete).AllowingDumps();

			DynValue r = script.DoString(@"
				local function lone() return 'a\u{D800}b' end
				local function keys() return { ['k\u{DC00}'] = 1, ['k\u{DC01}'] = 2 } end
				local function pair() return '\u{1F44B}' .. '\u{D83D}\u{DC4B}' end
				local ok1, m1 = pcall(string.dump, lone)
				local ok2, m2 = pcall(string.dump, keys)
				return ok1, m1, ok2, m2, load(string.dump(pair))() == pair()");

			Assert.AreEqual(false, r.Tuple[0].Boolean);
			StringAssert.Contains("unable to dump a string with an unpaired surrogate (U+D800)", r.Tuple[1].String);
			Assert.AreEqual(false, r.Tuple[2].Boolean);
			StringAssert.Contains("unpaired surrogate (U+DC0", r.Tuple[3].String);
			Assert.AreEqual(true, r.Tuple[4].Boolean);

			Assert.Throws<ArgumentException>(() => script.Dump(script.LoadString("return '\\u{DFFF}'"), new MemoryStream()));
		}

		// Gives at most a few bytes for each read, as a network or a compressed file can.
		class SlowStream : MemoryStream
		{
			readonly int m_Most;

			public SlowStream(byte[] bytes, int most) : base(bytes) { m_Most = most; }

			public override int Read(byte[] buffer, int offset, int count)
			{
				return base.Read(buffer, offset, Math.Min(count, m_Most));
			}
		}

		// The reader takes 4096 bytes at once. Texts of every length around that lie across two of them and more, and the
		// stream is where the dump ends after each load.
		[Test]
		public void BinDump_ManyDumpsInOneStream()
		{
			string[] texts = Array.ConvertAll(new[] { 0, 1, 127, 128, 1300, 1365, 1366, 2000, 4095, 4096, 4097, 9000, 70000 },
				length => string.Concat(System.Linq.Enumerable.Repeat("\u20ac", length)) + length);

			foreach (int most in new[] { 1, 7, 4095, 4096, int.MaxValue })
			foreach (bool registers in new[] { false, true })
			{
				Script compiler = new Script(CoreModules.None);
				compiler.Options.RegisterVm = true;
				MemoryStream all = new MemoryStream();
				List<long> ends = new List<long>();

				foreach (string text in texts)
				{
					MemoryStream one = new MemoryStream();
					compiler.Dump(compiler.LoadString("local a = 12345.5 return '" + text + "', a, -70000, 1e300"), one);
					one.WriteTo(all);
					ends.Add(all.Length);
				}

				all.WriteByte(42);
				Script script = new Script(CoreModules.None);
				script.Options.RegisterVm = registers;
				SlowStream stream = new SlowStream(all.ToArray(), most);

				for (int i = 0; i < texts.Length; i++)
				{
					DynValue[] r = script.Call(script.LoadStream(stream)).Tuple;
					Assert.AreEqual(texts[i], r[0].String);
					Assert.AreEqual(12345.5, r[1].Number);
					Assert.AreEqual(-70000, r[2].Number);
					Assert.AreEqual(1e300, r[3].Number);
					Assert.AreEqual(ends[i], stream.Position);
				}

				Assert.AreEqual(42, stream.ReadByte());
			}
		}
	}
}
