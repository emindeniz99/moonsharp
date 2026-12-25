using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using MoonSharp.Interpreter.Interop;
using MoonSharp.Interpreter.Interop.BasicDescriptors;
using MoonSharp.Interpreter.Interop.StandardDescriptors.HardwiredDescriptors;
using NUnit.Framework;

namespace MoonSharp.Interpreter.Tests.EndToEnd
{
	public static class SpelledExtensions
	{
		public static string FirstExtension(this InteropMembersTests.SpelledForExtensions self) { return "first"; }
		public static string SecondExtension(this InteropMembersTests.SpelledForExtensions self) { return "second"; }
	}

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
				// All of it: the text that orders overloads is made when somebody asks for it.
				for (long i = 0; i < n; i++) GC.KeepAlive(new MethodMemberDescriptor(add.Method, InteropAccessMode.Reflection).SortDiscriminant);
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
				Script s = NewNodeScript().AllowingDumps();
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

		public enum Size { Small, Big }

		public class Values
		{
			public const int Const = 12;
			public static string Static = "static";
			public int Int = 70000;
			public long Long = long.MaxValue;
			public ulong ULong = ulong.MaxValue;
			public string Text = "text";
			public string NoText = null;
			public bool Flag = true;
			public char Letter = 'x';
			public int? Something = 5;
			public int? NothingAtAll = null;
			public Size Size = Size.Big;
			public object Boxed = 1.5;
			public DynValue Dyn = DynValue.NewString("dyn");
			public DynValue NoDyn = null;
			public Node Node = new Node();
			public List<int> List = new List<int> { 1, 2 };
			public Type Type = typeof(Values);
			public Func<int, int> Function = x => x + 1;
			public int IntProperty { get { return Int; } }
			public string TextProperty { get { return Text; } }
			public Node NodeProperty { get { return Node; } }
			public int Failing { get { throw new InvalidOperationException("getter"); } }
			public int WriteOnly { set { } }
		}

		static string DescribeRead(Func<DynValue> read)
		{
			try
			{
				DynValue v = read();
				return v.Type + " " + (v.Type == DataType.UserData ? v.UserData.Object + " " + v.UserData.Descriptor.Name : v.Type == DataType.ClrFunction || v.Type == DataType.Table ? "" : v.ToString());
			}
			catch (Exception ex)
			{
				return ex.GetType().Name + " " + ex.Message;
			}
		}

		static void CompareReadsWithGetValue(Script s, Values values)
		{
			var descriptor = (StandardUserDataDescriptor)UserData.GetDescriptorForType<Values>(false);
			int compared = 0;

			foreach (var member in typeof(Values).GetMembers())
			{
				if (!(member is System.Reflection.FieldInfo) && !(member is System.Reflection.PropertyInfo))
					continue;

				string name = member.Name;
				string general = DescribeRead(() => descriptor.FindMember(name).GetValue(s, values));
				Assert.AreEqual(general, DescribeRead(() => s.DoString("return o." + name)), name);
				compared++;
			}

			Assert.AreEqual(24, compared);
		}

		// A field or property read in Lua does not go through IMemberDescriptor.GetValue, but gives its value.
		[Test]
		public void Interop_Members_ReadsGiveWhatGetValueGives()
		{
			Type[] types = { typeof(Values), typeof(Node), typeof(Size) };

			foreach (InteropAccessMode mode in new[] { InteropAccessMode.Reflection, InteropAccessMode.LazyOptimized })
			{
				using (new RegistrySnapshot(types))
				{
					UserData.RegisterType<Values>(mode);
					UserData.RegisterType<Node>(mode);
					UserData.RegisterType<Size>(mode);

					Script s = new Script();
					Values values = new Values();
					s.Globals["o"] = values;
					CompareReadsWithGetValue(s, values);
					s.Options.ExactInt64Interop = true;
					CompareReadsWithGetValue(s, values);

					Script.GlobalOptions.CustomConverters.SetClrToScriptCustomConversion<string>((_, v) => DynValue.NewString("custom " + v));
					Script.GlobalOptions.CustomConverters.SetClrToScriptCustomConversion<int>((_, v) => DynValue.NewString("int " + v));
					try
					{
						CompareReadsWithGetValue(s, values);
						Assert.AreEqual("custom text", s.DoString("return o.Text").String);
					}
					finally
					{
						Script.GlobalOptions.CustomConverters.SetClrToScriptCustomConversion(typeof(string), (Func<Script, object, DynValue>)null);
						Script.GlobalOptions.CustomConverters.SetClrToScriptCustomConversion(typeof(int), (Func<Script, object, DynValue>)null);
					}
				}
			}
		}

		sealed class DoublingProperty : PropertyMemberDescriptor, IMemberDescriptor
		{
			public DoublingProperty() : base(typeof(Values).GetProperty("IntProperty"), InteropAccessMode.Reflection) { }

			DynValue IMemberDescriptor.GetValue(Script script, object obj)
			{
				return DynValue.NewNumber(base.GetValue(script, obj).Number * 2);
			}
		}

		[Test]
		public void Interop_Members_ASubclassKeepsItsOwnGetValue()
		{
			using (new RegistrySnapshot(typeof(Values)))
			{
				UserData.RegisterType<Values>();
				((StandardUserDataDescriptor)UserData.GetDescriptorForType<Values>(false)).AddMember("Doubled", new DoublingProperty());
				Script s = new Script();
				s.Globals["o"] = new Values();
				Assert.AreEqual(140000, s.DoString("return o.Doubled").Number);
			}
		}

		sealed class HardwiredInt : HardwiredMemberDescriptor
		{
			public HardwiredInt(string name, MemberDescriptorAccess access) : base(typeof(int), name, false, access) { }

			protected override object GetValueImpl(Script script, object obj) { return ((Values)obj).Int; }
			protected override void SetValueImpl(Script script, object obj, object value) { ((Values)obj).Int = (int)value; }
		}

		[Test]
		public void Interop_Members_HardwiredMembersReadTheirValue()
		{
			using (new RegistrySnapshot(typeof(Values)))
			{
				UserData.RegisterType<Values>();
				var descriptor = (StandardUserDataDescriptor)UserData.GetDescriptorForType<Values>(false);
				descriptor.AddMember("Wired", new HardwiredInt("Wired", MemberDescriptorAccess.CanRead | MemberDescriptorAccess.CanWrite));
				descriptor.AddMember("WiredWriteOnly", new HardwiredInt("WiredWriteOnly", MemberDescriptorAccess.CanWrite));
				Script s = new Script();
				s.Globals["o"] = new Values();
				Assert.AreEqual(70001, s.DoString("o.Wired = o.Wired + 1 return o.Wired").Number);
				Assert.Throws<ScriptRuntimeException>(() => s.DoString("return o.WiredWriteOnly"));
			}
		}

		public class Spelled
		{
			public int SomeNumber { get; set; }
			public string Asked = "";
		}

		// Takes each spelling the engine tries, and has none of them: its own TryIndex and TrySetIndex send
		// every access down the path that asks for one spelling after another.
		sealed class SpellingDescriptor : StandardUserDataDescriptor
		{
			public SpellingDescriptor() : base(typeof(Spelled), InteropAccessMode.Reflection) { }

			protected override DynValue TryIndex(Script script, object obj, string indexName)
			{
				((Spelled)obj).Asked += indexName + " ";
				return null;
			}

			protected override bool TrySetIndex(Script script, object obj, string indexName, DynValue value)
			{
				((Spelled)obj).Asked += indexName + " ";
				return false;
			}
		}

		static void WithFuzzyMatching(FuzzySymbolMatchingBehavior flags, Action test)
		{
			FuzzySymbolMatchingBehavior before = Script.GlobalOptions.FuzzySymbolMatching;

			try
			{
				Script.GlobalOptions.FuzzySymbolMatching = flags;
				test();
			}
			finally
			{
				Script.GlobalOptions.FuzzySymbolMatching = before;
			}
		}

		[Test]
		public void Interop_Members_AWriteFindsTheOtherSpellingsToo()
		{
			// A script that reads obj.someNumber must be able to write it: a store that skips the other
			// spellings fails with "cannot assign to field" for a name that reads fine.
			InEveryMode(typeof(Spelled), (s, mode) =>
			{
				Assert.AreEqual(7, s.DoString("obj.someNumber = 7 return obj.SomeNumber").Number, mode);
				Assert.AreEqual(8, s.DoString("obj.some_number = 8 return obj.some_number").Number, mode);
				WithFuzzyMatching(FuzzySymbolMatchingBehavior.None, () =>
					Assert.Throws<ScriptRuntimeException>(() => s.DoString("obj.someNumber = 9")));
				Assert.AreEqual(8, s.DoString("return obj.SomeNumber").Number, mode);
			});
		}

		[Test]
		public void Interop_Members_EachFuzzyFlagAsksForItsOwnSpelling()
		{
			// The host turns spellings on one by one; each must ask a descriptor for its spelling and no other.
			using (new RegistrySnapshot(typeof(Spelled)))
			{
				UserData.RegisterType(new SpellingDescriptor());
				Script s = new Script();
				var target = new Spelled();
				s.Globals["obj"] = target;

				foreach (var spelling in new Dictionary<FuzzySymbolMatchingBehavior, string>
				{
					{ FuzzySymbolMatchingBehavior.None, "some_name " },
					{ FuzzySymbolMatchingBehavior.UpperFirstLetter, "some_name Some_name " },
					{ FuzzySymbolMatchingBehavior.Camelify, "some_name someName " },
					{ FuzzySymbolMatchingBehavior.PascalCase, "some_name SomeName " },
				})
				{
					WithFuzzyMatching(spelling.Key, () =>
					{
						foreach (string code in new[] { "return obj.some_name", "obj.some_name = 1" })
						{
							target.Asked = "";
							Assert.Throws<ScriptRuntimeException>(() => s.DoString(code));
							Assert.AreEqual(spelling.Value, target.Asked, code + " with " + spelling.Key);
						}
					});
				}
			}
		}

		public class SpelledForExtensions { }

		[Test]
		public void Interop_Members_AnExtensionMethodIsFoundUnderTheSpellingsTheHostAllows()
		{
			using (new RegistrySnapshot(typeof(SpelledForExtensions)))
			{
				UserData.RegisterType<SpelledForExtensions>();
				UserData.RegisterExtensionType(typeof(SpelledExtensions));
				Script s = new Script();
				s.Globals["obj"] = new SpelledForExtensions();

				foreach (FuzzySymbolMatchingBehavior flag in new[] { FuzzySymbolMatchingBehavior.None,
					FuzzySymbolMatchingBehavior.UpperFirstLetter, FuzzySymbolMatchingBehavior.Camelify })
				{
					WithFuzzyMatching(flag, () =>
						Assert.Throws<ScriptRuntimeException>(() => s.DoString("return obj:first_extension()"), flag.ToString()));
				}

				WithFuzzyMatching(FuzzySymbolMatchingBehavior.UpperFirstLetter, () =>
					Assert.AreEqual("first", s.DoString("return obj:firstExtension()").String));
				WithFuzzyMatching(FuzzySymbolMatchingBehavior.PascalCase, () =>
					Assert.AreEqual("second", s.DoString("return obj:second_extension()").String));
			}
		}

		public class WriteOnlyLength
		{
			public int Length { set { } }
			public int Count { get { return 3; } }
		}

		[Test]
		public void Interop_Members_TheLengthOperatorPassesALengthItCannotRead()
		{
			InEveryMode(typeof(WriteOnlyLength), (s, mode) => Assert.AreEqual(3, s.DoString("return #obj").Number, mode));
		}

		public class WithHiddenEvent
		{
			[MoonSharpHidden]
			public virtual event Action Changed { add { } remove { } }
		}

		public class OverridesHiddenEvent : WithHiddenEvent
		{
			public override event Action Changed { add { } remove { } }
		}

		[Test]
		public void Interop_Members_AnEventHiddenOnTheBaseTypeStaysHiddenOnItsOverride()
		{
			InEveryMode(typeof(OverridesHiddenEvent), (s, mode) =>
				Assert.Throws<ScriptRuntimeException>(() => s.DoString("return obj.Changed.add"), mode));
		}

		[Test]
		public void Interop_Members_AMethodThatGivesAPointerIsRefused()
		{
			// Scripts have no pointers: the member is left out, and a host that asks for it learns why.
			System.Reflection.MethodInfo toPointer = typeof(IntPtr).GetMethod("ToPointer");
			Assert.IsFalse(MethodMemberDescriptor.CheckMethodIsCompatible(toPointer, false));
			StringAssert.Contains("pointer", Assert.Throws<ArgumentException>(() => MethodMemberDescriptor.CheckMethodIsCompatible(toPointer, true)).Message);
		}

		[Test]
		public void Interop_Members_AnyTextBecomesAnIdentifier()
		{
			foreach (string[] pair in new[]
			{
				new[] { null, "_" }, new[] { "", "_" }, new[] { "_a1", "_a1" }, new[] { "name", "name" },
				new[] { "1st", "_1st" }, new[] { "a-b c", "a_b_c" }, new[] { "%", "__" },
			})
			{
				Assert.AreEqual(pair[1], DescriptorHelpers.ToValidSimpleIdentifier(pair[0]));
				Assert.IsTrue(DescriptorHelpers.IsValidSimpleIdentifier(pair[1]));
			}
		}

		public class EveryVisibility
		{
			public int A() { return 1; }
			protected int B() { return 1; }
			internal int C() { return 1; }
			protected internal int D() { return 1; }
			private int E() { return J; }
			public int F = 1;
			protected int G = 1;
			internal int H = 1;
			protected internal int I = 1;
			private int J = 1;
		}

		[Test]
		public void Interop_Members_DescriptorsNameTypesAndVisibilities()
		{
			// The visibility decides which members Hardwire writes code for; the short name is for hosts that list types.
			string all = "";

			foreach (string name in new[] { "A", "B", "C", "D", "E" })
				all += typeof(EveryVisibility).GetMethod(name, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public
					| System.Reflection.BindingFlags.NonPublic).GetClrVisibility() + " ";

			Assert.AreEqual("public protected internal protected-internal private ", all);

			all = "";

			foreach (string name in new[] { "F", "G", "H", "I", "J" })
				all += typeof(EveryVisibility).GetField(name, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public
					| System.Reflection.BindingFlags.NonPublic).GetClrVisibility() + " ";

			Assert.AreEqual("public protected internal protected-internal private ", all);

			var descriptor = new StandardUserDataDescriptor(typeof(EveryVisibility), InteropAccessMode.Reflection);
			Assert.AreEqual("EveryVisibility", descriptor.FriendlyName);
			Assert.AreEqual("Shown", new StandardUserDataDescriptor(typeof(EveryVisibility), InteropAccessMode.Reflection, "Shown").FriendlyName);
		}

		public class AnyOverload
		{
			public string Take(params object[] all) { return "many"; }
			public string Take(int n) { return "int"; }
			public int SomeNumber { get { return 3; } }
		}

		[Test]
		public void Interop_Members_OneFuzzyFlagAfterAnother()
		{
			// The spelling found under the flags of before is not one that the flags of now allow.
			using (new RegistrySnapshot(typeof(AnyOverload)))
			{
				UserData.RegisterType<AnyOverload>();
				Script s = new Script();
				s.Globals["obj"] = new AnyOverload();
				DynValue read = s.DoString("return function() return obj.someNumber end");
				WithFuzzyMatching(FuzzySymbolMatchingBehavior.UpperFirstLetter, () => Assert.AreEqual(3, s.Call(read).Number));
				WithFuzzyMatching(FuzzySymbolMatchingBehavior.Camelify, () => Assert.Throws<ScriptRuntimeException>(() => s.Call(read)));
				WithFuzzyMatching(FuzzySymbolMatchingBehavior.UpperFirstLetter, () => Assert.AreEqual(3, s.Call(read).Number));
			}
		}

		static object PrivateField(Type type, string name, object of)
		{
			return type.GetField(name, BindingFlags.NonPublic | BindingFlags.Instance).GetValue(of);
		}

		[Test]
		public void Interop_Members_WhatADescriptorRemembersIsBounded()
		{
			// A descriptor serves every script of the process and no memory limit counts it: scripts that ask for
			// ever new names, or call with ever new kinds of arguments, must not make it grow.
			using (new RegistrySnapshot(typeof(AnyOverload)))
			{
				UserData.RegisterType<AnyOverload>();
				IUserDataDescriptor descriptor = UserData.GetDescriptorForType<AnyOverload>(false);
				Script s = new Script();
				var target = new AnyOverload();
				s.Globals["obj"] = target;
				DynValue calls = s.DoString(@"
					local kinds = { 1, 1.5, 's', true, print }
					return function(n)
						for i = 0, n - 1 do
							local a, b, c, d, e, f = i % 5, math.floor(i / 5) % 5, math.floor(i / 25) % 5, math.floor(i / 125) % 5, math.floor(i / 625) % 5, math.floor(i / 3125) % 5
							obj:Take(kinds[a + 1], kinds[b + 1], kinds[c + 1], kinds[d + 1], kinds[e + 1], kinds[f + 1])
						end
					end");

				for (int i = 0; i < 5000; i++)
					descriptor.Index(s, target, DynValue.NewString("name" + i), true);

				s.Call(calls, 15625);

				// Counted, not measured: the heap of the process moved by up to 3 MB on macOS as NativeAOT code.
				object take = ((DispatchingUserDataDescriptor)descriptor).FindMember("Take");
				int names = ((ICollection)PrivateField(typeof(DispatchingUserDataDescriptor), "m_FuzzyNames", descriptor)).Count;
				int signatures = ((ICollection)PrivateField(typeof(OverloadedMethodMemberDescriptor), "m_Signatures", take)).Count;
				Assert.Greater(names, 0);
				Assert.LessOrEqual(names, 1024);
				Assert.Greater(signatures, 0);
				Assert.LessOrEqual(signatures, 8);
			}
		}
	}
}
