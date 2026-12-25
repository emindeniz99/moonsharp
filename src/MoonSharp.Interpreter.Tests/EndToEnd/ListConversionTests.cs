using System.Collections.Generic;
using NUnit.Framework;

namespace MoonSharp.Interpreter.Tests.EndToEnd
{
	/// <summary>
	/// A table that becomes a list or a dictionary of a value type for which the app has no such collection. Only an AOT build
	/// shows it: NativeAOT, and IL2CPP before Unity 2022.1.
	/// </summary>
	[TestFixture]
	public class ListConversionTests
	{
		// Lists that no code makes, so NativeAOT has none for them; those of the generated type are in its registration.
		internal struct NeverInAList { public int X; }
		internal struct NeverInADictionary { public int X; }
		internal struct ListedByTheGenerator { public int X; }
		internal struct MappedByTheGenerator { public int X; }

		internal class Lists
		{
			public int List(IEnumerable<NeverInAList> items) { int n = 0; foreach (NeverInAList item in items) n++; return n; }
			public int Map(IDictionary<int, NeverInADictionary> items) { return items.Count; }
		}

		[MoonSharpUserData]
		internal class GeneratedLists
		{
			public int List(IEnumerable<ListedByTheGenerator> items) { int n = 0; foreach (ListedByTheGenerator item in items) n++; return n; }
			public int Map(IDictionary<int, MappedByTheGenerator> items) { return items.Count; }
		}

		// Works where code is made at run time. Elsewhere the error is one that pcall catches, and says what to write.
		[Test]
		public void ListConversion_AListThatTheBuildHasNoCodeFor()
		{
			UserData.RegisterType<NeverInAList>();
			UserData.RegisterType<NeverInADictionary>();
			UserData.RegisterType<Lists>(InteropAccessMode.Reflection);
			Script s = new Script();
			s.Globals["lists"] = new Lists();
			s.Globals["a"] = new NeverInAList();
			s.Globals["b"] = new NeverInADictionary();

			DynValue r = s.DoString("return pcall(function() return lists:List({ a, a }) end)");
			if (r.Tuple[0].Boolean)
				Assert.AreEqual(2, r.Tuple[1].Number);
			else
				StringAssert.Contains("cannot make a List<NeverInAList> from a table: this build has no code for it. Write 'new List<NeverInAList>();'", r.Tuple[1].String);

			r = s.DoString("return pcall(function() return lists:Map({ b, b }) end)");
			if (r.Tuple[0].Boolean)
				Assert.AreEqual(2, r.Tuple[1].Number);
			else
				StringAssert.Contains("Write 'new Dictionary<int, NeverInADictionary>();'", r.Tuple[1].String);
		}

		[Test]
		public void ListConversion_TheGeneratorMakesTheListsThatItsTypesTake()
		{
			UserData.RegisterType<ListedByTheGenerator>();
			UserData.RegisterType<MappedByTheGenerator>();
			UserData.RegisterType(MoonSharp.Generated.GeneratedUserData.CreateDescriptor(typeof(GeneratedLists)));
			Script s = new Script();
			s.Globals["lists"] = new GeneratedLists();
			s.Globals["a"] = new ListedByTheGenerator();
			s.Globals["b"] = new MappedByTheGenerator();
			Assert.AreEqual(5, s.DoString("return lists:List({ a, a }) + lists:Map({ b, b, b })").Number);
		}
	}
}
