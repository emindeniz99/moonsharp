using System;
using System.Linq;
using System.Reflection;
using MoonSharp.Generated;
using MoonSharp.Interpreter.Interop;
using MoonSharp.Interpreter.Interop.BasicDescriptors;
using NUnit.Framework;

namespace MoonSharp.Interpreter.Tests.EndToEnd
{
	/// <summary>
	/// What the first script of a program does not do: look for overrides that cannot be there.
	/// </summary>
	[TestFixture]
	public class GameStartTests
	{
		const BindingFlags Private = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic;

		class Probe
		{
			public int Value { get { return 5; } }
		}

		class ShoutingDescriptor : StandardUserDataDescriptor
		{
			public ShoutingDescriptor() : base(typeof(Probe), InteropAccessMode.Reflection) { }

			public override DynValue Index(Script script, object obj, DynValue index, bool isDirectIndexing)
			{
				return DynValue.NewString("index " + index.String);
			}

			public override DynValue MetaIndex(Script script, object obj, string metaname)
			{
				return metaname == "__len" ? DynValue.NewCallback((c, a) => DynValue.NewNumber(77)) : null;
			}
		}

		// What a source generator older than GeneratedUserDataDescriptor wrote, with an override that it never wrote.
		class OldDescriptor : DispatchingUserDataDescriptor
		{
			public OldDescriptor() : base(typeof(Probe))
			{
				AddDynValue("Value", DynValue.NewNumber(6));
			}

			protected override DynValue TryIndex(Script script, object obj, string indexName)
			{
				return indexName == "Extra" ? DynValue.NewNumber(7) : base.TryIndex(script, obj, indexName);
			}
		}

		[Test]
		public void FirstUse_DescriptorsOverrideWhatTheySayTheyDo()
		{
			MethodInfo find = typeof(DispatchingUserDataDescriptor).GetMethod("FindPlain", Private);
			object all = typeof(DispatchingUserDataDescriptor).GetField("PLAIN_ALL", Private).GetValue(null);

			Assert.AreEqual(all, find.Invoke(new StandardUserDataDescriptor(typeof(Probe), InteropAccessMode.Reflection), null));

			Type[] generated = typeof(GeneratedUserData).GetNestedTypes(BindingFlags.NonPublic | BindingFlags.Public)
				.Where(t => typeof(DispatchingUserDataDescriptor).IsAssignableFrom(t)).ToArray();

			Assert.IsTrue(generated.Length > 40, "found " + generated.Length);

			foreach (Type t in generated)
			{
				Assert.IsTrue(typeof(GeneratedUserDataDescriptor).IsAssignableFrom(t), t.Name);
				Assert.AreEqual(all, find.Invoke(Activator.CreateInstance(t), null), t.Name);
			}
		}

		[Test]
		public void FirstUse_OverridesOfOtherDescriptorsAreCalled()
		{
			Script s = new Script();
			s.Globals["shout"] = UserData.Create(new Probe(), new ShoutingDescriptor());
			s.Globals["old"] = UserData.Create(new Probe(), new OldDescriptor());

			Assert.AreEqual("index Value,77", s.DoString("return shout.Value .. ',' .. #shout").String);
			Assert.AreEqual("6,7", s.DoString("return old.Value .. ',' .. old.Extra").String);
		}

		[Test]
		public void FirstUse_AllocatesLittleMoreThanTheSecond()
		{
			AllocationBudgetTests.SkipUnlessMeasurable();

			Func<DispatchingUserDataDescriptor>[] kinds =
			{
				() => new StandardUserDataDescriptor(typeof(Version), InteropAccessMode.Reflection),
				() => (DispatchingUserDataDescriptor)GeneratedUserData.CreateDescriptor(typeof(Version)),
			};

			Script s = new Script();
			DynValue read = s.DoString("return function(v) return v.Constant end");

			foreach (Func<DispatchingUserDataDescriptor> make in kinds)
			{
				long more = 0;

				// The first descriptor pays the runtime's own first time.
				for (int i = 0; i < 2; i++)
				{
					// A constant needs no reflection itself.
					DispatchingUserDataDescriptor d = make();
					d.AddDynValue("Constant", DynValue.NewNumber(1));
					DynValue version = UserData.Create(new Version(1, 2), d);

					long start = AllocationBudgetTests.AllocatedBytes();
					s.Call(read, version);
					long first = AllocationBudgetTests.AllocatedBytes();
					s.Call(read, version);
					long second = AllocationBudgetTests.AllocatedBytes();
					more = (first - start) - (second - first);
				}

				// 0 here, about 1,400 with a look for overrides.
				Assert.IsTrue(more <= 100, make().GetType().Name + ": " + more + " bytes more");
			}
		}
	}
}
