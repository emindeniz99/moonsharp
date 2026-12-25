using System;
using System.Collections.Generic;
using NUnit.Framework;

namespace MoonSharp.Interpreter.Tests.EndToEnd
{
	/// <summary>
	/// Structs of C# as keys of a table: found by value, in the same time however many there are, and not changed by a
	/// script that goes on with the struct it used.
	/// </summary>
	[TestFixture]
	[EveryLuaVersion]
	public class StructKeyTests
	{
		static int s_Compared;

		public struct Cell
		{
			public int X, Y;

			public Cell(int x, int y) { X = x; Y = y; }
			public void Move() { X++; }
			public override bool Equals(object other) { s_Compared++; return other is Cell && ((Cell)other).X == X && ((Cell)other).Y == Y; }
			public override int GetHashCode() { return X * 31 + Y; }
		}

		// As most structs are written: ValueType compares the fields.
		public struct Plain
		{
			public int X, Y;
		}

#pragma warning disable 659 // the mistake of a host: equal values have other hashes
		public struct NoHash
		{
			public int X, Y;
			public override bool Equals(object other) { return other is NoHash && ((NoHash)other).X == X; }
		}

		// .NET takes the hash of such a struct from its first field, which this one does not compare.
		public struct ByLastField
		{
			public int X, Y;
			public override bool Equals(object other) { return other is ByLastField && ((ByLastField)other).Y == Y; }
		}
#pragma warning restore 659

		public enum Color { Red, Green }

		// A class can change what its Equals compares while it is a key.
		public class Named
		{
			public string Name;
			public override bool Equals(object other) { return other is Named && ((Named)other).Name == Name; }
			public override int GetHashCode() { return Name.GetHashCode(); }
		}

		static Script NewScript(bool registers)
		{
			foreach (Type type in new[] { typeof(Cell), typeof(Plain), typeof(NoHash), typeof(ByLastField), typeof(Color), typeof(Named) })
				UserData.RegisterType(type);

			var s = new Script();
			s.Options.RegisterVm = registers;
			s.Globals["cell"] = (Func<int, int, Cell>)((x, y) => new Cell(x, y));
			s.Globals["plain"] = (Func<int, int, Plain>)((x, y) => new Plain { X = x, Y = y });
			s.Globals["nohash"] = (Func<int, int, NoHash>)((x, y) => new NoHash { X = x, Y = y });
			s.Globals["bylast"] = (Func<int, int, ByLastField>)((x, y) => new ByLastField { X = x, Y = y });
			s.Globals["named"] = (Func<string, Named>)(name => new Named { Name = name });
			s.Globals["Color"] = typeof(Color);
			return s;
		}

		[Test]
		public void StructKeys_ManyAreNotSearchedOneByOne()
		{
			Script s = NewScript(true);
			s_Compared = 0;
			Assert.AreEqual(1000, s.DoString(@"
				local t, n = {}, 0
				for i = 1, 1000 do t[cell(i, 1)] = i end
				for i = 1, 1000 do if t[cell(i, 1)] == i then n = n + 1 end end
				return n").Number);
			// one for each that is found, and a few with the same hash; it was a million
			Assert.Less(s_Compared, 5000);
		}

		[Test]
		public void StructKeys_AreFoundByValue()
		{
			foreach (bool registers in new[] { true, false })
			{
				Script s = NewScript(registers);
				Assert.AreEqual("a b a b 2 b a c1 c2 x", s.DoString(@"
					local t = {}
					t[cell(1, 2)] = 'a' t[cell(2, 1)] = 'b' t[plain(1, 2)] = 'a' t[plain(2, 1)] = 'b'
					local n = {}
					n[nohash(1, 2)] = 'a' n[nohash(2, 1)] = 'c' n[nohash(1, 5)] = 'b' n[nohash(2, 9)] = nil
					local count = 0
					for _ in pairs(n) do count = count + 1 end
					local e = { [Color.Red] = 'c1', [Color.Green] = 'c2' }
					local k = named('one')
					local c = { [k] = 'x' }
					k.Name = 'two'
					return table.concat({ t[cell(1, 2)], t[cell(2, 1)], t[plain(1, 2)], t[plain(2, 1)], count + 1, n[nohash(1, 7)], t[plain(1, 2)],
						e[Color.Red], e[Color.Green], c[named('two')] }, ' ')").String);
			}
		}

		// One entry for each value, as in a Dictionary of C#. The table had one entry whose key changed.
		[Test]
		public void StructKeys_TheTableKeepsTheValueOfTheTime()
		{
			foreach (bool registers in new[] { true, false })
			{
				foreach (string make in new[] { "cell(0, 0)", "plain(0, 0)" })
				{
					Script s = NewScript(registers);
					Assert.AreEqual("10 5 true nil", s.DoString(@"
						local p, t, n = " + make + @", {}, 0
						for i = 1, 10 do p.X = i t[p] = i end
						for k, v in pairs(t) do assert(k.X == v) n = n + 1 end
						p.X = 5
						local five = t[p]
						t[p] = nil
						local gone = t[p] == nil
						p.X = 11
						return n .. ' ' .. five .. ' ' .. tostring(gone) .. ' ' .. tostring(t[p])").String);
				}
			}
		}

		[Test]
		public void StructKeys_ALoopThatChangesItsKeysEnds()
		{
			foreach (bool registers in new[] { true, false })
			{
				Script s = NewScript(registers);
				Assert.AreEqual(20, s.DoString(@"
					local t, n = {}, 0
					for i = 1, 20 do t[cell(i, 0)] = i end
					for k, v in pairs(t) do
						k.X = k.X + 100 k:Move() n = n + 1
						for other in pairs({ 1, 2, 3 }) do end -- the place that next remembers is another one
					end
					assert(not pcall(next, t, cell(1000, 1000)))
					return n").Number);
			}
		}

		public struct Large
		{
			public double A, B, C, D, E, F, G, H;
		}

		const int LIMIT = 4 << 20;

		// Tables with eight struct keys each, until the memory limit ends it.
		static Script FillWithStructKeys(string make)
		{
			Script s = NewScript(true);
			s.Globals["large"] = (Func<Large>)(() => new Large());
			s.DoString("keep = {} keys = 0");
			DynValue fill = s.LoadString("local p = " + make + " for i = 1, 100000 do local k = {} keep[i] = k for j = 1, 8 do p."
				+ (make == "large()" ? "A" : "X") + " = j k[p] = true keys = keys + 1 end end");
			s.MemoryLimit = LIMIT;
			StringAssert.EndsWith("not enough memory", Assert.Throws<ScriptRuntimeException>(() => s.Call(fill)).Message);
			s.MemoryLimit = 0;
			return s;
		}

		// The table's copy of a key counts when it is added, and the struct in it as long as it is held. With eight keys in
		// each of many tables a script got to twice its limit. The keys are counted and not the heap, whose blocks are larger
		// with the collector of Unity: for a key a table holds 56 bytes itself, a userdata of 40 and a box of 16 and the fields.
		[Test]
		public void StructKeys_CountTowardsTheMemoryLimit()
		{
			UserData.RegisterType<Large>();

			foreach (var make in new Dictionary<string, int> { { "cell(0, 0)", 8 }, { "large()", 64 } })
			{
				Script s = FillWithStructKeys(make.Key);
				double held = s.Globals.Get("keys").Number * (56 + 40 + 16 + make.Value);
				Assert.Less(held, LIMIT, make.Key);
				Assert.Greater(held, LIMIT / 2, make.Key);
				Assert.Greater(s.MeasureMemory(), held, make.Key);
			}
		}

		[Test]
		public void StructKeys_TheMeasuredMemoryIsWhatTheHeapHolds()
		{
			AllocationBudgetTests.SkipUnlessMeasurable();
			UserData.RegisterType<Large>();
			var scripts = new List<Script>(); // one that goes while the next is measured would count

			foreach (string make in new[] { "cell(0, 0)", "large()" })
			{
				FillWithStructKeys(make); // what the first script of its kind leaves
				long before = AllocationBudgetTests.LiveBytes();
				Script s = FillWithStructKeys(make);
				long held = AllocationBudgetTests.LiveBytes() - before;
				scripts.Add(s);
				Assert.Less(held, LIMIT * 5L / 4, make);
				Assert.Less(Math.Abs(s.MeasureMemory() - held), 1 << 20, make + ": measured " + s.MeasureMemory() + ", held " + held);
			}

			GC.KeepAlive(scripts);
		}

		[Test]
		public void StructKeys_FromCSharp()
		{
			Script s = NewScript(true);
			var t = new Table(s);

			for (int i = 0; i < 100; i++)
				t[new Cell(i, i)] = i;

			Assert.AreEqual(42, t.Get(new Cell(42, 42)).Number);
			Assert.AreEqual(DynValue.FromObject(s, new Cell(1, 2)).GetHashCode(), DynValue.FromObject(s, new Cell(1, 2)).GetHashCode());
			Assert.AreEqual(DynValue.FromObject(s, new Cell(1, 2)), DynValue.FromObject(s, new Cell(1, 2)));
		}

		// The entry holds a copy of the struct, with the value that debug.setuservalue gave the one of the script.
		[Test]
		public void StructKeys_TheCopyHasTheUserValue()
		{
			NewScript(true); // registers the types
			var s = new Script(CoreModules.Preset_Complete);
			s.Globals["c"] = new Cell(1, 2);
			Assert.AreEqual("x", s.DoString("debug.setuservalue(c, { 'x' }) local t = { [c] = 1 } return debug.getuservalue((next(t)))[1]").String);
		}

		[Test]
		public void StructKeys_AStructWithoutAHashIsFoundByItsEquals()
		{
			Assert.AreEqual(50, NewScript(true).DoString(@"
				local t, n = {}, 0
				for i = 1, 50 do t[bylast(i, i)] = i end
				for i = 1, 50 do if t[bylast(i + 1000, i)] == i then n = n + 1 end end
				return n").Number);
		}
	}
}
