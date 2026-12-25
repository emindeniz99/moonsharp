using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;

namespace MoonSharp.Interpreter.Tests.EndToEnd
{
	/// <summary>
	/// Pins how a Table stores entries: which operations allocate, which keys a border (#t) sees and
	/// the order pairs() returns. Scripts and hosts depend on the last two, so a storage change must
	/// keep them exactly as they are.
	/// </summary>
	[TestFixture]
	public class TableStorageTests
	{
		static readonly Func<long> s_AllocatedBytes = AllocationBudgetTests.FindAllocatedBytesCounter();

		static long AllocatedBytes(Action action)
		{
			if (s_AllocatedBytes == null)
				Assert.Ignore("GC.GetAllocatedBytesForCurrentThread is not available on this runtime");

			action(); // JIT and first-use allocations happen outside the measurement
			long before = s_AllocatedBytes();
			action();
			return s_AllocatedBytes() - before;
		}

		[Test]
		public void UpdatingAnExistingKeyDoesNotAllocate()
		{
			// A store to a key that already exists must reuse the stored key. Allocating a fresh key
			// DynValue per store made every field update in a loop (o.v = o.v + 1) produce garbage.
			var t = new Table(new Script());
			DynValue one = DynValue.NewNumber(1);
			DynValue floatKey = DynValue.NewNumber(1.5);
			t.Set("field", one);
			t.Set(7, one);
			t.Set(floatKey, one);

			long bytes = AllocatedBytes(() =>
			{
				for (int i = 0; i < 1000; i++)
				{
					t.Set("field", one);
					t.Set(7, one);
					t.Set(DynValue.NewString("field"), one);
					t.Set(floatKey, one);
				}
			});

			// 1000 DynValue.NewString per run are the only allocations left (the caller's key).
			Assert.Less(bytes, 1000 * 80, "bytes allocated by 4000 updates of existing keys: " + bytes);

			bytes = AllocatedBytes(() =>
			{
				for (int i = 0; i < 1000; i++)
				{
					t.Set("field", one);
					t.Set(7, one);
				}
			});

			Assert.AreEqual(0, bytes, "bytes allocated by 2000 updates of existing string and integer keys");
		}

		[Test]
		public void UpdatingAKeyKeepsOneEntryWithTheOriginalKey()
		{
			// Integral float keys and integer keys are the same key; an update must not add a second entry
			// or change how the key prints.
			string res = Script.RunString(@"
				local t = {}
				t[1] = 'a'; t[1.0] = 'b'; t[2^53] = 'c'; t[2^53] = 'd'; t[1.5] = 'e'; t[1.5] = 'f'
				t.s = 'g'; t['s'] = 'h'
				local r = {}
				for k, v in pairs(t) do r[#r + 1] = type(k) .. ':' .. tostring(k) .. '=' .. v end
				return table.concat(r, ',')").String;

			Assert.AreEqual("number:1=b,number:9007199254740992=d,number:1.5=f,string:s=h", res);
		}

		[Test]
		public void NewIndexRunsForAbsentKeysOnlyWhenTheMetatableIsSetAfterTheFirstStores()
		{
			// A table without a metatable skips the __newindex lookup; that shortcut must not stick to
			// the table once it gets a metatable, nor when the metatable gains __newindex later.
			string res = Script.RunString(@"
				local log = {}
				local t = {}
				t.a = 1; t[1] = 1
				local mt = {}
				setmetatable(t, mt)
				t.b = 2                       -- metatable without __newindex: raw store
				mt.__newindex = function(tt, k, v) log[#log + 1] = tostring(k) rawset(tt, k, v * 10) end
				t.a = 3; t[1] = 3             -- existing keys: raw store, no __newindex
				t.c = 4; t[2] = 4             -- absent keys: __newindex
				t.a = nil; t.a = 5            -- a became absent: __newindex again
				setmetatable(t, nil)
				t.d = 6                       -- metatable removed: raw store
				return table.concat(log, ',') .. '|' .. t.a .. ',' .. t.b .. ',' .. t.c .. ',' .. t.d .. ',' .. t[1] .. ',' .. t[2]").String;

			Assert.AreEqual("c,2,a|50,2,40,6,3,40", res);
		}

		[Test]
		public void NewIndexTableChainStillStoresIntoTheTargetTable()
		{
			string res = Script.RunString(@"
				local store = {}
				local t = setmetatable({}, { __newindex = store })
				t.x = 1
				return tostring(rawget(t, 'x')) .. ',' .. store.x").String;

			Assert.AreEqual("nil,1", res);
		}

		[Test]
		public void StoringWithANilOrNaNKeyStillFailsWithoutAMetatable()
		{
			string res = Script.RunString(@"
				local t = {}
				local ok1, e1 = pcall(function() t[nil] = 1 end)
				local ok2, e2 = pcall(function() t[0/0] = 1 end)
				return tostring(ok1) .. ':' .. e1 .. '|' .. tostring(ok2) .. ':' .. e2").String;

			StringAssert.StartsWith("false:", res);
			StringAssert.Contains("table index is nil", res);
			StringAssert.Contains("|false:", res);
			StringAssert.Contains("table index is NaN", res);
		}

		// ---- Work bounds: #t and dead-key collection must not rescan the whole table per operation ----

		// Table counts the entries its length scans and dead-key sweeps visit in a private thread-static
		// counter; the tests read it by reflection to bound the work without timing anything.
		static long ScanSteps()
		{
			FieldInfo f = typeof(Table).GetField("s_ScanSteps", BindingFlags.NonPublic | BindingFlags.Static);
			Assert.IsNotNull(f, "Table.s_ScanSteps not found");
			return (long)f.GetValue(null);
		}

		static long ScanStepsOf(Script script, string code, out DynValue result)
		{
			long before = ScanSteps();
			result = script.DoString(code);
			return ScanSteps() - before;
		}

		[Test]
		public void TableInsertThenLengthDoesLinearWork()
		{
			// 10k table.insert used to rescan keys 1..n on every call (quadratic: ~0.6 s here).
			DynValue res;
			long steps = ScanStepsOf(new Script(), "local t = {} for i = 1, 10000 do table.insert(t, i) end return #t", out res);

			Assert.AreEqual(10000, res.Number);
			Assert.Less(steps, 4 * 10000, "entries visited by length scans");
		}

		[Test]
		public void AppendAtLengthPlusOneDoesLinearWork()
		{
			DynValue res;
			long steps = ScanStepsOf(new Script(), "local t = {} for i = 1, 10000 do t[#t + 1] = i end return #t", out res);

			Assert.AreEqual(10000, res.Number);
			Assert.Less(steps, 4 * 10000, "entries visited by length scans");
		}

		[Test]
		public void RemoveThenReaddChurnDoesLinearWork()
		{
			// Re-inserting after a nil swept every entry of the table looking for nil values, and the
			// sweep reset the cached length: each remove/re-add pair cost two full passes.
			var script = new Script();
			script.DoString("t, keys = {}, {} for i = 1, 10000 do t[i] = i end for i = 1, 64 do keys[i] = 'k' .. i t[keys[i]] = i end");

			DynValue res;
			long steps = ScanStepsOf(script, @"
				local s, j = 0, 1
				for i = 1, 2000 do
					local v = table.remove(t) t[#t + 1] = v
					local k = keys[j] t[k] = nil t[k] = i
					j = j % 64 + 1
					s = s + #t
				end
				return s", out res);

			Assert.AreEqual(2000 * 10000, res.Number);
			Assert.Less(steps, 10 * 2000, "entries visited by length scans and dead-key sweeps");
		}

		[Test]
		public void AStoreNextToAHoleDoesNotScanTheTable()
		{
			// t[1] = v after t[1] = nil walked the 10,000 values after it to find the length again, on every
			// store: 2,000 times slower than Lua 5.2 for a table of 40,000.
			var script = new Script();
			script.DoString("t, h = {}, {} for i = 1, 10000 do t[i] = i end for i = 10000, 1, -1 do h[i] = i end");

			DynValue res;
			long steps = ScanStepsOf(script, @"
				for i = 1, 1000 do
					t[1] = nil t[1] = i
					t[5000] = nil t[5000] = i
					h[1] = nil h[1] = i
				end
				return #t + #h", out res);

			Assert.AreEqual(20000, res.Number);
			Assert.Less(steps, 3 * 10000, "entries visited by length scans");
		}

		[Test]
		public void HolesFromTheEndOfAnArrayDoNotRebuildTheHashPart()
		{
			// Each new key after a t[i] = nil moved every entry of the hash part to make room for the keys
			// after i: quadratic, 640 times Lua 5.2 for 16,000 values on Mono.
			// The old code allocated a hash part per hole, 2.6 GB here.
			var script = new Script();
			DynValue res = null;
			long bytes = AllocatedBytes(() => res = script.DoString(@"
				local t = {} for i = 1, 10000 do t[i] = i end
				for i = 9999, 1, -2 do t[i] = nil t['x' .. i] = true end
				local n = 0 for k in pairs(t) do n = n + 1 end
				return n"));

			Assert.AreEqual(10000, res.Number);
			Assert.Less(bytes, 8 << 20, "bytes allocated");
		}

		[Test]
		public void AKeyThatIsGoneHasNoNextKey()
		{
			// Its place is still there: a hole in the ordered prefix, or a place in the run after a field. A loop that
			// went on from it would hide that its key is no longer valid.
			foreach (string code in new[] { "return { 1, 2, 3, 4, 5 }", "return { x = 1, 1, 2, 3, 4, 5 }" })
			{
				Table t = new Script().DoString(code).Table;
				Assert.IsTrue(t.Remove(3));
				Assert.IsNull(t.NextKey(DynValue.NewNumber(3)), code);
				Assert.AreEqual(4, t.NextKey(DynValue.NewNumber(2)).Value.Key.Number, code);

				// Set to nil, it stays until the table gets a new key.
				t.Set(4, DynValue.Nil);
				Assert.AreEqual(5, t.NextKey(DynValue.NewNumber(4)).Value.Key.Number, code);
				t.Set("new", DynValue.True);
				Assert.IsNull(t.NextKey(DynValue.NewNumber(4)), code);
			}
		}

		[Test]
		public void VarArgsInAConstructorRefuseAValueOfAnotherScript()
		{
			Script s = new Script();
			s.Globals["f"] = DynValue.NewCallback((c, a) => DynValue.NewTable(new Table(new Script())));
			Assert.Throws<ScriptRuntimeException>(() => s.DoString("local function g(...) return { ... } end return g(f())"));
		}

		[Test]
		public void KeysThatComeBackFromTheEndDoLinearWork()
		{
			// A forgotten key that gets a value again takes the keys after it out of the ordered prefix. At
			// least as many keys leave as there are entries to move, so the work is in proportion to the keys.
			var script = new Script();
			DynValue res = null;
			long before = ScanSteps();
			long bytes = AllocatedBytes(() => res = script.DoString(@"
				local t = {} for i = 1, 10000 do t[i] = i end
				for i = 9999, 1, -2 do t[i] = nil t['x' .. i] = true t[i] = -i end
				local n, last = 0 for k in pairs(t) do n = n + 1 last = k end
				return n * 100000 + last"));

			Assert.AreEqual(15000.0 * 100000 + 1, res.Number);
			Assert.Less(ScanSteps() - before, 12 * 10000, "entries visited");
			Assert.Less(bytes, 16 << 20, "bytes allocated");
		}

		[Test]
		public void RemoveOfEverySecondKeyFromTheEndDoesLinearWork()
		{
			// The old code allocated a hash part per removal, 2.6 GB here.
			Table table = null;

			long bytes = AllocatedBytes(() =>
			{
				table = new Table(new Script());
				for (int i = 1; i <= 10000; i++) table.Set(i, DynValue.NewNumber(i));
				for (int i = 9999; i >= 1; i -= 2) Assert.IsTrue(table.Remove(i));
			});

			Assert.AreEqual(5000, table.Pairs.Count());
			Assert.AreEqual(0, table.Length);
			Assert.Less(bytes, 8 << 20, "bytes allocated");
		}

		// Stores, nils, removals and a walk with next in a random order, against a list that keeps the order
		// by the rules of the class: a key that is forgotten and comes back goes to the end.
		[Test]
		public void OrderOfPairsUnderRandomStoresAndRemovals()
		{
			var random = new Random(4711);

			for (int round = 0; round < 300; round++)
			{
				var table = new Table(new Script());
				var order = new List<object>();
				var dead = new HashSet<object>();
				int size = 3 + random.Next(30);

				// every third table starts with a field, every third one at key 2: their keys are a run
				if (round % 3 == 1) { table.Set("first", DynValue.True); order.Add("first"); }

				for (int k = (round % 3 == 2) ? 2 : 1; k <= size; k++) { table.Set(k, DynValue.True); order.Add(k); }

				for (int step = 0; step < 200; step++)
				{
					object key = random.Next(3) == 0 ? (object)("s" + random.Next(6)) : 1 + random.Next(size + 4);
					int what = random.Next(6);

					if (what < 2)
					{
						// a store: a new key ends the wait of the dead ones
						bool isNew = !order.Contains(key);
						table.Set(key, DynValue.True);

						if (isNew || dead.Contains(key))
						{
							dead.Remove(key);
							foreach (object d in dead) order.Remove(d);
							dead.Clear();
							if (isNew) order.Add(key);
						}
					}
					else if (what < 4)
					{
						table.Set(key, DynValue.Nil);
						if (order.Contains(key)) dead.Add(key);
					}
					else if (what == 4)
					{
						table.Remove(key);
						order.Remove(key);
						dead.Remove(key);
					}

					var expected = order.Where(k => !dead.Contains(k)).Select(k => k.ToString()).ToArray();
					var actual = table.Pairs.Select(p => p.Key.ToObject().ToString()).ToArray();
					CollectionAssert.AreEqual(expected, actual, "round " + round + ", step " + step);

					// next from every key reaches the same keys
					var walked = new List<string>();
					for (TablePair? pair = table.NextKey(DynValue.Nil); pair != null && !pair.Value.Key.IsNil(); pair = table.NextKey(pair.Value.Key))
						walked.Add(pair.Value.Key.ToObject().ToString());
					CollectionAssert.AreEqual(expected, walked, "next, round " + round + ", step " + step);
				}
			}
		}

		[Test]
		public void FindingALengthAgainAndAgainReachesTheInterruptHandler()
		{
			// 5,000 instructions: without the scans the handler would not run once.
			var script = new Script();
			int calls = 0;
			script.Options.InterruptHandler = executed => { calls++; return false; };
			script.DoString("t = {} for i = 1, 20000 do t[i] = i end");
			calls = 0;

			DynValue res = script.DoString("local s = 0 for i = 1, 500 do t[1] = nil t[1] = i s = s + #t end return s");

			Assert.AreEqual(500 * 20000, res.Number);
			Assert.IsTrue(calls >= 500, calls + " interrupt handler calls for 10,000,000 keys looked at");
		}

		// Stores, removals and lengths in a random order, against a dictionary: the length is the first border
		// whenever it is asked for, in the array part and in the hash part.
		[Test]
		public void LengthIsTheFirstBorderUnderRandomStores()
		{
			var random = new Random(20261224);

			for (int round = 0; round < 200; round++)
			{
				var script = new Script();
				var table = new Table(script);
				var model = new HashSet<int>();
				int size = 2 + random.Next(40);

				if (round % 3 == 1)
					for (int k = size; k >= 1; k--) { table.Set(k, DynValue.True); model.Add(k); }
				else if (round % 3 == 2)
					for (int k = 1; k <= size; k++) { table.Set(k, DynValue.True); model.Add(k); }

				for (int step = 0; step < 300; step++)
				{
					int k = 1 + random.Next(size + 3);
					int what = random.Next(8);

					if (what < 3) { table.Set(k, DynValue.True); model.Add(k); }
					else if (what < 5) { table.Set(k, DynValue.Nil); model.Remove(k); }
					else if (what == 5) { table.Remove(k); model.Remove(k); }
					else if (what == 6) { table.Append(DynValue.True); int n = 0; while (model.Contains(n + 1)) n++; model.Add(n + 1); }

					if (what == 7 || random.Next(4) == 0)
					{
						int border = 0;
						while (model.Contains(border + 1)) border++;
						Assert.AreEqual(border, table.Length, "round " + round + ", step " + step);
					}
				}
			}
		}

		static int EntriesOf(Table table)
		{
			return (int)typeof(Table).GetField("m_Count", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(table);
		}

		// Integer keys stored one after the other need no entry each in the hash part for their place in the
		// order, also when the table does not start at 1 or has other keys first.
		[Test]
		public void IntegerKeysInARowShareOneEntry()
		{
			Script script = new Script();
			script.DoString(@"
				from2, from0, field, listed = {}, {}, { n = 0 }, { name = 'x', 1, 2, 3, 4, 5, 6, 7, 8 }
				for i = 2, 10000 do from2[i] = true end
				for i = 0, 10000 do from0[i] = i end
				for i = 1, 10000 do field[i] = i; field.n = i end
				for i = 9, 10000 do listed[i] = i end
			");

			Assert.AreEqual(1, EntriesOf(script.Globals.Get("from2").Table));
			Assert.AreEqual(2, EntriesOf(script.Globals.Get("from0").Table));
			Assert.AreEqual(2, EntriesOf(script.Globals.Get("field").Table));
			Assert.AreEqual(2, EntriesOf(script.Globals.Get("listed").Table));

			DynValue order = script.DoString(@"
				local out = {}
				from0.last = true
				from0[5] = nil
				from0.more = true        -- forgets key 5
				from0[5] = 'back'        -- so it goes to the end
				from0[10001] = 'new'
				local n = 0
				for k, v in pairs(from0) do
					n = n + 1
					if n <= 6 or n > 9998 then out[#out + 1] = tostring(k) end
				end
				out[#out + 1] = tostring(n)
				out[#out + 1] = tostring(next(from0, 10000))
				out[#out + 1] = tostring(next(listed, 'name')) .. tostring(next(listed, 8)) .. tostring(next(listed, 10000))
				return table.concat(out, ' ')");

			Assert.AreEqual("0 1 2 3 4 6 9999 10000 last more 5 10001 10004 last 19nil", order.String);
		}

		// The longest chain of entries that share a bucket of the hash part, read by reflection.
		static int LongestChain(Table table)
		{
			const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Public;
			Array entries = (Array)typeof(Table).GetField("m_Entries", flags).GetValue(table);
			FieldInfo next = entries.GetType().GetElementType().GetField("Next", flags);
			FieldInfo key = entries.GetType().GetElementType().GetField("Key", flags);
			FieldInfo first = key.FieldType.GetField("First", flags); // of the bucket with the number of this entry
			int longest = 0;

			foreach (object entry in entries)
			{
				int head = (int)first.GetValue(key.GetValue(entry)), length = 0;

				for (int i = head - 1; i >= 0; i = (int)next.GetValue(entries.GetValue(i)))
					length++;

				longest = Math.Max(longest, length);
			}

			return longest;
		}

		// 4,096 strings that Mono 6.8 gives one hash: its String.GetHashCode is Marvin with a seed written
		// in mscorlib (12874512). Each row is four characters in two forms that leave Marvin's state the
		// same. The table must not put them into one chain. (Ordinary strings where the runtime's hash has
		// a seed of its own, as on .NET 8.)
		[Test]
		public void StringKeysWithOneHashOnMonoAreSpread()
		{
			int[,] stages =
			{
				{ 26590, 49959, 7032, 46326, 38930, 22161, 65, 65 },
				{ 12553, 38730, 23328, 615, 50259, 42862, 65, 65 },
				{ 32767, 1088, 49544, 24836, 52198, 35341, 65, 65 },
				{ 53780, 38202, 1172, 38259, 44237, 52233, 65, 65 },
				{ 45696, 1969, 36474, 48912, 46941, 29586, 65, 65 },
				{ 12110, 23377, 45873, 38371, 18941, 25575, 65, 65 },
				{ 51321, 13080, 42416, 43938, 48624, 7266, 65, 65 },
				{ 17826, 53271, 21753, 11890, 23126, 19194, 65, 65 },
				{ 37595, 49687, 34061, 15870, 51856, 1587, 65, 65 },
				{ 26730, 47527, 54345, 19317, 1578, 12378, 65, 65 },
				{ 44387, 49799, 29992, 31006, 34453, 18945, 65, 65 },
				{ 34438, 37820, 6751, 8675, 10220, 29155, 65, 65 }
			};

			Table table = new Table(new Script());

			for (int i = 0; i < 4096; i++)
			{
				char[] key = new char[48];

				for (int stage = 0; stage < 12; stage++)
					for (int c = 0; c < 4; c++)
						key[stage * 4 + c] = (char)stages[stage, (i >> stage & 1) * 4 + c];

				table.Set(new string(key), DynValue.True);
			}

			Assert.AreEqual(4096, table.Pairs.Count());
			Assert.IsTrue(LongestChain(table) <= 16, "longest chain: " + LongestChain(table));
		}

		[Test]
		public void NumberKeysChosenForOneBucketAreSpread()
		{
			// Each family had one bucket for all its keys: 4,096 stores walked 8 million entries, 117 to 195
			// times the time of Lua 5.2. 340573321 is the inverse of the multiplier that the bucket function used.
			string[] families =
			{
				"local k = (p * 340573321) % 4294967296 if k >= 2147483648 then k = k - 4294967296 end t[k] = p",
				"t[p * 4294967297] = p",
				"t[p * 4294967297 + 0.5] = p",
				"t[p * 4294967296 + p / 8192] = p",
			};

			foreach (string family in families)
			{
				// The multiplier is drawn when the process starts, and 7 of the 32,768 give the first family a chain of 64 or more:
				// one bad draw is chance, and a script cannot know of it. So the keys are asked with a second step too. A table
				// whose buckets can be chosen fails with both, and of the draws only the old multiplier itself does.
				int longest = int.MaxValue;

				foreach (int step in new[] { 1, 7 })
				{
					Table table = new Script().DoString("local t = {} for p = " + step + ", " + 4096 * step + ", " + step + " do " + family + " end return t").Table;

					Assert.AreEqual(4096, table.Pairs.Count(), family);
					longest = Math.Min(longest, LongestChain(table));
				}

				Assert.Less(longest, 64, family);
			}
		}

		// ---- Border semantics: #t is the first border from 1 (the smallest n with t[n] ~= nil and t[n+1] == nil),
		// but for a constructor that lists a nil, which gives the border that Lua 5.2 gives ----

		// Lua 5.2.4 prints the same lines.
		[Test]
		public void LengthOfAConstructorWithNilsIsLuas()
		{
			string res = Script.RunString(@"
				local r = {}
				local function P(...) r[#r + 1] = table.concat({ ... }, ' ') end
				local function open() return nil, 'no such file' end
				local function pack(...) return { ... } end
				P(#{ open() }, select(2, table.unpack({ open() })))
				P(#pack(open()), #pack(nil), #pack(nil, nil, 3), #pack(1, nil, 3), #pack(1, nil, 3, nil))
				P(#{ nil, 2 }, #{ 1, nil, 3 }, #{ nil, 2, nil }, #{ 1, nil, 3, nil, 5 }, #{ nil, nil, 3, nil })
				P(#{ x = 1, nil, 2 }, #{ nil, 2, [3] = 3 }, #{ (open()) }, #{ 0, open() }, #{ open(), 1 })
				local t = { nil, 2, 3 }
				t[#t + 1] = 4 P(#t)
				t[#t] = nil P(#t)
				t[#t] = nil P(#t)
				t[#t] = nil P(#t)
				t = { nil, nil, 3 } t[#t] = nil P(#t)
				return table.concat(r, '|')").String;

			Assert.AreEqual("2 no such file|2 0 3 3 1|2 3 0 5 0|2 3 0 3 2|4|3|2|0|0", res);
		}

		// Every mix of nil and a value, up to 9 of them, through the C# methods that remove a key: the length
		// stays a border.
		[Test]
		public void LengthStaysABorderAfterAConstructorWithNils()
		{
			var script = new Script();
			var pack = script.DoString("return function(...) return { ... } end");

			for (int bits = 0; bits < 1 << 9; bits++)
			{
				var args = new DynValue[9];

				for (int i = 0; i < 9; i++)
					args[i] = (bits >> i & 1) != 0 ? DynValue.NewNumber(i + 1) : DynValue.Nil;

				for (int way = 0; way < 3; way++)
				{
					Table t = script.Call(pack, args).Table;

					for (int step = 0; step < 12; step++)
					{
						int n = t.Length, k = 1 + (bits + step * 5) % 10;

						Assert.IsTrue(n == 0 || !t.Get(n).IsNil(), "t[#t] of " + bits + " after step " + step);
						Assert.IsTrue(t.Get(n + 1).IsNil(), "t[#t + 1] of " + bits + " after step " + step);

						if (way == 0) t.Set(k, DynValue.Nil);
						else if (way == 1) t.Remove(k);
						else if (step % 2 == 0) t.Append(DynValue.True);
						else t.Set(DynValue.NewNumber(t.Length), DynValue.Nil);
					}
				}
			}
		}

		[Test]
		public void AConstructorWithNilsIsNoJsonList()
		{
			var script = new Script(CoreModules.Preset_Complete);

			Assert.AreEqual("{\"x\":1,\"2\":2}", script.DoString("return json.serialize({ nil, 2, x = 1 })").String);
			Assert.AreEqual("{\"1\":1,\"3\":3}", script.DoString("return json.serialize({ 1, nil, 3 })").String);
			Assert.AreEqual("[1,2]", script.DoString("return json.serialize({ 1, 2, nil })").String);
		}

		[Test]
		public void LengthWithHolesIsTheFirstBorder()
		{
			string res = Script.RunString(@"
				local r = {}
				local function L(t) r[#r + 1] = #t end
				local t = { 1, 2 }; t[4] = 4; L(t)
				t = {}; t[2] = 2; L(t)
				t = { n = 1 }; L(t)
				t = {}; t[1] = 1; t[2] = 2; t[4] = 4; L(t)
				t[3] = 3; L(t)                   -- filling the hole joins the run after it
				t[2] = nil; L(t)                 -- hole in the middle
				t[2] = 2; L(t)
				t[4] = nil; L(t)                 -- nil at the end
				t[#t] = nil; L(t)
				t[10] = 10; L(t)                 -- beyond the border: no change
				for i = 3, 9 do t[i] = i end; L(t)
				t[10] = nil; L(t)
				t[1] = nil; L(t)
				t[1] = 1; L(t)
				t[1.0] = 'one'; t[3.5] = 1; t['11'] = 1; L(t)
				t[0] = 0; t[-1] = -1; L(t)
				t[5] = false; L(t)               -- false is a value, not a hole
				return table.concat(r, ',')").String;

			Assert.AreEqual("2,0,0,2,4,1,4,3,2,2,10,9,0,9,9,9,9", res);
		}

		[Test]
		public void LengthIsCorrectAfterEveryAppendAndRemoveAtTheEnd()
		{
			string res = Script.RunString(@"
				local t, bad = {}, {}
				for i = 1, 300 do
					t[#t + 1] = i
					if #t ~= i then bad[#bad + 1] = 'append ' .. i .. ' -> ' .. #t end
				end
				for i = 300, 1, -1 do
					t[#t] = nil
					if #t ~= i - 1 then bad[#bad + 1] = 'remove ' .. i .. ' -> ' .. #t end
				end
				for i = 1, 50 do t[#t + 1] = i; t[#t + 1] = i; t[#t] = nil end
				if #t ~= 50 then bad[#bad + 1] = 'mixed -> ' .. #t end
				return table.concat(bad, '; ')").String;

			Assert.AreEqual("", res);
		}

		[Test]
		public void TableInsertAndRemoveKeepTheLengthAndContents()
		{
			string res = Script.RunString(@"
				local r = {}
				local t = {}
				local function S() r[#r + 1] = #t .. ':' .. table.concat(t, ',') end
				for i = 1, 5 do table.insert(t, i) end; S()
				table.insert(t, 1, 0); S()
				table.insert(t, 4, 9); S()
				table.insert(t, #t + 1, 7); S()
				r[#r + 1] = table.remove(t); S()
				r[#r + 1] = table.remove(t, 1); S()
				r[#r + 1] = table.remove(t, 3); S()
				while #t > 0 do table.remove(t) end; S()
				r[#r + 1] = tostring(table.remove(t)); S()
				table.insert(t, 'a'); table.insert(t, 'b'); S()
				t[4] = 'd'; table.insert(t, 'c'); S()   -- appending into the hole joins the run after it
				return table.concat(r, ' ')").String;

			Assert.AreEqual("5:1,2,3,4,5 6:0,1,2,3,4,5 7:0,1,2,9,3,4,5 8:0,1,2,9,3,4,5,7 7 7:0,1,2,9,3,4,5 0 6:1,2,9,3,4,5 9 5:1,2,3,4,5 0: nil 0: 2:a,b 4:a,b,c,d", res);
		}

		[Test]
		public void LengthMatchesTheFirstBorderUnderRandomEdits()
		{
			// C# API edits (Set, Remove, Append, Clear, CollectDeadKeys) on keys 1..24, checked after each
			// step against a scan of t[1], t[2], ... A fixed seed keeps the sequence reproducible.
			var rnd = new Random(20261028);
			var t = new Table(new Script());

			for (int step = 0; step < 5000; step++)
			{
				int op = rnd.Next(100);
				int k = rnd.Next(1, 25);

				if (op < 45) t.Set(k, DynValue.NewNumber(step));
				else if (op < 80) t.Set(DynValue.NewNumber(k), DynValue.Nil);
				else if (op < 88) t.Remove(k);
				else if (op < 95) t.Append(DynValue.NewNumber(step));
				else if (op < 98) t.CollectDeadKeys();
				else t.Clear();

				int border = 0;
				while (t.RawGet(border + 1) != null && !t.RawGet(border + 1).IsNil())
					border++;

				Assert.AreEqual(border, t.Length, "after step " + step);
			}
		}

		// ---- pairs order: insertion order, with today's rules for keys that were set to nil ----

		const string PairsToString = @"return function(t)
			local r = {}
			for k, v in pairs(t) do r[#r + 1] = tostring(k) .. '=' .. tostring(v) end
			return table.concat(r, ',')
		end";

		[Test]
		public void PairsOrderIsPinnedForMixedKeysWithRemovalsAndReinsertions()
		{
			// The rules, pinned: entries iterate in insertion order; assigning nil leaves the entry in
			// place; assigning a value to a key whose entry is still there keeps its place. Storing a value
			// into a new or nil key after a nil was stored drops every entry that holds nil, so a key whose
			// entry was dropped moves to the end when it gets a value again. (Until 2026-10 only the first
			// such entry was dropped; the last two checkpoints differed: '1=2,m=1 | 1=2,x=4,m=1,y=3'.)
			string res = Script.RunString(@"
				local r = {}
				local function P(t) local s = {} for k, v in pairs(t) do s[#s + 1] = tostring(k) .. '=' .. tostring(v) end r[#r + 1] = table.concat(s, ',') end
				local t = {}
				t[1] = 'a'; t.x = 'b'; t[2] = 'c'; t.y = 'd'; t[3] = 'e'; P(t)
				t.x = nil; t[2] = nil; P(t)
				t.x = 'B'; P(t)                  -- x keeps its place; the nil entry of 2 is dropped
				t[2] = 'C'; P(t)                 -- 2 is new again: appended
				t.z = 'f'; P(t)
				t[1] = nil; t.w = 'g'; P(t)      -- new key w drops the nil entry of 1
				t[1] = 'A'; P(t)
				t.y = nil; t.y = 'D'; P(t)       -- y re-set before any other insert: keeps its place
				t[3] = nil; t[3] = nil; t.q = nil; t[3] = 'E'; P(t)
				t.x = nil; t.q = 'h'; t.x = 'X'; P(t)
				for k in pairs(t) do t[k] = nil end; P(t)
				t.m = 1; t[1] = 2; P(t)          -- m drops every dead entry: 1 is new again
				t.y = 3; t.x = 4; P(t)           -- so are y and x: appended
				return table.concat(r, ' | ')").String;

			Assert.AreEqual(
				"1=a,x=b,2=c,y=d,3=e | 1=a,y=d,3=e | 1=a,x=B,y=d,3=e | 1=a,x=B,y=d,3=e,2=C | 1=a,x=B,y=d,3=e,2=C,z=f | " +
				"x=B,y=d,3=e,2=C,z=f,w=g | x=B,y=d,3=e,2=C,z=f,w=g,1=A | x=B,y=D,3=e,2=C,z=f,w=g,1=A | " +
				"x=B,y=D,3=E,2=C,z=f,w=g,1=A | y=D,3=E,2=C,z=f,w=g,1=A,q=h,x=X |  | m=1,1=2 | m=1,1=2,y=3,x=4", res);
		}

		[Test]
		public void EveryDeadKeyIsForgottenAtTheNextInsert()
		{
			// A key set to nil is forgotten when the next new key is stored, so it goes to the end when it
			// gets a value again. The sweep used to stop after the first dead key: b kept its old place
			// before c, so the order depended on how many keys had been cleared.
			string res = Script.RunString(@"
				local t = {}
				t.a = 1; t.b = 2; t.c = 3
				t.a = nil; t.b = nil
				t.d = 4
				t.b = 5; t.a = 6
				local s = {}
				for k, v in pairs(t) do s[#s + 1] = k .. '=' .. v end
				return table.concat(s, ',')").String;

			Assert.AreEqual("c=3,d=4,b=5,a=6", res);
		}

		static string HostView(Table t)
		{
			return string.Join(",", t.Pairs.Select(p => p.Key.ToPrintString() + "=" + p.Value.ToPrintString()))
				+ " | " + string.Join(",", t.Keys.Select(k => k.ToPrintString()))
				+ " | " + string.Join(",", t.Values.Select(v => v.ToPrintString()));
		}

		[Test]
		public void HostEnumerationSkipsKeysSetToNil()
		{
			// Table.Pairs, Keys and Values returned keys whose value had been set to nil (as nil pairs), so
			// hosts that convert tables saw fields the script had removed: a sequence with a cleared field
			// became the JSON object {"1":10,"2":20,"x":null} instead of [10,20].
			var script = new Script();
			script.DoString(@"
				seq = { 10, 20 }; seq.x = 1; seq.x = nil
				obj = {}; obj.a = 1; obj.b = 2; obj.c = 3; obj.a = nil; obj.b = nil; obj.d = 4
				json_obj = json.serialize(obj)
				rec = { a = 1, x = 2 }; rec.x = nil
				json_rec = json.serialize(rec)");

			Assert.AreEqual("1=10,2=20 | 1,2 | 10,20", HostView(script.Globals.Get("seq").Table), "cleared field, no insert after it");
			Assert.AreEqual("c=3,d=4 | c,d | 3,4", HostView(script.Globals.Get("obj").Table), "two cleared fields, then an insert");
			Assert.AreEqual("{\"c\":3,\"d\":4}", script.Globals.Get("json_obj").String);
			Assert.AreEqual("{\"a\":1}", script.Globals.Get("json_rec").String);
		}

		[Test]
		public void TableRemoveOnAnEmptyTableLeavesNoEntry()
		{
			// table.remove on an empty table used to store nil under an internal integer key 0 that script
			// key 0 cannot reach; when that entry came first, pairs() failed with "invalid key to 'next'".
			// Lua 5.2 returns t[0] and assigns nil to it, which changes nothing when t[0] is nil.
			var script = new Script();
			DynValue res = script.DoString(@"
				t = {}
				local r = table.remove(t)
				t[1] = 'a'
				local s = {}
				for k, v in pairs(t) do s[#s + 1] = tostring(k) .. '=' .. tostring(v) end
				return tostring(r) .. '|' .. table.concat(s, ',') .. '|' .. #t");

			Assert.AreEqual("nil|1=a|1", res.String);
			Assert.AreEqual(1, script.Globals.Get("t").Table.Pairs.Count(), "entries seen by hosts");
		}

		[Test]
		public void TableRemoveOnAnEmptyTableReturnsAndClearsKeyZero()
		{
			// Lua 5.2: with #t == 0 the default position is 0, so t[0] is returned and set to nil.
			string res = Script.RunString(@"
				local t = { [0] = 'x' }
				local r = table.remove(t)
				return tostring(r) .. ',' .. tostring(t[0]) .. ',' .. tostring(next(t))").String;

			Assert.AreEqual("x,nil,nil", res);
		}

		[Test]
		public void TableRemoveOnAnEmptyTableRejectsNegativePositions()
		{
			// Lua 5.2 checks 1 <= pos <= #t + 1 whenever pos differs from #t; MoonSharp skipped the check
			// on empty tables and stored nil under keys pos..0.
			string res = Script.RunString(@"
				local t = {}
				local ok, err = pcall(table.remove, t, -2)
				return tostring(ok) .. '|' .. tostring(err) .. '|' .. tostring(next(t))").String;

			StringAssert.StartsWith("false|", res);
			StringAssert.Contains("position out of bounds", res);
			StringAssert.EndsWith("|nil", res);
		}

		/// <summary>
		/// Reference model of the table's entry list as the linked-list table kept it (with its dead-key bugs
		/// fixed): entries in insertion order, a key set to nil keeps its entry (even a key that was absent),
		/// and storing a value into a new or nil key after a nil was stored drops every entry that holds nil.
		/// Keys are the keys' print strings.
		/// </summary>
		sealed class EntryListModel
		{
			readonly List<KeyValuePair<string, string>> m_Entries = new List<KeyValuePair<string, string>>();
			bool m_HasNil;

			public void Set(string key, string val)
			{
				int idx = m_Entries.FindIndex(e => e.Key == key);
				bool wasAbsentOrNil = idx < 0 || m_Entries[idx].Value == null;

				if (idx >= 0) m_Entries[idx] = new KeyValuePair<string, string>(key, val);
				else m_Entries.Add(new KeyValuePair<string, string>(key, val));

				if (m_HasNil && val != null && wasAbsentOrNil)
					Collect();
				else if (val == null)
					m_HasNil = true;
			}

			public void Remove(string key)
			{
				m_Entries.RemoveAll(e => e.Key == key);
			}

			public void Collect()
			{
				m_Entries.RemoveAll(e => e.Value == null);
				m_HasNil = false;
			}

			public bool IsLive(string key)
			{
				return m_Entries.Exists(e => e.Key == key && e.Value != null);
			}

			public int Border()
			{
				int n = 0;
				while (IsLive((n + 1).ToString())) n++;
				return n;
			}

			public string Live()
			{
				return string.Join(",", m_Entries.Where(e => e.Value != null).Select(e => e.Key + "=" + e.Value));
			}
		}

		static string HostPairs(Table t)
		{
			return string.Join(",", t.Pairs.Select(p => p.Key.ToPrintString() + "=" + (p.Value.IsNil() ? "nil" : p.Value.ToPrintString())));
		}

		[Test]
		public void PairsOrderMatchesTheInsertionModelUnderRandomEdits()
		{
			// Random script-style stores of mixed integer and string keys, C# removes and explicit
			// CollectDeadKeys calls must leave pairs() and Table.Pairs in the model's order.
			var rnd = new Random(1028);
			var script = new Script();
			var t = new Table(script);
			DynValue tv = DynValue.NewTable(t);
			DynValue pairsToString = script.DoString(PairsToString);
			var model = new EntryListModel();
			string[] keys = { "1", "2", "3", "4", "5", "6", "a", "b", "c", "d", "e", "f" };

			for (int step = 0; step < 3000; step++)
			{
				string key = keys[rnd.Next(keys.Length)];
				DynValue dkey = char.IsDigit(key[0]) ? DynValue.NewNumber(int.Parse(key)) : DynValue.NewString(key);
				int op = rnd.Next(100);

				if (op < 90)
				{
					string val = op < 50 ? step.ToString() : null;
					t.Set(dkey, val == null ? DynValue.Nil : DynValue.NewNumber(step));
					model.Set(key, val);
				}
				else if (op < 97)
				{
					t.Remove(dkey);
					model.Remove(key);
				}
				else
				{
					t.CollectDeadKeys();
					model.Collect();
				}

				string expected = model.Live();
				Assert.AreEqual(expected, HostPairs(t), "Table.Pairs after step " + step);
				Assert.AreEqual(expected, script.Call(pairsToString, tv).String, "pairs() after step " + step);
			}
		}

		[Test]
		public void ContentsLengthAndOrderMatchTheEntryListModelOverEveryKeyKind()
		{
			// Differential check against the model over keys that reach every storage path: a dense run
			// (array prefix), integer keys that arrive after other keys (pointer entries), sparse integers
			// (hash part, moved into the array when it grows), a queue over growing integer keys (the
			// sparse-array guard), zero and negatives, fractions, booleans and strings. Every step compares
			// contents and order (Table.Pairs) and #t; every 64th step also pairs() in a script.
			var rnd = new Random(20261028);
			var script = new Script();
			var t = new Table(script);
			DynValue tv = DynValue.NewTable(t);
			DynValue pairsToString = script.DoString(PairsToString);
			var model = new EntryListModel();
			int head = 1, tail = 1;

			for (int step = 0; step < 20000; step++)
			{
				DynValue dkey;
				int r = rnd.Next(100);

				if (step % 2000 == 0)
				{
					t.Clear();
					model = new EntryListModel();
					head = tail = 1;
				}

				if (r < 15)
				{
					// queue: push at the tail, sometimes pop at the head
					dkey = DynValue.NewNumber(tail++);
					if (rnd.Next(2) == 0)
					{
						DynValue h = DynValue.NewNumber(head++);
						t.Set(h, DynValue.Nil);
						model.Set(h.ToPrintString(), null);
					}
				}
				else if (r < 50) dkey = DynValue.NewNumber(rnd.Next(1, 41));
				else if (r < 60) dkey = DynValue.NewNumber(rnd.Next(41, 700));
				else if (r < 64) dkey = DynValue.NewNumber(-rnd.Next(0, 4));
				else if (r < 68) dkey = DynValue.NewNumber(rnd.Next(0, 20) + 0.5);
				else if (r < 70) dkey = DynValue.NewBoolean(rnd.Next(2) == 0);
				else dkey = DynValue.NewString("s" + rnd.Next(40));

				string key = dkey.ToPrintString();
				int op = rnd.Next(100);

				if (op < 55)
				{
					t.Set(dkey, DynValue.NewNumber(step));
					model.Set(key, step.ToString());
				}
				else if (op < 85)
				{
					t.Set(dkey, DynValue.Nil);
					model.Set(key, null);
				}
				else if (op < 92)
				{
					int n = model.Border() + 1;
					t.Append(DynValue.NewNumber(step));
					model.Set(n.ToString(), step.ToString());
				}
				else if (op < 98)
				{
					t.Remove(dkey);
					model.Remove(key);
				}
				else
				{
					t.CollectDeadKeys();
					model.Collect();
				}

				Assert.AreEqual(model.Live(), HostPairs(t), "Table.Pairs after step " + step);
				Assert.AreEqual(model.Border(), t.Length, "#t after step " + step);

				if (step % 64 == 0)
					Assert.AreEqual(model.Live(), script.Call(pairsToString, tv).String, "pairs() after step " + step);
			}
		}

		[Test]
		public void NextSurvivesClearingEveryKeyDuringTraversal()
		{
			// Lua allows assigning nil to existing fields while traversing; every key must still be visited.
			string res = Script.RunString(@"
				local t = {}
				for i = 1, 100 do t[i] = i; t['s' .. i] = i end
				local seen = 0
				for k, v in pairs(t) do seen = seen + 1; t[k] = nil end
				return seen .. ',' .. tostring(next(t)) .. ',' .. #t").String;

			Assert.AreEqual("200,nil,0", res);
		}

		[Test]
		public void NextSurvivesClearingKeysAheadDuringTraversal()
		{
			// Every storage path at once: a prefix run (1..20), array keys stored after a hash key (21..40),
			// a sparse integer, a fraction and strings. The loop clears the current key and, at key 10, two keys
			// it has not reached yet; those must be skipped, everything else visited once, in insertion order.
			string res = Script.RunString(@"
				local t = {}
				for i = 1, 20 do t[i] = i end
				t.a = 'a'
				for i = 21, 40 do t[i] = i end
				t[100] = 100; t[1.5] = 1.5; t.b = 'b'
				local seen = {}
				for k, v in pairs(t) do
					seen[#seen + 1] = tostring(k)
					t[k] = nil
					if k == 10 then t[30] = nil; t.b = nil end
				end
				return #seen .. ',' .. tostring(next(t)) .. ',' .. #t .. '|' .. table.concat(seen, ' ')").String;

			Assert.AreEqual("42,nil,0|1 2 3 4 5 6 7 8 9 10 11 12 13 14 15 16 17 18 19 20 a 21 22 23 24 25 26 27 28 29 " +
				"31 32 33 34 35 36 37 38 39 40 100 1.5", res);
		}

		[Test]
		public void HostEnumerationSurvivesClearingDuringTraversal()
		{
			var script = new Script();
			Table t = script.DoString("local t = {} for i = 1, 10 do t[i] = i end t.x = 1 t[11] = 11 t.y = 2 return t").Table;
			var seen = new List<string>();

			foreach (TablePair p in t.Pairs)
			{
				seen.Add(p.Key.ToPrintString());
				t.Set(p.Key, DynValue.Nil);
			}

			Assert.AreEqual("1,2,3,4,5,6,7,8,9,10,x,11,y", string.Join(",", seen));
			Assert.AreEqual(0, t.Pairs.Count());
		}

		[Test]
		public void IntegerKeysBelowOneSetFromTheHostAreTheScriptsKeys()
		{
			// Table.Set(int) stored keys below 1 in an index that script keys 0 and -1 never reached, so a
			// host's t.Set(0, v) was invisible to t[0] in a script (and the other way round).
			var script = new Script();
			Table t = script.DoString("t = { [-1] = 'script' } return t").Table;
			t.Set(0, DynValue.NewString("host"));

			string res = script.DoString("local s = {} for k, v in pairs(t) do s[#s + 1] = tostring(k) .. '=' .. v end return tostring(t[0]) .. '|' .. table.concat(s, ',')").String;

			Assert.AreEqual("host|-1=script,0=host", res);
			Assert.AreEqual("script", t.Get(-1).String);
			Assert.IsTrue(t.Remove(-1));
			Assert.AreEqual("nil", script.DoString("return tostring(t[-1])").String);
		}

		[Test]
		public void TablePairValueSetterStoresTheValue()
		{
			// The setter assigned the Value property to itself, so any write recursed until the stack
			// overflowed, which ends the process.
			var p = new TablePair(DynValue.NewString("k"), DynValue.NewNumber(1));
			p.Value = DynValue.NewNumber(2);

			Assert.AreEqual(2.0, p.Value.Number);
		}

		[Test]
		public void QueueOverGrowingIntegerKeysStaysSmall()
		{
			// A FIFO over ever-growing integer keys keeps 32 live entries. Growing the array part whenever
			// the next key fits kept a slot for every key ever pushed (8.4 MB after 1M push/pop pairs in the
			// prototype); the array grows only when more than half of the new size would hold values.
			var script = new Script();
			DynValue fill = script.DoString(@"return function(n)
				local q, head, tail = {}, 1, 1
				for i = 1, 32 do q[tail] = i tail = tail + 1 end
				for i = 1, n do q[tail] = i tail = tail + 1 q[head] = nil head = head + 1 end
				return q end");
			script.Call(fill, 10);

			// A measurement can hold memory that is not the queue's: Mono scans the stack conservatively and
			// kept 199,688 bytes once in six runs. What the queue keeps is in every measurement, so the
			// lowest of three hides none of it (as AllocationBudgetTests.AssertBudget).
			long retained = long.MaxValue;

			for (int again = 0; again < 3 && retained >= 64 * 1024; again++)
			{
				long before = AllocationBudgetTests.LiveBytes();
				DynValue q = script.Call(fill, 200000);
				retained = Math.Min(retained, AllocationBudgetTests.LiveBytes() - before);
				GC.KeepAlive(q);

				Assert.AreEqual(32, q.Table.Pairs.Count());
			}

			Assert.Less(retained, 64 * 1024, "bytes retained by a queue with 32 live entries after 200k push/pop pairs");
		}

		[Test]
		public void StoredValuesAreCopies()
		{
			// Tables keep values, not the host's DynValue objects: changing a DynValue after storing it does
			// not change the table, and what the table returns is read-only.
			var t = new Table(new Script());
			DynValue v = DynValue.NewNumber(1);
			t.Set("a", v);
			t.Set(1, v);
			v.Assign(DynValue.NewNumber(2));

			Assert.AreEqual(1, t.Get("a").Number);
			Assert.AreEqual(1, t.Get(1).Number);
			Assert.IsTrue(t.Get("a").ReadOnly);
			Assert.Throws<ScriptRuntimeException>(() => t.Get("a").Assign(DynValue.NewNumber(3)));
		}

		[Test]
		public void StoringNumbersFromScriptsDoesNotAllocate()
		{
			// Fractional numbers into new and existing keys of the array and hash parts, and the reads back.
			var script = new Script();
			DynValue fill = script.DoString(@"local t = { x = 0.5 } for i = 1, 64 do t[i] = 0.5 end
				return function() for i = 1, 64 do t[i] = t[i] * 1.5 t.x = t.x + i / 3 t[i + 0.5] = i / 7 end return t end");

			long bytes = AllocatedBytes(() => script.Call(fill));

			Assert.Less(bytes, 64 * 24, "bytes allocated by 192 number stores and 128 reads: " + bytes);
		}

		[Lua52]
		[Test]
		public void KeysKeepTheirSignAndDeadArrayKeysReadAsAbsent()
		{
			// -0 as a hash key prints as the script wrote it; a dead array key is absent for the host.
			var script = new Script();
			DynValue r = script.DoString(@"
				local t = {}
				local z = -0.0
				t[z] = 'zero'
				local k = next(t)
				local a = { 1, 2, 3 }
				a[2] = nil
				return tostring(k), t[0], a");

			Assert.AreEqual("-0", r.Tuple[0].String);
			Assert.AreEqual("zero", r.Tuple[1].String);
			Table a = r.Tuple[2].Table;
			Assert.IsNull(a.RawGet(2));
			Assert.IsTrue(a.Get(2).IsNil());
			Assert.AreEqual(new double[] { 1, 3 }, a.Values.Select(v => v.Number).ToArray());
		}

		[Lua52]
		[Test]
		public void UnpackFollowsLua52ForEmptyAndHugeRanges()
		{
			// i > j + 1 ended the process with OverflowException (new DynValue[j - i + 1]); Lua 5.2 returns no
			// values, reads 2^40 as luaL_optint does (low 32 bits: 0) and refuses more results than its stack
			// holds.
			DynValue r = Script.RunString(@"
				local ok, err = pcall(table.unpack, {}, 1, 1e7)
				return select('#', table.unpack({}, 2)), select('#', table.unpack({1}, 5, 1)),
					select('#', table.unpack({}, 1, 2^40)), ok, err");

			Assert.AreEqual(0, r.Tuple[0].Number);
			Assert.AreEqual(0, r.Tuple[1].Number);
			Assert.AreEqual(0, r.Tuple[2].Number);
			Assert.IsFalse(r.Tuple[3].Boolean);
			StringAssert.Contains("too many results to unpack", r.Tuple[4].String);
		}

		[Test]
		public void TableRemoveAcceptsPositionsUpToLengthPlusOne()
		{
			// Lua 5.2 allows 1 <= pos <= #t + 1 and ignores extra arguments; the fork raised "position out
			// of bounds" for #t + 1 (the empty-queue idiom table.remove(q, 1)) and "wrong number of
			// arguments" for a third argument.
			DynValue r = Script.RunString(@"
				local q = {}
				local a = table.remove(q, 1)
				local t = { 1, 2, 3 }
				local b = table.remove(t, 4)
				local c = table.remove(t, 1, 'ignored')
				local ok = pcall(table.remove, t, 5)
				return a, b, c, #t, t[1], t[2], ok");

			Assert.IsTrue(r.Tuple[0].IsNil());
			Assert.IsTrue(r.Tuple[1].IsNil());
			Assert.AreEqual(1, r.Tuple[2].Number);
			Assert.AreEqual(2, r.Tuple[3].Number);
			Assert.AreEqual(2, r.Tuple[4].Number);
			Assert.AreEqual(3, r.Tuple[5].Number);
			Assert.IsFalse(r.Tuple[6].Boolean);
		}

		[Test]
		public void TableInsertPicksItsFormByArgumentCount()
		{
			// table.insert(t, 1, nil) inserts nil at 1 in Lua 5.2; the fork took the nil for the two-argument
			// form and appended 1. One argument is an error.
			DynValue r = Script.RunString(@"
				local t = { 1, 2 }
				table.insert(t, 1, nil)
				local ok, err = pcall(table.insert, t)
				return t[1], t[2], t[3], ok, err");

			Assert.IsTrue(r.Tuple[0].IsNil());
			Assert.AreEqual(1, r.Tuple[1].Number);
			Assert.AreEqual(2, r.Tuple[2].Number);
			Assert.IsFalse(r.Tuple[3].Boolean);
			StringAssert.Contains("wrong number of arguments to 'insert'", r.Tuple[4].String);
		}

		[Test]
		public void NextGoesOnAfterAKeyClearedBeforeAnotherWasRemoved()
		{
			// The host stands on key 5, clears it, and removes key 2: the keys after 2 move to another form of
			// storage, and the cleared one must move along, or the walk cannot go on from it.
			Table t = new Script().DoString("local t = {} for i = 1, 8 do t[i] = i * 10 end return t").Table;
			t.Set(5, DynValue.Nil);
			Assert.IsTrue(t.Remove(2));

			string seen = "";

			for (TablePair? p = t.NextKey(DynValue.NewNumber(5)); p.Value.Key.IsNotNil(); p = t.NextKey(p.Value.Key))
				seen += p.Value.Key.Number + "=" + p.Value.Value.Number + " ";

			Assert.AreEqual("6=60 7=70 8=80 ", seen);
		}

		[Test]
		public void KeysOverASparseArrayDoLinearWork()
		{
			// The array part grows only for more than half of its new size: a refusal must not be decided again, over
			// the whole array, for each of the keys that follow.
			DynValue res;
			long steps = ScanStepsOf(new Script(), @"
				local t = {}
				for i = 1, 4096 do t[i] = i end
				for i = 1, 4000 do t[i] = nil end
				for i = 4097, 8000 do t[i] = i t[i] = nil end
				return t[4096]", out res);
			Assert.AreEqual(4096, res.Number);
			Assert.Less(steps, 100000);
		}

		[Test]
		public void FractionalKeysCloseToEachOtherAreFoundFast()
		{
			// With one hash for all fractions of an integer, a script could make the table a list: 100,000 keys took
			// 5 billion steps that no limit counts.
			var clock = System.Diagnostics.Stopwatch.StartNew();
			DynValue r = new Script().DoString(@"
				local t, sum = {}, 0
				for i = 1, 100000 do t[i / 100001] = 1 end
				for i = 1, 100000 do sum = sum + t[i / 100001] end
				return sum");
			Assert.AreEqual(100000, r.Number);
			Assert.Less(clock.Elapsed.TotalSeconds, 5.0);
		}

		[Test]
		public void AKeyThatCannotComeBackForMemoryChangesNothing()
		{
			// A forgotten key of the ordered prefix that gets a value again moves the keys after it into
			// entries. When the memory limit refuses those entries, the table is as it was.
			var script = new Script();
			var t = new Table(script);
			DynValue tv = DynValue.NewTable(t);
			DynValue pairsToString = script.DoString(PairsToString);
			DynValue set = script.DoString("return function(t, k, v) t[k] = v end");

			for (int k = 1; k <= 5000; k++)
				t.Set(k, DynValue.NewNumber(k));

			t.Set(2, DynValue.Nil);
			t.Set("x", DynValue.True);

			string before = script.Call(pairsToString, tv).String;
			script.MemoryLimit = script.MeasureMemory() + 1024;

			var e = Assert.Throws<ScriptRuntimeException>(() => script.Call(set, tv, DynValue.NewNumber(2), DynValue.NewNumber(2)));
			StringAssert.Contains("not enough memory", e.Message);

			script.MemoryLimit = 0;
			Assert.AreEqual(before, script.Call(pairsToString, tv).String);
			Assert.AreEqual(1, t.Length);
			Assert.IsTrue(t.Get(2).IsNil());

			script.Call(set, tv, DynValue.NewNumber(2), DynValue.NewNumber(2));
			string after = script.Call(pairsToString, tv).String;
			Assert.IsTrue(after.StartsWith("1=1,3=3,") && after.EndsWith(",5000=5000,x=true,2=2"), after.Substring(after.Length - 40));
			Assert.AreEqual(5000, t.Length);
		}

		[Test]
		public void LengthOfALongConstructorWithNilsKeepsTheRule()
		{
			// Lua 5.2 rounds the array of a constructor up from 17 values on, so it gives 0 and 8 here. The
			// rule of the shorter ones holds for every size: all the values when the last one is not nil.
			var script = new Script();

			Assert.AreEqual(17, script.DoString("return #{nil, nil, nil, nil, nil, nil, nil, nil, nil, nil, nil, nil, nil, nil, nil, nil, 17}").Number);
			Assert.AreEqual(17, script.DoString("return #{1, 2, 3, 4, 5, 6, 7, 8, nil, 10, 11, 12, 13, 14, 15, 16, 17}").Number);
			Assert.AreEqual(16, script.DoString("return #{nil, nil, nil, nil, nil, nil, nil, nil, nil, nil, nil, nil, nil, nil, nil, 16}").Number);
		}

		// A list of numbers of one kind is kept as their bits alone. Each of these makes it an ordinary table, or must not.
		[Test]
		public void ListOfNumbers_KeepsValuesKindsAndOrder()
		{
			foreach (LuaVersion version in new[] { LuaVersion.Lua52, LuaVersion.Lua55 })
			{
				var script = new Script(CoreModules.Preset_Complete, version);
				script.DoString(@"
					function show(t)
						local out = { #t .. ':' }
						for k, v in pairs(t) do out[#out + 1] = tostring(k) .. '=' .. tostring(v) end
						return table.concat(out, ' ')
					end
					function filled(from) local t = {} for i = 1, 5 do t[i] = from + i end return t end");
				bool integers = version == LuaVersion.Lua55;

				foreach (string[] c in new[]
				{
					new[] { "", "5: 1=11 2=12 3=13 4=14 5=15" },
					new[] { "t[3] = 'x'", "5: 1=11 2=12 3=x 4=14 5=15" },
					new[] { "t[3] = 0.5", "5: 1=11 2=12 3=0.5 4=14 5=15" },
					new[] { "t[6] = 0.5", "6: 1=11 2=12 3=13 4=14 5=15 6=0.5" },
					new[] { "t[3] = 2.0", integers ? "5: 1=11 2=12 3=2.0 4=14 5=15" : "5: 1=11 2=12 3=2 4=14 5=15" },
					new[] { "t[5] = nil", "4: 1=11 2=12 3=13 4=14" },
					new[] { "t[5] = nil t[5] = 7", "5: 1=11 2=12 3=13 4=14 5=7" },
					new[] { "t[1] = nil t[6] = 1 t[1] = 7", "6: 2=12 3=13 4=14 5=15 6=1 1=7" },
					new[] { "t[7] = nil t[0] = 3 t[6] = 16", "6: 1=11 2=12 3=13 4=14 5=15 0=3 6=16" },
					new[] { "t[8] = 18 t[7] = 17 t[6] = 16", "8: 1=11 2=12 3=13 4=14 5=15 8=18 7=17 6=16" },
					new[] { "t.n = 5 t[2] = 22", "5: 1=11 2=22 3=13 4=14 5=15 n=5" },
					new[] { "table.insert(t, 1, 10) table.remove(t)", "5: 1=10 2=11 3=12 4=13 5=14" },
					new[] { "table.sort(t, function(a, b) return a > b end)", "5: 1=15 2=14 3=13 4=12 5=11" },
					new[] { "for k in pairs(t) do t[k] = nil end t[1] = 'a'", "1: 1=a" },
				})
				{
					Assert.AreEqual(c[1], script.DoString("local t = filled(10) " + c[0] + " return show(t)").String, version + ", loop: " + c[0]);
					Assert.AreEqual(c[1], script.DoString("local t = { 11, 12, 13, 14, 15 } " + c[0] + " return show(t)").String, version + ", constructor: " + c[0]);
				}

				Assert.AreEqual("0.5 5 nil", script.DoString("local t = filled(-0.5) return t[1] .. ' ' .. #t .. ' ' .. tostring(next(t, 5))").String);
				Assert.IsFalse(script.DoString("return (pcall(next, filled(1), 6))").Boolean, "a key that is not in the list");
			}
		}

		// Remove takes a key out for good; one that the list had lost just before stayed known, and next went on from it.
		[Test]
		public void ListOfNumbers_RemoveOfAKeyThatItHasLost()
		{
			var t = new Script().DoString("local t = { 1, 2, 3 } t[3] = nil t[2] = nil return t").Table;
			Assert.IsTrue(t.NextKey(DynValue.NewNumber(3)).Value.Key.IsNil());
			Assert.IsFalse(t.Remove(3));
			Assert.IsNull(t.NextKey(DynValue.NewNumber(3)));
			Assert.IsTrue(t.NextKey(DynValue.NewNumber(2)).Value.Key.IsNil());
			Assert.AreEqual(1, t.Length);
			t.Append(DynValue.NewNumber(5));
			Assert.AreEqual(2, t.NextKey(DynValue.NewNumber(1)).Value.Key.Number);
		}

		// A stack of numbers became an ordinary table, three times as large, with the first value that was taken from it.
		[Test]
		public void ListOfNumbers_StaysOneWhenTheLastValueGoes()
		{
			foreach (LuaVersion version in new[] { LuaVersion.Lua52, LuaVersion.Lua55 })
			foreach (string pop in new[] { "t[#t] = nil", "table.remove(t)", "table.remove(t, #t - 5)", "table.remove(setmetatable(t, {}), 1)" })
			{
				var script = new Script(CoreModules.Preset_Complete, version);
				script.DoString("t = {} for i = 1, 1000 do t[i] = i end setmetatable(t, {}) function pop() " + pop + " end");
				script.DoString("pop() t[#t + 1] = 1000");
				long before = script.MeasureMemory();
				script.DoString("for i = 1, 500 do pop() end for i = 1, 200 do t[#t + 1] = i end");
				Assert.AreEqual(700, script.DoString("return #t").Number, pop);
				Assert.Less(Math.Abs(script.MeasureMemory() - before), 500, pop);
				script.DoString("t[3] = nil");
				Assert.Greater(script.MeasureMemory(), before + 10000, pop + ", an ordinary table");
			}
		}

		// The same steps on a list of numbers and on a table that never was one, which began with a text: the length, the order and
		// what next says for every key, also for those that are gone, must be the same after each step.
		[TestCase(LuaVersion.Lua52, false)]
		[TestCase(LuaVersion.Lua52, true)]
		[TestCase(LuaVersion.Lua55, false)]
		[TestCase(LuaVersion.Lua55, true)]
		public void ListOfNumbers_IsLikeAnyOtherTableAfterRandomSteps(LuaVersion version, bool registers)
		{
			var script = new Script(CoreModules.Preset_Complete, version);
			script.Options.RegisterVm = registers;
			script.Globals["collect"] = (Action<Table>)(t => t.CollectDeadKeys());
			Assert.AreEqual("", script.DoString(@"
				local seed = 1
				local function random(n) seed = (seed * 16807) % 2147483647 return seed % n + 1 end
				local insert, remove, move = table.insert, table.remove, table.move or function() end
				local function push(t, k, v) t[#t + 1] = v end
				local function pop(t) t[#t] = nil end
				local steps = {
					push, push, push, pop, pop, pop, pop,
					function(t) remove(t) end,
					function(t, k) if k <= #t then remove(t, k) end end,
					function(t, k, v) if k <= #t then insert(t, k, v) end end,
					function(t) move(t, 2, #t + 1, 1) end,
					function(t) move(t, 1, #t + 1, 0) end,
					function(t) move(t, 3, #t + 2, 1) end,
					function(t, k, v) move(t, k, k + 2, v % 10 + 1) end,
					function(t, k, v) move({ v, v + 1 }, 1, 3, k, t) end,
					function(t, k, v) move({ v, nil, v + 1 }, 1, 3, k, t) end,
					function(t, k, v) move({ v }, 1, 4, #t, t) end,
					function(t, k) t[k] = nil end,
					function(t, k, v) t[k] = v end,
					function(t, k, v) t[#t + 1] = v + 0.5 end,
					function(t, k, v) t.name = v end,
					function(t) t.name = nil end,
					function(t) for k in pairs(t) do t[#t] = nil end end,
					function(t) collect(t) end,
					function(t) t.name = 1 t.name = nil collect(t) end,
					function(t) for k in pairs(t) do t[k] = nil end end,
				}
				local function show(t)
					local out = { #t }
					for k, v in pairs(t) do out[#out + 1] = tostring(k) .. '=' .. tostring(v) end
					for k = 0, 14 do local ok, n, v = pcall(next, t, k) out[#out + 1] = ok and tostring(n) .. ':' .. tostring(v) or '!' end
					return table.concat(out, ' ')
				end
				for run = 1, 4000 do
					local list, other, names = {}, { 'text' }, {}
					other[1] = nil
					for i = 1, random(9) do list[i] = i other[i] = i end
					for i = 1, 8 do
						local step, k, v = random(#steps), random(10), random(100)
						names[i] = step .. '/' .. k
						steps[step](list, k, v) steps[step](other, k, v)
						local a, b = show(list), show(other)
						if a ~= b then return table.concat(names, ' ') .. ', a list: ' .. a .. ', any other: ' .. b end
					end
				end
				return ''").String);
		}

		[Test]
		public void ListOfNumbers_KeepsEveryBit()
		{
			var script = new Script(CoreModules.Preset_Complete, LuaVersion.Lua55);
			const string Integers = "math.mininteger, math.maxinteger, -1, 0, 0x7FF0000000000001, 0x7FF8000000000000, -4503599627370495";
			const string Floats = "1/0, -1/0, -0.0, 2^53, 5e-324, 0/0, 1.5";

			foreach (string values in new[] { Integers, Floats })
				foreach (string leave in new[] { "", "t[8] = 'x'" })
					Assert.AreEqual(7, script.DoString(@"
						local expected, t, same = { 'x', " + values + @" }, {}, 0
						for i = 1, 7 do t[i] = expected[i + 1] end " + leave + @"
						for i, v in ipairs({ " + values + @" }) do
							if string.pack('n', t[i]) == string.pack('n', v) and math.type(t[i]) == math.type(v) and tostring(t[i]) == tostring(expected[i + 1])
								then same = same + 1 end
						end
						return same").Number, values + leave);
		}

		[Test]
		public void ListOfNumbers_FromTheHost()
		{
			var script = new Script(CoreModules.Preset_Complete, LuaVersion.Lua55);
			var t = new Table(script);

			for (int i = 1; i <= 10; i++)
				t.Append(DynValue.NewInteger(i));

			Assert.IsTrue(t.Get(10).IsInteger);
			t.ReadOnly = true;
			script.Globals["t"] = t;
			Assert.Throws<ScriptRuntimeException>(() => script.DoString("t[2] = 5"));
			Assert.Throws<ScriptRuntimeException>(() => t.Append(DynValue.NewInteger(11)));
			t.ReadOnly = false;

			Assert.IsTrue(t.Remove(10));
			Assert.IsFalse(t.Remove(10));
			Assert.AreEqual(9, t.Length);
			Assert.AreEqual(45, t.Values.Sum(v => v.Number));
			t.Clear();
			Assert.AreEqual(0, t.Length);
			t.Append(DynValue.NewNumber(1.5));
			Assert.AreEqual("1.5", script.DoString("return tostring(t[1])").String);
		}

		// A table without a script keeps its integers for a Lua 5.5 script. For one of Lua 5.2 they become floats.
		[Test]
		public void ListOfNumbers_ASharedTableOfIntegersEntersALua52Script()
		{
			var t = new Table(null);

			for (int i = 1; i <= 10; i++)
				t.Append(DynValue.NewInteger(i));

			var newer = new Script(CoreModules.Preset_Complete, LuaVersion.Lua55);
			newer.Globals["t"] = t;
			Assert.AreEqual("integer", newer.DoString("return math.type(t[3])").String);

			var older = new Script(CoreModules.Preset_Complete, LuaVersion.Lua52);
			older.Globals["t"] = t;
			Assert.AreEqual(3.5, older.DoString("t[11] = 11 return t[3] + 0.5").Number);
			Assert.IsFalse(t.Get(3).IsInteger);
			Assert.AreEqual(66, older.DoString("local s = 0 for _, v in ipairs(t) do s = s + v end return s").Number);
			t.Append(DynValue.NewInteger(12));
			Assert.IsFalse(t.Get(12).IsInteger);
		}

		[Test]
		public void ListOfNumbers_WithoutTheMemoryToLeaveIt()
		{
			var script = new Script();
			Table t = script.DoString("t = {} for i = 1, 5000 do t[i] = i end return t").Table;
			script.DoString("function set() t[7] = 'x' end");
			script.MemoryLimit = script.MeasureMemory() + 1024;
			Assert.Throws<ScriptRuntimeException>(() => script.DoString("set()"));
			script.MemoryLimit = 0;
			Assert.AreEqual(7, t.Get(7).Number);
			Assert.AreEqual(5000, t.Length);
			script.DoString("set()");
			Assert.AreEqual("x", t.Get(7).String);
			Assert.AreEqual(8, t.Get(8).Number);
		}

		[Test]
		public void ListOfNumbers_ClearedByTheHost()
		{
			var script = new Script(CoreModules.Preset_Complete);
			Table t = script.DoString("t = { 1, 2, 3 } return t").Table;
			t.Clear();
			Assert.AreEqual(0, t.Length);
			Assert.AreEqual(0, t.Pairs.Count());
			Assert.AreEqual("nil nil 0", script.DoString("return tostring(t[1]) .. ' ' .. tostring(next(t)) .. ' ' .. #t").String);
			Assert.AreEqual("x 0.5 2", script.DoString("t[1] = 'x' t[2] = 0.5 return t[1] .. ' ' .. t[2] .. ' ' .. #t").String);

			script.DoString("u = {} for i = 1, 100000 do u[i] = i end");
			long held = script.MeasureMemory();
			script.Globals.Get("u").Table.Clear();
			Assert.Less(script.MeasureMemory(), held - 700000, "the numbers are gone");
		}

		// Behind the end of a list there is nothing, also where the array has room for more numbers.
		[EveryLuaVersion]
		[Test]
		public void ListOfNumbers_HasNothingBehindItsEnd()
		{
			Assert.AreEqual("nil nil nil 3", new Script(CoreModules.Preset_Complete).DoString(@"
				local t, i = {}, 4
				for k = 1, 3 do t[k] = k end
				local n = 0
				for _ in ipairs(t) do n = n + 1 end
				return tostring(t[4]) .. ' ' .. tostring(t[i]) .. ' ' .. tostring(rawget(t, i)) .. ' ' .. n").String);
		}

		// The integers above 2^53 that no float is become the nearest one, as keys, and keep their own values.
		[Test]
		public void ASharedTableWithIntegerKeysEntersALua52Script()
		{
			var t = new Table(null);

			for (int i = 53; i < 62; i++)
				t.Set(DynValue.NewInteger((1L << i) + 1), DynValue.NewString("v" + i));

			t.Set(DynValue.NewInteger(-5), DynValue.NewInteger(7));
			new Script(CoreModules.Preset_Complete, LuaVersion.Lua55).Globals["t"] = t;
			var older = new Script(CoreModules.Preset_Complete, LuaVersion.Lua52);
			older.Globals["t"] = t;
			Assert.AreEqual("v53 v61 7.5 10", older.DoString(@"
				local n = 0
				for k, v in pairs(t) do n = n + 1 assert(k == -5 or v:sub(1, 1) == 'v' and k == 2 ^ v:sub(2)) end
				return t[2 ^ 53] .. ' ' .. t[2 ^ 61] .. ' ' .. t[-5] + 0.5 .. ' ' .. n").String);
		}
	}
}
