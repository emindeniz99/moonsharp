using System;
using NUnit.Framework;

namespace MoonSharp.Interpreter.Tests.EndToEnd
{
	/// <summary>
	/// Field and global accesses with a constant name cache where they found the key. Each test runs the
	/// same instruction (inside one function) before and after a change that must make the cached place
	/// wrong, or on another table where the cached place is wrong, and checks that the second run sees the
	/// change. The cache is keyed by layout (the entry index of the key), so the tests after
	/// FieldCache_SharedByCoroutines run one instruction over several tables; each names the check in
	/// FieldCache or Table that it needs.
	/// </summary>
	[TestFixture]
	public class FieldCacheTests
	{
		static DynValue Run(string code)
		{
			return new Script().DoString(code);
		}

		static void AssertValues(DynValue r, params object[] expected)
		{
			for (int k = 0; k < expected.Length; k++)
			{
				DynValue v = r.Tuple[k];

				if (expected[k] == null)
					Assert.IsTrue(v.IsNil(), "value " + (k + 1) + ": expected nil, got " + v);
				else if (expected[k] is string)
					Assert.AreEqual(expected[k], v.String, "value " + (k + 1));
				else
					Assert.AreEqual(System.Convert.ToDouble(expected[k]), v.Number, "value " + (k + 1));
			}
		}

		// An __index function turns the cache of a site off. The entry that a string left there, its place in the string
		// library, stayed, and every later read tried it in vain and ran one more instruction.
		[Test]
		public void FieldCache_TurnedOffAfterAString()
		{
			Assert.AreEqual(InstructionsOfReads(""), InstructionsOfReads("get('s') get(f)"));
		}

		static long InstructionsOfReads(string before)
		{
			Script s = new Script();
			DynValue fn = s.DoString("local function get(o) return o.len end local f = setmetatable({}, { __index = function() return 1 end }) local p = { len = 1 } "
				+ before + " return function() for i = 1, 1000 do get(p) end end");
			DynValue co = s.CreateCoroutine(fn);
			co.Coroutine.AutoYieldCounter = 1;
			long resumes = 0;

			while (co.Coroutine.State != CoroutineState.Dead)
			{
				co.Coroutine.Resume();
				resumes++;
			}

			return resumes;
		}

		[Test]
		public void FieldCache_FieldRemovedAndAddedAgain()
		{
			DynValue r = Run(@"
				local t = { x = 1, y = 2 }
				local function get() return t.x end
				local a = get()
				t.x = nil
				local b = get()
				t.z = 3 -- a new key: the dead x is forgotten
				t.x = 4
				return a, b, get()");

			AssertValues(r, 1, null, 4);
		}

		[Test]
		public void FieldCache_RawsetAndHostSet()
		{
			Script s = new Script();
			DynValue r = s.DoString(@"
				t = { x = 1 }
				get = function() return t.x end
				local a = get()
				rawset(t, 'x', 2)
				local b = get()
				rawset(t, 'x', nil)
				return a, b, get()");

			AssertValues(r, 1, 2, null);

			s.Globals.Get("t").Table.Set("x", DynValue.NewNumber(5));
			Assert.AreEqual(5, s.DoString("return get()").Number);

			s.Globals.Get("t").Table.Remove("x");
			Assert.IsTrue(s.DoString("return get()").IsNil());

			s.Globals.Get("t").Table.Set("x", DynValue.NewNumber(6));
			Assert.AreEqual(6, s.DoString("return get()").Number);
			s.Globals.Get("t").Table.Clear();
			Assert.IsTrue(s.DoString("return get()").IsNil());
		}

		[Test]
		public void FieldCache_InstanceShadowsAMethodFoundThroughIndex()
		{
			DynValue r = Run(@"
				local C = {} C.__index = C
				function C:name() return 'class' end
				local o = setmetatable({}, C)
				local function call() return o:name() end
				local a = call()
				o.name = function() return 'instance' end
				local b = call()
				o.name = nil
				return a, b, call()");

			AssertValues(r, "class", "instance", "class");
		}

		[Test]
		public void FieldCache_DeadInstanceKeyGetsAValueAgain()
		{
			// The instance's own key died; the lookup went on to the class. Storing into the dead key
			// revives it in place, without adding a key, and must still win over the class.
			DynValue r = Run(@"
				local C = { v = 'class' } C.__index = C
				local o = setmetatable({ v = 'own' }, C)
				local function get() return o.v end
				local a = get()
				o.v = nil
				local b = get()
				rawset(o, 'v', 'again')
				return a, b, get()");

			AssertValues(r, "own", "class", "again");
		}

		[Test]
		public void FieldCache_MethodReplacedInTheClass()
		{
			DynValue r = Run(@"
				local C = {} C.__index = C
				function C:f() return 1 end
				local o = setmetatable({}, C)
				local function call() return o:f() end
				local a = call()
				function C:f() return 2 end
				return a, call()");

			AssertValues(r, 1, 2);
		}

		[Test]
		public void FieldCache_IndexReplacedOrRemoved()
		{
			DynValue r = Run(@"
				local A = { k = 'A' }
				local B = { k = 'B' }
				local mt = { __index = A }
				local o = setmetatable({}, mt)
				local function get() return o.k end
				local a = get()
				mt.__index = B
				local b = get()
				mt.__index = nil
				local c = get()
				mt.__index = A -- the dead __index entry gets a value again
				local d = get()
				mt.__index = function(t, k) return 'fn' end
				local e = get()
				mt.__index = B
				return a, b, c, d, e, get()");

			AssertValues(r, "A", "B", null, "A", "fn", "B");
		}

		[Test]
		public void FieldCache_MetatableReplaced()
		{
			DynValue r = Run(@"
				local A = { __index = { k = 'A' } }
				local B = { __index = { k = 'B' } }
				local o = setmetatable({}, A)
				local function get() return o.k end
				local a = get()
				setmetatable(o, B)
				local b = get()
				setmetatable(o, nil)
				return a, b, get()");

			AssertValues(r, "A", "B", null);
		}

		[Test]
		public void FieldCache_InheritanceChainChangesAtEveryLevel()
		{
			DynValue r = Run(@"
				local Base = {} Base.__index = Base
				function Base:who() return 'base' end
				local Derived = setmetatable({}, Base) Derived.__index = Derived
				local o = setmetatable({}, Derived)
				local function call() return o:who() end
				local a = call()
				function Derived:who() return 'derived' end
				local b = call()
				Derived.who = nil
				local c = call()
				function Base:who() return 'base2' end
				local d = call()
				local Other = { who = function() return 'other' end } Other.__index = Other
				setmetatable(Derived, Other)
				return a, b, c, d, call()");

			AssertValues(r, "base", "derived", "base", "base2", "other");
		}

		[Test]
		public void FieldCache_GlobalReassignedAndRemoved()
		{
			DynValue r = Run(@"
				function f() return 1 end
				local function call() return f() end
				local a = call()
				f = function() return 2 end
				local b = call()
				_G.f = function() return 3 end
				local c = call()
				rawset(_G, 'f', function() return 4 end)
				return a, b, c, call(), pcall(function() f = nil return call() end)");

			AssertValues(r, 1, 2, 3, 4);
			Assert.AreEqual(false, r.Tuple[4].Boolean);
		}

		[Test]
		public void FieldCache_SameInstructionOnManyTables()
		{
			// One field read on tables of the same and of different shapes, in turn.
			DynValue r = Run(@"
				local C = { x = 'c' } C.__index = C
				local list = { { x = 1 }, { y = 0, x = 2 }, setmetatable({}, C), { x = 4 }, setmetatable({ x = 5 }, C), {} }
				local out = {}
				for round = 1, 3 do
					for k, t in ipairs(list) do out[#out + 1] = tostring(t.x) end
				end
				return table.concat(out, ',')");

			Assert.AreEqual("1,2,c,4,5,nil,1,2,c,4,5,nil,1,2,c,4,5,nil", r.String);
		}

		[Test]
		public void FieldCache_TablesWithTheSameHistoryLengthButOtherLayouts()
		{
			// Both tables had two keys added, so their shape counters agree; x sits in another entry.
			DynValue r = Run(@"
				local t1 = {} t1.a = 1 t1.x = 'x1'
				local t2 = {} t2.x = 'x2' t2.b = 'b2'
				local function get(t) return t.x end
				return get(t1), get(t2), get(t1)");

			AssertValues(r, "x1", "x2", "x1");
		}

		[Test]
		public void FieldCache_HostCollectDeadKeysMovesEntries()
		{
			Script s = new Script();
			s.DoString("t = { a = 1, b = 2, c = 3 } get = function() return t.b end");
			Assert.AreEqual(2, s.DoString("return get()").Number);

			s.DoString("t.a = nil");
			s.Globals.Get("t").Table.CollectDeadKeys();
			Assert.AreEqual(2, s.DoString("return get()").Number);
		}

		[Test]
		public void FieldCache_HostRemoveOfAnArrayKeyMovesEntries()
		{
			// Removing a key of the array prefix turns the keys after it into entries placed before x.
			Script s = new Script();
			s.DoString("t = { 10, 20, 30 } t.x = 'x' get = function() return t.x end");
			Assert.AreEqual("x", s.DoString("return get()").String);

			s.Globals.Get("t").Table.Remove(2);
			Assert.AreEqual("x", s.DoString("return get()").String);
			Assert.AreEqual(30, s.DoString("return t[3]").Number);
		}

		[Test]
		public void FieldCache_EntriesMoveWhenTheTableGrows()
		{
			// Adding many keys rebuilds the hash part, so every cached entry index moves.
			DynValue r = Run(@"
				local t = { a = 1, b = 2 }
				local function get() return t.b end
				local x = get()
				for k = 1, 100 do t['k' .. k] = k end
				t.a = nil
				for k = 101, 200 do t['k' .. k] = k end
				t.b = 7
				return x, get(), t.k150");

			AssertValues(r, 2, 7, 150);
		}

		[Test]
		public void FieldCache_StoresSeeEveryChange()
		{
			DynValue r = Run(@"
				local t = { v = 0 }
				local log = {}
				local function set(x) t.v = x end
				set(1)
				local a = t.v
				set(nil)
				local b = rawget(t, 'v')
				set(2)
				local c = t.v
				setmetatable(t, { __newindex = function(tt, k, x) log[#log + 1] = x end })
				t.v = nil
				set(3) -- v is absent now: __newindex runs
				local d = rawget(t, 'v')
				return a, b, c, d, log[1]");

			AssertValues(r, 1, null, 2, null, 3);
		}

		[Test]
		public void FieldCache_CachedStoreIntoAMetatable()
		{
			// The same store instruction replaces __index twice, the second time through its cache.
			DynValue r = Run(@"
				local mt = { __index = false }
				local o = setmetatable({}, mt)
				local function setIndex(x) mt.__index = x end
				setIndex({ k = 1 })
				local a = o.k
				setIndex({ k = 2 })
				return a, o.k");

			AssertValues(r, 1, 2);
		}

		[Test]
		public void FieldCache_SharedByCoroutines()
		{
			DynValue r = Run(@"
				local A = { k = 'a' }
				local B = { k = 'b' }
				local function body(t) while true do coroutine.yield(t.k) end end
				local ca = coroutine.wrap(body)
				local cb = coroutine.wrap(body)
				local out = { ca(A), cb(B), ca(), cb() }
				A.k = 'a2'
				out[#out + 1] = ca()
				return table.concat(out, ',')");

			Assert.AreEqual("a,b,a,b,a2", r.String);
		}

		[Test]
		public void FieldCache_OneSiteOverManyObjectsOfOneLayout()
		{
			// Tables built with the same keys in the same order keep each key in the same entry, so one read
			// and one write site hit for all of them; each object keeps its own values.
			DynValue r = Run(@"
				local list = {}
				for k = 1, 8 do list[k] = { x = k, y = k * 10, z = 0.5 } end
				local function step(t) t.z = t.z + t.x * 0.25 return t.y end
				local s = 0
				for round = 1, 3 do
					for k = 1, 8 do s = s + step(list[k]) end
				end
				return s, list[1].z, list[8].z");

			AssertValues(r, 1080, 1.25, 6.5);
		}

		[Test]
		public void FieldCache_AnotherInstanceShadowsTheMethod()
		{
			// The path went through a's metatable because a has no 'name'. b, another instance of the same
			// class, has its own: the level check must look the key up in b (Table.FindStringEntry in
			// FieldCache.TryGet), not only compare it with a.
			DynValue r = Run(@"
				local C = {} C.__index = C
				function C:name() return 'class' end
				local a = setmetatable({}, C)
				local b = setmetatable({}, C)
				b.name = function() return 'own' end
				local c = setmetatable({ name = 1 }, C)
				c.name = nil -- a dead key: the lookup goes on to the class
				local function call(o) return o:name() end
				return call(a), call(b), call(a), call(c)");

			AssertValues(r, "class", "own", "class", "class");
		}

		[Test]
		public void FieldCache_InstanceWithoutAMetatableAfterOneWithIt()
		{
			// The cached path goes through a metatable; the next table has none (the null check).
			DynValue r = Run(@"
				local C = { k = 'class' } C.__index = C
				local list = { setmetatable({}, C), {}, setmetatable({}, C), { k = 'own' } }
				local out = {}
				for round = 1, 2 do
					for i, t in ipairs(list) do out[#out + 1] = tostring(t.k) end
				end
				return table.concat(out, ',')");

			Assert.AreEqual("class,nil,class,own,class,nil,class,own", r.String);
		}

		[Test]
		public void FieldCache_MetatablesWithIndexInAnotherEntry()
		{
			// mt2's first entry holds a table under another key; the cached __index entry of mt1 must be
			// checked for its key (Table.TryGetEntry), not only read.
			DynValue r = Run(@"
				local A = { k = 'A' }
				local B = { k = 'B' }
				local other = { k = 'other' }
				local o1 = setmetatable({}, { __index = A })
				local o2 = setmetatable({}, { other = other, __index = B })
				local function get(o) return o.k end
				return get(o1), get(o2), get(o1)");

			AssertValues(r, "A", "B", "A");
		}

		[Test]
		public void FieldCache_ClassesWithTheMethodInAnotherEntry()
		{
			// The holder of f is the class. B keeps another method where A keeps f, so the cached entry
			// must be checked for its key (Table.TryGetEntry).
			DynValue r = Run(@"
				local A = {} A.__index = A
				function A:f() return 'A' end
				local B = {} B.__index = B
				function B:g() return 'g' end
				function B:f() return 'B' end
				local function call(o) return o:f() end
				return call(setmetatable({}, A)), call(setmetatable({}, B)), call(setmetatable({}, A))");

			AssertValues(r, "A", "B", "A");
		}

		[Test]
		public void FieldCache_AnotherObjectWithTheKeyDead()
		{
			// b has v in the cached entry, dead: the read goes on to the class (the value check in
			// FieldCache.TryGet).
			DynValue r = Run(@"
				local C = { v = 'class' } C.__index = C
				local a = setmetatable({ v = 'a' }, C)
				local b = setmetatable({ v = 'b' }, C)
				b.v = nil
				local function get(o) return o.v end
				return get(a), get(b), get(a)");

			AssertValues(r, "a", "class", "a");
		}

		[Test]
		public void FieldCache_SmallerTableAfterALargerOne()
		{
			// The cached entry index is past the end of the next table's entries (the bounds check).
			DynValue r = Run(@"
				local big = { a = 1, b = 2, c = 3, d = 4, e = 5, x = 'big' }
				local small = { x = 'small' }
				local empty = {}
				local function get(t) return t.x end
				return get(big), get(small), get(big), get(empty)");

			AssertValues(r, "big", "small", "big", null);
		}

		[Test]
		public void FieldCache_StoreSiteOverTablesOfOtherLayouts()
		{
			// The cached entry of x in t1 holds b in t2: the store must check the key (Table.TrySetEntry).
			DynValue r = Run(@"
				local t1 = {} t1.a = 1 t1.x = 1
				local t2 = {} t2.x = 2 t2.b = 'b'
				local function set(t, v) t.x = v end
				set(t1, 10)
				set(t2, 20)
				set(t1, 11)
				return t1.x, t2.x, t2.b, t1.a");

			AssertValues(r, 11, 20, "b", 1);
		}

		[Test]
		public void FieldCache_StoreIntoAnotherObjectsDeadKeyRunsNewIndex()
		{
			// b's v is dead, so storing into it is a store to an absent key: __newindex runs (the value
			// check in Table.TrySetEntry).
			DynValue r = Run(@"
				local log = {}
				local mt = { __newindex = function(t, k, v) log[#log + 1] = v end }
				local a = setmetatable({ v = 1 }, mt)
				local b = setmetatable({ v = 2 }, mt)
				b.v = nil
				local function set(o, x) o.v = x end
				set(a, 10)
				set(b, 20)
				return a.v, rawget(b, 'v'), log[1]");

			AssertValues(r, 10, null, 20);
		}

		[Test]
		public void FieldCache_CachedStoreChecksScriptOwnership()
		{
			// A value owned by another script stored through the cached path fails as the uncached one
			// does (the ownership check in Table.TrySetEntry).
			Script other = new Script();
			Table foreign = new Table(other);
			Script s = new Script();
			s.Globals["foreign"] = DynValue.NewCallback((ctx, args) => DynValue.NewTable(foreign));
			s.DoString("t = { x = 1 } function set(v) t.x = v end set(2) set(3)");

			Assert.Throws<ScriptRuntimeException>(() => s.DoString("set(foreign())"));
			Assert.AreEqual(3, s.DoString("return t.x").Number);
		}

		[Test]
		public void FieldCache_HostChangesToOneOfManyObjects()
		{
			// Host-side Remove, Set, Clear and CollectDeadKeys on one object of a shared layout; the other
			// keeps hitting.
			Script s = new Script();
			s.DoString(@"
				C = { k = 'class' } C.__index = C
				a = setmetatable({ z = 1, k = 'a' }, C)
				b = setmetatable({ z = 2, k = 'b' }, C)
				get = function(o) return o.k end");
			Func<string, string> get = name => s.DoString("return tostring(get(" + name + "))").String;
			Table b = s.Globals.Get("b").Table;

			Assert.AreEqual("a", get("a"));
			Assert.AreEqual("b", get("b"));

			b.Remove("k");
			Assert.AreEqual("class", get("b"));
			Assert.AreEqual("a", get("a"));

			b.Set("k", DynValue.NewString("b2")); // now after z's entry and the hole k left
			Assert.AreEqual("b2", get("b"));
			Assert.AreEqual("a", get("a"));

			b.Set("z", DynValue.Nil);
			b.CollectDeadKeys(); // k moves to the first entry
			Assert.AreEqual("b2", get("b"));
			Assert.AreEqual("a", get("a"));

			b.Clear();
			Assert.AreEqual("class", get("b"));
			Assert.AreEqual("a", get("a"));

			s.DoString("rawset(a, 'k', nil)");
			Assert.AreEqual("class", get("a"));

			s.DoString("setmetatable(a, { __index = { k = 'other' } })");
			Assert.AreEqual("other", get("a"));
		}

		[Test]
		public void FieldCache_HostCollectDeadKeysMovesTheIndexEntryOfAMetatable()
		{
			// The metatable is checked by identity while its shape stays the same; collecting its dead key
			// moves "__index" one entry down and "other" into its place (the shape change in Allocate).
			Script s = new Script();
			s.DoString(@"
				A = { k = 'A' }
				B = { k = 'B' }
				mt = { a = 1, __index = A, other = B }
				o = setmetatable({}, mt)
				get = function() return o.k end
				mt.a = nil");
			Assert.AreEqual("A", s.DoString("return get()").String);

			s.Globals.Get("mt").Table.CollectDeadKeys();
			Assert.AreEqual("A", s.DoString("return get()").String);
		}

		[Test]
		public void FieldCache_HostClearOfAMetatableAndOfAnInstance()
		{
			// Clear drops the entries a cached path names (the shape change in Clear).
			Script s = new Script();
			s.DoString(@"
				C = { k = 'class' } C.__index = C
				o = setmetatable({ k = 'own' }, C)
				get = function() return o.k end
				o.k = nil");
			Assert.AreEqual("class", s.DoString("return get()").String);

			s.Globals.Get("o").Table.Clear();
			Assert.AreEqual("class", s.DoString("return get()").String);

			s.Globals.Get("C").Table.Clear();
			Assert.IsTrue(s.DoString("return get()").IsNil());
		}

		[Test]
		public void FieldCache_OneSiteOverObjectsThatFindTheKeyAtEveryDepth()
		{
			// Where the cached path does not fit an object, the lookup goes on from the table it reached
			// (FieldCache.Lookup with the depth): one site reads every pair of objects in turn, before and
			// after changes to the tables on the way, and must agree with a lookup that has no cache. A chain
			// longer than the cache follows ends the caching, so it comes last.
			DynValue r = Run(@"
				local function class(parent, fields)
					local c = fields or {}
					c.__index = c
					return setmetatable(c, parent)
				end
				local Base = class(nil, { k = 'base' })
				local Mid = class(Base, { other = 1 })
				local Late = class(Mid, { a = 1, b = 2, k = 'late' })
				local Empty = class(nil, { other = 1 })
				local list = {
					{ k = 'plain' }, { a = 1, b = 2, k = 'third' }, {},
					setmetatable({ k = 'own' }, Mid), setmetatable({}, Base), setmetatable({ z = 1 }, Mid),
					setmetatable({}, Late), setmetatable({}, class(Late)), setmetatable({}, Empty),
					setmetatable({}, { x = 1, __index = Mid }),
				}
				local dead = setmetatable({ k = 'dying' }, Late) dead.k = nil
				list[#list + 1] = dead

				local function find(t)
					while t do
						local v = rawget(t, 'k')
						if v ~= nil then return v end
						local mt = getmetatable(t)
						t = mt and rawget(mt, '__index')
					end
				end
				local function get(o) return o.k end
				local checked, wrong = 0, {}
				local function check()
					for i, a in ipairs(list) do
						for j, b in ipairs(list) do
							for _, o in ipairs({ a, b, a }) do
								checked = checked + 1
								if get(o) ~= find(o) then wrong[#wrong + 1] = i .. '/' .. j .. ' ' .. tostring(get(o)) end
							end
						end
					end
				end

				check()
				Mid.k = 'mid' check()
				Late.k = nil check()
				rawset(dead, 'k', 'alive') check()
				Mid.k = nil Base.k = 'base2' check()
				Late.__index = Empty check()
				Empty.k = 'empty' check()

				local deep = setmetatable({}, class(class(class(class(class(Base))))))
				list[#list + 1] = deep
				check()
				return checked, table.concat(wrong, ', ')");

			AssertValues(r, 7 * 11 * 11 * 3 + 12 * 12 * 3, "");
		}

		[Test]
		public void FieldCache_ChainPastTheLimitFailsOnTheFirstReadToo()
		{
			// Lua 5.2 follows 100 values. The first read of an instruction used to count from the table where
			// the cache gave up, so it passed where the second one failed.
			DynValue r = Run(@"
				local function read(n)
					local t = { k = 'end' }
					for i = 1, n do t = setmetatable({}, { __index = t }) end
					local get = load('local t = ... return t.k')
					return tostring(pcall(get, t)) .. ' ' .. tostring(pcall(get, t))
				end
				return read(99), read(100)");

			AssertValues(r, "true true", "false false");
		}

		// Methods of strings (s:sub()) are read from the table the string metatable's __index names, through
		// the same cache. A script can change every table on that path.

		[Test]
		public void FieldCache_StringMethodReplacedInTheStringTable()
		{
			DynValue r = Run(@"
				local function up(s) return s:upper() end
				local a = up('a')
				local original = string.upper
				string.upper = function(s) return 'replaced ' .. s end
				local b = up('b')
				string.upper = nil
				local ok = pcall(up, 'c')
				string.upper = original
				local d = up('d')
				function string.twice(s) return s .. s end
				local function twice(s) return s:twice() end
				return a, b, tostring(ok), d, twice('e'), twice('f')");

			AssertValues(r, "A", "replaced b", "false", "D", "ee", "ff");
		}

		[Test]
		public void FieldCache_StringMetatableIndexReplaced()
		{
			DynValue r = Run(@"
				local function len(s) return s:len() end
				local a = len('abc')
				local mt = getmetatable('')
				local original = mt.__index
				mt.__index = { len = function(s) return 'other table' end }
				local b = len('abc')
				mt.__index = function(s, k) return function() return 'function ' .. k end end
				local c = len('abc')
				mt.__index = nil
				local ok = pcall(len, 'abc')
				mt.__index = original
				return a, b, c, tostring(ok), len('abcd'), len('abcde')");

			AssertValues(r, 3, "other table", "function len", "false", 4, 5);
		}

		[Test]
		public void FieldCache_StringMetatableReplacedByTheHost()
		{
			// The new metatable keeps "__index" in its second entry: the hint of the first one must be
			// checked for its key (Table.TryGetEntry in Processor.StringIndexTable).
			Script s = new Script();
			s.DoString("function len(x) return x:len() end");
			Assert.AreEqual(3, s.DoString("return len('abc')").Number);
			Assert.AreEqual(3, s.DoString("return len('abc')").Number);

			s.DoString("mt = { other = { len = function() return 'wrong' end }, __index = { len = function() return 'new' end } }");
			s.SetTypeMetatable(DataType.String, s.Globals.Get("mt").Table);
			Assert.AreEqual("new", s.DoString("return len('abc')").String);
			Assert.AreEqual("new", s.DoString("return len('abc')").String);

			s.SetTypeMetatable(DataType.String, null);
			Assert.Throws<ScriptRuntimeException>(() => s.DoString("return len('abc')"));
		}

		[Test]
		public void FieldCache_StringTableWithItsOwnIndexAndOneSiteForStringsAndTables()
		{
			DynValue r = Run(@"
				local extra = { shout = function(s) return s:upper() .. '!' end }
				setmetatable(string, { __index = extra })
				local function shout(x) return x:shout() end
				local t = { shout = function() return 'table' end }
				local a, b, c = shout('a'), shout(t), shout('c')
				extra.shout = function(s) return 'changed' end
				local d = shout('d')
				string.shout = function(s) return 'own' end
				return a, b, c, d, shout('e'), shout(t)");

			AssertValues(r, "A!", "table", "C!", "changed", "own", "table");
		}

		[Test]
		public void FieldCache_StringMethodsThroughDumpAndLoad()
		{
			// The cache is not part of the dump: a loaded chunk gives the results of the source and sees a
			// change to the string table.
			string code = @"
				local function f(s) return s:sub(2, 3) .. ('x'):rep(3) .. s:len() end
				local a = f('hello')
				local sub = string.sub
				string.sub = function(s) return '<' .. s .. '>' end
				local b = f('hello')
				string.sub = sub
				return a .. ' ' .. b .. ' ' .. f('hello')";

			Script s1 = new Script();
			string fromSource = s1.DoString(code).String;

			using (System.IO.MemoryStream ms = new System.IO.MemoryStream())
			{
				s1.Dump(s1.LoadString(code), ms);
				ms.Seek(0, System.IO.SeekOrigin.Begin);

				Script s2 = new Script();
				Assert.AreEqual("elxxx5 <hello>xxx5 elxxx5", fromSource);
				Assert.AreEqual(fromSource, s2.Call(s2.LoadStream(ms)).String);
			}
		}

		[Test]
		public void FieldCache_IndexInstructionsAgreeWithRawAccess()
		{
			// t[k], t.x and their stores read and replace a live value without the general path, and rawget and
			// rawset always take it. Every key and value here must give what those give, or go to the
			// metamethod when the key has no value.
			string code = @"
				local log
				local mt = {
					__index = function(t, k) return 'index ' .. tostring(k) end,
					__newindex = function(t, k, v) log = tostring(k) .. '=' .. tostring(v) end }
				local function new()
					local t = { 10, 20, nil, 40, 50, x = 'x', y = false }
					t[5] = nil
					t[1.5] = 'float' t[-1] = 'minus' t[0] = 'zero' t[2^31] = 'big' t[2^32 + 1] = 'wraps to 1' t['1'] = 'string'
					t[true] = 'bool'
					return t
				end
				local keys = { 1, 2, 3, 4, 5, 6, 100, 0, -0.0, -1, -2, 1.5, 2.5, 1 + 2^-40, 2^31, -2^31, 2^32 + 1, 2^32 + 2, 2^53,
					1/0, -1/0, '1', '2', 'x', 'y', 'z', true, false }
				local values = { 7, 's', false, true, {}, print }

				local function read(t, k, what)
					local v, raw = t[k], rawget(t, k)
					if raw == nil and getmetatable(t) then raw = 'index ' .. tostring(k) end
					if v ~= raw or type(v) ~= type(raw) then error('read ' .. tostring(k) .. ' ' .. what) end
				end
				local function write(k, v, meta)
					local t, u = new(), new()
					if meta then setmetatable(t, mt) end
					local had = rawget(t, k) ~= nil
					log = nil
					t[k] = v
					if had or not meta then
						rawset(u, k, v)
						if log then error('__newindex for ' .. tostring(k)) end
					elseif log ~= tostring(k) .. '=' .. tostring(v) then
						error('no __newindex for ' .. tostring(k))
					end
					if #t ~= #u then error('length after ' .. tostring(k)) end
					local a, b = next(t), next(u)
					while a ~= nil or b ~= nil do
						if a ~= b or rawget(t, a) ~= rawget(u, b) then error('order after ' .. tostring(k)) end
						a, b = next(t, a), next(u, b)
					end
				end

				local n = 0
				for _, meta in ipairs { false, true } do
					local t = new()
					if meta then setmetatable(t, mt) end
					for i = 1, #keys do
						read(t, keys[i], tostring(meta))
						for j = 1, #values + 1 do
							write(keys[i], values[j], meta)
							n = n + 1
						end
					end
				end
				if new()[0/0] ~= nil then error('nan') end
				return n";

			Assert.AreEqual(2 * 28 * 7, Run(code).Number);
		}

		[Test]
		public void FieldCache_AStoreTakesOneValueOfACall()
		{
			// Only one value is stored in place: of several results the first or the one that belongs to the
			// assignment's target, and none or nil removes the key.
			DynValue r = Run(@"
				local function none() end
				local function two() return 'a', 'b' end
				local out = {}
				local i, j, k = 1, 2, 3
				-- a stored list of values would count as several, and a stored 'no value' as none
				local function counts(t)
					out[#out + 1] = select('#', t[i]) .. select('#', t[j]) .. select('#', t[k])
						.. select('#', t.x) .. select('#', t.y) .. select('#', t.z)
				end
				for round = 1, 2 do
					local t = { 1, 2, 3, x = 1, y = 2, z = 3 }
					t[i] = two()
					t[j], t[k] = two()
					t.x = two()
					t.y, t.z = two()
					out[#out + 1] = t[i] .. t[j] .. t[k] .. t.x .. t.y .. t.z
					counts(t)
					t[k] = none()
					t.x = none()
					t[j], t[i] = 'c'
					t.y, t.z = 'd'
					out[#out + 1] = tostring(t[i]) .. t[j] .. tostring(t[k]) .. tostring(t.x) .. t.y .. tostring(t.z)
					counts(t)
					local keys = 0
					for _ in pairs(t) do keys = keys + 1 end
					out[#out + 1] = keys
				end
				return table.concat(out, ' ')");

			Assert.AreEqual("aabaab 111111 nilcnilnildnil 111111 2 aabaab 111111 nilcnilnildnil 111111 2", r.String);
		}

		[Test]
		public void FieldCache_AStoreOverAValueChecksTheOwner()
		{
			// A table without an owner is shared between scripts, so it may not get a table of one of them.
			Script s = new Script();
			s.Globals["t"] = DynValue.NewPrimeTable();
			s.DoString("k = 1 t.x = 1 t[k] = 1 function field(v) t.x = v end function element(v) t[k] = v end field(2) element(2)");

			foreach (string f in new[] { "field", "element" })
			{
				ScriptRuntimeException ex = Assert.Throws<ScriptRuntimeException>(() => s.DoString(f + "({})"));
				Assert.AreEqual("Attempt to perform operations with a script private resource on a shared resource.", ex.Message);
			}

			AssertValues(s.DoString("return t.x, t[1]"), 2, 2);
		}

		[Test]
		public void FieldCache_MetatablesWithTheSameHistoryLengthButIndexInAnotherEntry()
		{
			// Two keys each, in the other order: as many changes, other entries.
			DynValue r = Run(@"
				local A, B, other = { k = 'A' }, { k = 'B' }, { k = 'other' }
				local m1, m2 = {}, {}
				m1.other = other m1.__index = A
				m2.__index = B m2.other = other
				local o1, o2 = setmetatable({}, m1), setmetatable({}, m2)
				local function get(o) return o.k end
				return get(o1), get(o2), get(o1)");

			AssertValues(r, "A", "B", "A");
		}

		// Tables of one constructor share a shape (ConstructorSites) until their entries part. One instruction reads each of them
		// after another one went its own way: a key removed, added, given nil by the constructor, or all of them cleared.
		[Test]
		public void FieldCache_TablesOfOneConstructorPart()
		{
			DynValue r = Run(@"
				local C = { x = 'Cx', y = 'Cy', z = 'Cz' } C.__index = C
				local function new(a, b) return setmetatable({ x = a, y = b }, C) end
				local function getx(t) return t.x end
				local function gety(t) return t.y end
				local function getz(t) return t.z end
				local out = {}
				local function show(...) out[#out + 1] = table.concat({ ... }, ' ') end

				for round = 1, 3 do
					local a, b, c, d, e = new(1, 2), new(3, 4), new(5, 6), new(7, nil), new(nil, 10)
					show(getx(a), gety(a), getz(a), getx(b), gety(b), getz(b), gety(d), getx(e), gety(e))
					a.x = nil
					show(getx(a), getx(b), getx(a))
					a.w = 1 a.v = 2 -- the dead x is forgotten
					show(getx(a), getx(b), getx(c), gety(a))
					c.z = 'own'
					show(getz(b), getz(c), getz(b))
					b.z = 'own2' b.x = nil b.w = 1
					show(getz(b), getz(c), getx(b), getx(c), getz(new(1, 2)))
					d.y = 8 e.x = 9 -- the same two keys in another order than in c
					show(getx(d), gety(d), getx(e), gety(e), getz(d), getz(e))
					for k in pairs(e) do e[k] = nil end
					show(getx(e), gety(e), getx(d))
					e.y = 'y' e.x = 'x'
					show(getx(e), gety(e), getx(d), gety(d))
				end

				return table.concat(out, '; ', 1, 8), table.concat(out, '; ', 9, 16), table.concat(out, '; ', 17, 24)");

			const string Expected = "1 2 Cz 3 4 Cz Cy Cx 10; Cx 3 Cx; Cx 3 5 2; Cz own Cz; own2 own Cx 5 Cz; 7 8 9 10 Cz Cz; Cx Cy 7; x y 7 8";
			AssertValues(r, Expected, Expected, Expected);
		}

		// Two tables of one constructor that got another key each, and one that lost a key without getting one, which only C# can do.
		[Test]
		public void FieldCache_TablesOfOneConstructorGetOtherKeys()
		{
			Script script = new Script();
			script.Globals["remove"] = (Action<Table, string>)((t, key) => t.Remove(key));
			DynValue r = script.DoString(@"
				local C = { x = 'Cx', z = 'Cz' } C.__index = C
				local function new() return setmetatable({ x = 1, y = 2 }, C) end
				local function getx(t) return t.x end
				local function getz(t) return t.z end
				local out = ''

				for round = 1, 2 do
					local a, b, c, d = new(), new(), new(), new()
					a.w = 'w' b.z = 'z'
					out = out .. getz(a) .. getz(b) .. getz(a) .. ' '
					remove(c, 'x')
					out = out .. getx(c) .. getx(d) .. getx(c) .. ' '
				end

				return out");
			AssertValues(DynValue.NewTuple(r, r), "CzzCz Cx1Cx CzzCz Cx1Cx ");
		}

		// Two metatables of one constructor: the same shape, another __index.
		[Test]
		public void FieldCache_MetatablesOfOneConstructor()
		{
			DynValue r = Run(@"
				local function meta(v) return { __index = { q = v }, tag = v } end
				local function get(t) return t.q end
				local m1, m2 = meta('one'), meta('two')
				local a, b = setmetatable({}, m1), setmetatable({}, m2)
				local before = get(a) .. get(b) .. get(a)
				m1.__index = nil
				local none, two = get(a), get(b)
				m1.extra = 1
				m1.__index = { q = 'new' }
				return before, none, two, get(a), get(b)");
			AssertValues(r, "onetwoone", null, "two", "new", "two");
		}
	}
}
