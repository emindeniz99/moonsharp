using System;
using NUnit.Framework;

namespace MoonSharp.Interpreter.Tests.EndToEnd
{
	/// <summary>
	/// Methods whose compiled call differed from the reflected one: a call works the same way in every
	/// <see cref="InteropAccessMode"/>.
	/// </summary>
	[TestFixture]
	public class OptimizedMethodTests
	{
		public struct Vec { public int X; }

		public class Host
		{
			private int m_Slot = 7;

			public string Opt(int a, Vec v = default(Vec)) { return a + ":" + v.X; }
			public string OptNullable(int a, Vec? v = null) { return a + ":" + (v.HasValue ? "value" : "null"); }
			public string OptClass(int a, Host h = null) { return a + ":" + (h == null ? "null" : "value"); }
			public ref int Slot() { return ref m_Slot; }
		}

		private static readonly InteropAccessMode[] s_Modes =
		{
			InteropAccessMode.Reflection, InteropAccessMode.LazyOptimized, InteropAccessMode.Preoptimized
		};

		private static void InEveryMode(string expected, string code, object o)
		{
			foreach (InteropAccessMode mode in s_Modes)
			{
				UserData.UnregisterType<Vec>();
				UserData.UnregisterType(o.GetType());
				UserData.RegisterType<Vec>(mode);
				UserData.RegisterType(o.GetType(), mode);

				try
				{
					Script s = new Script();
					s.Globals["o"] = UserData.Create(o);
					s.Globals["v"] = UserData.Create(new Vec() { X = 5 });
					Assert.AreEqual(expected, s.DoString(code).ToPrintString(), mode.ToString());
				}
				finally
				{
					UserData.UnregisterType<Vec>();
					UserData.UnregisterType(o.GetType());
				}
			}
		}

		[Test]
		public void OptimizedMethod_MissingStructArgumentIsTheDefaultStruct()
		{
			InEveryMode("1:0 1:5", "return o.Opt(1) .. ' ' .. o.Opt(1, v)", new Host());
		}

		[Test]
		public void OptimizedMethod_MissingNullableAndClassArgumentsStayNull()
		{
			InEveryMode("1:null 1:value 1:null 1:value",
				"return o.OptNullable(1) .. ' ' .. o.OptNullable(1, v) .. ' ' .. o.OptClass(1) .. ' ' .. o.OptClass(1, o)", new Host());
		}

		[Test]
		public void OptimizedMethod_RefReturnGivesTheValue()
		{
			if (Type.GetType("Mono.Runtime") != null)
			{
				TestRunner.Skip();
				Assert.Ignore("Mono's reflection cannot call a method that returns a ref");
			}

			InEveryMode("7", "return o.Slot()", new Host());
		}

		[Lua52]
		[Test]
		public void OptimizedMethod_ArrayGetAndSetTakeTheirOwnParameters()
		{
			InEveryMode("5 3 2", "o.Set(1, v); return o.Get(1).X .. ' ' .. o.Get(0).X .. ' ' .. o.Length", new Vec[] { new Vec() { X = 3 }, new Vec() });
		}

		[Test]
		public void OptimizedMethod_ArrayConstructorTakesALength()
		{
			foreach (InteropAccessMode mode in s_Modes)
			{
				UserData.UnregisterType<int[]>();
				UserData.RegisterType<int[]>(mode);

				try
				{
					Script s = new Script();
					s.Globals["Ints"] = UserData.CreateStatic<int[]>();
					Assert.AreEqual(4, s.DoString("return Ints.__new(4).Length").Number, mode.ToString());
				}
				finally
				{
					UserData.UnregisterType<int[]>();
				}
			}
		}
	}
}
