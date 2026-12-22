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
	}
}
