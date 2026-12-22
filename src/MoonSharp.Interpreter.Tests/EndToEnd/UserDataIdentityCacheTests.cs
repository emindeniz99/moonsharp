using System;
using System.Threading;
using MoonSharp.Interpreter.Interop;
using NUnit.Framework;

namespace MoonSharp.Interpreter.Tests.EndToEnd
{
	/// <summary>
	/// The prototype behind <see cref="ScriptOptions.UserDataCache"/>
	/// (docs/research/2026-12-22-userdata-identity-cache.md): what a script and a host can observe when one
	/// C# object has one userdata, next to what they observe today. The tests of the default mode are here
	/// too, so that a change of today's behaviour does not go unnoticed in the note's "today" column.
	/// </summary>
	[TestFixture]
	public class UserDataIdentityCacheTests
	{
		static readonly UserDataCacheMode[] s_CacheModes = { UserDataCacheMode.WeakTable, UserDataCacheMode.Recent };
		static readonly UserDataCacheMode[] s_AllModes = { UserDataCacheMode.None, UserDataCacheMode.WeakTable, UserDataCacheMode.Recent };

		public interface INamed { string Name { get; } }

		public class Item : INamed
		{
			public string Name { get { return "item"; } }
			public int Id;
			public Item Child;
			public Item Self() { return this; }
			public int Twice(int x) { return x * 2; }
		}

		public struct Point { public int X; }

		// Two objects with the same Id are Equal and must still be two userdata.
		public class ById
		{
			public int Id;
			public override bool Equals(object obj) { return obj is ById && ((ById)obj).Id == Id; }
			public override int GetHashCode() { return Id; }
		}

		// Breaks the rule that an object equals itself, as a wrapper of NaN does.
		public class NeverEqual
		{
			public override bool Equals(object obj) { return false; }
			public override int GetHashCode() { return 1; }
		}

		// A descriptor without a text of its own: tostring shows the userdata's id.
		sealed class PlainDescriptor : IUserDataDescriptor
		{
			public string Name { get { return "plain"; } }
			public Type Type { get { return typeof(Item); } }
			public DynValue Index(Script script, object obj, DynValue index, bool isDirectIndexing) { return null; }
			public bool SetIndex(Script script, object obj, DynValue index, DynValue value, bool isDirectIndexing) { return false; }
			public string AsString(object obj) { return null; }
			public DynValue MetaIndex(Script script, object obj, string metaname) { return null; }
			public bool IsTypeCompatible(Type type, object obj) { return type.IsInstanceOfType(obj); }
		}

		static Script NewScript(UserDataCacheMode mode)
		{
			Script s = new Script(CoreModules.Preset_Complete);
			s.Options.UserDataCache = mode;
			return s;
		}

		static RegistrySnapshot Register()
		{
			var snapshot = new RegistrySnapshot(typeof(Item), typeof(INamed), typeof(Point), typeof(ById), typeof(NeverEqual));
			UserData.RegisterType<Item>();
			UserData.RegisterType<Point>();
			UserData.RegisterType<ById>();
			UserData.RegisterType<NeverEqual>();
			return snapshot;
		}

		[Test]
		public void UserDataCache_IsOffByDefault()
		{
			using (Register())
			{
				Script s = new Script();
				Item o = new Item();
				Assert.AreEqual(UserDataCacheMode.None, s.Options.UserDataCache);
				Assert.IsFalse(ReferenceEquals(DynValue.FromObject(s, o).UserData, DynValue.FromObject(s, o).UserData));
			}
		}

		[Test]
		public void UserDataCache_OneUserDataPerObjectAndScript()
		{
			using (Register())
			{
				foreach (UserDataCacheMode mode in s_CacheModes)
				{
					Script s = NewScript(mode), other = NewScript(mode);
					Item o = new Item { Child = new Item() };
					o.Child.Child = o;
					UserData ud = DynValue.FromObject(s, o).UserData;

					Assert.IsTrue(ReferenceEquals(ud, DynValue.FromObject(s, o).UserData), mode + ": converted again");
					Assert.IsTrue(ReferenceEquals(ud, s.Call(s.DoString("return function(x) return x end"), o).UserData), mode + ": argument");
					Assert.IsTrue(ReferenceEquals(ud, s.Call(s.DoString("return function(x) return x:Self() end"), o).UserData), mode + ": method result");
					Assert.IsTrue(ReferenceEquals(ud, s.Call(s.DoString("return function(x) return x.Child.Child end"), o).UserData), mode + ": field");

					Assert.IsFalse(ReferenceEquals(ud, DynValue.FromObject(other, o).UserData), mode + ": each script has its own");
					Assert.IsFalse(ReferenceEquals(ud, UserData.Create(o).UserData), mode + ": UserData.Create knows no script");
				}
			}
		}

		[Test]
		public void UserDataCache_StructsAreNotCached()
		{
			using (Register())
			{
				foreach (UserDataCacheMode mode in s_CacheModes)
				{
					Script s = NewScript(mode);
					object box = new Point { X = 1 };
					Assert.IsFalse(ReferenceEquals(DynValue.FromObject(s, box).UserData, DynValue.FromObject(s, box).UserData), mode.ToString());
				}
			}
		}

		[Test]
		public void UserDataCache_IsByReferenceNotEquals()
		{
			using (Register())
			{
				foreach (UserDataCacheMode mode in s_CacheModes)
				{
					Script s = NewScript(mode);
					DynValue r = s.Call(s.DoString(@"return function(a, b)
						debug.setuservalue(a, { 'a' })
						return a == b, debug.getuservalue(b) end"), new ById { Id = 1 }, new ById { Id = 1 });
					Assert.IsTrue(r.Tuple[0].Boolean, mode + ": Equal objects are equal in Lua, as today");
					Assert.IsTrue(r.Tuple[1].IsNil(), mode + ": and keep their own user values");
				}
			}
		}

		[Test]
		public void UserDataCache_UserValueIsSharedByEveryConversion()
		{
			// The behaviour change ROADMAP.md names. Lua 5.2 has one user value per userdata, and a binding
			// that keeps one userdata per object gives what the cache gives.
			using (Register())
			{
				foreach (UserDataCacheMode mode in s_AllModes)
				{
					Script s = NewScript(mode);
					Item o = new Item();
					s.Call(s.DoString("return function(x) debug.setuservalue(x, { tag = 'seen' }) end"), o);
					DynValue r = s.Call(s.DoString("return function(x) local v = debug.getuservalue(x) return v and v.tag end"), o);
					Assert.AreEqual(mode == UserDataCacheMode.None ? null : "seen", r.CastToString(), mode.ToString());
				}
			}
		}

		[Test]
		public void UserDataCache_RecentLosesTheUserValueWhenTheSlotIsTaken()
		{
			// Why an array of recent objects is no base for a documented behaviour: 5,000 other objects later
			// the user value is gone, although the object is the same. The weak table keeps it.
			using (Register())
			{
				foreach (UserDataCacheMode mode in s_CacheModes)
				{
					Script s = NewScript(mode);
					Item o = new Item();
					s.Call(s.DoString("return function(x) debug.setuservalue(x, { tag = 'seen' }) end"), o);

					for (int i = 0; i < 5000; i++)
						DynValue.FromObject(s, new Item());

					DynValue r = s.Call(s.DoString("return function(x) return debug.getuservalue(x) ~= nil end"), o);
					Assert.AreEqual(mode == UserDataCacheMode.WeakTable, r.Boolean, mode.ToString());
				}
			}
		}

		[Test]
		public void UserDataCache_EqualityAndTableKeysStay()
		{
			using (Register())
			{
				foreach (UserDataCacheMode mode in s_AllModes)
				{
					Script s = NewScript(mode);
					DynValue r = s.Call(s.DoString(@"return function(a, b, c)
						local t = { [a] = 'a' }
						t[a:Self()] = 'again'
						local n = 0
						for k in pairs(t) do n = n + 1 end
						return a == a:Self(), rawequal(a, a:Self()), a == b, t[a:Self()], t[b], n, c == c end"),
						new Item(), new Item(), new ById());
					Assert.AreEqual("true\ttrue\tfalse\tagain\tnil\t1\ttrue", r.ToPrintString(), mode.ToString());
				}
			}
		}

		[Test]
		public void UserDataCache_AnObjectThatIsNotEqualToItself()
		{
			// Two conversions of one object are the same userdata, and == compares references before it asks
			// __eq (Lua 5.2 manual, 2.4). A table key still asks Equals and is never found, in every mode.
			using (Register())
			{
				foreach (UserDataCacheMode mode in s_AllModes)
				{
					Script s = NewScript(mode);
					NeverEqual o = new NeverEqual();
					DynValue r = s.Call(s.DoString("return function(a, b) return a == b, a == a, rawequal(a, b), ({ [a] = 1 })[b] end"), o, o);
					string first = mode == UserDataCacheMode.None ? "false" : "true";
					Assert.AreEqual(first + "\ttrue\tfalse\tnil", r.ToPrintString(), mode.ToString());
				}
			}
		}

		[Test]
		public void UserDataCache_MethodsReadTwiceAreOneFunction()
		{
			using (Register())
			{
				foreach (UserDataCacheMode mode in s_AllModes)
				{
					Script s = NewScript(mode);
					Item o = new Item();
					DynValue r = s.Call(s.DoString("return function(a, b) return a.Twice == b.Twice end"), o, o);
					Assert.AreEqual(mode != UserDataCacheMode.None, r.Boolean, mode.ToString());
				}
			}
		}

		[Test]
		public void UserDataCache_ToStringOfAPlainDescriptorIsStable()
		{
			using (new RegistrySnapshot(typeof(Item)))
			{
				UserData.RegisterType<Item>(new PlainDescriptor());

				foreach (UserDataCacheMode mode in s_AllModes)
				{
					Script s = NewScript(mode);
					Item o = new Item();
					DynValue r = s.Call(s.DoString("return function(a, b) return tostring(a) == tostring(b) end"), o, o);
					Assert.AreEqual(mode != UserDataCacheMode.None, r.Boolean, mode.ToString());
				}
			}
		}

		[Test]
		public void UserDataCache_FollowsTheDescriptorOfTheType()
		{
			// First known by its interface, then by its class: the old userdata must not come back.
			foreach (UserDataCacheMode mode in s_CacheModes)
			{
				using (new RegistrySnapshot(typeof(Item), typeof(INamed)))
				{
					Script s = NewScript(mode);
					DynValue id = s.DoString("return function(x) return x.Id end");
					Item o = new Item { Id = 7 };

					UserData.RegisterType<INamed>();
					UserData byInterface = DynValue.FromObject(s, o).UserData;
					Assert.Throws<ScriptRuntimeException>(() => s.Call(id, o));

					UserData.RegisterType<Item>();
					UserData byClass = DynValue.FromObject(s, o).UserData;
					Assert.IsFalse(ReferenceEquals(byInterface, byClass), mode.ToString());
					Assert.AreEqual(7, s.Call(id, o).Number, mode.ToString());
					Assert.IsTrue(ReferenceEquals(byClass, DynValue.FromObject(s, o).UserData), mode + ": and the new one is kept");
				}
			}
		}

		[Test]
		public void UserDataCache_ThreadsGetOneUserData()
		{
			// A host may convert values for a script on another thread. The weak table gives every thread the
			// same userdata; the array may give two, never a userdata of another object.
			using (Register())
			{
				foreach (UserDataCacheMode mode in s_CacheModes)
				{
					Script s = NewScript(mode);
					Item[] items = new Item[2000];
					for (int i = 0; i < items.Length; i++) items[i] = new Item { Id = i };

					UserData[][] seen = new UserData[4][];
					Exception error = null;
					Thread[] threads = new Thread[seen.Length];
					ManualResetEvent go = new ManualResetEvent(false);

					for (int t = 0; t < threads.Length; t++)
					{
						UserData[] mine = seen[t] = new UserData[items.Length];
						threads[t] = new Thread(() =>
						{
							try
							{
								go.WaitOne();
								for (int i = 0; i < items.Length; i++) mine[i] = DynValue.FromObject(s, items[i]).UserData;
							}
							catch (Exception ex) { error = ex; }
						});
						threads[t].Start();
					}

					go.Set();
					foreach (Thread t in threads) t.Join();
					Assert.IsNull(error, mode + ": " + error);

					for (int i = 0; i < items.Length; i++)
						for (int t = 0; t < seen.Length; t++)
						{
							Assert.IsTrue(ReferenceEquals(items[i], seen[t][i].Object), mode.ToString());
							if (mode == UserDataCacheMode.WeakTable)
								Assert.IsTrue(ReferenceEquals(seen[0][i], seen[t][i]));
						}
				}
			}
		}

		// ---------------------------------------------------------------------------------------------
		// Lifetime. Work happens on another thread so that no stale stack slot keeps an object alive on a
		// conservative collector, and the checks allow a few survivors for the same reason.

		static void OnAnotherThread(ThreadStart work)
		{
			Exception error = null;
			Thread t = new Thread(() => { try { work(); } catch (Exception ex) { error = ex; } });
			t.Start();
			t.Join();
			Assert.IsNull(error, "" + error);
		}

		static int Alive(WeakReference[] refs)
		{
			for (int i = 0; i < 4; i++)
			{
				GC.Collect();
				GC.WaitForPendingFinalizers();
			}

			int alive = 0;
			foreach (WeakReference r in refs) if (r.IsAlive) alive++;
			return alive;
		}

		[Test]
		public void UserDataCache_WeakTableDoesNotKeepObjectsAlive()
		{
			using (Register())
			{
				foreach (UserDataCacheMode mode in s_AllModes)
				{
					Script s = NewScript(mode);
					WeakReference[] refs = new WeakReference[1000];
					OnAnotherThread(() =>
					{
						for (int i = 0; i < refs.Length; i++)
						{
							Item o = new Item();
							DynValue.FromObject(s, o);
							refs[i] = new WeakReference(o);
						}
					});

					int alive = Alive(refs);
					GC.KeepAlive(s);

					if (mode == UserDataCacheMode.Recent)
						Assert.IsTrue(alive > 100 && alive <= 266, "the array keeps the objects in it: " + alive);
					else
						Assert.IsTrue(alive <= 10, mode + ": " + alive);
				}
			}
		}

		[Test]
		public void UserDataCache_ALongLivedObjectKeepsScriptsAliveOnDotNet()
		{
			// A defect of the weak table, pinned here so that the note's claim stays checked. The userdata of a
			// live object refers to its script through a user value or a bound method, and on .NET an entry of
			// a ConditionalWeakTable whose value refers to the table keeps the table alive for as long as the
			// key lives (https://github.com/dotnet/runtime/issues/12255). Every script the host drops stays.
			// Mono marks the entries only through the table, so there the scripts go.
			using (Register())
			{
				foreach (UserDataCacheMode mode in s_AllModes)
				{
					Item global = new Item();
					WeakReference[] scripts = new WeakReference[50];
					OnAnotherThread(() =>
					{
						for (int i = 0; i < scripts.Length; i++)
						{
							Script s = NewScript(mode);
							// half of the scripts store a user value, half only read a method without calling it
							s.Call(s.DoString("return function(x, i) if i % 2 == 0 then debug.setuservalue(x, {}) else local f = x.Twice end end"), global, i);
							scripts[i] = new WeakReference(s);
						}
					});

					int alive = Alive(scripts);
					GC.KeepAlive(global);

					if (mode == UserDataCacheMode.WeakTable && Type.GetType("Mono.Runtime") == null)
						Assert.AreEqual(scripts.Length, alive, "if this fails the leak is gone: update the note");
					else
						Assert.IsTrue(alive <= 10, mode + ": " + alive);
				}
			}
		}

		// ---------------------------------------------------------------------------------------------
		// Allocations, as AllocationBudgetTests counts them.

		[Test]
		public void UserDataCache_SavesTheUserDataPerConversion()
		{
			AllocationBudgetTests.SkipUnlessMeasurable();

			using (Register())
			{
				foreach (UserDataCacheMode mode in s_AllModes)
				{
					Script s = NewScript(mode);
					Item o = new Item();
					o.Child = o;
					DynValue self = s.DoString("return function(x, n) for i = 1, n do x = x:Self() end end");
					DynValue child = s.DoString("return function(x, n) for i = 1, n do x = x.Child end end");
					double userData = mode == UserDataCacheMode.None ? 56 : 0;

					double perSelf = AllocationBudgetTests.BytesPerIteration(n => s.Call(self, o, n), 4000);
					double perChild = AllocationBudgetTests.BytesPerIteration(n => s.Call(child, o, n), 4000);
					Assert.IsTrue(Math.Abs(perSelf - userData) < 1, mode + ": method " + perSelf);
					Assert.IsTrue(Math.Abs(perChild - userData) < 1, mode + ": field " + perChild);
				}
			}
		}
	}
}
