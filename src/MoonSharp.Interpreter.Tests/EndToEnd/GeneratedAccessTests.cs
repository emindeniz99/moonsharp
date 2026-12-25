using System;
using MoonSharp.Generated;
using MoonSharp.Interpreter.Interop;
using NUnit.Framework;

namespace MoonSharp.Interpreter.Tests.EndToEnd
{
	/// <summary>
	/// What generated code leaves to the library (GeneratedUserDataDescriptor): the names of parameters in errors, the
	/// methods of System.Object, no result. Each use gives what reflection gives.
	/// </summary>
	[TestFixture]
	[EveryLuaVersion]
	public class GeneratedAccessTests
	{
		[MoonSharpUserData]
		public class Hidden
		{
			public int Level = 1;
			public string Where() { return "base"; }
		}

		[MoonSharpUserData]
		public class Probe : Hidden
		{
			public Probe() { }
			public Probe(int first, string second) { Value = first; }

			public int Value { get; set; }
			public static int Shared { get; set; }
			public new int Level = 2;
			public new string Where() { return "derived"; }
			public int this[int place] { get { return place; } set { Value = value; } }

			public void Nothing(int count) { }
			public DynValue Null() { return null; }
			[Obsolete] public Gone GetGone() { return new Gone(); }
			[Obsolete] public Gone? Gone { get { return null; } }
			public int Two(int first, float second) { return first; }
			public int Rest(string head, params int[] tail) { return tail.Length; }
			public int Skip(Script script, int wanted, out int found) { found = 1; return wanted; }
			public int SkipOut(out int found, int wanted) { found = 1; return wanted; }
			public int ByRef(ref int one, int two) { return one; }
			public static int Static(int one, int two) { return one; }

			public override string ToString() { return "probe " + Value; }
			public override bool Equals(object obj) { return obj is int || obj is double || ReferenceEquals(obj, this); }
			public override int GetHashCode() { return 42; }
		}

		[MoonSharpUserData]
		public struct Pair
		{
			public int A;
			public readonly int B;
			public static int C = 5;
			public Pair(int a, int b) { A = a; B = b; }
			public override string ToString() { return A + " " + B; }
		}

		// C# lets only obsolete code use it, and the code that the members share is not.
		[Obsolete("gone", true)]
		public struct Gone { public int A; }

		// An override that names its parameter: that name is in no error, as anything becomes an object, but reflection has it.
		[MoonSharpUserData]
		public class Named
		{
			public override bool Equals(object other) { return other == null; }
			public override int GetHashCode() { return 0; }
		}

		static readonly string[] s_Uses =
		{
			"p.Value", "p.Shared", "P.Shared", "p.Level", "p:Where()", "p[3]", "p:Null()", "p.Gone", "pcall(p.GetGone, p)", "p:Nothing(1)", "select('#', p:Nothing(1))", "p:Rest('a', 1, 2)",
			"set(p, 'Value', 7)", "set(p, 'Shared', 8)", "set(P, 'Shared', 9)", "p:get_Value()", "select('#', p:set_Value(3))", "p.Value",
			"p:Nothing({})", "p.Nothing(p, {})", "p.Nothing({})", "p:Two({}, 1)", "p:Two(1, {})", "p.Two(p, 1, {})", "p:Two(1)", "p:Rest({})", "p:Rest('a', {})", "p:Rest('a', 1, 2, {})",
			"p:Skip({})", "p:Skip(1)", "p:SkipOut({})", "p:SkipOut(1)", "p:ByRef({}, 1)", "p:ByRef(1, {})", "P.Static({}, 1)", "P.Static(1, {})", "p:Static(1, {})",
			"P.__new({}, 'a')", "P.__new(1, {})", "P.__new(1, 'a').Value", "set(p, 'Value', {})", "p:set_Value({})", "p.set_Value(p, {})", "set(p, 1, {})", "set(p, {}, 1)", "p[{}]",
			"p:Two(1.5, 1)", "p:Two(2^40, 1)", "set(p, 'Value', 1.5)", "p:set_Value(1.5)",
			"p:Equals(p)", "p:Equals(nil)", "p:Equals()", "p:Equals(1)", "p:Equals('a')", "p:Equals({})", "p.Equals(p, 1)", "p:GetHashCode()", "p:ToString()", "p:GetType() == p:GetType()",
			"P.ToString()", "P.Equals(p, p)", "p.ToString()", "n:Equals(nil)", "n:Equals(1)",
			"q.A", "q.B", "q.C", "Q.C", "Q.__new(3, 4).B", "Q.__new(3, {})", "q:ToString()", "q:Equals(q)", "q:Equals(1)", "Q.__new().A",
			"p.Missing", "p:Missing()",
		};

		static string[] Results(Func<Type, IUserDataDescriptor> describe)
		{
			Script s = new Script();
			s.Globals["p"] = UserData.Create(new Probe(), describe(typeof(Probe)));
			s.Globals["P"] = UserData.CreateStatic(describe(typeof(Probe)));
			s.Globals["n"] = UserData.Create(new Named(), describe(typeof(Named)));
			s.Globals["q"] = UserData.Create(new Pair(1, 2), describe(typeof(Pair)));
			s.Globals["Q"] = UserData.CreateStatic(describe(typeof(Pair)));
			Probe.Shared = 0;
			s.DoString("function set(o, k, v) o[k] = v return o[k] end");

			return Array.ConvertAll(s_Uses, use =>
			{
				DynValue v = s.DoString("local r = table.pack(pcall(function() return " + use + " end)) for i = 1, r.n do r[i] = tostring(r[i]) end return r.n .. ': ' .. table.concat(r, ', ')", null, "c");
				return use + " -> " + v.String;
			});
		}

		[Test]
		public void Generated_AccessGivesWhatReflectionGives()
		{
			using (new RegistrySnapshot(typeof(Hidden), typeof(Probe), typeof(Pair), typeof(Named)))
			{
				string[] expected = null;

				foreach (bool generated in new[] { false, true })
				{
					foreach (Type t in new[] { typeof(Hidden), typeof(Probe), typeof(Pair), typeof(Named) })
					{
						UserData.UnregisterType(t);
						UserData.RegisterType(generated ? GeneratedUserData.CreateDescriptor(t) : new StandardUserDataDescriptor(t, InteropAccessMode.Reflection));
					}

					string[] results = Results(t => UserData.GetDescriptorForType(t, false));

					if (!generated)
						expected = results;
					else
						CollectionAssert.AreEqual(expected, results);
				}

				StringAssert.Contains("'first'", Array.Find(expected, r => r.StartsWith("p:Two({}, 1)")));
				StringAssert.Contains("'tail'", Array.Find(expected, r => r.StartsWith("p:Rest('a', 1, 2, {})")));
			}
		}

		[Test]
		public void Generated_CreateDescriptorKnowsOnlyWhatIsGenerated()
		{
			Assert.AreEqual(typeof(Probe), GeneratedUserData.CreateDescriptor(typeof(Probe)).Type);
			// In the table of types, but only as the type of a parameter.
			Assert.IsNull(GeneratedUserData.CreateDescriptor(typeof(int)));
			Assert.IsNull(GeneratedUserData.CreateDescriptor(typeof(GeneratedAccessTests)));
		}
	}
}
