using System;
using System.Linq;
using System.Reflection;
using System.Threading;
using MoonSharp.Generated;
using MoonSharp.Interpreter.Debugging;
using MoonSharp.Interpreter.Interop;
using MoonSharp.Interpreter.Interop.BasicDescriptors;
using NUnit.Framework;

namespace MoonSharp.Interpreter.Tests.EndToEnd
{
	/// <summary>
	/// What the first script of a program does not do: look for overrides that cannot be there, and split texts into lines
	/// that nobody reads.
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
			object types = typeof(GeneratedUserData).GetMethod("Types", BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, null);

			foreach (Type t in generated)
			{
				Assert.IsTrue(typeof(GeneratedUserDataDescriptor).IsAssignableFrom(t), t.Name);
				Assert.AreEqual(all, find.Invoke(Activator.CreateInstance(t, types), null), t.Name);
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

		[Test]
		public void SourceLines_AreSplitWhenSomebodyAsks()
		{
			Script s = new Script();
			DynValue function = s.LoadString("local a = 1\n\nreturn a\r\n", null, "two\nlines"); // holds the text
			SourceCode source = s.GetSourceCode(s.SourceCodeCount - 1);

			object text = typeof(SourceCode).GetField("m_Text", Private).GetValue(source);
			text = (text as WeakReference)?.Target ?? text;
			Assert.IsNull(text.GetType().GetField("Lines", Private).GetValue(text));

			string[][] seen = new string[8][];
			Thread[] threads = Enumerable.Range(0, seen.Length).Select(i => new Thread(() => seen[i] = source.Lines)).ToArray();

			foreach (Thread t in threads) t.Start();
			foreach (Thread t in threads) t.Join();

			// The first line names the chunk, whatever its name holds.
			CollectionAssert.AreEqual(new string[] { "-- Begin of chunk : two\nlines ", "local a = 1", "", "return a\r", "" }, seen[0]);
			Assert.IsTrue(seen.All(lines => ReferenceEquals(lines, seen[0])));
			Assert.AreSame(seen[0], source.Lines);
			GC.KeepAlive(function);
		}

		[Test]
		public void SourceLines_TheMemoryLimitCountsTheTextOnce()
		{
			Script s = new Script();
			s.MemoryLimit = 3000000;
			// 2 MB of text.
			Assert.AreEqual(1, s.DoString("--" + new string('x', 1000000) + "\nreturn 1").Number);
		}

		// The debugger asks on its own thread while the script waits in a callback. A count towards the memory limit there
		// would measure the script, that is, read tables that the other thread may change.
		[Test]
		public void SourceLines_ADebuggersThreadDoesNotMeasureTheRunningScript()
		{
			Script s = new Script();
			s.MemoryLimit = 4 << 20;
			DynValue function = s.LoadString(new string('\n', 400000)); // 13 MB as lines
			SourceCode source = s.GetSourceCode(s.SourceCodeCount - 1);
			Assert.Throws<ScriptRuntimeException>(() => GC.KeepAlive(source.Lines));

			string[] seen = null;
			Exception error = null;

			s.Globals["pause"] = (Action)(() =>
			{
				Thread debugger = new Thread(() =>
				{
					try { seen = source.Lines; }
					catch (Exception e) { error = e; }
				});

				debugger.Start();
				debugger.Join();
			});

			s.DoString("pause()");

			Assert.IsNull(error);
			Assert.AreEqual(400002, seen.Length);
			GC.KeepAlive(function);
		}
	}
}
