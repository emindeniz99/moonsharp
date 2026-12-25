using System;
using System.Collections.Generic;
using MoonSharp.Interpreter.Interop;
using NUnit.Framework;

namespace MoonSharp.Interpreter.Tests.EndToEnd
{
	/// <summary>
	/// Methods, properties and fields of C# objects from both engines: register code goes a shorter way to them than stack
	/// code, and a script and the C# code must not see it.
	/// </summary>
	[TestFixture]
	public class RegisterMemberTests
	{
		public class Probe
		{
			public readonly List<string> Log = new List<string>();
			public Script Script;
			public DynValue Function;
			public int Field = 3;
			public int Reads, Writes;
			int m_Hp = 10;

			public int Hp { get { Reads++; return m_Hp; } set { Writes++; m_Hp = value; } }
			public string Text { get; set; }
			public int ReadOnly { get { return 1; } }
			public int Bad { get { throw new InvalidOperationException("get"); } set { throw new InvalidOperationException("set"); } }

			// A getter and a setter that run Lua, so deep that the value stack and the frames move.
			public int Deep { get { return (int)Script.Call(Function, 300).Number; } set { m_Hp = (int)Script.Call(Function, value).Number; } }

			public DynValue Pair { get { return DynValue.NewTuple(DynValue.NewNumber(1), DynValue.NewNumber(2)); } }
			public DynValue None { get { return DynValue.Void; } }

			public string Echo(string s) { return s; }
			public int Add(int a, int b) { return a + b; }
			public string Over(int a) { return "int"; }
			public string Over(string a) { return "string"; }
			public void Quiet() { Log.Add("quiet"); }
			public DynValue Two() { return DynValue.NewTuple(DynValue.NewNumber(1), DynValue.NewNumber(2)); }
			public DynValue Nothing() { return DynValue.Void; }
			public DynValue Tail(DynValue f) { return DynValue.NewTailCallReq(f, DynValue.NewNumber(4)); }
			public int Call(int n) { return (int)Script.Call(Function, n).Number; }
			public void Fail(string text) { throw new InvalidOperationException(text); }
			public void LuaFail() { throw new ScriptRuntimeException("from C#"); }
			public object Null() { return null; }
			public Probe Self() { return this; }
			public int Count(params int[] values) { return values.Length; }
			public int Count(Table t) { return 1; }
			public static int Twice(int n) { return n * 2; }
		}

		static void InBothEngines(Action<string, Script, Probe> test)
		{
			foreach (LuaVersion version in new[] { LuaVersion.Lua55, LuaVersion.Lua52 })
				foreach (InteropAccessMode mode in new[] { InteropAccessMode.Reflection, InteropAccessMode.LazyOptimized })
					foreach (bool registers in new[] { false, true })
						using (new RegistrySnapshot(typeof(Probe)))
						{
							UserData.RegisterType<Probe>(mode);
							var script = new Script(version);
							script.Options.RegisterVm = registers;
							var probe = new Probe { Script = script };
							script.Globals["p"] = probe;
							probe.Function = script.DoString("local function deep(n) if n == 0 then return 0 end return 1 + deep(n - 1) end return deep");
							test(version + " " + mode + (registers ? " registers: " : " stack: "), script, probe);
						}
		}

		static string Run(Script script, string code)
		{
			DynValue result = script.DoString("local function f() " + code + " end return f()");
			var texts = new List<string>();

			foreach (DynValue v in result.Type == DataType.Tuple ? result.Tuple : new[] { result })
				texts.Add(v.Type == DataType.Number ? v.Number.ToString() : v.ToPrintString());

			return string.Join(" ", texts.ToArray());
		}

		[Test]
		public void RegisterMembers_EachAccessRunsOnce()
		{
			InBothEngines((mode, script, p) =>
			{
				Assert.AreEqual("10 11 5", Run(script, "local p = p local a = p.Hp p.Hp = 11 local b = p.Hp p.Field = 5 return a, b, p.Field"), mode);
				Assert.AreEqual(2, p.Reads, mode);
				Assert.AreEqual(1, p.Writes, mode);
				Assert.AreEqual("200", Run(script, "local p, n = p, 0 for i = 1, 200 do p.Hp = i n = p.Hp end return n"), mode);
				Assert.AreEqual(202, p.Reads, mode);
				Assert.AreEqual(201, p.Writes, mode);
			});
		}

		[Test]
		public void RegisterMembers_ResultsOfEveryKind()
		{
			InBothEngines((mode, script, p) =>
			{
				Assert.AreEqual("5 int string nil 8", Run(script, "local p = p p:Quiet() return p:Add(2, 3), p:Over(1), p:Over('x'), p:Null(), p:Self():Twice(4)"), mode);
				Assert.AreEqual("quiet", string.Join(" ", p.Log.ToArray()), mode);
				Assert.AreEqual("1 2", Run(script, "local p = p return p:Two()"), mode);
				Assert.AreEqual("1 nil", Run(script, "local p = p local a, b = (p:Two()) return a, b"), mode);
				Assert.AreEqual("1 2 nil", Run(script, "local p = p local a, b, c = p:Two() return a, b, c"), mode);
				Assert.AreEqual("nil nil", Run(script, "local p = p local a = p:Nothing() local b = p:Quiet() return a, b"), mode);
				Assert.AreEqual("0", Run(script, "local p = p return select('#', p:Nothing())"), mode);
				Assert.AreEqual("40", Run(script, "local p = p local x = p:Tail(function(n) return n * 10 end) return x"), mode);
				Assert.AreEqual("3 0 70", Run(script, "local p, t = p, {} for i = 1, 70 do t[i] = i end return p:Count(1, 2, 3), p:Count(), p:Count(table.unpack(t))"), mode);
				Assert.AreEqual("1", Run(script, "local p = p local x = p.Pair return x"), mode);
				Assert.AreEqual("nil", Run(script, "local p = p local x = p.None return x"), mode);
				Assert.AreEqual("text nil", Run(script, "local p = p p.Text = 'text' local a = p.Text p.Text = nil return a, p.Text"), mode);
			});
		}

		// Functions bound to a class or an object, called with '.' and ':' and from other places.
		[Test]
		public void RegisterMembers_BoundFunctions()
		{
			InBothEngines((mode, script, p) =>
			{
				script.Globals["P"] = UserData.CreateStatic<Probe>();
				Assert.AreEqual("8 8 8 5 5", Run(script, "local P, p, f = P, p, P.Twice return P.Twice(4), f(4), p.Twice(4), p.Add(2, 3), p:Add(2, 3)"), mode);
				Assert.AreEqual("180", Run(script, "local P, n = P, 0 for i = 1, 9 do n = n + P.Twice(i) + P.Twice(i) end return n"), mode);

				foreach (ColonOperatorBehaviour colon in new[] { ColonOperatorBehaviour.TreatAsColon, ColonOperatorBehaviour.TreatAsDot, ColonOperatorBehaviour.TreatAsDotOnUserData })
				{
					script.Options.ColonOperatorClrCallbackBehaviour = colon;
					string[] outcomes = new string[4];
					string[] codes = { "return p:Add(2, 3)", "local t = { Add = p.Add } return t.Add(2, 3)", "local t = { Add = p.Add } return t:Add(3)", "local P = P return P:Twice(4)" };

					for (int k = 0; k < codes.Length; k++)
					{
						try { outcomes[k] = Run(script, codes[k]); }
						catch (ScriptRuntimeException ex) { outcomes[k] = ex.Message; }
					}

					string key = mode.Substring(0, mode.LastIndexOf(' ')) + colon, expected;

					if (s_Colon.TryGetValue(key, out expected))
						Assert.AreEqual(expected, string.Join("|", outcomes), mode + colon);
					else
						s_Colon.Add(key, string.Join("|", outcomes));
				}
			});

			s_Colon.Clear();
		}

		static readonly Dictionary<string, string> s_Colon = new Dictionary<string, string>();

		// A coroutine that yields in a Lua function which C# asked the VM to call, and one that C# calls itself.
		[Test]
		public void RegisterMembers_InsideACoroutine()
		{
			InBothEngines((mode, script, p) =>
			{
				Assert.AreEqual("7 40 9", Run(script, @"local p = p local co = coroutine.wrap(function(a) local x = p:Tail(function(n) local r = coroutine.yield(a) return n * r end)
					coroutine.yield(x) return p:Add(4, 5) end) return co(7), co(10), co()"), mode);
				Assert.AreEqual("false", Run(script, "local p = p local co = coroutine.create(function() p:Call(1) end) p.Function = function() coroutine.yield() end return (coroutine.resume(co))"), mode);
				Assert.AreEqual("5", Run(script, "return p:Add(2, 3)"), mode);
			});
		}

		// The handler is asked and the count goes on in and after calls of C#.
		[Test]
		public void RegisterMembers_CanBeInterrupted()
		{
			InBothEngines((mode, script, p) =>
			{
				script.Options.InterruptHandler = n => n > 100000;
				Assert.Throws<ScriptInterruptedException>(() => Run(script, "local p = p while true do p:Add(1, 2) p.Hp = p.Hp end"), mode);
				script.Options.InterruptHandler = null;
				Assert.AreEqual("5", Run(script, "return p:Add(2, 3)"), mode);
			});
		}

		// The handler runs between the return of the method and the arrival of its result.
		[Test]
		public void RegisterMembers_AnInterruptHandlerThatRunsLuaKeepsTheResult()
		{
			InBothEngines((mode, script, p) =>
			{
				script.Globals["long"] = new string('x', 200000);
				DynValue other = script.DoString("local p = p return function() return p:Add(1, 2) .. string.format('%d', 7) .. #string.rep('ab', 3) end");
				int calls = 0;
				bool inside = false;
				script.Options.InterruptHandler = n =>
				{
					if (!inside)
					{
						inside = true;
						calls++;
						Assert.AreEqual("376", script.Call(other).String, mode);
						inside = false;
					}
					return false;
				};
				Assert.AreEqual("nil", Run(script, @"local p, long, rep, wrong = p, long, string.rep
					for i = 1, 20 do local s = p:Echo(long) if s ~= long then wrong = i end s = rep(long, 1) if s ~= long then wrong = -i end end return wrong"), mode);
				script.Options.InterruptHandler = null;
				Assert.Greater(calls, 20, mode);
			});
		}

		// What a call was given and gave can be collected when nothing of the script has it.
		[Test]
		public void RegisterMembers_LetGoOfArgumentsAndResults()
		{
			InBothEngines((mode, script, p) =>
			{
				var weak = new List<WeakReference>();
				script.Globals["make"] = DynValue.NewCallback((c, a) => { var t = new Table(script); weak.Add(new WeakReference(t)); return DynValue.NewTable(t); });
				script.Globals["count"] = DynValue.NewCallback((c, a) =>
				{
					GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
					int alive = 0;
					foreach (WeakReference w in weak) if (w.IsAlive) alive++;
					return DynValue.NewNumber(alive);
				});
				double alive1 = double.Parse(Run(script, "local p = p for i = 1, 50 do p:Count(make()) end return count()"));
				Assert.LessOrEqual(alive1, 3, mode);
			});
		}

		[Test]
		public void RegisterMembers_CSharpThatRunsLua()
		{
			InBothEngines((mode, script, p) =>
			{
				Assert.AreEqual("a 300 b", Run(script, "local p, a, b = p, 'a', 'b' local x = p.Deep return a, x, b"), mode);
				Assert.AreEqual("a 250 b", Run(script, "local p, a, b = p, 'a', 'b' p.Deep = 250 return a, p.Hp, b"), mode);
				Assert.AreEqual("a 400 b", Run(script, "local p, a, b = p, 'a', 'b' local x = p:Call(400) return a, x, b"), mode);
			});
		}

		[Test]
		public void RegisterMembers_ErrorsAreTheSame()
		{
			var seen = new Dictionary<string, string>();

			InBothEngines((mode, script, p) =>
			{
				foreach (string code in new[] { "p:Add('x', 1)", "p:Add()", "p:Missing()", "return p.Missing", "p.Missing = 1", "p.ReadOnly = 1", "p.Hp = 'x'", "p.Hp = {}",
					"p:LuaFail()", "p:Fail('C#')", "return p.Bad", "p.Bad = 1", "local ok, e = pcall(function() p:LuaFail() end) return tostring(e)",
					"local ok, e = pcall(function() p.Hp = {} end) return tostring(e)" })
				{
					string outcome;

					try
					{
						outcome = "returned " + Run(script, "local p = p " + code);
					}
					catch (InterpreterException ex)
					{
						outcome = ex.DecoratedMessage + "\n" + Trace(ex);
					}
					catch (InvalidOperationException ex)
					{
						outcome = "C# " + ex.Message;
					}

					string key = mode.Substring(0, mode.LastIndexOf(' ')) + code, expected;

					if (seen.TryGetValue(key, out expected))
						Assert.AreEqual(expected, outcome, mode + code);
					else
						seen.Add(key, outcome);

					// The script goes on after it.
					Assert.AreEqual("5", Run(script, "local p = p return p:Add(2, 3)"), mode + code);
				}
			});
		}

		static string Trace(InterpreterException ex)
		{
			var frames = new List<string>();

			if (ex.CallStack != null)
				foreach (var frame in ex.CallStack)
					frames.Add(frame.Name + " " + (frame.Location != null ? frame.Location.FromLine + ":" + frame.Location.FromChar : ""));

			return string.Join(" < ", frames.ToArray());
		}

		public class Named
		{
			public string Hp { get { return "property"; } set { Log += "property=" + value; } }
			public string Log = "";
			public string this[string key] { get { return "indexer " + key; } set { Log += key + "=" + value; } }
			public string Say() { return "method"; }
		}

		// o.Hp is the property and o["Hp"] the indexer.
		[Test]
		public void RegisterMembers_BracketsAreTheIndexer()
		{
			InBothEngines((mode, script, p) =>
			{
				using (new RegistrySnapshot(typeof(Named)))
				{
					UserData.RegisterType<Named>();
					var named = new Named();
					script.Globals["n"] = named;

					for (int k = 0; k < 2; k++)
						Assert.AreEqual("property indexer Hp indexer Say method", Run(script, "local n = n local a, b, c = n.Hp, n['Hp'], n['Say'] return a, b, c, n.Say()"), mode);

					script.DoString("local function f() local n = n n.Hp = 1 n['Hp'] = 2 end f() f()");
					Assert.AreEqual("property=1Hp=2property=1Hp=2", named.Log, mode);
				}
			});
		}

		// One instruction meets objects of different types, a descriptor that changes, and what is no C# object.
		[Test]
		public void RegisterMembers_ThePlaceMeetsOtherObjects()
		{
			InBothEngines((mode, script, p) =>
			{
				script.DoString("function get(o) return o.Field end function set(o, v) o.Field = v end function add(o) return o:Add(1, 2) end");
				Assert.AreEqual("3 7 3 nil", Run(script, "local t = { Field = 7 } return get(p), get(t), get(p), get({})"), mode);
				Assert.AreEqual("8 9", Run(script, "local t = {} set(p, 8) set(t, 9) set(p, 8) return get(p), get(t)"), mode);
				Assert.AreEqual("3 table 3", Run(script, "return add(p), add({ Add = function() return 'table' end }), add(p)"), mode);

				var descriptor = (StandardUserDataDescriptor)UserData.GetDescriptorForType<Probe>(false);
				descriptor.RemoveMember("Field");
				Assert.Throws<ScriptRuntimeException>(() => Run(script, "return get(p)"), mode);
				Assert.Throws<ScriptRuntimeException>(() => Run(script, "set(p, 1)"), mode);
			});
		}

		[Test]
		public void RegisterMembers_MemoryLimitCountsResults()
		{
			InBothEngines((mode, script, p) =>
			{
				p.Text = new string('x', 100000);
				script.MemoryLimit = 8 * 1024 * 1024;
				Assert.Throws<ScriptRuntimeException>(() => Run(script, "local p, t = p, {} for i = 1, 1e9 do t[i] = p:Self().Text .. i end"), mode);
			});
		}
	}
}
