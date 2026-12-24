using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using NUnit.Framework;

namespace MoonSharp.Interpreter.Tests.EndToEnd
{
	[TestFixture]
	public class UserDataIndexerTests
	{
		public class IndexerTestClass
		{
			Dictionary<int, int> mymap = new Dictionary<int, int>();

			public int this[int idx]
			{
				get { return mymap[idx]; }
				set { mymap[idx] = value; }
			}

			public int this[int idx1, int idx2, int idx3]
			{
				get { int idx = (idx1 + idx2) * idx3; return mymap[idx]; }
				set { int idx = (idx1 + idx2) * idx3; mymap[idx] = value; }
			}
		}

		private void IndexerTest(string code, int expected)
		{
			Script S = new Script();

			IndexerTestClass obj = new IndexerTestClass();

			UserData.RegisterType<IndexerTestClass>();

			S.Globals.Set("o", UserData.Create(obj));

			DynValue v = S.DoString(code);

			Assert.AreEqual(DataType.Number, v.Type);
			Assert.AreEqual(expected, v.Number);
		}

		[Test]
		public void Interop_SingleSetterOnly()
		{
			string script = @"o[1] = 1; return 13";
			IndexerTest(script, 13);
		}


		[Test]
		public void Interop_SingleIndexerGetSet()
		{
			string script = @"o[5] = 19; return o[5];";
			IndexerTest(script, 19);
		}

		[Test]
		public void Interop_MultiIndexerGetSet()
		{
			string script = @"o[1,2,3] = 47; return o[1,2,3];";
			IndexerTest(script, 47);
		}

		// Of a Lua function, of a C# one and of '...', read as well as written.
		[Test]
		public void Interop_Indexer_GetsEveryResultOfACall()
		{
			IndexerTest("function f() return 1, 2, 3 end; o[f()] = 47; return o[f()]", 47);
			IndexerTest("o[table.unpack{ 1, 2, 3 }] = 47; return o[table.unpack{ 1, 2, 3 }]", 47);
			IndexerTest("local function g(...) return o[...] end; o[1,2,3] = 47; return g(1, 2, 3)", 47);
			IndexerTest("function f() return 4, 2 end; o[4] = 47; return o[(f())]", 47);
			IndexerTest("function f() return 4, 2 end; local t = { [4] = 47 }; return t[f()]", 47);
		}

		[Test]
		public void Interop_MultiIndexerMetatableGetSet()
		{
			string script = @"
				m = { 
					__index = o,
					__newindex = o
				}

				t = { }

				setmetatable(t, m);

				t[10,11,12] = 1234; return t[10,11,12];";
			IndexerTest(script, 1234);
		}

		[Test]
		[ExpectedException(typeof(ScriptRuntimeException))]
		public void Interop_MultiIndexerMetamethodGetSet()
		{
			string script = @"
				m = { 
					__index = function() end,
					__newindex = function() end
				}

				t = { }

				setmetatable(t, m);

				t[10,11,12] = 1234; return t[10,11,12];";
			IndexerTest(script, 1234);
		}





		[Test]
		public void Interop_MixedIndexerGetSet()
		{
			string script = @"o[3,2,3] = 119; return o[15];";
			IndexerTest(script, 119);
		}

		// A script could end its host with a wrong index: the CLR's exceptions passed through pcall.
		[Lua52]
		[Test]
		public void Interop_WrongArrayIndexIsAScriptError()
		{
			Script s = new Script();
			s.Globals["a"] = UserData.Create(new int[2], new Interop.StandardUserDataDescriptor(typeof(int[]), InteropAccessMode.Reflection));
			s.Globals["g"] = UserData.Create(new int[2, 3], new Interop.StandardUserDataDescriptor(typeof(int[,]), InteropAccessMode.Reflection));

			DynValue r = s.DoString(@"
				a[1] = 5; g[1, 2] = 7
				local t = { a[1], g[1, 2] }
				for _, f in ipairs { function() return a[2] end, function() return a[-1] end, function() a[2] = 1 end,
					function() return g[1, 3] end, function() return g[1] end, function() return a[1, 1] end } do
					t[#t + 1] = select(2, pcall(f)):match(': (.*)')
				end
				return table.concat(t, '; ')");

			Assert.AreEqual("5; 7; array index out of range (2); array index out of range (-1); array index out of range (2); array index out of range (3); "
				+ "wrong number of indices for an array (2 expected, got 1); wrong number of indices for an array (1 expected, got 2)", r.String);
		}

		[Test]
		public void Interop_IndexFromCSharpGivesAValueToWriteTo()
		{
			using (new RegistrySnapshot(typeof(int[]), typeof(System.Collections.Generic.List<bool>)))
			{
				UserData.RegisterType<int[]>();
				UserData.RegisterType<System.Collections.Generic.List<bool>>();

				// 5 and true are values that a script shares.
				foreach (object o in new object[] { new[] { 5 }, new System.Collections.Generic.List<bool> { true } })
				{
					DynValue v = UserData.GetDescriptorForObject(o).Index(new Script(), o, DynValue.NewNumber(0), false);
					Assert.IsFalse(v.ReadOnly, o.GetType().Name);
					v.Assign(DynValue.NewString("mine"));
				}
			}
		}

		[Test]
		public void Interop_CompareWithAnotherTypeIsAScriptError()
		{
			Script s = new Script();
			s.Globals["v"] = UserData.Create(new Version(1, 2), new Interop.StandardUserDataDescriptor(typeof(Version), InteropAccessMode.Reflection));

			DynValue r = s.DoString("return pcall(function() return v < 'x' end)");
			Assert.IsFalse(r.Tuple[0].Boolean);
			StringAssert.EndsWith("attempt to compare userdata with string", r.Tuple[1].String);
		}

		[Test]
		[ExpectedException(typeof(ScriptRuntimeException))]
		public void Interop_ExpListIndexingCompilesButNotRun1()
		{
			string script = @"    
				x = { 99, 98, 97, 96 }				
				return x[2,3];
				";

			DynValue res = Script.RunString(script);

			Assert.AreEqual(DataType.Number, res.Type);
			Assert.AreEqual(98, res.Number);
		}

		[Test]
		[ExpectedException(typeof(ScriptRuntimeException))]
		public void Interop_ExpListIndexingCompilesButNotRun2()
		{
			string script = @"    
				x = { 99, 98, 97, 96 }				
				x[2,3] = 5;
				";

			DynValue res = Script.RunString(script);

			Assert.AreEqual(DataType.Number, res.Type);
			Assert.AreEqual(98, res.Number);
		}




		public class Reentrant
		{
			public Closure Inner;
			public string Log = "";
			public CallbackArguments Kept;

			public int this[int i]
			{
				get { return i > 0 ? 10 * (int)Inner.Call(this, i - 1).Number + i : 0; }
				set { if (i > 0) Inner.Call(this, i - 1, value); Log += i + "=" + value + " "; }
			}

			public int this[CallbackArguments args, string s] { get { Kept = args; return args.Count; } }
		}

		// An indexer reads its arguments from a place that the script uses again for the next indexer call.
		[Test]
		public void Interop_Indexer_CanIndexAgainWhileItRuns()
		{
			using (new RegistrySnapshot(typeof(Reentrant)))
			{
				foreach (InteropAccessMode mode in new[] { InteropAccessMode.Reflection, InteropAccessMode.LazyOptimized })
				{
					UserData.UnregisterType<Reentrant>();
					UserData.RegisterType<Reentrant>(mode);
					Script s = new Script();
					Reentrant o = new Reentrant();
					s.Globals["o"] = o;
					o.Inner = s.DoString("return function(o, i, v) if v then o[i] = v + 1 else return o[i] end end").Function;

					Assert.AreEqual(123, s.DoString("return o[3]").Number);
					s.DoString("o[2] = 5");
					Assert.AreEqual("0=7 1=6 2=5 ", o.Log);
				}
			}
		}

		[Test]
		public void Interop_Indexer_GetsArgumentsItCanKeep()
		{
			using (new RegistrySnapshot(typeof(Reentrant)))
			{
				UserData.RegisterType<Reentrant>();
				Script s = new Script();
				Reentrant o = new Reentrant();
				s.Globals["o"] = o;

				Assert.AreEqual(1, s.DoString("return o['a']").Number);
				CallbackArguments kept = o.Kept;
				s.DoString("return o['b']");
				Assert.AreEqual("a", kept[0].String);
			}
		}

		// The error leaves the arguments of the next call alone.
		[Lua52]
		[Test]
		public void Interop_Indexer_WorksAfterAnError()
		{
			using (new RegistrySnapshot(typeof(List<int>)))
			{
				UserData.RegisterType<List<int>>();
				Script s = new Script();
				s.Globals["l"] = new List<int> { 5, 6 };
				Assert.AreEqual("false 6", s.DoString("local ok = pcall(function() return l[{}] end) return tostring(ok) .. ' ' .. l[1]").String);
			}
		}
	}
}
