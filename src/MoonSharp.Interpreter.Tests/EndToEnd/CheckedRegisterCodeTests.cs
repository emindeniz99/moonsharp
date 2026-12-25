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
	// The code of a dump is checked at every load, by rules of its own
	// (RegisterCheck.cs). Each test takes the dump of a program, changes one thing in the register code of a
	// function and expects the load to refuse it with the rule that the change breaks.
	public partial class CheckedBytecodeTests
	{
		class RIns
		{
			public byte Op;
			public bool IsFlagged;
			public int Position, A, N, B, C;

			public RIns Copy() { return (RIns)MemberwiseClone(); }
		}

		class RStatement { public int Pc, Position, Temporaries; }
		class RScope { public int Local, From, To, Written; }
		class RConstant { public byte Kind; public object Value; }
		class RNames { public int Positional; public List<string> Keys = new List<string>(); }

		class RFunction
		{
			public int Parameters, FrameSize, VarArgs = -1;
			public int Locals { get { return LocalNames.Count; } }
			public bool IsChunk;
			public string Name;
			public List<string> LocalNames = new List<string>(), Keys = new List<string>(); // of the locals, and of the caches
			public List<List<int>> Functions = new List<List<int>>(); // for each function inside it its upvalues: twice a local, or an upvalue twice and 1
			public List<RIns> Code = new List<RIns>();
			public List<RStatement> Statements = new List<RStatement>();
			public List<RScope> Scopes = new List<RScope>();
			public List<RConstant> K = new List<RConstant>();
			public List<RNames> Names = new List<RNames>();

			// The n-th instruction with this operation.
			public int At(string op, int n = 0)
			{
				byte code = RegisterDump.Op(op);

				for (int i = 0; i < Code.Count; i++)
					if (Code[i].Op == code && n-- == 0)
						return i;

				throw new InvalidOperationException("no " + op + " in:\n" + this);
			}

			public RIns The(string op, int n = 0) { return Code[At(op, n)]; }

			public override string ToString()
			{
				return string.Join("\n", Code.Select((x, pc) => pc + " " + Enum.GetName(RegisterDump.s_ROp, x.Op) + " A" + x.A + " B" + x.B + " C" + x.C + " N" + x.N + (x.IsFlagged ? " flagged" : "")))
					+ "\nlocals " + Locals + " frame " + FrameSize + " varargs " + VarArgs
					+ "\n" + string.Join(" ", Scopes.Select(s => "L" + s.Local + ":" + s.Written + "/" + s.From + "-" + s.To))
					+ "\n" + string.Join(" ", Statements.Select(s => s.Pc + "+" + s.Temporaries));
			}
		}

		// A dump of register code without source locations as Processor_RegisterDump.cs writes it; written here with every step in its
		// long form.
		class RegisterDump
		{
			const int A = 1, B = 2, C = 4, N = 8, FLAGGED = 0x80;
			public const byte NUMBER = 4, SMALL_INTEGER = 5, STRING = 7;

			public static readonly Type s_ROp = typeof(Script).Assembly.GetType("MoonSharp.Interpreter.Execution.VM.ROp");
			static readonly MethodInfo s_Operands = typeof(Script).Assembly.GetType("MoonSharp.Interpreter.Execution.VM.Processor")
				.GetMethod("OperandsOf", BindingFlags.Static | BindingFlags.NonPublic);

			byte[] m_Header; // up to the flag for _ENV
			public bool HasUpvalues;
			public List<RFunction> Functions = new List<RFunction>();

			public static byte Op(string name) { return (byte)Enum.Parse(s_ROp, name); }

			static int Operands(byte op) { return (int)s_Operands.Invoke(null, new object[] { Enum.ToObject(s_ROp, op) }); }

			public RegisterDump(string source, LuaVersion version, bool luau)
			{
				MemoryStream ms = new MemoryStream();
				Script script = RegisterScript(version, luau);
				script.Dump(script.LoadString(source), ms, false);
				byte[] dump = ms.ToArray();
				m_Header = dump.Take(12 + Script.VERSION.Length + 1).ToArray();
				Assert.AreEqual(8, m_Header[11] & 9, "register code without locations");
				BinDumpBinaryReader br = new BinDumpBinaryReader(new MemoryStream(dump, m_Header.Length, dump.Length - m_Header.Length), Encoding.UTF8);
				HasUpvalues = br.ReadBoolean();

				for (int left = br.ReadInt32(); left > 0; left--)
				{
					RFunction f = new RFunction();
					int has = br.ReadByte();
					f.Parameters = br.ReadInt32();
					int locals = br.ReadInt32();
					f.FrameSize = br.ReadInt32();
					int code = br.ReadInt32(), statements = br.ReadInt32(), scopes = br.ReadInt32();

					if ((has & 1) != 0) f.VarArgs = br.ReadInt32();
					f.IsChunk = (has & 2) != 0;
					int caches = (has & 4) != 0 ? br.ReadInt32() : 0;
					int constants = (has & 8) != 0 ? br.ReadInt32() : 0;
					int names = (has & 16) != 0 ? br.ReadInt32() : 0;
					int functions = (has & 32) != 0 ? br.ReadInt32() : 0;
					f.Name = (has & 64) != 0 ? br.ReadString() : null;

					for (int i = 0; i < locals; i++)
						f.LocalNames.Add(br.ReadString());

					for (int i = 0; i < functions; i++)
					{
						f.Functions.Add(new List<int>());

						for (int k = br.ReadInt32(); k > 0; k--)
							f.Functions[i].Add(br.ReadInt32());
					}

					for (int i = 0; i < constants; i++)
					{
						RConstant k = new RConstant { Kind = br.ReadByte() };

						if (k.Kind == 3 || k.Kind == SMALL_INTEGER) k.Value = br.ReadInt32();
						else if (k.Kind == NUMBER) k.Value = br.ReadDouble();
						else if (k.Kind == 6) k.Value = br.ReadInt64();
						else if (k.Kind == STRING) k.Value = br.ReadString();

						f.K.Add(k);
					}

					for (int i = 0; i < caches; i++)
						f.Keys.Add(br.ReadString());

					for (int i = 0; i < code; i++)
					{
						int op = br.ReadByte();
						RIns x = new RIns { Op = (byte)(op & ~FLAGGED), IsFlagged = (op & FLAGGED) != 0 };
						int packed = br.ReadByte(), operands = Operands(x.Op);
						Assert.AreEqual(4, packed & 15, "the same position as before");
						x.A = packed >> 4 == 15 ? br.ReadInt32() : packed >> 4;

						if ((operands & N) != 0) x.N = br.ReadSByte();
						if ((operands & B) != 0) x.B = br.ReadInt32();
						if ((operands & C) != 0) x.C = br.ReadInt32();

						f.Code.Add(x);
					}

					int pc = 0, temporaries = 0;

					for (int i = 0; i < statements; i++)
					{
						int packed = br.ReadByte();
						pc += (packed & 7) == 7 ? br.ReadInt32() : packed & 7;
						Assert.AreEqual(0, (packed & 7) == 7 ? br.ReadInt32() : packed >> 3 & 15, "the same position as before");

						if ((packed & 0x80) != 0)
							temporaries = br.ReadInt32();

						f.Statements.Add(new RStatement { Pc = pc, Temporaries = temporaries });
					}

					int from = 0, to = code, local = -1;

					for (int i = 0; i < scopes; i++)
					{
						int packed = br.ReadByte();
						from += (packed & 15) == 15 ? br.ReadInt32() : packed & 15;
						local = (packed & 0x10) != 0 ? br.ReadInt32() : local + 1;

						if ((packed & 0x20) != 0)
							to = from + br.ReadInt32();

						f.Scopes.Add(new RScope { Local = local, From = from, To = to, Written = (packed & 0x40) != 0 ? from + br.ReadInt32() : from });
					}

					for (int i = 0; i < names; i++)
					{
						RNames n = new RNames { Positional = br.ReadInt32() };

						for (int k = br.ReadInt32(); k > 0; k--)
							n.Keys.Add(br.ReadString());

						f.Names.Add(n);
					}

					Functions.Add(f);
				}
			}

			public byte[] Write()
			{
				MemoryStream ms = new MemoryStream();
				BinDumpBinaryWriter bw = new BinDumpBinaryWriter(ms, Encoding.UTF8);
				bw.Write(m_Header);
				bw.Write(HasUpvalues);
				bw.Write(Functions.Count);

				foreach (RFunction f in Functions)
				{
					bw.Write((byte)((f.VarArgs >= 0 ? 1 : 0) | (f.IsChunk ? 2 : 0) | (f.Keys.Count != 0 ? 4 : 0) | (f.K.Count != 0 ? 8 : 0)
						| (f.Names.Count != 0 ? 16 : 0) | (f.Functions.Count != 0 ? 32 : 0) | (f.Name != null ? 64 : 0)));
					bw.Write(f.Parameters);
					bw.Write(f.Locals);
					bw.Write(f.FrameSize);
					bw.Write(f.Code.Count);
					bw.Write(f.Statements.Count);
					bw.Write(f.Scopes.Count);

					if (f.VarArgs >= 0) bw.Write(f.VarArgs);
					if (f.Keys.Count != 0) bw.Write(f.Keys.Count);
					if (f.K.Count != 0) bw.Write(f.K.Count);
					if (f.Names.Count != 0) bw.Write(f.Names.Count);
					if (f.Functions.Count != 0) bw.Write(f.Functions.Count);
					if (f.Name != null) bw.Write(f.Name);

					foreach (string name in f.LocalNames)
						bw.Write(name);

					foreach (List<int> upvalues in f.Functions)
					{
						bw.Write(upvalues.Count);

						foreach (int upvalue in upvalues)
							bw.Write(upvalue);
					}

					foreach (RConstant k in f.K)
					{
						bw.Write(k.Kind);

						if (k.Kind == 3 || k.Kind == SMALL_INTEGER) bw.Write((int)k.Value);
						else if (k.Kind == NUMBER) bw.Write((double)k.Value);
						else if (k.Kind == 6) bw.Write((long)k.Value);
						else if (k.Kind == STRING) bw.Write((string)k.Value);
					}

					foreach (string key in f.Keys)
						bw.Write(key);

					int position = 0;

					foreach (RIns x in f.Code)
					{
						int operands = Operands(x.Op);
						bw.Write((byte)(x.Op | (x.IsFlagged ? FLAGGED : 0)));
						bw.Write((byte)0xFF);
						bw.Write(x.Position - position);
						bw.Write(x.A);
						position = x.Position;

						if ((operands & N) != 0) bw.Write((sbyte)x.N);
						if ((operands & B) != 0) bw.Write(x.B);
						if ((operands & C) != 0) bw.Write(x.C);
					}

					int pc = 0, at = 0;

					foreach (RStatement s in f.Statements)
					{
						bw.Write((byte)0xFF);
						bw.Write(s.Pc - pc);
						bw.Write(s.Position - at);
						bw.Write(s.Temporaries);
						pc = s.Pc;
						at = s.Position;
					}

					int from = 0;

					foreach (RScope s in f.Scopes)
					{
						bw.Write((byte)0x7F);
						bw.Write(s.From - from);
						bw.Write(s.Local);
						bw.Write(s.To - s.From);
						bw.Write(s.Written - s.From);
						from = s.From;
					}

					foreach (RNames n in f.Names)
					{
						bw.Write(n.Positional);
						bw.Write(n.Keys.Count);

						foreach (string key in n.Keys)
							bw.Write(key);
					}
				}

				return ms.ToArray();
			}
		}

		static Script RegisterScript(LuaVersion version, bool luau)
		{
			Script script = new Script(CoreModules.Preset_Complete, version);

			if (luau)
				script.Options.LuauFeatures = LuauFeatures.All;

			return script;
		}

		// The check has a budget for a function, by its length, and refuses what goes over it. Constructors that are evaluated as
		// written did, from 136 values with conditions on: they had registers for all their values from the start, and each
		// one without a value costs at every jump. Those of the fewer ones, values or fields, are all that wait now.
		[Test]
		public void CheckedRegisters_ALongConstructorEvaluatedAsWrittenLoads()
		{
			const string condition = "((a and 1 or 2) + (b and 3 or 4))";

			foreach (int values in new[] { 2, 60, 136, 3000 })
			foreach (int namedEach in new[] { 1, 2, 3, 50, 1000 })
			{
				var source = new System.Text.StringBuilder("local a, b = 1 local calls = 0 local function f() calls = calls + 1 return calls end local t = {");

				for (int k = 0; k < values; k++)
				{
					source.Append(k % 7 == 0 ? "f()" : condition).Append(", ");

					if (k % namedEach == 0)
						source.Append("k").Append(k).Append(" = f(), ");
				}

				source.Append("} return #t .. ' ' .. t[1] .. ' ' .. t.k0 .. ' ' .. t[2] .. ' ' .. calls");

				Script script = RegisterScript(LuaVersion.Lua52, false);
				DynValue function = script.LoadString(source.ToString());
				int calls = (values + 6) / 7 + (values + namedEach - 1) / namedEach;
				string expected = values + " 1 2 5 " + calls;
				Assert.AreEqual(expected, script.Call(function).String);

				MemoryStream dump = new MemoryStream();
				script.Dump(function, dump);
				dump.Position = 0;
				Assert.AreEqual(expected, script.Call(script.LoadStream(dump)).String);
			}
		}

		// The refusal itself, with changed code, since no source is known to reach it any more: one value of a call is
		// written 3,000 registers up, which leaves 3,000 registers without a value, and the state at the next target of a
		// jump is larger than the budget of a function of this length.
		[Test]
		public void CheckedRegisters_AFunctionTooCostlyToCheckIsRefused()
		{
			string refused = Changed("local f, a = ... return f(1, a and 2 or 3)", f =>
			{
				f.The("LoadN").A += 3000;
				f.FrameSize += 3000;
			});

			StringAssert.StartsWith("bad binary format (register code: the function 0 is too costly to check (instruction ", refused);
			StringAssert.EndsWith("); send this script as source)", refused);
		}

		/// <summary>
		/// What a load says of the dump of <paramref name="source"/> after <paramref name="change"/> to the register code
		/// of its <paramref name="function"/>-th function (0 is the chunk): "loaded", or the message of the refusal.
		/// Unchanged, the dump loads.
		/// </summary>
		static string Changed(string source, Action<RFunction> change, LuaVersion version = LuaVersion.Lua52, int function = 0, bool luau = false, Action<RegisterDump> whole = null)
		{
			RegisterDump dump = new RegisterDump(source, version, luau);
			Script script = RegisterScript(version, luau);
			script.LoadStream(new MemoryStream(dump.Write()));

			if (change != null)
				change(dump.Functions[function]);

			if (whole != null)
				whole(dump);

			try
			{
				script.LoadStream(new MemoryStream(dump.Write()));
				return "loaded\n" + dump.Functions[function];
			}
			catch (SyntaxErrorException ex)
			{
				Assert.AreEqual(3.0, script.DoString("return 1 + 2").Number);
				StringAssert.StartsWith("bad binary format (", ex.Message);
				return ex.Message;
			}
		}

		[Test]
		public void CheckedRegisters_ADumpWrittenAgainRunsAsItsSource()
		{
			foreach (LuaVersion version in new[] { LuaVersion.Lua52, LuaVersion.Lua55 })
			{
				foreach (string source in new[]
				{
					"local s = 0 for i = 1, 10 do s = s + i end return s",
					"local t = { 1, 2, x = 3, 4 } local n = 0 for k, v in pairs(t) do n = n + v end return n .. '/' .. #t",
					"local function f(a, ...) local b, c = ... return a and b or c, select('#', ...) end return f(1, 2, 3), f(false, nil, 'c')",
					"local up = 1 local function inc() up = up + 1 return up end local c = coroutine.wrap(function(a) local b = coroutine.yield(a + inc()) return b .. '!' end) return c(1), c('x')",
					"local t = setmetatable({}, { __index = function(_, k) return k .. k end }) return t.a, (pcall(function() return t.b + 1 end))",
				})
				{
					string expected = RegisterScript(version, false).DoString(source).ToPrintString();
					RegisterDump dump = new RegisterDump(source, version, false);
					Assert.Greater(dump.Functions.Count, 0);

					Script script = RegisterScript(version, false);
					Assert.AreEqual(expected, script.Call(script.LoadStream(new MemoryStream(dump.Write()))).ToPrintString(), source);
				}
			}
		}

		// A long dump that the last rule of all refuses: a script that loads it is stopped before that.
		[Test]
		public void CheckedRegisters_TheCheckAsksTheInterruptHandler()
		{
			RegisterDump dump = new RegisterDump("local x = 0 " + string.Concat(Enumerable.Repeat("x = x + 1 ", 50000)) + "return x", LuaVersion.Lua52, false);
			dump.Functions[0].The("Ret1").A = dump.Functions[0].FrameSize;
			byte[] bytes = dump.Write();
			Script script = RegisterScript(LuaVersion.Lua52, false);
			StringAssert.Contains("RET1: a register the function does not have", Assert.Throws<SyntaxErrorException>(() => script.LoadStream(new MemoryStream(bytes))).Message);

			script.Globals["dump"] = DynValue.NewString("MoonSharp_dump_b64::" + Convert.ToBase64String(bytes));
			script.AllowingDumps().Options.InterruptHandler = executed => true;
			Assert.Throws<ScriptInterruptedException>(() => script.DoString("return load(dump)"));
		}

		// What a function says that it holds counts as memory before there is room for it, and what a load needed is given back.
		[Test]
		public void CheckedRegisters_TheCountsOfAFunctionCountAsMemory()
		{
			RegisterDump dump = new RegisterDump("local a = 1 return a", LuaVersion.Lua52, false);

			for (int k = 0; k < 400000; k++)
				dump.Functions[0].K.Add(new RConstant { Kind = 0 });

			byte[] many = dump.Write();
			Script script = RegisterScript(LuaVersion.Lua52, false);
			script.MemoryLimit = 4 << 20;
			var ex = Assert.Throws<ScriptRuntimeException>(() => script.LoadStream(new MemoryStream(many)));
			StringAssert.EndsWith("not enough memory", ex.Message);
			long before = script.MeasureMemory();
			byte[] whole = new RegisterDump(Program, LuaVersion.Lua52, false).Write();

			for (int k = 0; k < 20; k++)
			{
				script.CheckStream(new MemoryStream(whole));
				Assert.Throws<SyntaxErrorException>(() => script.LoadStream(new MemoryStream(whole, 0, whole.Length - 1)));
				Assert.Throws<ScriptRuntimeException>(() => script.LoadStream(new MemoryStream(many)));
			}

			Assert.Less(script.MeasureMemory() - before, 8 << 10);

			// More than the bytes that are there: refused before any room is made.
			MemoryStream cut = new MemoryStream();
			cut.Write(whole, 0, 12 + Script.VERSION.Length + 2);
			BinDumpBinaryWriter bw = new BinDumpBinaryWriter(cut, Encoding.UTF8);

			foreach (int count in new[] { 1, 0, 0, 1, 1, int.MaxValue, 0, 0 })
				bw.Write(count);

			bw.Flush();
			Assert.AreEqual("bad binary format (Invalid register code)", Assert.Throws<SyntaxErrorException>(() => script.LoadStream(new MemoryStream(cut.ToArray()))).Message);
		}

		static void RunsFromItsDump(string source, LuaVersion version, bool luau)
		{
			string expected = RegisterScript(version, luau).DoString(source).ToPrintString();
			RegisterDump dump = new RegisterDump(source, version, luau);
			Script script = RegisterScript(version, luau);
			Assert.AreEqual(expected, script.Call(script.LoadStream(new MemoryStream(dump.Write()))).ToPrintString(), source);
		}

		// a .. b .. c .. d is three Concats, and the first says that two more follow: the loop then joins the four values at
		// once. It reads no opcode of the two and writes only the last result, so the check proves what it takes for granted.
		[Test]
		public void CheckedRegisters_AJoinOfConcatsIsOneJoin()
		{
			const string source = "local a, b, c, d = ... return a .. b .. c .. d";

			foreach (LuaVersion version in new[] { LuaVersion.Lua52, LuaVersion.Lua55 })
			{
				string loaded = Changed(source, null, version);
				StringAssert.StartsWith("loaded", loaded);

				StringAssert.Contains("CONCAT: a join of more than it has", Changed(source, f => f.The("Concat").N = 7, version));
				StringAssert.Contains("CONCAT: a join of more than it has", Changed(source, f => f.The("Concat").N = -1, version));
				// The third instruction after it is the return.
				StringAssert.Contains("CONCAT: a join with what is no part of it", Changed(source, f => f.The("Concat").N = 3, version));
				// The N of a later part is for a join that starts there: the compiler stops counting at six.
				StringAssert.StartsWith("loaded", Changed(source, f => f.The("Concat", 1).N = 0, version));
				StringAssert.Contains("CONCAT: a join with what is no part of it", Changed(source, f => f.The("Concat", 1).C = 0, version));
				StringAssert.Contains("CONCAT: a join with what is no part of it", Changed(source, f => f.The("Concat", 2).Op = f.The("Ret1").Op, version));
				// The loop would take the operand before the part that writes it has run.
				StringAssert.Contains("CONCAT: a join that reads its own result", Changed(source, f => f.The("Concat", 2).B = f.The("Concat").A, version));
				// A result between is written only when the join is done piece by piece: the return reads the one of the second part.
				StringAssert.Contains("a register without a value", Changed(source, f =>
				{
					f.The("Concat", 2).A = f.The("Concat", 1).A + 1;
					f.FrameSize = Math.Max(f.FrameSize, f.The("Concat", 2).A + 1);
				}, version));

				foreach (string chain in new[]
				{
					"local a, b, c, d = 'a', 2, 'c', 4.5 return a .. b .. c .. d",
					"local t = {} for i = 1, 12 do t[i] = i end return t[1] .. t[2] .. t[3] .. t[4] .. t[5] .. t[6] .. t[7] .. t[8] .. t[9] .. t[10] .. t[11] .. t[12]",
					"local a, b = 'x', 'y' local s = a .. (b .. a) .. (a .. b .. (a .. b)) s = s .. a .. s .. b return s",
					"local m = setmetatable({}, { __concat = function(l, r) return (type(l) == 'table' and 'T' or l) .. (type(r) == 'table' and 'T' or r) end }) return 1 .. m .. 2 .. 'z' .. m",
					"local a, n = 'p', 0 for i = 1, 3 do if i == 2 then goto skip end a = a .. i .. a .. n n = n + 1 ::skip:: end return a",
				})
					RunsFromItsDump(chain, version, false);
			}
		}

		[Test]
		public void CheckedRegisters_CodeOfTheCompilerKeepsTheRules()
		{
			// Programs whose dumps a rule once refused.
			foreach (string source in new[]
			{
				// 'continue' goes past a local that the condition has in scope.
				"local n = 0 repeat n += 1 local stop = n >= 4 if not stop then continue end local unused = 1 until stop return n",
				"local n, s = 0, '' repeat n += 1 if n % 2 == 0 then continue end local a, b = n, n * 2 s = s .. a .. b until n > 5 return s",
				// 'continue' goes past a local of the body of every other loop.
				"local t, n = { 1, 2, 3 }, 0 for k, v in pairs(t) do n += 1 if n % 2 == 0 then continue end local w = k n += w end return n",
				"local n = 0 for k = 1, 5 do if k % 2 == 0 then continue end local w = function() return k end n += w() end return n",
				"local n = 0 while n < 9 do n += 1 if n % 2 == 0 then continue end local a, b = n, 2 n += a * b end return n",
				// 'goto' goes past a local to a label at the end of the block.
				"local out = {} for i = 2, 5 do if i % 2 == 0 then goto continue end local x = i * 10 out[#out + 1] = x ::continue:: end return table.concat(out, ',')",
				"local function f(n) do goto done end local a, b = n, n + 1 n = a + b ::done:: end return n, f(3)",
				// The values that wait are closed between a call and the return of all its values.
				"local log = {} local function f(...) local x <close> = setmetatable({}, { __close = function() log[#log + 1] = 'closed' end }) return ... end return select('#', f(1, nil, 3)), #log",
				"local t = { 5 } for k in pairs(t) do return k, math.type(k) end",
			})
				RunsFromItsDump(source, LuaVersion.Lua55, true);

			// A third of the instructions of the inner function are the target of a jump: the check holds a state for each.
			string chain = @"local log = {} local function P(...) log[#log + 1] = select(""#"", ...) end local function L(i, v) P(""L"", i) return v end local function N() end local function two() return nil, true end local un, u = 0 local o = setmetatable({}, { __index = function(t, k) if k == ""m"" then return function() return nil, 2 end end end }) local a, b, c, d, n, m, k = {}, """", """", 1, 2, 0, ""x"" local t = { ""s"", ""s"", x = 1, y = true, n = 1 } return pcall(function(...) local a, b, c, d, n, m, k = a, b, c, d, n, m, k t.x = "
				+ @"b or t.z ~= un or u.x or two() or 1 > #t or o:m() or t[k] or (...) == a or o:m() or (...)"
				+ @" or (function() end)() == #t or true or d or t.n >= (n + 1) or (function() end)() or 1 >= 2 or u.x"
				+ @" or 1 == (two()) or ... or (function() end)() ~= (function() end)() or ... or #t < m or o:m() or (n + 1) or b"
				+ @" or #t >= m or (n + 1) or (...) or 2 <= un or t.z or (two()) or (...) == 1 or L(5, a) or a or #t or (n + 1)"
				+ @" or un >= #t or N() or n < (n + 1) or (function() end)() or true or (function() end)() or t.n > (n + 1)"
				+ @" or n == m or un <= n or t[k] or """" or t.y or t[k] == (n + 1) or (n + 1) or t.n == (n + 1) or b == a or (...)"
				+ @" or #t or (two()) or un == u or L(8, nil) or (n + 1) ~= #t or t[k] == #t or un == u.x or m ~= 2 or 0 or t[k]"
				+ @" or t[2] or (...) or u or -n ~= b or m <= 1 or #t <= t.n or (function() end)()"
				+ " return t.x end, false)";
			RunsFromItsDump(chain, LuaVersion.Lua52, false);
			RunsFromItsDump(chain, LuaVersion.Lua55, false);

			// The body of a lambda has no statement: its first instruction is at the start of the function.
			RunsFromItsDump("local function g(z) return |a| a + z end local f = |x, y, z| x * (y + z) return g(3)(2), f(2, 3, 4)", LuaVersion.Lua52, false);
		}

		[Test]
		public void CheckedRegisters_ARegisterIsInTheFrame()
		{
			const string source = "local a = ... local b = a return b";

			StringAssert.Contains("register code: MOVE: a register the function does not have", Changed(source, f => f.The("Move").B = f.FrameSize));
			StringAssert.Contains("MOVE: a register the function does not have", Changed(source, f => f.The("Move").B = -1));
			StringAssert.Contains("MOVE: a register the function does not have", Changed(source, f => f.The("Move").A = f.FrameSize));
			// The frame is as long as the registers that the code uses, and not shorter than the locals.
			StringAssert.Contains("a register the function does not have", Changed("local a = ... return a .. a .. a", f => f.FrameSize = f.Locals));
			StringAssert.Contains("Invalid register code", Changed(source, f => f.FrameSize = f.Locals - 1));
		}

		[Test]
		public void CheckedRegisters_ARegisterHasAValueBeforeItIsRead()
		{
			// A frame starts with what other functions left in its registers.
			StringAssert.Contains("RET1: a register without a value", Changed("local a = ... return a", f => { f.The("Ret1").A = f.Locals; f.FrameSize++; }));
			// On one of two ways only.
			StringAssert.Contains("a register without a value", Changed("local a, b = ... local c if a then c = b end return c",
				f => { int temporary = f.FrameSize++; f.The("Move").A = temporary; f.The("Ret1").A = temporary; }));
			// A call takes the registers from its function on.
			StringAssert.Contains("a register without a value", Changed("local f, a = ... local b = a + 1 f(b) return b + a",
				f => { RIns call = f.The("Call"); f.Code.Last(x => x.Op == RegisterDump.Op("AddRR")).B = call.A + 1; }));
		}

		[Test]
		public void CheckedRegisters_ALocalIsReadInItsScope()
		{
			const string source = "local a = ... do local b = a + 1 a = b end return a";

			// Outside it a measurement of the memory forgets the value, and a debugger does not get it.
			StringAssert.Contains("a local outside its scope", Changed(source, f => f.Scopes.Last().To--));
			StringAssert.Contains("the scopes of the locals", Changed(source, f => f.Scopes.Reverse()));
			StringAssert.Contains("the scopes of the locals", Changed(source, f => f.Scopes.Last().Written = f.Scopes.Last().From + 1));
			StringAssert.Contains("the scopes of the locals", Changed(source, f => f.Scopes.Add(f.Scopes.Last())));
			StringAssert.Contains("a local outside its scope", Changed(source, f => f.Scopes.RemoveAt(f.Scopes.Count - 1)));
		}

		[Test]
		public void CheckedRegisters_VarArgsStayWhatTheyAre()
		{
			const string source = "local function f(a, ...) local b = a return b, ... end return f";

			// The value of '...' is a range of the value stack: no instruction takes it for a value, none writes it,
			// and those that give its values take no other register for it.
			StringAssert.Contains("MOVE: '...' as one value", Changed(source, f => f.The("Move").B = f.VarArgs, function: 1));
			StringAssert.Contains("MOVE: a store into '...'", Changed(source, f => f.The("Move").A = f.VarArgs, function: 1));
			StringAssert.Contains("VARARG: not '...'", Changed(source, f => f.The("VarArg").B = 0, function: 1));
			StringAssert.Contains("'...' without its scope", Changed(source, f => f.Scopes.RemoveAll(s => s.Local == f.VarArgs), function: 1));
			StringAssert.Contains("'...' without its scope", Changed(source, f => f.Scopes.First(s => s.Local == f.VarArgs).To = f.Code.Count - 1, function: 1));
			StringAssert.Contains("a statement that starts with a local without a value", Changed(source, f => f.VarArgs = -1, function: 1));
			StringAssert.Contains("a parameter in the place of '...'", Changed(source, f => f.VarArgs = 0, function: 1));
		}

		[Test]
		public void CheckedRegisters_ConstantsAndUpvaluesExist()
		{
			StringAssert.Contains("LOADK: a constant the function does not have", Changed("local a = 'x' return a", f => f.The("LoadK").B = f.K.Count));
			StringAssert.Contains("LOADK: a constant the function does not have", Changed("local a = 'x' return a", f => f.The("LoadK").B = -1));
			StringAssert.Contains("an upvalue the function does not have", Changed("local a = 1 return function() return a end", f => f.The("GetUpval").B = 2, function: 1));
			StringAssert.Contains("a name twice in a constructor", Changed("local a = ... return { x = a, y = a }", f => f.Names[0].Keys[1] = "x"));
			StringAssert.Contains("a constant that no script of this format writes", Changed("local a = 'x' return a",
				f => { f.K[0].Kind = RegisterDump.SMALL_INTEGER; f.K[0].Value = 1; }));
			StringAssert.Contains("Invalid register code", Changed("local a = 'x' return a", f => f.K[0].Kind = 9)); // no kind of constant
		}

		[Test]
		public void CheckedRegisters_WhatIsReadAsANumberIsOne()
		{
			// The loop reads these without a look at what they are.
			StringAssert.Contains("not a number of the function", Changed("local a = ... return a + 1.5",
				f => { f.K[0].Kind = RegisterDump.STRING; f.K[0].Value = "x"; }));
			StringAssert.Contains("LOADN: not a number of the function", Changed("local a = 2.5 return a",
				f => { f.K[0].Kind = RegisterDump.STRING; f.K[0].Value = "x"; }));

			const string loop = "local s = 0 for i = 1, 10 do s = s + i end return s";
			StringAssert.Contains("FORPREP: not the three numbers of a for", Changed(loop, f => f.The("LoadN", 2).Op = RegisterDump.Op("LoadNil")));
			StringAssert.Contains("not the three numbers of a for", Changed(loop, f => f.The("ForLoop").A--));
			// What the body does to them counts as well.
			StringAssert.Contains("FORLOOP: not the three numbers of a for", Changed(loop, f => f.The("AddRR").A = f.The("ForLoop").A + 1));
		}

		[Test]
		public void CheckedRegisters_OnlyANewTableIsFilledAsOne()
		{
			// The instructions of a constructor write into the table without a look at what it is, and past its metatable.
			StringAssert.Contains("INITARRAY: not the table of a constructor", Changed("local function f(a) local t = { 1, 2, a } return t end return f",
				f => f.The("InitArray").A = 0, function: 1));
			StringAssert.Contains("INITFIELD: not the table of a constructor", Changed("local function f(a, k) local t = { [k] = a } return t end return f",
				f => f.The("InitField").A = 0, function: 1));
			// A table that the program has had in its hands is no longer one.
			StringAssert.Contains("not the table of a constructor", Changed("local function f(a, g) local t = { 1, g(a) } return t end return f",
				f => { RIns move = f.The("Move"); move.B = f.The("NewTable").A; }, function: 1));
		}

		[Test]
		public void CheckedRegisters_AllValuesGoToTheNextInstruction()
		{
			const string source = "local f, g = ... if f then return f(g()) end";

			// "All the values" of a call lie above the frame, where only the instruction after it finds them.
			StringAssert.Contains("takes values that the instruction before it did not leave there", Changed("local f, g = ... local t = {g()} return t", f => f.The("Call").C = 1));
			StringAssert.Contains("takes values that the instruction before it did not leave there", Changed("local f, g = ... local t = {g()} return t", f => f.Code.Insert(f.At("Call") + 1, f.The("Move").Copy())));
			StringAssert.Contains("a call where the locals are", Changed("local f, a = ... f(a) return a", f => f.The("Call").A = 0));
			StringAssert.Contains("no values", Changed("local a, b = ... return `{a}-{b}`", f => f.The("JoinStr").C = 0, luau: true));
		}

		[Test]
		public void CheckedRegisters_CachesAndPositionsAreOfTheFunction()
		{
			const string source = "local t = ... t.y = t.x return t.x";

			// What a cache keeps of a userdata's member for a read is not what a store needs.
			StringAssert.Contains("GETFIELD: not a cache of its own", Changed(source, f => f.The("GetField", 1).C = f.The("GetField").C));
			StringAssert.Contains("SETFIELD: not a cache of its own", Changed(source, f => f.The("SetField").B = f.The("GetField").C));
			StringAssert.Contains("GETFIELD: not a cache of its own", Changed(source, f => f.The("GetField").C = -1));
			StringAssert.Contains("GETFIELD: not a cache of its own", Changed(source, f => f.The("GetField").C = f.Keys.Count));

			// Without locations there is one position. The others are out of the table.
			StringAssert.Contains("Invalid register code", Changed(source, f => f.The("Ret1").Position = 1));
			StringAssert.Contains("Invalid register code", Changed(source, f => f.The("Ret1").Position = -1));
			StringAssert.Contains("Invalid register code", Changed(source, f => f.Statements[1].Position = 1));
			StringAssert.Contains("Invalid register code", Changed(source, f => f.Statements[1].Position = -1));
		}

		// A function has the ones that are written in it, and each has one function around it.
		[Test]
		public void CheckedRegisters_FunctionsLieInsideEachOther()
		{
			const string source = "local a, b = ... local f = function() return a end local g = function(...) local x = ... return function() return x, b end end return f, g";

			StringAssert.Contains("CLOSURE: a function that is not in this one", Changed(source, f => f.The("Closure").B = 2));
			StringAssert.Contains("CLOSURE: a function that is not in this one", Changed(source, f => f.The("Closure").B = -1));
			StringAssert.Contains("CLOSURE: a function that is not in this one", Changed(source, f => f.The("Closure").C = -1));
			StringAssert.Contains("Invalid register code", Changed(source, null, whole: d => d.Functions.RemoveAt(3)));
			StringAssert.Contains("Invalid register code", Changed(source, null, whole: d => d.Functions.Add(d.Functions[3])));
			StringAssert.Contains("Invalid register code", Changed(source, null, whole: d => d.Functions.Clear()));
			StringAssert.Contains("Invalid register code", Changed(source, f => f.Functions.Add(new List<int>()), function: 3));
			// One more in the first function is taken for the next one, which needs an upvalue.
			StringAssert.Contains("an upvalue the function does not have", Changed(source, f => f.Functions.Add(new List<int>())));

			// Only the first can be a chunk, which takes _ENV from its upvalue.
			StringAssert.Contains("Invalid register code", Changed(source, f => f.IsChunk = true, function: 1));
			StringAssert.Contains("Invalid register code", Changed(source, null, whole: d => d.HasUpvalues = false));

			// What a function takes is a local or an upvalue of the one around it, and never '...'.
			StringAssert.Contains("Invalid register code", Changed(source, f => f.Functions[0][0] = 2 * f.Locals));
			StringAssert.Contains("Invalid register code", Changed(source, f => f.Functions[0][0] = -2));
			StringAssert.Contains("Invalid register code", Changed(source, f => f.Functions[0][0] = 2 * f.VarArgs));
			StringAssert.Contains("Invalid register code", Changed(source, f => f.Functions[0][0] = 2 * 1 + 1));
			StringAssert.Contains("an upvalue the function does not have", Changed(source, f => f.Functions[0].Clear()));

			// It has a value when the function is made.
			StringAssert.Contains("CLOSURE: a local outside its scope", Changed(source, f => f.Functions[0][0] = 2 * (f.Locals - 1)));
		}

		// The way of 'continue' goes over a local, a return has values ready while a <close> runs, and a long condition takes more than
		// the check may use: the dumps of these were refused. The last one loads without register code for that function.
		[Test]
		public void CheckedRegisters_WhatAScriptWritesLoads()
		{
			string terms = string.Join(" or ", Enumerable.Range(0, 400).Select(i => "t[" + i + "] == n or x" + i % 7));

			foreach (string source in new[]
			{
				"local n = 0 while n < 6 do n = n + 1 if n < 4 then goto continue end local u = n ::continue:: end return n",
				"local n = 0 for i = 1, 5 do if i < 4 then goto continue end local u = i n = n + u ::continue:: end return n",
				"local n = 0 for _, i in ipairs({ 1, 2, 3 }) do if i < 3 then goto continue end local u = i local f = function() return u end n = n + f() ::continue:: end return n",
				"local x = 1 do local y <close> = setmetatable({}, { __close = function() x = 2 end }) return x, (function(...) return ... end)(3, 4) end",
				"local t, n = {}, 5 local v = " + terms + " or 7 return v",
				// Returns, breaks and gotos inside and outside of the blocks that close.
				@"local n = 0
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
				return f(0) .. f(1) .. f(2) .. f(3) .. f(9) .. n",
			})
			{
				RunsFromItsDump(source, LuaVersion.Lua55, false);
			}
		}

		[Test]
		public void CheckedRegisters_TheCodeStaysInside()
		{
			const string source = "local a = ... if a then a = 1 end return a";

			StringAssert.Contains("a jump out of the function", Changed(source, f => f.The("JmpIfNot").C = f.Code.Count));
			StringAssert.Contains("a jump out of the function", Changed(source, f => f.The("JmpIfNot").C = -2 - f.At("JmpIfNot")));

			// The far ones have B and C as one number: of the instruction, or of the constant.
			Action<RFunction, int> farJump = (f, target) => { RIns jump = f.The("Jmp"); jump.Op = RegisterDump.Op("JmpX"); jump.B = (short)target; jump.C = target >> 16; };
			const string both = "local a = ... if a then a = 1 else a = 2 end return a";
			StringAssert.Contains("loaded", Changed(both, f => farJump(f, f.At("Jmp") + 1 + f.The("Jmp").C)));
			StringAssert.Contains("a jump out of the function", Changed(both, f => farJump(f, f.Code.Count)));
			StringAssert.Contains("a jump out of the function", Changed(both, f => farJump(f, -1)));
			StringAssert.Contains("a jump out of the function", Changed(both, f => farJump(f, 1 << 16)));
			StringAssert.Contains("loaded", Changed("local a = 'x' return a", f => f.The("LoadK").Op = RegisterDump.Op("LoadKX")));
			StringAssert.Contains("LOADKX: a constant the function does not have", Changed("local a = 'x' return a", f => { f.The("LoadK").B = f.K.Count; f.The("LoadK").Op = RegisterDump.Op("LoadKX"); }));
			StringAssert.Contains("LOADKX: a constant the function does not have", Changed("local a = 'x' return a", f => { f.The("LoadK").C = 1; f.The("LoadK").Op = RegisterDump.Op("LoadKX"); }));
			StringAssert.Contains("LOADKX: a constant the function does not have", Changed("local a = 'x' return a", f => { f.The("LoadK").B = f.The("LoadK").C = -1; f.The("LoadK").Op = RegisterDump.Op("LoadKX"); }));
			StringAssert.Contains("code that runs past its end", Changed("local a = ... if a then a = 1 end", f => f.The("Ret0").Op = RegisterDump.Op("LoadNil")));
			StringAssert.Contains("an unknown instruction", Changed(source, f => f.Code[0].Op = 250));
			StringAssert.Contains("not an instruction of this format", Changed("local a = ... return a + 1", f => f.Code[f.Code.Count - 2].Op = RegisterDump.Op("AddI")));
		}

		// The flags of a dump say which language it is in, and it has no instructions that only another one writes.
		[Test]
		public void CheckedRegisters_InstructionsAreOfTheLanguage()
		{
			const string no = "not an instruction of this format";

			foreach (string op in new[] { "AddI", "Bits", "FloorDivRR", "JoinStr" })
				StringAssert.Contains(no, Changed("local a, b = ... local c = a + b return c", f => f.The("AddRR").Op = RegisterDump.Op(op)), op);

			foreach (string op in new[] { "ForPrep", "FloorDivRR", "JoinStr" })
				StringAssert.Contains(no, Changed("local s = 0 for i = 1, 3 do s = i end return s", f => f.The("ForPrepI").Op = RegisterDump.Op(op), LuaVersion.Lua55), op);

			StringAssert.Contains(no, Changed("for k, v in pairs({ 1, 2 }) do end", f => f.The("ForEachPrep").N = 1));

			// Luau's loop over a table keeps a function of the interpreter in the register of the iterator, which believes that the loop called it.
			foreach (LuaVersion version in new[] { LuaVersion.Lua52, LuaVersion.Lua55 })
			{
				const string loop = "local got for k, v in { 1, 2 } do got = k end return got";
				StringAssert.Contains("MOVE: takes the iterator of a loop", Changed(loop, f => f.The("Move").B = f.The("ForEach").A, version, luau: true));
				StringAssert.Contains("the chunk was compiled with Luau syntax", Assert.Throws<SyntaxErrorException>(() =>
					RegisterScript(version, false).LoadStream(new MemoryStream(new RegisterDump(loop, version, true).Write()))).Message);
				RunsFromItsDump(loop, version, true);
			}
		}

		[Test]
		public void CheckedRegisters_AGenericForCallsItsIterator()
		{
			const string source = "local t, n = ..., 0 for k, v in pairs(t) do n = n + v end return n";

			StringAssert.Contains("without the call of its iterator", Changed(source, f => f.The("IterCall").Op = RegisterDump.Op("LoadNil")));
			StringAssert.Contains("the call of an iterator outside its loop", Changed(source, f =>
			{
				int at = f.At("IterTest") + 1;
				f.Code.Insert(at, f.The("IterCall").Copy());

				// The jumps over it go where they did, and the statements behind it start there: the checker looks at them first.
				f.The("ForEach").C++;
				f.The("IterTest").C++;
				f.The("Jmp").C--;

				foreach (var statement in f.Statements)
				{
					if (statement.Pc >= at)
						statement.Pc++;
				}
			}));

			// 130 variables: the number is in the call.
			string many = "local t, n = ..., 0 for " + string.Join(", ", new string[130].Select((x, k) => "v" + k).ToArray()) + " in pairs(t) do n = n + v1 end return n";
			StringAssert.Contains("without the call of its iterator", Changed(many, f => f.The("ForEach").N--));
			StringAssert.Contains("without the call of its iterator", Changed(many, f => f.The("IterCall").C = 126));
			StringAssert.Contains("registers the function does not have", Changed(many, f => f.The("IterCall").C = 20000));
			StringAssert.Contains("without a value", Changed(many.Replace("v1 end", "v129 end"), f => f.The("IterCall").C = 129));
		}

		// More than 120 arguments are open values: all of them have a value, and the call takes them where they are.
		[Test]
		public void CheckedRegisters_OpenArgumentsHaveValues()
		{
			string source = "local f = ... return f(" + string.Join(", ", new string[121].Select((x, k) => "f").ToArray()) + ")";

			StringAssert.Contains("register code", Changed(source, f => f.The("Open").B++));
			StringAssert.Contains("register code", Changed(source, f => f.The("Open").A++));
			StringAssert.Contains("register code", Changed(source, f => f.The("Open").A--));
			StringAssert.Contains("a negative count", Changed(source, f => f.The("Open").N = 2));
			StringAssert.Contains("takes values that the instruction before it did not leave there", Changed(source, f => f.The("Open").N = 1));
		}

		// { f(), x = v }: all the values of f are one value until the table takes them, and no other instruction can have it.
		[Test]
		public void CheckedRegisters_SeveralValuesAsOneGoWhereTheyBelong()
		{
			const string source = "local f, a = ... local t = { a, f(), x = f(a) } return t, a";

			StringAssert.Contains("takes values that the instruction before it did not leave there", Changed(source, f => f.The("Pack").B++));
			StringAssert.Contains("takes values that the instruction before it did not leave there", Changed(source, f => f.Code[f.At("Pack") - 1].C = 1));
			StringAssert.Contains("values where the locals are", Changed(source, f => f.The("Pack").A = 1));
			StringAssert.Contains("INITNAME: takes several values as one", Changed(source, f => f.The("InitName").C = f.The("Pack").A));
			StringAssert.Contains("INITARRAY: takes several values as one", Changed(source, f => f.The("InitArray").N = 0));
			StringAssert.Contains("INITARRAY: takes several values as one", Changed(source, f => { f.The("InitArray").B = f.The("Pack").A; f.FrameSize += 2; }));
			StringAssert.Contains("CALL: takes several values as one", Changed("local f, a = ... local t = { f(), x = f(a), y = a } return t",
				f => f.Code.Insert(f.At("Pack") + 1, new RIns { Op = RegisterDump.Op("Call"), A = f.The("Pack").A })));

			const string target = "local f, a = ... a, a[f()] = 1, 2 return a";
			StringAssert.Contains("SETTABLEM: takes values that the instruction before it did not leave there", Changed(target, f => f.The("SetTableM").N = 0));
			StringAssert.Contains("SETTABLEM: not several values as one", Changed(target, f => f.The("SetTableM").B--));
			StringAssert.Contains("SETTABLEM: unknown kind", Changed(target, f => f.The("SetTableM").N = 2));
			StringAssert.Contains("SETTABLE: takes several values as one", Changed(target, f => f.The("SetTableM").Op = RegisterDump.Op("SetTable")));
		}

		[Test]
		public void CheckedRegisters_AStatementStartsWithTheRegistersThatItSays()
		{
			const string source = "local a, f = ... local b = f(a) + 1 a = b * 2 return a";
			const string loop = "local t, s = ..., 0 for i = 1, 10 do s = s + i end for _, v in ipairs(t) do s = s + v end return s";

			// A checkpoint clears the temporaries above the number of the statement: the code that still reads one is refused.
			for (int less = 1; less <= 3; less++)
			{
				StringAssert.Contains("not the three numbers of a for", Changed(loop, f => f.Statements.First(s => s.Temporaries == 3).Temporaries -= less));
				StringAssert.Contains("a register without a value", Changed(loop, f => f.Statements.Last(s => s.Temporaries == 3).Temporaries -= less));
			}

			// It keeps one more than it must: no harm.
			StringAssert.Contains("loaded", Changed(source, f => { f.Statements[1].Temporaries++; f.FrameSize++; }));
			StringAssert.Contains("Invalid register code", Changed(source, f => f.Statements[1].Temporaries = f.FrameSize));
			StringAssert.Contains("Invalid register code", Changed(source, f => f.Statements[1].Temporaries = -1));

			StringAssert.Contains("a statement that starts with a local without a value", Changed("local a, c = ... local b = c a = c return a", f => f.The("Move").A = 3));
			StringAssert.Contains("the starts of the statements", Changed(source, f => f.Statements[1].Pc = f.Statements[2].Pc + 1));
			StringAssert.Contains("the starts of the statements", Changed(source, f => f.Statements[1].Pc = f.Code.Count));
		}

		// The end of a function has a rule for what waits to be closed, the end of a block has none: each time around such a loop lets one
		// more wait, until the memory limit ends it.
		[Test]
		public void CheckedRegisters_WhatWaitsToBeClosedCountsAsMemory()
		{
			RegisterDump dump = new RegisterDump("local m = ... while true do local c <close> = m end", LuaVersion.Lua55, false);
			RIns close = dump.Functions[0].The("CloseFrom");
			close.Op = RegisterDump.Op("Jmp");
			close.C = 0;

			Script script = RegisterScript(LuaVersion.Lua55, false);
			script.MemoryLimit = 4 << 20;
			script.Globals["dump"] = script.LoadStream(new MemoryStream(dump.Write()));

			DynValue r = script.DoString("return select(2, pcall(dump, setmetatable({}, { __close = function() end })))");
			StringAssert.EndsWith("not enough memory", r.String);
		}

		[Test]
		public void CheckedRegisters_AValueThatWaitsIsClosed()
		{
			const string source = "local a = ... do local x <close> = a a = 1 end return a";

			StringAssert.Contains("a value still waits to be closed", Changed(source, f => { int at = f.At("CloseFrom"); f.Code[at].Op = RegisterDump.Op("Jmp"); f.Code[at].C = 0; }, LuaVersion.Lua55));

			// The key: which local it is, for the name in an error.
			StringAssert.Contains("a key of no local", Changed(source, f => f.The("ToClose").B = -1, LuaVersion.Lua55));
			StringAssert.Contains("a key of no local", Changed(source, f => f.The("ToClose").B = 2 * f.Locals, LuaVersion.Lua55));
			StringAssert.Contains("a value still waits to be closed", Changed(source, f => f.The("ToClose").B = 0, LuaVersion.Lua55));
			StringAssert.Contains("a register without a value", Changed("global x = 1 return x", f => f.The("GlobalDef").B = f.FrameSize++, LuaVersion.Lua55));
			StringAssert.Contains("a constant the function does not have", Changed("global x = 1 return x", f => f.The("GlobalDef").B = -1 - f.K.Count, LuaVersion.Lua55));
		}
	}
}
