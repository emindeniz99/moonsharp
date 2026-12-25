using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using MoonSharp.Interpreter.IO;
using NUnit.Framework;

namespace MoonSharp.Interpreter.Tests.EndToEnd
{
	// A dump is checked when it is loaded (docs/research/2026-12-24-checked-bytecode.md): code that the compiler
	// could not have written is refused before any of it runs. Each dump here is one of the compiler with one
	// change by somebody who knows the format; before the check each of them loaded. Every Script names its version.
	[TestFixture]
	public partial class CheckedBytecodeTests
	{
		// A dump as its parts, so that one field changes and the rest stays well formed.
		class Symbol { public byte Type; public int Index; public string Name; public int Env; }

		class Ins
		{
			public byte Op;
			public int N1, N2, N3;
			public string Name = "";
			public bool HasValue;
			public byte ValueType;
			public object Value;
			public int Symbol = -1;
			public int[] Symbols = new int[0];

			public Ins Copy(Action<Ins> set = null)
			{
				Ins copy = (Ins)MemberwiseClone();

				if (set != null)
					set(copy);

				return copy;
			}

			public Ins Clone() { Ins c = (Ins)MemberwiseClone(); c.Symbols = (int[])Symbols.Clone(); return c; }
		}

		class Dump
		{
			const int SYMBOL = 1, SYMBOLS = 2, NAME = 4, VALUE = 8, NUM = 0x10, NUM2 = 0x20, NUM3 = 0x40;
			const byte INTEGER = 0xFF;

			static readonly Type s_OpCode = typeof(Script).Assembly.GetType("MoonSharp.Interpreter.Execution.VM.OpCode");
			static readonly MethodInfo s_Usage = typeof(Script).Assembly.GetType("MoonSharp.Interpreter.Execution.InstructionFieldUsage_Extensions")
				.GetMethod("GetFieldUsage", BindingFlags.Static | BindingFlags.NonPublic);

			public int Version, Length;
			public byte Flags;
			public bool HasUpvalues;
			public List<Symbol> Symbols = new List<Symbol>();
			public List<Ins> Code = new List<Ins>();
			byte[] m_Locations;

			// The register code of the functions, of a dump without source locations (CheckedRegisterCodeTests.cs).
			public RegisterBlock Block;

			public static Dump WithRegisterCode(string source, LuaVersion version, bool luau)
			{
				MemoryStream ms = new MemoryStream();
				Script script = new Script(CoreModules.Preset_Complete, version);
				script.Options.RegisterVm = true;

				if (luau)
					script.Options.LuauFeatures = LuauFeatures.All;

				script.Dump(script.LoadString(source), ms, false);
				ms.Position = 0;
				return new Dump(ms);
			}

			public static byte Op(string name) { return (byte)Enum.Parse(s_OpCode, name); }

			// The fields of an instruction in a dump; none for one that no dump holds.
			static int Usage(byte op)
			{
				try { return (int)s_Usage.Invoke(null, new object[] { Enum.ToObject(s_OpCode, op) }); }
				catch (TargetInvocationException) { return 0; }
			}

			public Dump(string source, LuaVersion version = LuaVersion.Lua52)
				: this(Compile(source, version))
			{
			}

			static MemoryStream Compile(string source, LuaVersion version)
			{
				MemoryStream ms = new MemoryStream();
				Script script = new Script(CoreModules.Preset_Complete, version);
				script.Options.RegisterVm = false; // the model has the stack code only
				script.Dump(script.LoadString(source), ms);
				ms.Position = 0;
				return ms;
			}

			public static Dump Read(byte[] dump) { return new Dump(new MemoryStream(dump)); }

			Dump(MemoryStream ms)
			{

				BinDumpBinaryReader br = new BinDumpBinaryReader(ms, Encoding.UTF8);
				br.ReadUInt64();
				Version = br.ReadInt32();
				Flags = br.ReadByte();
				br.ReadBytes(Script.VERSION.Length + 1);
				HasUpvalues = br.ReadBoolean();
				Length = br.ReadInt32();
				int symbols = br.ReadInt32();

				for (int i = 0; i < symbols; i++)
					Symbols.Add(new Symbol { Type = br.ReadByte(), Index = br.ReadInt32(), Name = br.ReadString() });

				for (int i = 0; i < symbols; i++)
					Symbols[i].Env = br.ReadInt32();

				for (int i = 0; i <= Length; i++)
				{
					Ins x = new Ins { Op = br.ReadByte() };
					int u = Usage(x.Op);

					if ((u & NUM) != 0) x.N1 = br.ReadInt32();
					if ((u & NUM2) != 0) x.N2 = br.ReadInt32();
					if ((u & NUM3) != 0) x.N3 = br.ReadInt32();
					if ((u & NAME) != 0) x.Name = br.ReadString();

					if ((u & VALUE) != 0 && (x.HasValue = br.ReadBoolean()))
					{
						x.ValueType = br.ReadByte();

						if (x.ValueType == INTEGER) x.Value = br.ReadInt64();
						else if (x.ValueType == (byte)DataType.Boolean) x.Value = br.ReadBoolean();
						else if (x.ValueType == (byte)DataType.Number) x.Value = br.ReadDouble();
						else if (x.ValueType == (byte)DataType.String) x.Value = br.ReadString();
					}

					if ((u & SYMBOL) != 0) x.Symbol = br.ReadInt32();

					if ((u & SYMBOLS) != 0)
					{
						x.Symbols = new int[br.ReadInt32()];

						for (int k = 0; k < x.Symbols.Length; k++)
							x.Symbols[k] = br.ReadInt32();
					}

					Code.Add(x);
				}

				if ((Flags & 9) == 8)
					Block = RegisterBlock.Read(br);

				m_Locations = br.ReadBytes((int)(ms.Length - ms.Position));
			}

			public byte[] Write()
			{
				MemoryStream ms = new MemoryStream();
				BinDumpBinaryWriter bw = new BinDumpBinaryWriter(ms, Encoding.UTF8);
				bw.Write(0x1A0D234E4F4F4D1DUL);
				bw.Write(Version);
				bw.Write(Flags);
				bw.Write(Encoding.ASCII.GetBytes(Script.VERSION + "\0"));
				bw.Write(HasUpvalues);
				bw.Write(Length);
				bw.Write(Symbols.Count);

				foreach (Symbol s in Symbols) { bw.Write(s.Type); bw.Write(s.Index); bw.Write(s.Name); }
				foreach (Symbol s in Symbols) bw.Write(s.Env);

				foreach (Ins x in Code)
				{
					int u = Usage(x.Op);
					bw.Write(x.Op);

					if ((u & NUM) != 0) bw.Write(x.N1);
					if ((u & NUM2) != 0) bw.Write(x.N2);
					if ((u & NUM3) != 0) bw.Write(x.N3);
					if ((u & NAME) != 0) bw.Write(x.Name);

					if ((u & VALUE) != 0)
					{
						bw.Write(x.HasValue);

						if (x.HasValue)
						{
							bw.Write(x.ValueType);

							if (x.ValueType == INTEGER) bw.Write((long)x.Value);
							else if (x.ValueType == (byte)DataType.Boolean) bw.Write((bool)x.Value);
							else if (x.ValueType == (byte)DataType.Number) bw.Write((double)x.Value);
							else if (x.ValueType == (byte)DataType.String) bw.Write((string)x.Value);
						}
					}

					if ((u & SYMBOL) != 0) bw.Write(x.Symbol);

					if ((u & SYMBOLS) != 0)
					{
						bw.Write(x.Symbols.Length);

						foreach (int k in x.Symbols)
							bw.Write(k);
					}
				}

				bw.Write(m_Locations);

				if (Block != null)
					Block.Write(bw);

				bw.Flush();
				return ms.ToArray();
			}

			// The n-th instruction with this opcode.
			public int At(string op, int n = 0)
			{
				byte code = Op(op);

				for (int i = 0; i < Code.Count; i++)
					if (Code[i].Op == code && n-- == 0)
						return i;

				throw new InvalidOperationException("the program has no " + op + " for this test");
			}

			public Ins First(string op, int n = 0) { return Code[At(op, n)]; }

			public int SymbolNamed(string name) { return Symbols.FindIndex(s => s.Name == name); }

			public int AddSymbol(SymbolRefType type, int index, string name)
			{
				Symbols.Add(new Symbol { Type = (byte)type, Index = index, Name = name, Env = -1 });
				return Symbols.Count - 1;
			}

			// New instructions before the one at an address, in code without jumps over that place. The functions
			// around it grow; no table of locations fits any more.
			public void Insert(int at, params Ins[] added)
			{
				for (int i = 0; i < Code.Count; i++)
				{
					Ins x = Code[i];

					if (x.Op == Op("Meta") && i < at && i + x.N1 >= at)
						x.N1 += added.Length;
					else if (x.Op == Op("Jump") && i < at && x.N1 >= at)
						x.N1 += added.Length;
				}

				Code.InsertRange(at, added);
				Length += added.Length;
				DropLocations();
			}

			public void DropLocations()
			{
				Flags &= 0xFE;
				m_Locations = new byte[0];
			}

			public void Replace(int at, string op, Action<Ins> set = null)
			{
				Code[at] = new Ins { Op = Op(op) };

				if (set != null)
					set(Code[at]);
			}
		}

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

		const string Program55 = @"
			local function f(...t) return t.n end
			local n = 0
			for k in pairs({}) do n = n + 1 end
			do local c <close> = nil end
			return f(1, 2) + (7 // 2) + n";

		static string LoadError(byte[] dump, LuaVersion version = LuaVersion.Lua52)
		{
			Script script = new Script(CoreModules.Preset_Complete, version);

			try
			{
				script.LoadStream(new MemoryStream(dump));
				return "loaded";
			}
			catch (SyntaxErrorException ex)
			{
				// The code that was read before the refusal is gone, and the Script goes on.
				Assert.AreEqual(3.0, script.DoString("return 1 + 2").Number);
				return ex.Message;
			}
		}

		static void Refused(string expected, Action<Dump> change, string program = Program, LuaVersion version = LuaVersion.Lua52)
		{
			Dump dump = new Dump(program, version);
			Assert.AreEqual("loaded", LoadError(dump.Write(), version), "the model writes the dump as the compiler does");

			change(dump);
			string message = LoadError(dump.Write(), version);

			StringAssert.StartsWith("bad binary format (", message, expected);
			StringAssert.Contains(expected, message);
		}

		// What a host sees of a changed dump that its own script loads into a table of its own, with a local of the
		// host's function beside it: "refused: <message>", or "ran" and what the dump got hold of.
		static string InASandbox(byte[] dump, string then = "return f()")
		{
			Script script = new Script(CoreModules.Preset_Complete, LuaVersion.Lua52).AllowingDumps();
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
			foreach (bool registers in new[] { false, true })
			{
				const string source = "local t = {} for i = 1, 5 do t[#t + 1] = i * i end local function f(a, ...) return a .. select('#', ...) end return f(table.concat(t, ','), 1, 2)";
				Script script = new Script(CoreModules.Preset_Complete, version);
				script.Options.RegisterVm = registers;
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

			// What the check refuses loads here, which is the whole difference: a store outside the frame in code that never
			// runs. The same dump through every other way in is refused.
			Dump dead = new Dump("do return 7 end local a = 2 return a");
			dead.Symbols[dead.SymbolNamed("a")].Index = 50;
			byte[] bytes = dead.Write();

			Script host = new Script(CoreModules.Preset_Complete, LuaVersion.Lua52);
			StringAssert.StartsWith("bad binary format (", Assert.Throws<SyntaxErrorException>(() => host.LoadStream(new MemoryStream(bytes))).Message);
			host.Options.BinaryChunks = BinaryChunks.Allowed;
			host.Globals["dump"] = DynValue.NewString("MoonSharp_dump_b64::" + Convert.ToBase64String(bytes));
			StringAssert.StartsWith("bad binary format (", host.DoString("return select(2, load(dump))").String);
			StringAssert.StartsWith("bad binary format (", Assert.Throws<SyntaxErrorException>(() => host.DoString("MoonSharp_dump_b64::" + Convert.ToBase64String(bytes))).Message);
			Assert.AreEqual(7.0, host.Call(host.LoadVerifiedDump(new MemoryStream(bytes))).Number);
		}

		// The reason for the check, first: one changed byte, the place of a local. Without the check the dump below wrote
		// into the frame of the host's function that loaded it (2 places down, the local 'found' was a number
		// afterwards; 10 places down, its _ENV), and a read in place of the store gave it "a local of the host" at 8
		// and "the globals of the host" at 10. From 12 down it was an IndexOutOfRangeException.
		[Test]
		public void Checked_OneChangedByteDoesNotLeaveTheSandbox()
		{
			for (int below = 1; below <= 16; below++)
			{
				Dump store = new Dump("local a = 1 return a");
				store.Symbols[store.SymbolNamed("a")].Index = -below;
				StringAssert.StartsWith("refused: bad binary format (", InASandbox(store.Write(), "return found(f())"), "a store " + below + " places below the frame");

				Dump read = new Dump("local a = 1 return a");
				read.First("Local").Symbol = read.AddSymbol(SymbolRefType.Local, -below, "a");
				StringAssert.StartsWith("refused: bad binary format (", InASandbox(read.Write(), "return found(f())"), "a read " + below + " places below the frame");
			}

			// The type of symbol that names the globals of the script: the debugger reads it, the instructions do not,
			// and a dump got nothing by it. No dump has one.
			for (int symbol = 0; symbol < new Dump("local a = 1 return a, b").Symbols.Count; symbol++)
			{
				Dump dump = new Dump("local a = 1 return a, b");
				dump.Symbols[symbol].Type = (byte)SymbolRefType.DefaultEnv;
				StringAssert.StartsWith("refused: bad binary format (", InASandbox(dump.Write(), "return found(f())"), "symbol " + symbol);
			}
		}

		// The second: '...' names a part of the stack. A closure that keeps it after its function has returned reads
		// what lies there later. Without the check the host's function below got "a local of the host" back from the
		// closure; with one argument more, its own locals had changed ("attempt to call upvalue 'found' (a string value)").
		[Test]
		public void Checked_VarArgsDoNotOutliveTheirFunction()
		{
			foreach (string arguments in new[] { "1, 2, 3", "1, 2, 3, 4" })
			{
				Dump dump = new Dump("local function mk(a, ...) return function() return a end end g = mk(" + arguments + ")");
				Ins inner = dump.Code.FindAll(i => i.Op == Dump.Op("Closure"))[1];
				Assert.AreEqual("a", dump.Symbols[inner.Symbols[0]].Name);
				inner.Symbols[0] = dump.SymbolNamed("...");

				StringAssert.StartsWith("refused: bad binary format (", InASandbox(dump.Write(),
					"f() local function d2(g, ...) local a, b, c, d = secret, secret, secret, secret return found(g()) end return d2(env.g, 1, 2, 3)"));
			}
		}

		[Test]
		public void Checked_JumpsStayInTheirFunction()
		{
			Refused("JF: a jump out of the function", d => d.First("Jf").N1 = d.Code.Count + 5);
			Refused("JF: a jump out of the function", d => d.First("Jf").N1 = 0);
			Refused("JF: a jump out of the function", d => d.First("Jf").N1 = 1);
			Refused("JUMP: a jump out of the function", d => d.First("Jump", 1).N1 = d.At("Meta", 1) + 3); // into f
			Refused("FORLOOP: a jump out of the function", d => d.First("ForLoop").N1 = -4);
			Refused("CLOSURE: not one function of this function", d => d.First("Closure").N1 += 1);
			Refused("CLOSURE: not one function of this function", d => d.First("Closure", 1).N1 = d.First("Closure").N1);
		}

		[Test]
		public void Checked_OperandsExist()
		{
			// A debugger reads the locals through the names of BeginFn: the k-th is the name of slot k.
			Refused("BEGINFN: a name that is no local", d => d.Symbols[d.SymbolNamed("a")].Index = 99);
			Refused("STORELCL: a local the function does not have", d => d.First("StoreLcl", 3).Symbol = d.AddSymbol(SymbolRefType.Local, -1, "q"));
			Refused("UPVALUE: an upvalue the function does not have", d => d.Symbols[d.First("Upvalue").Symbol].Index = 3);
			Refused("UPVALUE: an upvalue the function does not have", d => d.Symbols[d.First("Upvalue").Symbol].Type = (byte)SymbolRefType.DefaultEnv);
			Refused("CLOSURE: an upvalue that is no variable of the function", d => d.First("Closure").Symbols = new[] { d.AddSymbol(SymbolRefType.Local, 99, "q") });
			Refused("CLOSURE: an upvalue that is no variable of the function", d => d.First("Closure").Symbols = new[] { d.AddSymbol(SymbolRefType.DefaultEnv, 0, "_ENV") });
			Refused("BEGINFN: more locals than names", d => d.First("BeginFn").N1 = 1000);
			Refused("FORLOOP: locals the function does not have", d => d.First("ForLoop").N2 = -5);
			Refused("CLEAN: locals the function does not have", d => d.First("Clean").N2 = 1000);
			Refused("RET: more than one value", d => d.First("Ret").N1 = 2);
			Refused("POP: a negative count", d => d.First("Pop").N1 = -1);
			Refused("a chunk without _ENV", d => d.HasUpvalues = false);
		}

		[Test]
		public void Checked_ConstantsAreWhatAScriptWrites()
		{
			// The table of a dump is the environment it is loaded with.
			Refused("LITERAL: a constant that no script writes", d => d.First("Literal").ValueType = (byte)DataType.Table);
			Refused("LITERAL: a constant that no script writes", d => d.First("Literal").ValueType = (byte)DataType.Void);
			Refused("INDEX: a constant that no script writes", d => d.First("Index").ValueType = (byte)DataType.Table);

			// An integer in a Lua 5.2 chunk.
			Refused("LITERAL: a constant that no script writes", d => { d.First("Literal").ValueType = 0xFF; d.First("Literal").Value = 1L; });
		}

		[Test]
		public void Checked_TheStackIsTheSameOnEveryWay()
		{
			Refused("POP: takes more values than the stack has", d => d.First("Pop").N1 = 9);
			Refused("STORELCL: takes more values than the stack has", d => d.First("StoreLcl").N1 = 5);
			Refused("INDEXSET: takes more values than the stack has", d => d.Replace(d.At("Pop"), "IndexSet", i => i.N1 = int.MaxValue));
			Refused("CALL: takes more values than the stack has", d => d.First("Call").N1 = int.MaxValue);

			// A loop that leaves a value more each time.
			Refused("the stack differs from the one of another way", d => d.Replace(d.At("ThisCall") + 2, "Nop"));

			// A function without its end runs into what follows it.
			Refused("the function does not end here", d =>
			{
				int end = d.At("Meta", 1) + d.First("Meta", 1).N1;
				d.Replace(end - 1, "Nop");
				d.Replace(end, "Nop");
			});
		}

		[Test]
		public void Checked_ValuesAreOfTheKindAnInstructionChangesInPlace()
		{
			// The numbers of a numeric for, which its instructions add to where they are.
			Refused("JFOR: a value that is no number", d => { Ins i = d.Code[d.At("JFor") - 2]; i.ValueType = (byte)DataType.String; i.Value = "x"; });

			// The table of a constructor, which TblInitN writes to without looking.
			Refused("no table of a constructor below", d => d.Replace(d.At("NewTable"), "Literal", i => { i.HasValue = true; i.ValueType = (byte)DataType.Nil; }));

			// What LessEq leaves for CNot.
			Refused("LESSEQ: without CNOT", d => d.Replace(d.At("CNot"), "ToBool"));
			Refused("LESS: without TOBOOL", d => d.Replace(d.At("Less") + 1, "Not"));
			Refused("CNOT: not after LESSEQ", d => d.Replace(d.At("Not"), "CNot"), "local a = ... return not a");
		}

		[Test]
		public void Checked_WhatIsKnownByItsMarkOrPlaceIsWhereTheCompilerPutsIt()
		{
			// '...' is known by a mark on its symbol (a bit beside the type). Without it, the part of the stack that
			// '...' names would be read as one value.
			Refused("LOCAL: '...' without its mark", d =>
			{
				Ins load = d.Code.Find(i => i.Op == Dump.Op("Local") && d.Symbols[i.Symbol].Name == "...");
				load.Symbol = d.AddSymbol(SymbolRefType.Local, d.Symbols[load.Symbol].Index, "...");
			});
			Refused("Invalid symbol", d => d.Symbols.Find(s => s.Type == (byte)SymbolRefType.Upvalue).Type |= 0x80);
			Refused("ARGS: a parameter in the place of '...'", d =>
			{
				Ins args = d.Code.Find(i => i.Op == Dump.Op("Args") && i.Symbols.Length > 1);
				args.Symbols[0] = d.AddSymbol(SymbolRefType.Local, d.Symbols[args.Symbols[args.Symbols.Length - 1]].Index, "x");
			}, "local function f(x, ...) return x, ... end return f(1, 2)");
			Refused("STORELCL: a store into '...'", d => d.First("StoreLcl", 1).Symbol = d.First("Args").Symbols[0]);

			// The call of an iterator is an instruction of its own.
			Refused("ITERCALL: the call of an iterator outside its loop", d => d.Replace(d.At("Call"), "IterCall", i => i.N1 = d.First("Call").N1));
			Refused("ITERCALL: the call of an iterator outside its loop", d => d.First("IterCall").N1 = 1);
			Refused("ITERCALL: the call of an iterator outside its loop", d => d.Code[d.At("IterCall") - 1].N1 = 1);
			Refused("ITERCALL: the call of an iterator outside its loop", d => d.Code[d.At("IterCall") + 1].N2 = 1);

			// The instructions of a function's start run once.
			Refused("ARGS: not at the start of the function", d => d.Code[d.At("Clean")] = d.First("Args").Clone());
			Refused("BEGINFN: inside a function", d => d.Code[d.At("Clean")] = d.First("BeginFn").Clone());
			Refused("function", d => d.Code[d.At("Clean")] = d.First("Meta", 1).Clone());

			// The return of a list gives its caller the first value without looking whether there is one.
			Refused("MKTUPLE: a list of fewer than two values", d => d.First("MkTuple").N1 = 1);
			Refused("MKTUPLE: a list of fewer than two values", d => d.First("MkTuple").N1 = 0);

			// The method of a call.
			Refused("SWAP: not the one of a method call", d => d.Code[d.At("ThisCall") - 1].N2 = 2);
		}

		// A name is for people: messages and a debugger show it, and nothing runs differently for it. The two names
		// that had a meaning before the marks, on a call and on a local that are neither, change nothing; so does the
		// mark of '...' on a local that holds one value, which only keeps the fusion pass away from it.
		[Test]
		public void Checked_NamesHaveNoMeaning()
		{
			string expected = new Script(CoreModules.Preset_Complete, LuaVersion.Lua52).DoString(Program).ToPrintString();

			foreach (Action<Dump> change in new Action<Dump>[]
			{
				d => { },
				d => { foreach (Ins i in d.Code) if (i.Op == Dump.Op("Call")) i.Name = "for..in"; },
				d => { foreach (Symbol s in d.Symbols) if (s.Type == (byte)SymbolRefType.Local && s.Name != "...") s.Name = "..."; },
				d => { foreach (Symbol s in d.Symbols) s.Name = s.Name == "..." ? "x" : "..."; },
				d => { foreach (Symbol s in d.Symbols) if (s.Type == (byte)SymbolRefType.Local) s.Type |= 0x80; },
			})
			{
				Dump dump = new Dump(Program);
				change(dump);

				Script script = new Script(CoreModules.Preset_Complete, LuaVersion.Lua52);
				Assert.AreEqual(expected, script.Call(script.LoadStream(new MemoryStream(dump.Write()))).ToPrintString());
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

		[Test]
		public void Checked_InstructionsBelongToTheFormatOfTheDump()
		{
			Refused("BAND: not an instruction of this format", d => d.Replace(d.At("Add"), "BAnd"));
			Refused("FORPREP: not an instruction of this format", d => d.Replace(d.At("JFor"), "ForPrep", i => i.N1 = d.Code.Count - 1));
			Refused("FLOORDIV: not an instruction of this format", d => d.Replace(d.At("Add"), "FloorDiv"));
			Refused("INVALID: not an instruction of a dump", d => d.Replace(d.At("Clean"), "Invalid"));

			// What the fusion pass writes into loaded code is in no dump: the pass makes it from checked code, and
			// the reader knows no fields for it.
			foreach (string fused in new[] { "StackI", "PowI", "AddI", "InitFieldF", "ForEachF" })
				Refused("InstructionFieldUsage for instruction " + Dump.Op(fused), d => d.Replace(d.At("Add"), fused));

			// The flags say which instructions a dump may hold, and a script loads the dumps of its own version of Lua.
			Refused("the chunk was compiled for Lua 5.5 and this script runs Lua 5.2", d => d.Flags |= 4);
		}

		[Test]
		public void Checked_Lua55()
		{
			Refused("JFOR: not an instruction of this format", d => d.Replace(d.At("ForPrep"), "JFor", i => i.N1 = d.Code.Count - 1),
				"for i = 1, 2 do end", LuaVersion.Lua55);

			// VarArgTbl reads where '...' is from the value itself.
			Refused("VARARGTBL: not '...'", d => d.Code[d.At("VarArgTbl") - 1].Symbol = d.SymbolNamed("t"), Program55, LuaVersion.Lua55);

			// A call that returns to the ToClose of a generic for runs the IterPrep after it, too.
			Refused("TOCLOSE: without ITERPREP", d => d.Replace(d.At("IterPrep"), "Pop", i => i.N1 = 1), Program55, LuaVersion.Lua55);
			Refused("ITERPREP: without TOCLOSE", d => d.Replace(d.At("IterPrep") - 1, "Nop"), Program55, LuaVersion.Lua55);
			Refused("TOCLOSE: not a local of the function", d => d.First("ToClose", 1).N2 = 1000, Program55, LuaVersion.Lua55);
		}

		[Test]
		public void Checked_CountsAreNotBelievedBeforeTheyAreUsed()
		{
			Dump dump = new Dump(Program);
			MemoryStream ms = new MemoryStream();
			BinDumpBinaryWriter bw = new BinDumpBinaryWriter(ms, Encoding.UTF8);
			bw.Write(0x1A0D234E4F4F4D1DUL);
			bw.Write(dump.Version);
			bw.Write(dump.Flags);
			bw.Write(Encoding.ASCII.GetBytes(Script.VERSION + "\0"));
			bw.Write(true);
			bw.Write(dump.Length);
			bw.Write(int.MaxValue); // symbols
			bw.Flush();

			Assert.AreEqual("bad binary format (Invalid symbol count)", LoadError(ms.ToArray()));
		}

		// A dump that declares a to-be-closed variable in a loop and never leaves its block: the list of what
		// waits to be closed counts for the memory limit.
		[Test]
		public void Checked_WhatWaitsToBeClosedCountsAsMemory()
		{
			Dump dump = new Dump("local m = ... while true do local c <close> = m end", LuaVersion.Lua55);

			// The Close before a return has a rule; the one at the end of a block has none.
			for (int i = 0; i < dump.Code.Count; i++)
				if (dump.Code[i].Op == Dump.Op("Close") && dump.Code[i + 1].Op != Dump.Op("Ret"))
					dump.Replace(i, "Nop");

			Script script = new Script(CoreModules.Preset_Complete, LuaVersion.Lua55);
			script.MemoryLimit = 4 << 20;
			script.Globals["dump"] = script.LoadStream(new MemoryStream(dump.Write()));

			DynValue r = script.DoString("return select(2, pcall(dump, setmetatable({}, { __close = function() end })))");
			StringAssert.EndsWith("not enough memory", r.String);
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

		// What a second and a third reader found in the check, each with the dump that showed it.

		static Dump Nested(int depth)
		{
			// Closure, Jump, Meta and BeginFn open a function; the innermost one is a Ret, the others end as the
			// first one of the pattern does.
			Dump d = new Dump("return function() return function() end end");
			int outer = d.At("Closure"), inner = d.At("Closure", 1);
			int outerEnd = outer + 2 + d.Code[outer + 2].N1;
			Assert.AreEqual(outer + 4, inner);

			List<Ins> head = d.Code.GetRange(0, outer), open = d.Code.GetRange(outer, 4), openInside = d.Code.GetRange(inner, 4), tail = d.Code.GetRange(outerEnd + 1, d.Code.Count - outerEnd - 1);
			List<Ins> close = d.Code.GetRange(inner + 5, outerEnd - inner - 4);
			Ins last = d.Code[inner + 4];
			int innermost = outer + 4 * depth;

			d.Code = new List<Ins>(head);

			for (int level = 0; level < depth; level++)
			{
				int at = outer + 4 * level, end = innermost + (depth - 1 - level) * close.Count;

				if (level == 1)
					open = openInside;
				d.Code.Add(open[0].Copy(i => i.N1 = at + 2));
				d.Code.Add(open[1].Copy(i => i.N1 = end + 1));
				d.Code.Add(open[2].Copy(i => i.N1 = end - at - 2));
				d.Code.Add(open[3].Copy());
			}

			d.Code.Add(last);

			for (int level = 1; level < depth; level++)
				d.Code.AddRange(close);

			d.Code.AddRange(tail);
			d.DropLocations();
			d.Length = d.Code.Count - 1;
			d.Code[0].N1 = d.Length;
			return d;
		}

		[Test]
		public void Checked_AFunctionInsideManyIsLookedAtOnce()
		{
			Assert.AreEqual("loaded", LoadError(Nested(2).Write()), "the pattern of the test");

			byte[] dump = Nested(100000).Write();
			System.Diagnostics.Stopwatch watch = System.Diagnostics.Stopwatch.StartNew();
			Assert.AreEqual("loaded", LoadError(dump));

			// Each level was walked once for every level around it: a quarter of a minute for this dump.
			Assert.Less(watch.ElapsedMilliseconds, 5000);
		}

		[Test]
		public void Checked_ALongConstructorWithACallLoads()
		{
			// With a call among its values and a field that is no constant, a constructor is evaluated as it is
			// written: every value waits on the stack, and each store copies the table from below them all. The check
			// went down the stack one value at a time for each copy, and 400 values were too long to check.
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
		public void Checked_TheCheckAsksTheInterruptHandler()
		{
			// A long dump that the last rule of all refuses. A script that loads it is stopped before that.
			Dump dump = new Dump("local x = 0 " + string.Concat(Enumerable.Repeat("x = x + 1 ", 50000)) + "return x");
			dump.Replace(dump.Code.FindLastIndex(i => i.Op == Dump.Op("Ret") && i.N1 == 1), "Pop", i => i.N1 = 5);
			StringAssert.Contains("POP: takes more values than the stack has", LoadError(dump.Write()));

			Script script = new Script(CoreModules.Preset_Complete, LuaVersion.Lua52);
			script.Globals["dump"] = DynValue.NewString("MoonSharp_dump_b64::" + Convert.ToBase64String(dump.Write()));
			script.Options.InterruptHandler = executed => true;

			Assert.Throws<ScriptInterruptedException>(() => script.DoString("return load(dump)"));
		}

		[Test]
		public void Checked_TheCheckTakesNoMoreMemoryThanTheCodeIsLong()
		{
			// A Swap of the top with a value of another kind deep in the stack is a new shape of the stack for every
			// value above that one: thousands of shapes for one instruction.
			Dump dump = new Dump("return 1, 'a'");
			int at = dump.At("Literal");
			List<Ins> added = new List<Ins>();

			for (int k = 0; k < 3000; k++)
				added.Add(dump.Code[at + k % 2]);

			for (int k = 0; k < 3000; k++)
				added.Add(new Ins { Op = Dump.Op("Swap"), N1 = 0, N2 = 2999 - k });

			dump.Insert(at, added.ToArray());
			StringAssert.Contains("the dump takes too much to check", LoadError(dump.Write()));
		}

		[Test]
		public void Checked_TheTableOfSymbolsCountsAsMemory()
		{
			Dump dump = new Dump(Program);
			MemoryStream ms = new MemoryStream();
			BinDumpBinaryWriter bw = new BinDumpBinaryWriter(ms, Encoding.UTF8);
			bw.Write(0x1A0D234E4F4F4D1DUL);
			bw.Write(dump.Version);
			bw.Write(dump.Flags);
			bw.Write(Encoding.ASCII.GetBytes(Script.VERSION + "\0"));
			bw.Write(true);
			bw.Write(dump.Length);
			bw.Write(200000); // symbols, with the bytes they need at least
			bw.Write(new byte[800000]);
			bw.Flush();

			Script script = new Script(CoreModules.Preset_Complete, LuaVersion.Lua52);
			script.MemoryLimit = 4 << 20;
			ScriptRuntimeException ex = Assert.Throws<ScriptRuntimeException>(() => script.LoadStream(new MemoryStream(ms.ToArray())));
			StringAssert.EndsWith("not enough memory", ex.Message);

			// What a load needed while it ran is given back.
			long before = script.MeasureMemory();
			script.LoadStream(new MemoryStream(dump.Write()));
			script.CheckStream(new MemoryStream(dump.Write()));
			Assert.Throws<SyntaxErrorException>(() => script.LoadStream(new MemoryStream(Nested(3).Write().Reverse().ToArray())));
			Assert.Less(script.MeasureMemory() - before, 64 << 10);
		}

		[Test]
		public void Checked_AFunctionClosesWhatItMadeWait()
		{
			// A frame that ends takes nothing from the list of the values that wait: with the value of this function
			// still there, the caller's Close would stop at it and leave its own value unclosed.
			const string program = @"
				local log = {}
				local function closer(name) return setmetatable({}, { __close = function() log[#log + 1] = name end }) end
				local function inner() local a <close> = closer('inner') return 1 end
				local function outer() local b <close> = closer('outer') return inner() end
				outer()
				return table.concat(log, ' ')";

			Refused("RET: a value still waits to be closed", d =>
			{
				int close = d.Code.FindIndex(i => i.Op == Dump.Op("Close") && i.N1 == 0);
				Assert.AreEqual(Dump.Op("Ret"), d.Code[close + 1].Op);
				d.Replace(close, "Nop");
			}, program, LuaVersion.Lua55);

			// Closing less than everything is no way out either, nor is a jump past the Close.
			Refused("RET: a value still waits to be closed", d => d.Code.Find(i => i.Op == Dump.Op("Close") && i.N1 == 0).N1 = 1000, program, LuaVersion.Lua55);

			// What the compiler writes passes: returns, breaks and gotos inside and outside the blocks that close.
			const string all = @"
				local n = 0
				local function closer() return setmetatable({}, { __close = function() n = n + 1 end }) end
				local function f(x)
					if x == 0 then return 'early' end
					for i = 1, 3 do
						local a <close> = closer()
						if i == x then break end
						do local b <close> = closer() if i + 1 == x then goto next end end
						while true do local c <close> = closer() if x > 5 then return 'deep' end break end
						::next::
					end
					for k in pairs({}) do local d <close> = closer() end
					return 'end'
				end
				return f(0) .. f(1) .. f(2) .. f(3) .. f(9) .. n";

			Script script = new Script(CoreModules.Preset_Complete, LuaVersion.Lua55);
			string fromSource = script.DoString(all).String;
			Assert.AreEqual(fromSource, script.Call(script.LoadStream(new MemoryStream(new Dump(all, LuaVersion.Lua55).Write()))).String);
			StringAssert.StartsWith("earlyendendenddeep", fromSource);
		}

		[Test]
		public void Checked_FusedInstructionsDoWhatTheirPartsDo()
		{
			// A field of a table constructor is one instruction for three. The last of the three keeps a cache for
			// its key, and a jump can bring it another key first.
			Dump dump = new Dump("return function(flag) local t = {x = 1} return t.x, t.y end");
			int table = dump.At("NewTable");
			Ins key = dump.Code[table + 1], value = dump.Code[table + 2];
			Assert.AreEqual(Dump.Op("TblInitN"), dump.Code[table + 3].Op);

			dump.Insert(table,
				new Ins { Op = Dump.Op("Local"), Symbol = dump.SymbolNamed("flag") },
				new Ins { Op = Dump.Op("Jf"), N1 = table + 6 },
				dump.Code[table].Copy(),
				key.Copy(i => i.Value = "y"),
				value.Copy(),
				new Ins { Op = Dump.Op("Jump"), N1 = table + 9 });

			Script script = new Script(CoreModules.Preset_Complete, LuaVersion.Lua52);
			script.Globals["f"] = script.Call(script.LoadStream(new MemoryStream(dump.Write())));
			Assert.AreEqual("nil 1 1 nil", script.DoString("local a, b = f(true) local c, d = f(false) return table.concat({tostring(a), tostring(b), tostring(c), tostring(d)}, ' ')").String);

			// The step of pairs and its test for the end are one instruction too. At the end the loop's variables
			// are nil, also where the jump out of the loop does not go to the instruction that clears them.
			dump = new Dump("local last for k, v in pairs({10, 20}) do last = k end return last");
			Ins jump = dump.First("JNil");
			Assert.AreEqual(Dump.Op("Clean"), dump.Code[jump.N1].Op);
			jump.N1++;
			dump.Code.FindLast(i => i.Op == Dump.Op("Local")).Symbol = dump.SymbolNamed("k");

			script = new Script(CoreModules.Preset_Complete, LuaVersion.Lua52);
			Assert.AreEqual(DataType.Nil, script.Call(script.LoadStream(new MemoryStream(dump.Write()))).Type);
		}

		[Test]
		public void Checked_WhatTheEngineTakesForGrantedOfAFunctionsStartAndEnd()
		{
			// The fusion of a function's start reads its last parameter.
			Refused("ARGS: no parameter", d => d.Code.Find(i => i.Op == Dump.Op("Args") && i.Symbols.Length == 2).Symbols = new int[0]);

			// Args makes '...' from what the caller passed, once.
			Refused("a jump to the start of the function", d =>
			{
				int args = d.Code.FindIndex(i => i.Op == Dump.Op("Args") && i.Symbols.Length == 2);
				d.Replace(d.Code.FindIndex(args, i => i.Op == Dump.Op("Nop") || i.Op == Dump.Op("Jump")), "Jump", i => i.N1 = args);
			}, "local function f(a, b) while true do end end return f");

			// A call that returns to a Ret gives its results to the caller's caller, whatever the Ret says.
			Refused("RET: returns nothing after a call", d =>
			{
				int call = d.At("Call");
				Assert.AreEqual(Dump.Op("Pop"), d.Code[call + 1].Op);
				d.Replace(call + 1, "Ret");
			}, "local function g() return 1, 2 end local function f() g() end return f()");
		}

		[Test]
		public void Checked_OnlyItsLoopHasTheIteratorOfATable()
		{
			// Luau's loop over a table keeps a function of the interpreter in the slot of the iterator, which
			// believes that the loop called it.
			Script compiler = new Script(CoreModules.Preset_Complete, LuaVersion.Lua52);
			compiler.Options.LuauFeatures = LuauFeatures.All;
			MemoryStream ms = new MemoryStream();
			compiler.Dump(compiler.LoadString("local got for k, v in {1, 2} do got = k end return got"), ms);

			Script script = new Script(CoreModules.Preset_Complete, LuaVersion.Lua52);
			ms.Position = 0;
			SyntaxErrorException ex = Assert.Throws<SyntaxErrorException>(() => script.LoadStream(ms));
			StringAssert.Contains("the chunk was compiled with Luau syntax", ex.Message);

			script.Options.LuauFeatures = LuauFeatures.All;
			ms.Position = 0;
			Assert.AreEqual(2.0, script.Call(script.LoadStream(ms)).Number);

			foreach (string taker in new[] { "StoreLcl", "Ret", "Call" })
			{
				Dump dump = Dump.Read(ms.ToArray());
				int step = dump.At("IterCall");

				// In place of the copy of the control variable: the iterator on top of the stack, and then taken.
				dump.Replace(step - 1, "Copy", i => i.N1 = 4);
				dump.Replace(step, taker, i => { i.N1 = taker == "Call" ? 0 : 1; i.Symbol = dump.SymbolNamed("got"); });

				ex = Assert.Throws<SyntaxErrorException>(() => script.LoadStream(new MemoryStream(dump.Write())));
				StringAssert.Contains("takes the iterator of a loop", ex.Message, taker);
			}
		}

		[Test]
		public void Checked_ADumpIsTheWholeStream()
		{
			byte[] dump = new Dump(Program).Write();
			Script script = new Script(CoreModules.Preset_Complete, LuaVersion.Lua52).AllowingDumps();

			// A string is one dump: bytes after it would be loaded without anybody having looked at them. A stream
			// of the host can hold the next thing to read (BinDump_AWrongInstructionCountIsRefused).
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
