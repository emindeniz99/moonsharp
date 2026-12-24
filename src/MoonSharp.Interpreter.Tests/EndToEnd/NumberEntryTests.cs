using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using MoonSharp.Interpreter.Interop;
using MoonSharp.Interpreter.Serialization;
using NUnit.Framework;

namespace MoonSharp.Interpreter.Tests.EndToEnd
{
	/// <summary>
	/// DynValue.NewNumber(5) is an integer. A Lua 5.2 script has none, so its VM has to get a float at every place where a
	/// value of C# enters. One case for each: taking the conversion out of one place fails its case.
	/// </summary>
	[TestFixture]
	public class NumberEntryTests
	{
		static DynValue Five { get { return DynValue.NewNumber(5); } }

		public class Holder
		{
			public DynValue Property { get { return Five; } }
			public DynValue Field = Five;
			public DynValue Method() { return Five; }
			public DynValue this[string key] { get { return Five; } }
			public void Out(out DynValue a, out DynValue b) { a = Five; b = Five; }
			public List<DynValue> List = new List<DynValue> { Five, Five };
		}

		class OwnDescriptor : IUserDataDescriptor
		{
			public string Name { get { return "Own"; } }
			public Type Type { get { return typeof(OwnDescriptor); } }
			public DynValue Index(Script script, object obj, DynValue index, bool isDirectIndexing) { return Five; }
			public bool SetIndex(Script script, object obj, DynValue index, DynValue value, bool isDirectIndexing) { return false; }
			public string AsString(object obj) { return "own"; }
			// MoonSharp's __iterator may be the three values themselves; the function gives its state and its control variable.
			public DynValue MetaIndex(Script script, object obj, string metaname) { return metaname == "__iterator" ? DynValue.NewTuple(Seen((string)obj == "state" ? 0 : 1), Five, Five) : null; }
			public bool IsTypeCompatible(Type type, object obj) { return type.IsInstanceOfType(obj); }
		}

		class OwnIndex : MoonSharp.Interpreter.Interop.BasicDescriptors.DispatchingUserDataDescriptor
		{
			public OwnIndex() : base(typeof(object)) { }
			public override DynValue Index(Script script, object obj, DynValue index, bool isDirectIndexing) { return Five; }
		}

		sealed class HardwiredFive : MoonSharp.Interpreter.Interop.StandardDescriptors.HardwiredDescriptors.HardwiredMemberDescriptor
		{
			public HardwiredFive() : base(typeof(DynValue), "Hardwired", false, MoonSharp.Interpreter.Interop.BasicDescriptors.MemberDescriptorAccess.CanRead) { }
			protected override DynValue GetValueImpl(Script script, object obj, ScriptExecutionContext context) { return Five; }
		}

		struct Converted { }

		static DynValue Run(Script s, string code, params object[] globals)
		{
			for (int i = 0; i < globals.Length; i += 2)
				s.Globals[(string)globals[i]] = globals[i + 1];

			return s.DoString(code);
		}

		static DynValue Callback(Func<ScriptExecutionContext, DynValue> result)
		{
			return DynValue.NewCallback((ctx, args) => result(ctx));
		}

		// A callback that gives an argument back: as a string when a Lua 5.2 script passes an integer, which the way back would hide.
		static DynValue Seen(int argument)
		{
			return DynValue.NewCallback((c, a) => a[argument].IsInteger && c.GetScript().Options.LanguageVersion == LuaVersion.Lua52 ? DynValue.NewString("an integer") : a[argument]);
		}

		static readonly Func<ScriptExecutionContext, DynValue> One = ctx => Five, Two = ctx => DynValue.NewTuple(Five, Five);

		// Each gives a value that a script got at that place.
		static readonly Dictionary<string, Func<Script, DynValue>> s_Places = new Dictionary<string, Func<Script, DynValue>>
		{
			{ "Script.Call", s => s.Call(s.LoadString("return (...)"), Five) },
			{ "Script.Call, second argument", s => s.Call(s.LoadString("return (select(2, ...))"), DynValue.Nil, Five) },
			{ "Script.Call with an array", s => s.Call(s.LoadString("return (select(5, ...))"), new[] { Five, Five, Five, Five, Five }) },
			{ "Script.Call with an array, last", s => s.Call(s.LoadString("return (select(6, ...))"), new[] { Five, Five, Five, Five, Five, Five }) },
			{ "Script.Call with a tuple", s => s.Call(s.LoadString("return (select(2, ...))"), DynValue.NewTuple(Five, Five)) },
			{ "Script.Call with a tuple that is not last", s => s.Call(s.LoadString("return (...)"), DynValue.NewTuple(Five, Five), Five) },
			{ "Script.Call with an object", s => s.Call(s.LoadString("return (...)"), (object)Five) },
			{ "Closure.Call", s => s.LoadString("return (...)").Function.Call(Five) },
			{ "Closure.Call, typed, with a tuple that is not last", s => s.LoadString("return (...)").Function.Call<DynValue, DynValue, DynValue>(DynValue.NewTuple(Five, Five), DynValue.Nil) },
			{ "Closure.Call, typed", s => s.LoadString("return (...)").Function.Call<DynValue, DynValue>(Five) },
			{ "a delegate", s => s.LoadString("return (...)").Function.ToDelegate<Func<DynValue, DynValue>>()(Five) },
			{ "a callback", s => Run(s, "return (f())", "f", Callback(One)) },
			{ "a callback in an operator", s => Run(s, "return f() + 0", "f", Callback(One)) },
			{ "a callback with several results", s => Run(s, "local a, b = f(); return b", "f", Callback(Two)) },
			{ "a callback with several results, as arguments", s => Run(s, "return (select(2, f()))", "f", Callback(Two)) },
			{ "a callback with several results, in a table", s => Run(s, "return ({ f() })[2]", "f", Callback(Two)) },
			{ "a callback with several results, the first", s => Run(s, "return (f())", "f", Callback(Two)) },
			{ "a callback with several results, in an operator", s => Run(s, "return f() + 0", "f", Callback(Two)) },
			{ "a callback with several results, returned", s => Run(s, "local function g() return f() end; local a, b = g(); return b", "f", Callback(Two)) },
			{ "a callback with a tuple in a tuple", s => Run(s, "return (f())", "f", Callback(c => DynValue.NewTuple(DynValue.NewTuple(Five, Five), Five))) },
			{ "a callback with no value among the results", s => Run(s, "local a, b = f(); return b", "f", Callback(c => DynValue.NewTuple(DynValue.Void, Five))) },
			{ "a callback, ScriptExecutionContext.Return", s => Run(s, "return (f())", "f", Callback(c => c.Return((object)Five))) },
			{ "a callback, Return of two", s => Run(s, "local a, b = f(); return b", "f", Callback(c => c.Return(Five, Five))) },
			{ "a callback with a memory limit", s => { s.MemoryLimit = 100000000; return Run(s, "local a, b = f(); return b", "f", Callback(Two)); } },
			{ "pcall of a callback", s => Run(s, "local ok, a = pcall(f); return a", "f", Callback(One)) },
			{ "pcall of a callback, second result", s => Run(s, "local ok, a, b = pcall(f); return b", "f", Callback(Two)) },
			{ "pcall of a callback, in a table", s => Run(s, "return ({ pcall(f) })[3]", "f", Callback(Two)) },
			{ "the continuation of a tail call", s => Run(s, "return (f())", "f", Callback(c => DynValue.NewTailCallReq(new TailCallData { Function = s.LoadString("return 1"), Args = new DynValue[0], Continuation = new CallbackFunction((x, args) => Five) }))) },
			{ "the continuation of a tail call, second value", s => Run(s, "local a, b = f(); return b", "f", Callback(c => DynValue.NewTailCallReq(new TailCallData { Function = s.LoadString("return 1"), Args = new DynValue[0], Continuation = new CallbackFunction((x, args) => Two(x)) }))) },
			{ "the error handler of a tail call", s => Run(s, "return (f())", "f", Callback(c => DynValue.NewTailCallReq(new TailCallData { Function = s.LoadString("error('x')"), Args = new DynValue[0], ErrorHandler = new CallbackFunction((x, args) => Five) }))) },
			{ "the error handler of a tail call, second value", s => Run(s, "local a, b = f(); return b", "f", Callback(c => DynValue.NewTailCallReq(new TailCallData { Function = s.LoadString("error('x')"), Args = new DynValue[0], ErrorHandler = new CallbackFunction((x, args) => Two(x)) }))) },
			{ "a tail call of a callback", s => Run(s, "function g(x) return x end; return (f())", "f", Callback(c => DynValue.NewTailCallReq(c.GetScript().Globals.Get("g"), Five))) },
			{ "a yield of a callback", s => Run(s, "local ok, a = coroutine.resume(coroutine.create(function() f() end)); return a", "f", Callback(c => DynValue.NewYieldReq(new[] { Five }))) },
			{ "a yield of a callback, second value", s => Run(s, "local ok, a, b = coroutine.resume(coroutine.create(function() f() end)); return b", "f", Callback(c => DynValue.NewYieldReq(new[] { Five, Five }))) },
			{ "a metamethod", s => Run(s, "return setmetatable({}, { __index = f }).x", "f", Callback(One)) },
			{ "an iterator", s => Run(s, "for i in f do return i end", "f", Callback(One)) },
			{ "an iterator's control variable", s => Run(s, "for i in f() do return i end", "f", Callback(c => DynValue.NewTuple(Seen(1), DynValue.Nil, Five))) },
			{ "an iterator's state", s => Run(s, "for i in f() do return i end", "f", Callback(c => DynValue.NewTuple(Seen(0), Five, DynValue.Nil))) },
			{ "a coroutine's start", s => s.CreateCoroutine(s.LoadString("return (...)")).Coroutine.Resume(Five) },
			{ "a coroutine's resume", s => Resumed(s, "return (coroutine.yield())", Five) },
			{ "a coroutine's resume with two values", s => Resumed(s, "local a, b = coroutine.yield(); return b", Five, Five) },
			{ "a coroutine's resume, C# body", s => { DynValue c = s.CreateCoroutine(s.Globals.Get("coroutine").Table.Get("yield")); c.Coroutine.Resume(); s.Globals["resume"] = Callback(x => c.Coroutine.Resume(Five)); return Run(s, "local v = resume(); return v"); } },
			{ "Closure.SetUpvalue", s => { DynValue f = s.DoString("local x = 1; return function() return x end"); f.Function.SetUpvalue(f.Function.GetUpvalueName(0) == "x" ? 0 : 1, Five); return f.Function.Call(); } },
			{ "Table.Set, a name", s => { s.Globals.Set("x", Five); return s.DoString("return x"); } },
			{ "Table.Set, an int", s => { s.Globals.Set(1, Five); return s.DoString("return _G[1]"); } },
			{ "Table.Set, a DynValue", s => { s.Globals.Set(DynValue.NewString("x"), Five); return s.DoString("return x"); } },
			{ "Table.Set, an object", s => { s.Globals.Set((object)"x", Five); return s.DoString("return x"); } },
			{ "Table.Set, the key", s => { var t = new Table(s); t.Set(Five, DynValue.True); return Run(s, "return (next(t))", "t", t); } },
			{ "Table.Set, a key that a double rounds", s => { var t = new Table(s); t.Set(DynValue.NewNumber(9007199254740993), DynValue.True); return SameAsDouble(s, Run(s, "return (next(t))", "t", t)); } },
			{ "Table.Get, a key that a double rounds", s => { var t = Rounded(s); return SameAsDouble(s, t.Get(DynValue.NewNumber(9007199254740993)).IsNil() ? DynValue.Nil : t.Pairs.First().Key); } },
			{ "Table.Remove, a key that a double rounds", s => { var t = Rounded(s); DynValue key = t.Pairs.First().Key; return SameAsDouble(s, t.Remove(DynValue.NewNumber(9007199254740993)) ? key : DynValue.Nil); } },
			{ "Table.NextKey, a key that a double rounds", s => { var t = Rounded(s); DynValue key = t.Pairs.First().Key; return SameAsDouble(s, t.NextKey(DynValue.NewNumber(9007199254740993)).HasValue ? key : DynValue.Nil); } },
			{ "Table[object]", s => { s.Globals["x"] = Five; return s.DoString("return x"); } },
			{ "Table.Append", s => { s.Globals.Append(Five); return s.DoString("return _G[1]"); } },
			{ "Table's constructor", s => Run(s, "return t[2]", "t", new Table(s, Five, Five)) },
			{ "a property", s => Run(s, "return h.Property", "h", new Holder()) },
			{ "a field", s => Run(s, "return h.Field", "h", new Holder()) },
			{ "a value that the host added to a type", s => Run(s, "return h.Added", "h", new Holder()) },
			{ "a value that the host added to a type, brackets", s => Run(s, "return h['Added']", "h", new Holder()) },
			{ "a hardwired member", s => Run(s, "return h.Hardwired", "h", new Holder()) },
			{ "a member of a subclassed descriptor", s => Run(s, "return o.x", "o", UserData.Create(new object(), new OwnIndex())) },
			{ "a member of a subclassed descriptor, brackets", s => Run(s, "return o[1]", "o", UserData.Create(new object(), new OwnIndex())) },
			{ "a method", s => Run(s, "return (h.Method())", "h", new Holder()) },
			{ "an indexer", s => Run(s, "return h['x y']", "h", new Holder()) },
			{ "out parameters", s => Run(s, "local a, b = h.Out(); return b", "h", new Holder()) },
			{ "a list", s => Run(s, "return l[1]", "l", new List<DynValue> { Five, Five }) },
			{ "a list, iterated", s => Run(s, "for x in l do return x end", "l", new List<DynValue> { Five, Five }) },
			{ "a descriptor", s => Run(s, "return o.x", "o", UserData.Create(new object(), new OwnDescriptor())) },
			{ "a descriptor, brackets", s => Run(s, "return o[1]", "o", UserData.Create(new object(), new OwnDescriptor())) },
			{ "a descriptor's iterator, state", s => Run(s, "for x in o do return x end", "o", UserData.Create("state", new OwnDescriptor())) },
			{ "a descriptor's iterator, control variable", s => Run(s, "for x in o do return x end", "o", UserData.Create("variable", new OwnDescriptor())) },
			{ "a custom converter", s => s.Call(s.LoadString("return (...)"), new Converted()) },
			{ "a custom converter, Table[object]", s => { s.Globals["x"] = new Converted(); return s.DoString("return x"); } },
		};

		// A table whose key is what the script reads for this number.
		static Table Rounded(Script s)
		{
			return s.DoString("return { [" + (s.Options.LanguageVersion == LuaVersion.Lua52 ? "9007199254740992" : "9007199254740993") + "] = true }").Table;
		}

		static DynValue SameAsDouble(Script s, DynValue key)
		{
			Assert.AreEqual(s.Options.LanguageVersion == LuaVersion.Lua52 ? "9007199254740992" : "9007199254740993", key.Type == DataType.Number ? ((decimal)(key.IsInteger ? key.Integer : (long)key.Number)).ToString() : key.ToString());
			return key.IsInteger ? DynValue.NewInteger(5) : DynValue.NewNumber(5.0);
		}

		static DynValue Resumed(Script s, string code, params DynValue[] values)
		{
			DynValue c = s.CreateCoroutine(s.LoadString(code));
			c.Coroutine.Resume();
			return c.Coroutine.Resume(values);
		}

		static void Check(LuaVersion version, bool integer)
		{
			using (new RegistrySnapshot(typeof(Holder), typeof(List<DynValue>)))
				CheckPlaces(version, integer);
		}

		static void CheckPlaces(LuaVersion version, bool integer)
		{
			UserData.RegisterType<Holder>();
			var holder = (StandardUserDataDescriptor)UserData.GetDescriptorForType<Holder>(false);
			holder.AddDynValue("Added", Five);
			holder.AddMember("Hardwired", new HardwiredFive());
			UserData.RegisterType<List<DynValue>>();
			Script.GlobalOptions.CustomConverters.SetClrToScriptCustomConversion<Converted>((Script s, Converted c) => Five);
			var wrong = new List<string>();

			try
			{
				foreach (var place in s_Places)
				{
					try
					{
						DynValue v = place.Value(new Script(CoreModules.Preset_Complete, version)).ToScalar();

						if (v.Type != DataType.Number || v.Number != 5 || v.IsInteger != integer)
							wrong.Add(place.Key + ": " + v.ToString() + (v.IsInteger ? " (integer)" : ""));
					}
					catch (Exception ex)
					{
						wrong.Add(place.Key + ": " + ex.Message);
					}
				}
			}
			finally
			{
				Script.GlobalOptions.CustomConverters.SetClrToScriptCustomConversion(typeof(Converted), (Func<Script, object, DynValue>)null);
			}

			Assert.IsTrue(wrong.Count == 0, wrong.Count + " wrong: " + string.Join("; ", wrong.ToArray()));
		}

		[Test]
		public void NumberEntry_Lua52HasFloats()
		{
			Check(LuaVersion.Lua52, false);
		}

		[Test]
		public void NumberEntry_Lua55HasIntegers()
		{
			Check(LuaVersion.Lua55, true);
		}

		[Test]
		public void NumberEntry_TheTupleOfTheHostStays()
		{
			DynValue tuple = DynValue.NewTuple(Five, DynValue.NewNumber(9007199254740993));

			foreach (LuaVersion version in new[] { LuaVersion.Lua52, LuaVersion.Lua55 })
			{
				var s = new Script(CoreModules.Preset_Complete, version);
				Run(s, "local a, b = f(); assert(a == 5 and b > 2^52)", "f", Callback(c => tuple));
				Assert.IsTrue(tuple.Tuple[0].IsInteger && tuple.Tuple[1].Integer == 9007199254740993, version.ToString());
			}
		}

		static Table SharedTable(DynValue number, DynValue key)
		{
			var inner = new Table(null);
			var t = new Table(null);
			t.Set("inner", DynValue.NewTable(inner));
			t.Set("cycle", DynValue.NewTable(t));
			t.Set("x", number);
			t.Append(number);
			t.Set(key, number);
			inner.Set("x", number);
			inner.MetaTable = new Table(null);
			inner.MetaTable["__index"] = new Table(null, number);
			t.ReadOnly = true;
			return t;
		}

		// A table without a script keeps the integers that C# gives it, and gives them up when a Lua 5.2 script gets it.
		[Test]
		public void NumberEntry_ATableWithoutAScriptKeepsIntegersUntilALua52ScriptGetsIt()
		{
			const string Seen = @"
				local sum = 0
				for k, v in pairs(t) do if type(v) == 'number' then sum = sum + 1 end end
				return t.x, t[1], t.inner.x, t.cycle.x, t.inner[1], t[9007199254740992], (next(t, 'x')), sum";

			var ways = new Dictionary<string, Action<Script, Table>>
			{
				{ "Globals.Set", (s, t) => s.Globals.Set("t", DynValue.NewTable(t)) },
				{ "Globals[]", (s, t) => s.Globals["t"] = t },
				{ "in a table", (s, t) => { var owned = new Table(s); owned["t"] = t; s.Globals["o"] = owned; s.DoString("t = o.t"); } },
				{ "Script.Call", (s, t) => s.Call(s.LoadString("t = ..."), DynValue.NewTable(t)) },
				{ "Script.Call, an object", (s, t) => s.Call(s.LoadString("t = ..."), (object)t) },
				{ "Closure.Call, typed", (s, t) => s.LoadString("t = ...").Function.Call<Table, DynValue>(t) },
				{ "a callback", (s, t) => Run(s, "t = f()", "f", Callback(c => DynValue.NewTable(t))) },
				{ "a callback with several results", (s, t) => Run(s, "local a; a, t = f()", "f", Callback(c => DynValue.NewTuple(DynValue.Nil, DynValue.NewTable(t)))) },
				{ "a callback with several results and an integer", (s, t) => Run(s, "local a; a, t = f()", "f", Callback(c => DynValue.NewTuple(Five, DynValue.NewTable(t)))) },
				{ "a callback, Return", (s, t) => Run(s, "t = f()", "f", Callback(c => c.Return(t))) },
				{ "a callback, Return of two", (s, t) => Run(s, "local a; a, t = f()", "f", Callback(c => c.Return(1, t))) },
				{ "pcall of a callback", (s, t) => Run(s, "local ok; ok, t = pcall(f)", "f", Callback(c => DynValue.NewTable(t))) },
				{ "a resume", (s, t) => Resumed(s, "t = coroutine.yield()", DynValue.NewTable(t)) },
				{ "a yield", (s, t) => Run(s, "local ok; ok, t = coroutine.resume(coroutine.create(function() f() end))", "f", Callback(c => DynValue.NewYieldReq(new[] { DynValue.NewTable(t) }))) },
				{ "SetUpvalue", (s, t) => { DynValue f = s.DoString("local x; return function() t = x end"); for (int i = 0; i < 2; i++) if (f.Function.GetUpvalueName(i) == "x") f.Function.SetUpvalue(i, DynValue.NewTable(t)); f.Function.Call(); } },
				{ "a metatable", (s, t) => { var owned = new Table(s) { MetaTable = new Table(null) }; owned.MetaTable["__index"] = t; var outer = new Table(s) { MetaTable = owned.MetaTable }; s.Globals["o"] = outer; s.DoString("t = o.cycle"); } },
			};
			var wrong = new List<string>();

			foreach (var way in ways)
			{
				foreach (LuaVersion version in new[] { LuaVersion.Lua52, LuaVersion.Lua55 })
				{
					bool integer = version == LuaVersion.Lua55;
					var s = new Script(CoreModules.Preset_Complete, version);
					Table t = SharedTable(DynValue.NewNumber(5), DynValue.NewNumber(9007199254740993));
					Assert.IsTrue(t.Get("x").IsInteger && t.Get(1).IsInteger && t.Pairs.Any(p => p.Key.IsInteger && p.Key.Integer == 9007199254740993));
					way.Value(s, t);
					DynValue[] seen = s.DoString(Seen).Tuple;
					string text = string.Join(" ", seen.Select(v => v.IsNil() ? "nil" : (v.IsInteger ? "int " : "") + v.Number.ToString("R", CultureInfo.InvariantCulture)).ToArray());
					// Only the double is the key that the Lua 5.2 script asks for.
					string expected = integer ? "int 5 int 5 int 5 int 5 int 5 nil int 1 int 3" : "5 5 5 5 5 5 1 3";

					if (text != expected || !t.ReadOnly || t.Get("inner").Table.Get("x").IsInteger != integer)
						wrong.Add(version + " " + way.Key + ": " + text);
				}
			}

			Assert.IsTrue(wrong.Count == 0, string.Join("; ", wrong.ToArray()));
		}

		// From the first Lua 5.2 script on it is a table of Lua 5.2: what C# writes becomes a float at once, and no later call
		// walks the table again.
		[Test]
		public void NumberEntry_ATableThatALua52ScriptHasHoldsFloats()
		{
			foreach (bool filled in new[] { true, false })
			{
				Table t = filled ? SharedTable(DynValue.NewNumber(5), DynValue.NewNumber(9007199254740993)) : new Table(null);

				if (filled)
					t = t.Get("inner").Table;

				Assert.IsFalse(t.ReadOnly);
				var s = new Script(CoreModules.Preset_Complete, LuaVersion.Lua52);
				s.Globals["t"] = t;

				var inner = new Table(null);
				inner["a"] = 7;
				inner["deep"] = new Table(null);
				inner.Get("deep").Table["a"] = 7;
				var meta = new Table(null);
				meta["a"] = 7;

				t["frame"] = 7;
				t.Set(DynValue.NewNumber(9007199254740993), DynValue.True);
				t.Append(DynValue.NewNumber(7));
				t["new"] = inner;
				t.MetaTable = meta;
				inner["later"] = 7;

				foreach (DynValue v in new[] { t.Get("frame"), t.Get(t.Length), inner.Get("a"), inner.Get("later"), inner.Get("deep").Table.Get("a"), meta.Get("a") })
					Assert.IsTrue(v.Number == 7 && !v.IsInteger, filled.ToString());

				Assert.IsTrue(t.Pairs.All(p => !p.Key.IsInteger && !p.Value.IsInteger));
				Assert.AreEqual("7 7 7 true", s.DoString("return t.frame .. ' ' .. t.new.later .. ' ' .. t.new.deep.a .. ' ' .. tostring(t[9007199254740992])").String);
			}
		}

		// A Lua 5.5 script that gets such a table too writes floats into it: the Lua 5.2 script reads it without looking again.
		[Test]
		public void NumberEntry_ALua55ScriptWritesFloatsIntoATableOfALua52Script()
		{
			const string Big = "9007199254740993";

			// Each stores big as t.n, t[1] or t[big], where a value was before (1.5) and where none was, with and without a metatable.
			string[] stores =
			{
				"t.n = big", "t['n'] = big", "local k = 'n' t[k] = big", "t[1] = big", "local i = 1 t[i] = big", "local n = big t.n = n assert(math.type(n) == 'integer')",
				"local n, i = big, 1 t[i] = n assert(math.type(n) == 'integer')", "rawset(t, 'n', big)", "rawset(t, 1, big)", "table.insert(t, 1, big)", "table.move({ big }, 1, 1, 1, t)",
				"t.n, t[1] = big, big", "for i = big, big do t.n = i end", "t[big] = true", "local k = big t[k] = true assert(t[k] and t[big] and rawget(t, big))",
				"rawset(t, big, true)", "for i = 1, 3 do t.n = big t[1] = big end", "t[1] = big table.sort(t)", "local u = { n = big } for k, v in pairs(u) do t[k] = v end",
			};
			var wrong = new List<string>();

			foreach (string store in stores)
				foreach (bool filled in new[] { true, false })
					foreach (bool meta in new[] { true, false })
						foreach (bool call in new[] { true, false })
						{
							var lua52 = new Script(CoreModules.Preset_Complete, LuaVersion.Lua52);
							var lua55 = new Script(CoreModules.Preset_Complete, LuaVersion.Lua55);
							var t = new Table(null);

							if (filled)
							{
								t["n"] = 1.5;
								t[1] = 1.5;
							}
							if (meta)
								t.MetaTable = new Table(null);

							lua52.Globals["t"] = t;

							if (call)
								lua55.Call(lua55.LoadString("local t = ... local big = " + Big + " " + store), DynValue.NewTable(t));
							else
							{
								lua55.Globals["t"] = t;
								lua55.DoString("local big = " + Big + " " + store);
							}

							t["host"] = long.Parse(Big, CultureInfo.InvariantCulture);
							string seen = lua52.DoString("local s = {} for k, v in pairs(t) do if v ~= true and v ~= 1.5 then s[#s + 1] = tostring(v == v + 1 and v == rawget(t, k)) end "
								+ "if v == true then s[#s + 1] = tostring(k == k + 1 and t[k]) end end return table.concat(s, ' ')").String;

							if (seen.Replace("true", "").Trim().Length > 0 || !seen.Contains("true true") || t.Pairs.Any(p => p.Key.IsInteger || p.Value.IsInteger))
								wrong.Add(store + (filled ? " filled" : "") + (meta ? " meta" : "") + (call ? " call" : "") + ": " + seen);
						}

			Assert.IsTrue(wrong.Count == 0, wrong.Count + " wrong: " + string.Join("; ", wrong.Take(8).ToArray()));
		}

		// Filled or made by a Lua 5.5 script, and given to one of Lua 5.2 after it.
		[Test]
		public void NumberEntry_ATableThatALua55ScriptFilled()
		{
			foreach (string code in new[] { "return ${ 5 }", "local t = f(); t[1] = 5; return t", "local a, t = g(); t[1] = 5; return t" })
			{
				var s = new Script(CoreModules.Preset_Complete, LuaVersion.Lua55);
				s.Globals["f"] = Callback(c => DynValue.NewTable(new Table(null)));
				s.Globals["g"] = Callback(c => DynValue.NewTuple(DynValue.Nil, DynValue.NewTable(new Table(null))));
				Table t = s.DoString(code).Table;
				Assert.IsTrue(t.Get(1).IsInteger, code);
				Assert.IsFalse(Run(new Script(CoreModules.Preset_Complete, LuaVersion.Lua52), "return t[1]", "t", t).IsInteger, code);
				Assert.IsFalse(t.Get(1).IsInteger, code);
			}
		}

		// Host threads that share one table give it to their own scripts at the same time.
		[Test]
		public void NumberEntry_ATableSharedByThreads()
		{
			for (int round = 0; round < 20; round++)
			{
				var t = new Table(null);

				for (int i = 1; i <= 2000; i++)
					t.Set(i, DynValue.NewNumber(i));

				int wrong = 0;
				var threads = Enumerable.Range(0, 4).Select(k => new System.Threading.Thread(() =>
				{
					DynValue sum = Run(new Script(CoreModules.Preset_Complete, LuaVersion.Lua52), "local n = 0; for i = 1, #t do n = n + t[i] end; return n", "t", t);

					if (sum.IsInteger || sum.Number != 2001000)
						System.Threading.Interlocked.Increment(ref wrong);
				})).ToArray();

				foreach (var thread in threads) thread.Start();
				foreach (var thread in threads) thread.Join();
				Assert.AreEqual(0, wrong);
			}
		}

		// ToObject knows no script either, and follows the version of the default options.
		[Test]
		public void NumberEntry_ToObjectFollowsTheDefault()
		{
			LuaVersion before = Script.DefaultOptions.LanguageVersion;
			var t = new Script().DoString("return ${ 1, 2.5 }").Table;

			try
			{
				Script.DefaultOptions.LanguageVersion = LuaVersion.Lua52;
				Assert.AreEqual(2, DynValue.NewNumber(2.5).ToObject<int>());
				CollectionAssert.AreEqual(new[] { 1, 2 }, DynValue.NewTable(t).ToObject<int[]>());

				Script.DefaultOptions.LanguageVersion = LuaVersion.Lua55;
				StringAssert.Contains("no integer representation", Assert.Throws<ScriptRuntimeException>(() => DynValue.NewNumber(2.5).ToObject<int>()).Message);
				StringAssert.Contains("no integer representation", Assert.Throws<ScriptRuntimeException>(() => DynValue.NewTable(t).ToObject<int[]>()).Message);
				Assert.AreEqual(3, DynValue.NewNumber(3.0).ToObject<int>());
			}
			finally
			{
				Script.DefaultOptions.LanguageVersion = before;
			}
		}

		[Test]
		public void NumberEntry_SerializeWritesTheSubtype()
		{
			Assert.AreEqual("1.0 -0.0 1e+100 1", string.Join(" ", new[] { DynValue.NewNumber(1.0), DynValue.NewNumber(-0.0), DynValue.NewNumber(1e100), DynValue.NewNumber(1) }.Select(v => v.SerializeValue()).ToArray()));
			var t = new Table(null, DynValue.NewNumber(2.0));
			Assert.AreEqual("${\n\t[1] = 2.0,\n}\n", t.Serialize().Replace("\r", ""));
		}

		[Test]
		public void NumberEntry_TheLeastIntegerSerializedForBothVersions()
		{
			string text = "return " + DynValue.NewInteger(long.MinValue).SerializeValue();
			Assert.AreEqual(long.MinValue, new Script(CoreModules.Preset_Complete, LuaVersion.Lua55).DoString(text).Integer);
			Assert.AreEqual(-9223372036854775808.0, new Script(CoreModules.Preset_Complete, LuaVersion.Lua52).DoString(text).Number);
		}

		[Test]
		public void NumberEntry_TheMetatableOfNumbersIsThatOfIntegers()
		{
			foreach (LuaVersion version in new[] { LuaVersion.Lua52, LuaVersion.Lua55 })
			{
				var s = new Script(CoreModules.Preset_Complete, version);
				s.SetTypeMetatable(DataType.Number, s.DoString("return { __index = { twice = function(n) return n * 2 end }, __call = function(n, x) return n + x end }").Table);
				Assert.AreEqual("10 5 7 7.5", s.DoString("return table.concat({ (5):twice(), (2.5):twice() + 0 == 5 and '5', (5)(2), (5.5)(2) }, ' ')").String, version.ToString());
				Assert.AreEqual(DataType.Table, s.DoString("return getmetatable(5)").Type, version.ToString());
			}
		}

		// The float of a Lua 5.2 script is made in place: no more garbage than with NewNumber(100000.0), alone and in a tuple.
		[Test]
		public void NumberEntry_MakesNoGarbage()
		{
			AllocationBudgetTests.SkipUnlessMeasurable();
			var script = new Script(CoreModules.Preset_Complete, LuaVersion.Lua52);
			script.Globals["int1"] = Callback(c => DynValue.NewNumber(100000));
			script.Globals["float1"] = Callback(c => DynValue.NewNumber(100000.0));
			script.Globals["int2"] = Callback(c => DynValue.NewTuple(DynValue.NewNumber(100000), DynValue.NewNumber(200000)));
			script.Globals["float2"] = Callback(c => DynValue.NewTuple(DynValue.NewNumber(100000.0), DynValue.NewNumber(200000.0)));

			foreach (string results in new[] { "1", "2" })
			{
				Func<string, double> bytes = name => AllocationBudgetTests.BytesPerIteration(AllocationBudgetTests.LuaLoop(script,
					"local f, g = " + name + results + ", function(x) return x end; return function(n) for i = 1, n do local a, b = f(); a = f() + 1; g(f()) end end"), 2000);
				Assert.LessOrEqual(bytes("int"), bytes("float") + 1, results);
			}

			Table t = new Table(script);
			DynValue big = DynValue.NewNumber(100000);
			double set = AllocationBudgetTests.BytesPerIteration(n => { for (long i = 0; i < n; i++) t.Set("x", big); }, 2000);
			Assert.LessOrEqual(set, 1);
		}
	}
}
