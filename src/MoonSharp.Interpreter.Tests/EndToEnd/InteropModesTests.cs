using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using MoonSharp.Generated;
using MoonSharp.Interpreter.Interop;
using NUnit.Framework;

[assembly: MoonSharp.Interpreter.MoonSharpUserDataTypes(
	typeof(MoonSharp.Interpreter.Tests.EndToEnd.InteropModesTests.IBag),
	typeof(MoonSharp.Interpreter.Tests.EndToEnd.InteropModesTests.GenericPair<int>),
	typeof(MoonSharp.Interpreter.Tests.EndToEnd.InteropModesTests.GenericPair<string>))]

namespace MoonSharp.Interpreter.Tests.EndToEnd
{
	/// <summary>
	/// Values, overloads, events and errors where Lua and C# meet. Unless a test says otherwise, it runs under
	/// each access mode and under generated descriptors, and the answer is the one C# gives.
	/// </summary>
	[TestFixture]
	public partial class InteropModesTests
	{
		public enum Fruit { Apple, Pear, Plum = 5 }
		public enum Tiny : byte { A = 1 }

		[MoonSharpUserData]
		public class Numbers
		{
			public Fruit? MaybeField;
			public Fruit? MaybeProperty { get; set; }

			public string One(Fruit f) { return f.ToString(); }
			public string Small(Tiny t) { return t.ToString(); }
			public string Maybe(Fruit? f) { return f.HasValue ? f.ToString() : "none"; }
			public string Many(params Fruit[] fs) { return string.Join("+", fs.Select(f => f.ToString()).ToArray()); }
			public string List(List<Fruit> fs) { return Many(fs.ToArray()); }
			public string Keys(Dictionary<Fruit, int> d) { return Many(d.Keys.ToArray()); }
			public string Buffer([Out] int[] b, int i) { return b[i].ToString(); }
			public string Letter(char? c) { return c.HasValue ? c.ToString() : "none"; }
			public string Ages(Dictionary<int, string> d) { return d.Count.ToString(); }
			public string Default(int a, [Optional] int b, Fruit? f = Fruit.Plum) { return a + f.ToString() + b; }
			public string NoFruit(int a, [Optional] int b, Fruit? f = null) { return a + f.ToString() + b; }
		}

		public class Animal { }
		public class Cat : Animal { }
		public class Dog : Animal { }

		[MoonSharpUserData]
		public class Overloads
		{
			public string Feed(Cat c) { return "cat"; }
			public string Feed(Dog d) { return "dog"; }
			public static string Pair(Overloads a, Overloads b) { return "static pair"; }
			public string Pair(Overloads a) { return "one"; }
			public static string Side(object o) { return "static"; }
			public string Side(Animal a) { return "instance"; }
			public string Fill(Script s) { return "script"; }
			public string Fill(int a) { return "int"; }
			public string Split(out int a, int b) { a = b; return "out"; }
			public string Split(int a, string b) { return "both"; }
		}

		public class Chest { }
		public class Crate { }

		[MoonSharpUserData]
		public class Tie
		{
			public string Open(Crate c) { return "crate"; }
			public string Open(Chest c) { return "chest"; }
		}

		[MoonSharpUserData]
		public class Sources
		{
			public Func<int> Several;
			public List<string> Log = new List<string>();

			public Sources()
			{
				Several = () => { Log.Add("first"); return 1; };
				Several += () => { Log.Add("second"); return 2; };
			}

			public IEnumerable<int> Iterate() { yield return 1; yield return 2; }
		}

		[MoonSharpUserData]
		public class Below : IComparable
		{
			// A sign is all that IComparable promises.
			public int CompareTo(object other) { return int.MinValue; }
		}

		[MoonSharpUserData]
		public class Shape
		{
			public int Tag = 1;
			public string Hidden = "base";
			public string Method() { return "base"; }
			public string Field = "base";
			public virtual int Size { get; set; }
			public virtual string Describe(int x) { return "base int"; }
			public virtual string this[int i] { get { return "base item"; } }
			public override string ToString() { return "shape"; }
		}

		[MoonSharpUserData]
		public class Box : Shape
		{
			public new string Tag = "derived";
			public new int Hidden { get { return 7; } }
			public new string Method = "field";
			public new string Field() { return "method"; }
			public override int Size { get { return base.Size + 100; } }
			public override string Describe(int x) { return "int"; }
			public string Describe(long x) { return "long"; }
			public override string this[int i] { get { return "item"; } }
			public string this[long i] { get { return "long item"; } }
			public override string ToString() { return "box"; }
			public string ToString(string format = "none") { return "box " + format; }
		}

		public class Safe
		{
			[MoonSharpHidden]
			public virtual int Secret { get { return 1; } }
			[MoonSharpHidden]
			public virtual int Spy() { return 1; }
			[MoonSharpVisible(true)]
			internal virtual int Shown { get { return 1; } }
			[MoonSharpHidden]
			public virtual int Opened { get { return 1; } }
			[MoonSharpHidden]
			public virtual int Open() { return 1; }
			[MoonSharpVisible(true)]
			protected int Sealed { get; private set; }
		}

		[MoonSharpUserData]
		public class Vault : Safe
		{
			public override int Secret { get { return 2; } }
			public override int Spy() { return 3; }
			internal override int Shown { get { return 4; } }
			[MoonSharpVisible(true)]
			public override int Opened { get { return 5; } }
			[MoonSharpVisible(true)]
			public override int Open() { return 6; }
		}

		public abstract class Container<T>
		{
			public virtual T Value { get; set; }
			public static string Kind(char c) { return "char"; }
			public string Which() { return "base"; }
		}

		[MoonSharpUserData]
		public class IntContainer : Container<int>
		{
			public override int Value { set { base.Value = value * 2; } }
			public static string Kind(int i) { return "int"; }
		}

		[MoonSharpUserData]
		public class StaticContainer : IntContainer
		{
			public static new string Which() { return "derived"; }
		}

		[MoonSharpUserData]
		public class LastContainer : StaticContainer { }

		public interface INamed
		{
			string Name { get; }
			string Hello();
			string Hello(int n);
			event Action Renamed;
		}

		public interface ICounted { int Count { get; } int Limit { get; } }
		public interface ISized { int Count { get; } string Limit(); int Size { get; set; } }

		public interface IBag : INamed, ICounted, ISized
		{
			new string Hello();
			string Own();
		}

		class Bag : IBag
		{
			public string Name { get { return "bag"; } }
			string INamed.Hello() { return "INamed"; }
			public string Hello() { return "IBag"; }
			public string Hello(int n) { return "n" + n; }
			public event Action Renamed { add { } remove { } }
			public int Count { get { return 1; } }
			int ICounted.Limit { get { return 1; } }
			string ISized.Limit() { return "limit"; }
			public int Size { get; set; }
			public string Own() { return "own"; }
		}

		// Only generated code can get these wrong: each one used to stop the build or the registration.
		[MoonSharpUserData]
		public class HardToGenerate
		{
			public int Count;

			[Obsolete("an error for C# code", true)]
			public int Old() { return 1; }
			[Obsolete("an error for C# code", true)]
			public int OldValue { get; set; }
			public dynamic Echo(dynamic x) { return x; }
			public dynamic Any { get; set; }
			[Conditional("NEVER_DEFINED")]
			public void OnlyWhenDefined() { Count++; }
			[MoonSharpVisible(true)]
			string Take(NotPublic n = null) { return "taken"; }
			class NotPublic { }
		}

		[MoonSharpUserData]
		public partial struct ObsoleteStruct
		{
			public int X;
			[Obsolete("an error for C# code", true)]
			public int Old() { return ++X; }
		}

		public partial struct GenericPair<T>
		{
			public class Inner { }
			public T First;
			public T Get() { return First; }
			public void Set(T value) { First = value; }
		}

		public class ByReference
		{
			int m_Value = 3;
			public ref int Value { get { return ref m_Value; } }
			public int Plain { get { return m_Value; } }
		}

		public ref struct Slice { public int Length; }

		public class SliceReader
		{
			public Slice First { get { return new Slice(); } }
			public Slice Read(int from) { return new Slice(); }
			public ref struct Reader { public Reader(int from) { } }
			public int Plain { get { return 3; } }
		}

		[MoonSharpUserData]
		public readonly struct InOperands
		{
			public readonly int X;
			public InOperands(int x) { X = x; }
			public static InOperands operator +(in InOperands a, in InOperands b) { return new InOperands(a.X + b.X); }
			public static InOperands operator -(in InOperands a) { return new InOperands(-a.X); }
			public static implicit operator int(in InOperands a) { return a.X; }
			public int Plus(in InOperands b) { return X + b.X; }
		}

		[MoonSharpUserData]
		public class TwinA
		{
			public static string operator +(TwinA a, TwinB b) { return "A"; }
			public static string operator -(TwinA a, TwinB b) { return "-"; }
			public static explicit operator TwinB(TwinA a) { return new TwinB(); }
		}

		[MoonSharpUserData]
		public class TwinB
		{
			public static string operator +(TwinA a, TwinB b) { return "B"; }
			public static explicit operator TwinB(TwinA a) { return new TwinB(); }
		}

		[MoonSharpUserData]
		public class Widened
		{
			public long Field;
			public long Property { get; set; }
			public string Long(long x) { return "long " + x; }
			public string Double(double x) { return "double " + x; }
			public string Enum(Fruit x) { return "enum " + x; }
			public string Nullable(long? x) { return "nullable " + x; }
			public string Array(long[] x) { return "array " + x[0]; }
			public string Short(short x) { return "short " + x; }
		}

		public class Signals
		{
			public event Action None;
			public event Action<string> One;
			public event Action<string, object> Two;
			int m_Adds, m_Removes;
			Action<string> m_Handlers;

			public event Action<string> FirstAddFails
			{
				add { if (m_Adds++ == 0) throw new InvalidOperationException("add"); m_Handlers += value; }
				remove { m_Handlers -= value; }
			}

			public event Action<string> FirstRemoveFails
			{
				add { m_Handlers += value; }
				remove { if (m_Removes++ == 0) throw new InvalidOperationException("remove"); m_Handlers -= value; }
			}

			public void Fire()
			{
				if (None != null) None();
				if (One != null) One("a");
				if (Two != null) Two("a", null);
				if (m_Handlers != null) m_Handlers("x");
			}
		}

		static readonly InteropAccessMode?[] Modes =
		{
			InteropAccessMode.Reflection, InteropAccessMode.LazyOptimized, InteropAccessMode.Preoptimized, null, // null: generated
		};

		static void Register(Type t, InteropAccessMode? mode)
		{
			if (mode.HasValue)
				UserData.RegisterType(t, mode.Value);
			else
				UserData.RegisterType(GeneratedUserData.CreateDescriptor(t));
		}

		/// <summary>Runs each line in each mode with a new "o" and "T" (its type), twice: the second call uses the caches.</summary>
		static void Check(Type type, Type[] others, params string[] codeAndExpected)
		{
			foreach (InteropAccessMode? mode in Modes)
			{
				using (new RegistrySnapshot(others.Concat(new[] { type }).ToArray()))
				{
					Register(type, mode);

					foreach (Type t in others)
						UserData.RegisterType(t);

					for (int i = 0; i < codeAndExpected.Length; i += 2)
					{
						Script s = new Script();
						s.Globals["o"] = UserData.Create(Activator.CreateInstance(type));
						s.Globals["o2"] = UserData.Create(Activator.CreateInstance(type));
						s.Globals["T"] = type;

						foreach (Type t in others)
							s.Globals[t.Name] = t;

						for (int k = 0; k < 2; k++)
							Assert.AreEqual(codeAndExpected[i + 1], Run(s, codeAndExpected[i]), (mode.HasValue ? mode.ToString() : "generated") + ": " + codeAndExpected[i]);
					}
				}
			}
		}

		static string Run(Script s, string code)
		{
			try
			{
				DynValue v = s.DoString("return " + code);
				return string.Join(" ", (v.Type == DataType.Tuple ? v.Tuple : new[] { v }).Select(x => x.ToPrintString()).ToArray());
			}
			catch (Exception ex)
			{
				return ex.GetType().Name;
			}
		}

		[Test]
		public void InteropModes_NumbersConvertToEnumsWhereverAnEnumGoes()
		{
			Check(typeof(Numbers), new[] { typeof(Fruit) },
				"o:One(5)", "Plum",
				"o:Maybe(5)", "Plum",
				"o:Maybe(Fruit.Pear), o:Maybe(nil)", "Pear none",
				"o:Many(1, Fruit.Apple, 5)", "Pear+Apple+Plum",
				"o:List({1, 5})", "Pear+Plum",
				"o:Keys({[5] = 1})", "Plum",
				"(function() o.MaybeField = 1 o.MaybeProperty = 5 return o.MaybeField, o.MaybeProperty end)()", "Pear Plum",
				// A number the enum cannot hold is a script error, which pcall catches.
				"o:Small(300)", "ScriptRuntimeException",
				"o:Many(1e30)", "ScriptRuntimeException",
				"(pcall(function() o.MaybeField = 1e30 end))", "false");

			Script script = new Script();
			Assert.AreEqual(Fruit.Plum, script.DoString("return 5").ToObject(typeof(Fruit)));
			Assert.AreEqual(Fruit.Plum, script.DoString("return function() return 5 end").Function.Call<Fruit?>());
		}

		[Test]
		public void InteropModes_ANullableCharTakesWhatACharTakes()
		{
			Check(typeof(Numbers), new Type[0], "o:Letter('x'), o:Letter(nil)", "x none", "o:Letter({})", "ScriptRuntimeException");
		}

		[Test]
		public void InteropModes_TwoTableKeysThatBecomeOneAreAScriptError()
		{
			Check(typeof(Numbers), new Type[0], "o:Ages({[1] = 'a', [2] = 'b'})", "2", "(pcall(function() return o:Ages({[1] = 'a', [1.2] = 'b'}) end))", "false");
		}

		[Test]
		public void InteropModes_OmittedArgumentsTakeTheDefaultOfCSharp()
		{
			Check(typeof(Numbers), new Type[0], "o:Default(1, 2, 0)", "1Apple2", "o:Default(1, nil, nil)", "10", "o:NoFruit(1)", "10");

			foreach (InteropAccessMode? mode in Modes)
			{
				using (new RegistrySnapshot(typeof(Numbers)))
				{
					Register(typeof(Numbers), mode);
					Script s = new Script();
					s.Globals["o"] = new Numbers();
					string one = "1Plum0", two = "1Plum2";
#if ENABLE_IL2CPP && !UNITY_6000_0_OR_NEWER
					// Reflection does not know the value there: an error, and not a random number.
					if (mode.HasValue)
						one = two = "ScriptRuntimeException";
#endif
					Assert.AreEqual(one, Run(s, "o:Default(1)"), mode.ToString());
					Assert.AreEqual(two, Run(s, "o:Default(1, 2)"), mode.ToString());
				}
			}
		}

		[Test]
		public void InteropModes_AnArrayWithAnOutAttributeIsAnArgument()
		{
			Check(typeof(Numbers), new Type[0], "o:Buffer({4, 5}, 1)", "5");
		}

		[Test]
		public void InteropModes_CachedOverloadsAreForTheSameKindOfCall()
		{
			// Cat and Dog share the descriptor of their registered base class.
			foreach (InteropAccessMode? mode in Modes)
			{
				using (new RegistrySnapshot(typeof(Overloads), typeof(Animal)))
				{
					Register(typeof(Overloads), mode);
					UserData.RegisterType<Animal>();
					Script s = new Script();
					s.Globals["o"] = new Overloads();
					s.Globals["b"] = new Overloads();
					s.Globals["T"] = typeof(Overloads);
					s.Globals["cat"] = new Cat();
					s.Globals["dog"] = new Dog();

					Assert.AreEqual("cat dog cat", Run(s, "o:Feed(cat), o:Feed(dog), o:Feed(cat)"));
					// Both calls have two userdata arguments, but the object before the colon is not one of them.
					Assert.AreEqual("one static pair one", Run(s, "o:Pair(b), T.Pair(o, b), o:Pair(b)"));
					// The same argument without an object, and with one.
					Assert.AreEqual("static instance static", Run(s, "T.Side(cat), o.Side(cat), T.Side(cat)"));
				}
			}
		}

		[Test]
		public void InteropModes_AnArgumentCountsAgainstTheParametersAScriptPasses()
		{
			UserData.RegisterExtensionType(typeof(InteropModesOverloadsExtensions));
			Check(typeof(Overloads), new Type[0], "o:Greet(), o:Greet(3)", "nobody n3", "o:Fill(3), o:Fill()", "int script", "o:Split(3), o:Split(3, 'x')", "out both");
		}

		[Test]
		public void InteropModes_GenericExtensionMethodsThatDoNotFitAreSkipped()
		{
			UserData.RegisterExtensionType(typeof(InteropModesGenericExtensions));

			using (new RegistrySnapshot(typeof(Overloads), typeof(List<int>), typeof(List<string>)))
			{
				UserData.RegisterType<Overloads>();
				UserData.RegisterType<List<int>>();
				UserData.RegisterType<List<string>>();
				Script s = new Script();
				s.Globals["o"] = new Overloads();
				s.Globals["ints"] = new List<int>();
				s.Globals["strings"] = new List<string>();

				// "cannot access field", as for any other name the type does not have.
				Assert.AreEqual("ScriptRuntimeException", Run(s, "o.OfArray"));
				Assert.AreEqual("ScriptRuntimeException", Run(s, "o.OfAny"));
				Assert.AreEqual("ScriptRuntimeException", Run(s, "strings.OfStructs"));
				Assert.AreEqual("ScriptRuntimeException", Run(s, "ints.OfClasses"));
				Assert.AreEqual("ScriptRuntimeException", Run(s, "strings.OfNew"));
				Assert.AreEqual("ScriptRuntimeException", Run(s, "ints.OfTies"));
				Assert.AreEqual("structs", new List<int>().OfStructs()); // so that IL2CPP has the code
				Assert.AreEqual("structs", Run(s, "ints:OfStructs()"));
				Assert.AreEqual("classes", Run(s, "strings:OfClasses()"));
			}
		}

		[Test]
		public void InteropModes_EqualOverloadsAreChosenTheSameWayInEveryCulture()
		{
			CultureInfo before = Thread.CurrentThread.CurrentCulture;

			try
			{
				// Czech sorts "ch" after "h", so Chest comes after Crate.
				Thread.CurrentThread.CurrentCulture = new CultureInfo("cs-CZ");
				Check(typeof(Tie), new Type[0], "o:Open(nil)", "chest");
			}
			finally
			{
				Thread.CurrentThread.CurrentCulture = before;
			}
		}

		[Test]
		public void InteropModes_ScriptsOnSeveralThreadsShareADescriptor()
		{
			const int THREADS = 4;
			UserData.RegisterExtensionType(typeof(InteropModesOverloadsExtensions));
			var failures = new List<string>();

			using (new RegistrySnapshot(typeof(Overloads), typeof(Animal)))
			{
				var scripts = new Script[THREADS];
				var functions = new DynValue[THREADS];

				for (int i = 0; i < THREADS; i++)
				{
					scripts[i] = new Script();
					functions[i] = scripts[i].DoString(@"return function(o, b, T, cat, dog)
						for i = 1, 10 do
							local r = o:Feed(cat) .. o:Feed(dog) .. o:Pair(b) .. T.Pair(o, b) .. o:Greet(i)
							if r ~= 'catdogonestatic pairn' .. i then return r end
						end
						return 'ok'
					end");
				}

				for (int round = 0; round < 150 && failures.Count == 0; round++)
				{
					// The first calls after a registration sort the overloads and find the extension method.
					UserData.UnregisterType<Overloads>();
					UserData.RegisterType<Overloads>();
					UserData.RegisterType<Animal>();
					int waiting = THREADS;

					Thread[] threads = Enumerable.Range(0, THREADS).Select(i => new Thread(() =>
					{
						object[] args = { new Overloads(), new Overloads(), typeof(Overloads), new Cat(), new Dog() };
						string result;
						Interlocked.Decrement(ref waiting);
						while (Volatile.Read(ref waiting) > 0) { }

						try { result = scripts[i].Call(functions[i], args).String; }
						catch (Exception ex) { result = ex.GetType().Name + ": " + ex.Message; }

						if (result != "ok")
							lock (failures) failures.Add(result);
					})).ToArray();

					foreach (Thread t in threads) t.Start();
					foreach (Thread t in threads) t.Join();
				}
			}

			Assert.AreEqual("", string.Join("\n", failures.ToArray()));
		}

		[Test]
		public void InteropModes_ADelegateWithSeveralTargetsCallsThemAll()
		{
			Check(typeof(Sources), new[] { typeof(List<string>) }, "(function() o.Log:Clear() local r = o.Several() return r, o.Log.Count, o.Log[0], o.Log[1] end)()", "2 2 first second");
		}

		[Test]
		public void InteropModes_AnIteratorMethodEndsOnce()
		{
			Check(typeof(Sources), new Type[0], "(function() local n, it = 0, o:Iterate() for x in it do n = n + x end for x in it do n = n + x end return n end)()", "3");
		}

		[Test]
		public void InteropModes_ComparisonsUseOnlyTheSignOfCompareTo()
		{
			// The object is below 5 whichever side it is on.
			Check(typeof(Below), new Type[0], "o < 5, 5 > o, 5 < o, o >= 5", "true true false false");
		}

		[Test]
		public void InteropModes_DerivedMembersAreTheOnesCSharpCodeSees()
		{
			Check(typeof(Box), new Type[0],
				"o.Tag, o.Hidden, o.Method, o:Field()", "derived 7 field method");
		}

		[Test]
		public void InteropModes_TheOverloadMoonSharpChoosesIsTheOneThatRuns()
		{
			Check(typeof(Box), new Type[0],
				// F(int) overridden next to F(long): C# itself would call F(long).
				"o:Describe(1)", "int",
				"o[1]", "item",
				"tostring(o), o:ToString('f')", "box box f");
		}

		[Test]
		public void InteropModes_AnOverrideOfOneAccessorKeepsTheOther()
		{
			Check(typeof(Box), new Type[0], "(function() o.Size = 5 return o.Size end)()", "105");
		}

		[Test]
		public void InteropModes_AnOverrideOfTheSetterAloneCanBeRegistered()
		{
			Check(typeof(IntContainer), new Type[0], "(function() o.Value = 4 return o.Value end)()", "8");
		}

		[Test]
		public void InteropModes_AStaticMethodHidesOnlyTheSameParameters()
		{
			Check(typeof(IntContainer), new Type[0], "T.Kind('s'), T.Kind(1)", "char int");
			// Of the same parameters, the most derived method.
			Check(typeof(LastContainer), new Type[0], "o.Which()", "derived");
		}

		[Test]
		public void InteropModes_HiddenAndVisibleAttributesAreInherited()
		{
			Check(typeof(Vault), new Type[0],
				// Only Safe itself can set it.
				"o.Sealed", "0", "(pcall(function() o.Sealed = 1 end))", "false",
				"o.Secret", "ScriptRuntimeException", "o:Spy()", "ScriptRuntimeException", "o.Shown", "4", "o.Opened, o:Open()", "5 6");
		}

		// The property of a derived class as IL2CPP shows it: with the private setter of the base class.
		private class Il2CppProperty : PropertyInfo
		{
			const BindingFlags MEMBER = BindingFlags.Instance | BindingFlags.NonPublic;
			readonly PropertyInfo m_Property = typeof(Vault).GetProperty("Sealed", MEMBER);

			public override MethodInfo GetSetMethod(bool nonPublic) { return typeof(Safe).GetProperty("Sealed", MEMBER).GetSetMethod(nonPublic); }
			public override MethodInfo GetGetMethod(bool nonPublic) { return m_Property.GetGetMethod(nonPublic); }
			public override Type ReflectedType { get { return m_Property.ReflectedType; } }
			public override Type DeclaringType { get { return m_Property.DeclaringType; } }
			public override Type PropertyType { get { return m_Property.PropertyType; } }
			public override string Name { get { return m_Property.Name; } }
			public override PropertyAttributes Attributes { get { return m_Property.Attributes; } }
			public override bool CanRead { get { return true; } }
			public override bool CanWrite { get { return true; } }
			public override MethodInfo[] GetAccessors(bool nonPublic) { return m_Property.GetAccessors(nonPublic); }
			public override ParameterInfo[] GetIndexParameters() { return m_Property.GetIndexParameters(); }
			public override object GetValue(object obj, BindingFlags flags, Binder binder, object[] index, CultureInfo culture) { throw new NotSupportedException(); }
			public override void SetValue(object obj, object value, BindingFlags flags, Binder binder, object[] index, CultureInfo culture) { throw new NotSupportedException(); }
			public override object[] GetCustomAttributes(bool inherit) { return m_Property.GetCustomAttributes(inherit); }
			public override IList<CustomAttributeData> GetCustomAttributesData() { return m_Property.GetCustomAttributesData(); } // NativeAOT asks for these
			public override object[] GetCustomAttributes(Type type, bool inherit) { return m_Property.GetCustomAttributes(type, inherit); }
			public override bool IsDefined(Type type, bool inherit) { return m_Property.IsDefined(type, inherit); }
		}

		[Test]
		public void InteropModes_ThePrivateSetterOfABaseClassIsOutOfReachOnIl2Cpp()
		{
			PropertyMemberDescriptor descriptor = PropertyMemberDescriptor.TryCreateIfVisible(new Il2CppProperty(), InteropAccessMode.Reflection);

			Assert.IsTrue(descriptor.CanRead);
			Assert.IsFalse(descriptor.CanWrite);
		}

		[Test]
		public void InteropModes_AnInterfaceHasTheMembersOfTheInterfacesItExtends()
		{
			foreach (InteropAccessMode? mode in Modes)
			{
				using (new RegistrySnapshot(typeof(IBag)))
				{
					Register(typeof(IBag), mode);
					Script s = new Script();
					s.Globals["o"] = new Bag();

					Assert.AreEqual("bag n2 own 7", Run(s, "o.Name, o:Hello(2), o:Own(), (function() o.Size = 7 return o.Size end)()"), mode.ToString());
					Assert.AreEqual("IBag", Run(s, "o:Hello()"), mode.ToString());
					Assert.AreEqual("userdata", Run(s, "type(o.Renamed)"), mode.ToString());
					// Two interfaces have them, and neither extends the other: an error in C# as well.
					Assert.AreEqual("ScriptRuntimeException", Run(s, "o.Count"), mode.ToString());
					Assert.AreEqual("ScriptRuntimeException", Run(s, "o.Limit"), mode.ToString());
				}
			}
		}

		[Test]
		public void InteropModes_AListThatContainsItselfIsAScriptError()
		{
			// As a registered type a list stays an object.
			using (new RegistrySnapshot(RegistrySnapshot.UserTypes()))
			{
				var list = new List<object> { 1 };
				list.Add(new Dictionary<string, object> { { "list", list } });
				Script s = new Script();

				StringAssert.Contains("200 levels", Assert.Throws<ScriptRuntimeException>(() => DynValue.FromObject(s, list)).Message);

				// Nesting is counted per conversion, and as deep as the limit allows.
				object nested = 1;
				for (int i = 0; i < 200; i++)
					nested = new List<object> { nested };

				for (int i = 0; i < 2; i++)
					Assert.AreEqual(DataType.Table, DynValue.FromObject(s, nested).Type);
			}
		}

		[Test]
		public void InteropModes_MembersThatAreHardToGenerateWork()
		{
			Check(typeof(HardToGenerate), new Type[0],
				"o:Old(), (function() o.OldValue = 4 return o.OldValue end)()", "1 4",
				"o:Echo(1), o:Echo('s'), (function() o.Any = true return o.Any end)()", "1 s true",
				"(function() o.Count = 0 o:OnlyWhenDefined() return o.Count end)()", "1",
				"o:Take()", "taken");
			Check(typeof(ObsoleteStruct), new Type[0], "(function() o.X = 1 return o:Old(), o.X end)()", "2 2");
			Check(typeof(GenericPair<int>), new Type[0], "(function() o:Set(3) return o:Get(), o.First end)()", "3 3");
			Check(typeof(GenericPair<string>), new Type[0], "(function() o.First = 'x' return o:Get(), o.First end)()", "x x");
			// Reflection sees the open type GenericPair<>.Inner, which cannot be registered.
			Check(typeof(GenericPair<int>), new Type[0], "T.Inner", "ScriptRuntimeException");
		}

		[Test]
		public void InteropModes_AReferenceReturningPropertyDoesNotStopItsType()
		{
			foreach (InteropAccessMode mode in new[] { InteropAccessMode.Reflection, InteropAccessMode.LazyOptimized, InteropAccessMode.Preoptimized })
			{
				using (new RegistrySnapshot(typeof(ByReference)))
				{
					UserData.RegisterType<ByReference>(mode);
					Script s = new Script();
					s.Globals["o"] = new ByReference();
					Assert.AreEqual("3", Run(s, "o.Plain"), mode.ToString());
					// Mono's reflection cannot call it.
					string value = Run(s, "o.Value");
					Assert.IsTrue(value == "3" || value == "NotSupportedException", mode + ": " + value);
				}
			}
		}

		[Test]
		public void InteropModes_AMemberThatReturnsARefStructDoesNotStopItsType()
		{
			foreach (InteropAccessMode mode in new[] { InteropAccessMode.Reflection, InteropAccessMode.LazyOptimized, InteropAccessMode.Preoptimized })
			{
				using (new RegistrySnapshot(typeof(SliceReader)))
				{
					UserData.RegisterType<SliceReader>(mode);
					Script s = new Script();
					s.Globals["o"] = new SliceReader();
					Assert.AreEqual("3", Run(s, "o.Plain"), mode.ToString());

					// A ref struct cannot become an object. The compiled call was an InvalidProgramException.
					foreach (string code in new[] { "o.First", "o:Read(1)" })
						Assert.AreNotEqual("InvalidProgramException", Run(s, code), mode + ": " + code);
				}
			}
		}

		[Test]
		public void InteropModes_AMemberThatCannotBeCompiledDoesNotStopItsType()
		{
			// A property that is a pointer, and on Mono Concat(object, object, object, object, __arglist).
			foreach (Type t in new[] { typeof(System.IO.UnmanagedMemoryStream), typeof(string) })
				foreach (InteropAccessMode mode in new[] { InteropAccessMode.Reflection, InteropAccessMode.LazyOptimized, InteropAccessMode.Preoptimized })
					using (new RegistrySnapshot(t))
						Assert.IsNotNull(UserData.RegisterType(t, mode), t + " " + mode);
		}

		[Test]
		public void InteropModes_OperatorsWithInParameters()
		{
			// The generated code did not compile.
			Check(typeof(InOperands), new Type[0],
				"(T.__new(2) + T.__new(3)).X", "5",
				"(-T.__new(2)).X", "-2",
				"(T.__toInt32(T.__new(4)))", "4");
		}

		public class Named { public string Name(int n) { return "n" + n; } }

		[Test]
		public void InteropModes_AnExtensionMethodDoesNotChangeTheErrorOfAStaticCall()
		{
			UserData.RegisterType<Named>();
			UserData.RegisterExtensionType(typeof(InteropModesNamedExtensions));
			Script s = new Script();
			s.Globals["o"] = new Named();
			s.Globals["T"] = typeof(Named);

			// The first call of the method on an object looks for its extension methods.
			for (int i = 0; i < 2; i++)
			{
				var ex = Assert.Throws<ScriptRuntimeException>(() => s.DoString("return T.Name(1)"));
				Assert.AreEqual("attempt to access instance member Name from a static userdata", ex.Message);
				Assert.AreEqual("n1 ext", Run(s, "o:Name(1), o:Name('x')"));
			}
		}

		[Test]
		public void InteropModes_OperatorDeclaredByBothOperandTypes()
		{
			// The generated code did not compile.
			Check(typeof(TwinA), new[] { typeof(TwinB) },
				"T.__new() + TwinB.__new()", "A",
				"T.__new() - TwinB.__new()", "-");
		}

		[Test]
		public void InteropModes_AConverterMayGiveATypeThatWidens()
		{
			// Reflection widens the int, or char, or base type of the enum; compiled and generated code cast it.
			CustomConvertersCollection converters = Script.GlobalOptions.CustomConverters;

			try
			{
				converters.SetScriptToClrCustomConversion(DataType.Number, typeof(long), v => (int)v.Number + 1);
				converters.SetScriptToClrCustomConversion(DataType.Number, typeof(double), v => 'b');
				converters.SetScriptToClrCustomConversion(DataType.Number, typeof(Fruit), v => (byte)v.Number);
				converters.SetScriptToClrCustomConversion(DataType.Number, typeof(long?), v => (int)v.Number + 2);
				converters.SetScriptToClrCustomConversion(DataType.Number, typeof(short), v => (short)v.Number);

				Check(typeof(Widened), new[] { typeof(Fruit) },
					"o:Long(1)", "long 2",
					"o:Double(1)", "double 98",
					"o:Enum(5)", "enum Plum",
					"o:Array({1})", "array 2",
					"o:Short(1)", "short 1",
					"(function() o.Field = 1 o.Property = 2 return o.Field, o.Property end)()", "2 3");

				// Reflection itself refuses an int for a long?; it gets a long now.
				Check(typeof(Widened), new Type[0], "o:Nullable(1)", "nullable 3");
			}
			finally
			{
				foreach (Type t in new[] { typeof(long), typeof(double), typeof(Fruit), typeof(long?), typeof(short) })
					converters.SetScriptToClrCustomConversion(DataType.Number, t, null);
			}
		}

		static Script SignalsScript(Signals signals)
		{
			Script s = new Script();
			s.Globals["o"] = signals;
			s.DoString("log = '' function h(...) log = log .. select('#', ...) end");
			return s;
		}

		[Test]
		public void InteropModes_AnEventPassesItsOwnArguments()
		{
			using (new RegistrySnapshot(typeof(Signals)))
			{
				UserData.RegisterType<Signals>();
				Signals signals = new Signals();
				Script s = SignalsScript(signals);
				s.DoString("o.None.add(h) o.One.add(h) o.Two.add(h)");
				signals.Fire();
				Assert.AreEqual("012", s.Globals.Get("log").String);
			}
		}

		[Test]
		public void InteropModes_AnEventAccessorThatThrowsReachesTheHostAndLeavesNoTrace()
		{
			using (new RegistrySnapshot(typeof(Signals)))
			{
				UserData.RegisterType<Signals>();
				Signals signals = new Signals();
				Script s = SignalsScript(signals);

				// The exception itself, as methods and properties give it, not a TargetInvocationException.
				Assert.AreEqual("InvalidOperationException", Run(s, "o.FirstAddFails.add(h)"));
				s.DoString("o.FirstAddFails.add(h)");
				signals.Fire();
				Assert.AreEqual("1", s.Globals.Get("log").String, "the handler of the failed add must not run too");

				signals = new Signals();
				s = SignalsScript(signals);
				s.DoString("o.FirstRemoveFails.add(h)");
				Assert.AreEqual("InvalidOperationException", Run(s, "o.FirstRemoveFails.remove(h)"));
				s.DoString("o.FirstRemoveFails.add(h)");
				signals.Fire();
				Assert.AreEqual("11", s.Globals.Get("log").String, "the remove failed, so the event has the first one too");
			}
		}

		[Test]
		public void InteropModes_AConverterSetToNullIsRemoved()
		{
			var converters = Script.GlobalOptions.CustomConverters;

			try
			{
				converters.SetClrToScriptCustomConversion<Version>((s, v) => DynValue.NewString("converted"));
				Assert.AreEqual("converted", DynValue.FromObject(new Script(), new Version(1, 2)).String);
				converters.SetClrToScriptCustomConversion<Version>((Func<Script, Version, DynValue>)null);
				Assert.IsNull(converters.GetClrToScriptCustomConversion(typeof(Version)));
			}
			finally
			{
				converters.Clear();
			}
		}

		[Test]
		public void InteropModes_ATypedDelegateTakesTheFirstResult()
		{
			Closure f = new Script().DoString("return function(a) return a, 'second' end").Function;
			Assert.AreEqual(3, f.GetDelegate<int>()(3));
			Assert.AreEqual(DataType.Tuple, f.GetDelegate<DynValue>()(3).Type);
			Assert.AreEqual(2, ((DynValue[])f.GetDelegate<object>()(3)).Length);
		}
	}

	public static class InteropModesOverloadsExtensions
	{
		public static string Greet(this InteropModesTests.Overloads o) { return "nobody"; }
		public static string Greet(this InteropModesTests.Overloads o, int n) { return "n" + n; }
	}

	public static class InteropModesNamedExtensions
	{
		public static string Name(this InteropModesTests.Named o, string s) { return "ext"; }
	}

	public static class InteropModesGenericExtensions
	{
		public static string OfArray<T>(this T[] a) { return "array"; }
		public static string OfAny<T, U>(this InteropModesTests.Overloads o, U u) { return "any"; }
		public static string OfStructs<T>(this List<T> l) where T : struct { return "structs"; }
		public static string OfClasses<T>(this List<T> l) where T : class { return "classes"; }
		public static string OfNew<T>(this List<T> l) where T : new() { return "new"; }
		public static string OfTies<T>(this List<T> l) where T : InteropModesTests.Tie { return "ties"; }
	}
}
