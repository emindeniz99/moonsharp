using System;
using MoonSharp.Interpreter.Interop;
using NUnit.Framework;

namespace MoonSharp.Interpreter.Tests.EndToEnd
{
	/// <summary>
	/// Members of registered types read, written and called from Lua: the errors a host sees, and what the
	/// shortcuts past <see cref="DynValue"/> must keep.
	/// </summary>
	[TestFixture]
	public class InteropMembersTests
	{
		static readonly InteropAccessMode[] s_Modes =
		{
			InteropAccessMode.Reflection, InteropAccessMode.LazyOptimized, InteropAccessMode.Preoptimized,
		};

		public enum Level { Low = 1, High = 2 }

		public class Checked
		{
			public int Number { get { return 1; } set { throw new ArgumentOutOfRangeException("value", "number " + value); } }
			public string Text { get { return ""; } set { throw new InvalidCastException("text " + value); } }
			public Level Level { get { return Level.Low; } set { throw new InvalidCastException("level " + value); } }
			public string NoText { get { return ""; } set { if (value == null) throw new ArgumentNullException("value"); } }
			public static int Shared { get { return 1; } set { throw new ArgumentException("shared " + value); } }
		}

		static void InEveryMode(Type type, Action<Script, string> test)
		{
			foreach (InteropAccessMode mode in s_Modes)
			{
				using (new RegistrySnapshot(type))
				{
					UserData.RegisterType(type, mode);
					Script s = new Script();
					s.Globals["obj"] = Activator.CreateInstance(type);
					test(s, mode.ToString());
				}
			}
		}

		// ArgumentException and InvalidCastException are also what a value of the wrong type gives, so a
		// setter that threw one was reported as "cannot find a conversion" and its message was lost.
		[Test]
		public void Interop_Members_ASettersOwnExceptionReachesTheHost()
		{
			InEveryMode(typeof(Checked), (s, mode) =>
			{
				StringAssert.Contains("number 5", Assert.Throws<ArgumentOutOfRangeException>(() => s.DoString("obj.Number = 5")).Message);
				Assert.AreEqual("text a", Assert.Throws<InvalidCastException>(() => s.DoString("obj.Text = 'a'")).Message, mode);
				Assert.AreEqual("level High", Assert.Throws<InvalidCastException>(() => s.DoString("obj.Level = 2")).Message, mode);
				Assert.Throws<ArgumentNullException>(() => s.DoString("obj.NoText = nil"));
				Assert.AreEqual("shared 3", Assert.Throws<ArgumentException>(() => s.DoString("obj.Shared = 3")).Message, mode);
			});
		}

		[Test]
		public void Interop_Members_AValueOfTheWrongTypeIsStillAScriptError()
		{
			var converters = Script.GlobalOptions.CustomConverters;

			InEveryMode(typeof(Checked), (s, mode) =>
			{
				try
				{
					Assert.AreEqual("cannot convert a table to a clr type System.Int32",
						Assert.Throws<ScriptRuntimeException>(() => s.DoString("obj.Number = {}")).Message, mode);

					// Only a converter that returns another type gets as far as the setter.
					converters.SetScriptToClrCustomConversion(DataType.String, typeof(int), v => v.String);
					converters.SetScriptToClrCustomConversion(DataType.Number, typeof(string), v => v.Number);

					Assert.AreEqual("cannot find a conversion from a MoonSharp string to a clr System.Int32",
						Assert.Throws<ScriptRuntimeException>(() => s.DoString("obj.Number = 'x'")).Message, mode);
					Assert.AreEqual("cannot find a conversion from a MoonSharp number to a clr System.String",
						Assert.Throws<ScriptRuntimeException>(() => s.DoString("obj.Text = 1")).Message, mode);
				}
				finally
				{
					converters.SetScriptToClrCustomConversion(DataType.String, typeof(int));
					converters.SetScriptToClrCustomConversion(DataType.Number, typeof(string));
				}
			});
		}

		[Test]
		public void Interop_Members_ColonBehaviourComesFromTheDefaultOptions()
		{
			ColonOperatorBehaviour before = Script.DefaultOptions.ColonOperatorClrCallbackBehaviour;

			try
			{
				Script.DefaultOptions.ColonOperatorClrCallbackBehaviour = ColonOperatorBehaviour.TreatAsDotOnUserData;
				Script s = new Script();
				Assert.AreEqual(ColonOperatorBehaviour.TreatAsDotOnUserData, s.Options.ColonOperatorClrCallbackBehaviour);
			}
			finally
			{
				Script.DefaultOptions.ColonOperatorClrCallbackBehaviour = before;
			}
		}

		// NativeAOT makes a new MethodInfo on every read of Delegate.Method, so a cache keyed by reference
		// never hit there and every conversion of the same delegate built a descriptor.
		[Test]
		public void Interop_Members_ADelegateConvertedAgainBuildsNoDescriptor()
		{
			AllocationBudgetTests.SkipUnlessMeasurable();
			Script s = new Script();
			Func<int, int, int> add = (a, b) => a + b;

			double descriptor = AllocationBudgetTests.BytesPerIteration(n =>
			{
				for (long i = 0; i < n; i++) new MethodMemberDescriptor(add.Method, InteropAccessMode.Reflection);
			}, 200);
			double conversion = AllocationBudgetTests.BytesPerIteration(n =>
			{
				for (long i = 0; i < n; i++) CallbackFunction.FromDelegate(s, add, InteropAccessMode.Reflection);
			}, 200);

			Assert.Less(conversion, descriptor / 2, conversion + " bytes per conversion, " + descriptor + " per descriptor");
		}

		public class Node
		{
			public string Name = "n";
			public Node Child;
			public Node GetChild() { return Child; }
			public string GetName(string suffix) { return Name + suffix; }
			public object Data(ScriptExecutionContext context, object set)
			{
				object before = context.AdditionalData;
				context.AdditionalData = set;
				return before;
			}
			public static string Shared(string s) { return "shared " + s; }
		}

		public class Other
		{
			public string GetName(string suffix) { return "other" + suffix; }
		}

		static Script NewNodeScript()
		{
			UserData.RegisterType<Node>();
			UserData.RegisterType<Other>();
			Script s = new Script();
			s.Globals["a"] = new Node { Name = "a", Child = new Node { Name = "b" } };
			s.Globals["other"] = new Other();
			s.Globals["Node"] = UserData.CreateStatic<Node>();
			return s;
		}

		// obj:Method() calls one callback for every object; anything else that reads the method gets one bound
		// to its object.
		[Test]
		public void Interop_Members_OneCallSiteServesEveryObject()
		{
			using (new RegistrySnapshot(typeof(Node), typeof(Other)))
			{
				Script s = NewNodeScript();
				Assert.AreEqual("a1 b1 other1 table1 a1 b2 other2 table2", s.DoString(@"
					local t = { GetName = function(self, x) return 'table' .. x end }
					local r = {}
					local function add(o, x) r[#r + 1] = o:GetName(x) end
					add(a, 1) add(a:GetChild(), 1) add(other, 1) add(t, 1)
					r[#r + 1] = a:getName(1)
					add(a:GetChild(), 2) add(other, 2) add(t, 2)
					return table.concat(r, ' ')").String);

				// The object is the userdata the table's __index names, and self is the table.
				Assert.AreEqual("a1", s.DoString("local t = setmetatable({}, { __index = a }) return t:GetName(1)").String);
				Assert.AreEqual("b1", s.DoString("local f = a:GetChild().GetName return f(1)").String);
				Assert.AreEqual("shared 1", s.DoString("return Node:Shared(1)").String);
				Assert.AreEqual("a1", s.DoString("local function f(...) return (...):GetName(1) end return f(a, other)").String);
				Assert.AreEqual("a1", s.DoString("return coroutine.wrap(function() return a:GetName(1) end)()").String);
				Assert.Throws<ScriptRuntimeException>(() => s.DoString("return Node:GetName(1)"));
				Assert.AreEqual("a1", s.DoString("return load(string.dump(function() return a:GetName(1) end))()").String);
			}
		}

		[Test]
		public void Interop_Members_ACallSiteSeesChangedMembersAndFlags()
		{
			using (new RegistrySnapshot(typeof(Node), typeof(Other)))
			{
				Script s = NewNodeScript();
				var descriptor = (StandardUserDataDescriptor)UserData.GetDescriptorForType<Node>(false);
				DynValue call = s.DoString("return function() return a:GetName(1) end");
				DynValue fuzzy = s.DoString("return function() return a:getName(1) end");
				Assert.AreEqual("a1", s.Call(call).String);
				Assert.AreEqual("a1", s.Call(fuzzy).String);

				FuzzySymbolMatchingBehavior before = Script.GlobalOptions.FuzzySymbolMatching;
				try
				{
					Script.GlobalOptions.FuzzySymbolMatching = FuzzySymbolMatchingBehavior.None;
					Assert.Throws<ScriptRuntimeException>(() => s.Call(fuzzy));
				}
				finally
				{
					Script.GlobalOptions.FuzzySymbolMatching = before;
				}

				descriptor.RemoveMember("GetName");
				Assert.Throws<ScriptRuntimeException>(() => s.Call(call));
				descriptor.AddDynValue("GetName", s.DoString("return function(self, x) return 'lua' .. x end"));
				Assert.AreEqual("lua1", s.Call(call).String);
			}
		}

		[Test]
		public void Interop_Members_AdditionalDataStaysWithItsCall()
		{
			using (new RegistrySnapshot(typeof(Node), typeof(Other)))
			{
				Script s = NewNodeScript();
				Assert.IsTrue(s.DoString("a:Data('of a') return a:GetChild():Data('of b') == nil").Boolean);
				// A callback the script keeps also keeps its data.
				Assert.AreEqual("of a", s.DoString("local f = a.Data f('of a') return f()").String);
			}
		}
	}
}
