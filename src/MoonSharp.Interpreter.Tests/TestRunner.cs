using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using MoonSharp.Interpreter.Compatibility;
using NUnit.Framework;

namespace MoonSharp.Interpreter.Tests
{
	public enum TestResultType
	{
		Message,
		Ok,
		Fail,
		Skipped
	}

	public class TestResult
	{
		public string FixtureName;
		public string TestName;
		public string Message;
		public Exception Exception;
		public TestResultType Type;
	}

	internal class SkipThisTestException : Exception { }

	/// <summary>
	/// On a class with tests that is no fixture of the suite: a sample that one test hands to a runner of its own.
	/// </summary>
	[AttributeUsage(AttributeTargets.Class)]
	internal sealed class NotInTheSuiteAttribute : Attribute { }

	/// <summary>
	/// On a test, or on a fixture for all its tests: written for Lua 5.2. It runs with
	/// <see cref="LuaVersion.Lua52"/> as the default of <see cref="Script.DefaultOptions"/>, whatever the default
	/// of the library is. A test without it runs with the library's default and says so where it needs another version.
	/// </summary>
	[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
	public sealed class Lua52Attribute : Attribute { }

	/// <summary>
	/// On a test, or on a fixture for all its tests: holds in every version of the language, and what it checks
	/// (a count of instructions or of bytes, a limit) has to hold in each. It runs once with Lua 5.2 and once
	/// with Lua 5.5 as the default.
	/// </summary>
	[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
	public sealed class EveryLuaVersionAttribute : Attribute { }

	public class TestRunner
	{
		Action<TestResult> loggerAction;
		public int Ok = 0;
		public int Fail = 0;
		public int Total = 0;
		public int Skipped = 0;

		public static bool IsRunning { get; private set; }

		public TestRunner(Action<TestResult> loggerAction)
		{
			IsRunning = true;

			this.loggerAction = loggerAction;

			// LazyOptimized compiles a member at its first use, so that the tests of that mode run what it compiles. By name, since
			// it is not public; NativeAOT does not keep the name and compiles nothing.
			SetUsesBeforeCompiling(1);

			Console_WriteLine("MoonSharp Test Suite Runner - {0} [{1}]", Script.VERSION, Script.GlobalOptions.Platform.GetPlatformName());
			Console_WriteLine("http://www.moonsharp.org");
			Console_WriteLine("");
		}

		/// <summary>
		/// How often reflection serves a member before LazyOptimized compiles it. Returns what it was, 0 where it cannot be set.
		/// </summary>
		internal static int SetUsesBeforeCompiling(int uses)
		{
			var field = typeof(Script).Assembly.GetType("MoonSharp.Interpreter.Interop.Converters.CompiledAccess")
				?.GetField("UsesBefore", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);

			if (field == null)
				return 0;

			int before = (int)field.GetValue(null);
			field.SetValue(null, uses);
			return before;
		}

		public void Test(string whichTest = null, string[] testsToSkip = null)
		{
			foreach (TestResult tr in IterateOnTests(whichTest, testsToSkip))
				loggerAction(tr);
		}


		/// <param name="types">The fixtures to run. Without them, every fixture of <paramref name="assemblies"/>
		/// runs, and a test in a class that is no fixture is reported as a failure.</param>
		/// <param name="assemblies">Where to look for fixtures; the assembly of the tests when null.</param>
		public IEnumerable<TestResult> IterateOnTests(string whichTest = null, string[] testsToSkip = null, Type[] types = null, Assembly[] assemblies = null)
		{
			HashSet<string> skipList = new HashSet<string>();

			if (testsToSkip != null)
				skipList.UnionWith(testsToSkip);

			// A run of the whole assembly also looks at the classes that are no fixtures: a test in one of
			// them would never run, and nothing would say so.
			Type[] others = new Type[0];

			if (types == null)
			{
				assemblies = assemblies ?? new[] { Framework.Do.GetAssembly(typeof(TestRunner)) };
				Type[] all = assemblies.SelectMany(a => Framework.Do.GetAssemblyTypes(a)).ToArray();
				types = all.Where(t => Framework.Do.GetCustomAttributes(t, typeof(TestFixtureAttribute), true).Any()).ToArray();
				// not the base class of a fixture, whose tests run in the fixture
				others = all.Except(types).Where(t => !types.Any(fixture => fixture.IsSubclassOf(t))
					&& !Framework.Do.GetCustomAttributes(t, typeof(NotInTheSuiteAttribute), false).Any()).ToArray();
			}

#if UNITY_EDITOR_OSX
            File.WriteAllLines(Path.GetTempPath() + Path.DirectorySeparatorChar + "types.cs", types.Select(t => t.FullName).ToArray());
#endif

			Console_WriteLine("Found {0} test types.", types.Length);

			foreach (Type t in others)
			{
				foreach (MethodInfo mi in Framework.Do.GetMethods(t))
				{
					if (mi.DeclaringType == t && NUnitAttributes(mi.GetCustomAttributes(true)).Length > 0 && whichTest == null)
						yield return Count(Refused(t, mi.Name, "its class has no [TestFixture], so it never ran"));
				}
			}

			foreach (Type t in types)
			{
				string fixtureProblem = UnknownAttribute(Framework.Do.GetCustomAttributes(t, true), typeof(TestFixtureAttribute));

				if (fixtureProblem != null && whichTest == null)
					yield return Count(Refused(t, t.Name, fixtureProblem));

				foreach (MethodInfo mi in Framework.Do.GetMethods(t))
				{
					object[] attributes = mi.GetCustomAttributes(true);

					if (NUnitAttributes(attributes).Length == 0)
						continue;

					if (whichTest != null && mi.Name != whichTest)
						continue;

					if (skipList.Contains(mi.Name))
					{
						++Skipped;
						TestResult trs = new TestResult()
						{
							FixtureName = t.Name,
							TestName = mi.Name,
							Message = "skipped (skip-list)",
							Type = TestResultType.Skipped
						};
						yield return trs;
						continue;
					}

					string problem = Problem(mi, attributes);

					if (problem != null)
					{
						yield return Count(Refused(t, mi.Name, problem));
						continue;
					}

					// One run for [Test], one for each [TestCase].
					TestCaseAttribute[] cases = attributes.OfType<TestCaseAttribute>().ToArray();

					for (int i = 0; i < Math.Max(cases.Length, 1); i++)
					{
						TestResult tr = RunTest(t, mi, cases.Length > 0 ? cases[i] : null);
						tr.FixtureName = t.Name;
						yield return Count(tr);
					}
				}
			}

			Console_WriteLine("");
			Console_WriteLine("OK : {0}/{2}, Failed {1}/{2}, Skipped {3}/{2}", Ok, Fail, Total, Skipped);
		}

		private void Console_WriteLine(string message, params object[] args)
		{
			loggerAction(new TestResult()
			{
				Type = TestResultType.Message,
				Message = string.Format(message, args)
			});
		}

		private TestResult Count(TestResult tr)
		{
			if (tr.Type == TestResultType.Fail)
				++Fail;
			else if (tr.Type == TestResultType.Ok)
				++Ok;
			else
				++Skipped;

			++Total;
			return tr;
		}

		private static TestResult Refused(Type t, string name, string problem)
		{
			return new TestResult()
			{
				FixtureName = t.Name,
				TestName = name,
				Message = "not run: " + problem,
				Type = TestResultType.Fail
			};
		}

		private static object[] NUnitAttributes(object[] attributes)
		{
			return attributes.Where(a => a.GetType().Namespace == typeof(TestAttribute).Namespace).ToArray();
		}

		// What this runner does for a test, it does by [TestFixture], [Test], [TestCase], [Ignore] and
		// [ExpectedException]. NUnit acts on many more ([SetUp], [TestCaseSource], [Explicit], [Category],
		// [Values] on a parameter, Ignore = "..." on a case). A test that carries one of those would run here
		// in another way than its author meant, or not at all, and nothing would say so: it is a failure.
		private static string UnknownAttribute(object[] attributes, params Type[] known)
		{
			foreach (object attribute in NUnitAttributes(attributes))
			{
				Type type = attribute.GetType();

				if (!known.Contains(type))
					return "the runner does not know [" + type.Name.Replace("Attribute", "") + "]";

				foreach (PropertyInfo property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
				{
					if (s_HarmlessSettings.Contains(property.Name) || property.GetIndexParameters().Length > 0
						|| (attribute is TestCaseAttribute && s_CaseSettings.Contains(property.Name)))
						continue;

					object value = property.GetValue(attribute, null);
					bool isSet = property.Name == "RunState" ? value.ToString() != "Runnable"
						: value is string ? ((string)value).Length > 0
						: value is Array ? ((Array)value).Length > 0
						: value is ValueType ? !value.Equals(Activator.CreateInstance(value.GetType()))
						: value != null;

					if (isSet)
						return "the runner does not know " + property.Name + " of [" + type.Name.Replace("Attribute", "") + "]";
				}
			}

			return null;
		}

		// Settings of a [TestCase] that the runner acts on, and those of any attribute that change nothing in a run.
		static readonly string[] s_CaseSettings = { "Arguments", "ExpectedResult", "HasExpectedResult", "TestName" };
		static readonly string[] s_HarmlessSettings = { "ExpectedException", "Description", "Author", "TypeId", "Properties" };

		private static string Problem(MethodInfo mi, object[] attributes)
		{
			string unknown = UnknownAttribute(attributes, typeof(TestAttribute), typeof(TestCaseAttribute), typeof(IgnoreAttribute), typeof(ExpectedExceptionAttribute));

			if (unknown != null)
				return unknown;

			foreach (ParameterInfo parameter in mi.GetParameters())
			{
				object[] onParameter = NUnitAttributes(parameter.GetCustomAttributes(true));

				if (onParameter.Length > 0)
					return "the runner does not know [" + onParameter[0].GetType().Name.Replace("Attribute", "") + "] on a parameter";
			}

			TestCaseAttribute[] cases = attributes.OfType<TestCaseAttribute>().ToArray();

			if (cases.Length == 0 && !attributes.OfType<TestAttribute>().Any())
				return "it has no [Test]";

			if (cases.Length == 0 && mi.GetParameters().Length > 0)
				return "it takes arguments and has no [TestCase]";

			if (cases.Length > 0 && attributes.OfType<ExpectedExceptionAttribute>().Any())
				return "[ExpectedException] with [TestCase] is not supported";

			if (mi.ReturnType != typeof(void) && !(cases.Length > 0 && cases.All(c => c.HasExpectedResult)))
				return "it returns a value that nothing checks";

			return null;
		}

		private static string CaseName(MethodInfo mi, TestCaseAttribute testCase)
		{
			if (!string.IsNullOrEmpty(testCase.TestName))
				return testCase.TestName;

			return mi.Name + "(" + string.Join(", ", testCase.Arguments.Select(a => a == null ? "null"
				: a is string ? "\"" + a + "\""
				: Convert.ToString(a, System.Globalization.CultureInfo.InvariantCulture)).ToArray()) + ")";
		}

		// As NUnit: an argument of another type than the parameter is converted (an int for a double).
		private static object[] CaseArguments(MethodInfo mi, TestCaseAttribute testCase)
		{
			ParameterInfo[] parameters = mi.GetParameters();
			object[] arguments = (object[])testCase.Arguments.Clone();

			for (int i = 0; i < arguments.Length && i < parameters.Length; i++)
			{
				Type type = Nullable.GetUnderlyingType(parameters[i].ParameterType) ?? parameters[i].ParameterType;

				if (arguments[i] is IConvertible && !Framework.Do.IsInstanceOfType(type, arguments[i]) && !Framework.Do.IsEnum(type))
					arguments[i] = Convert.ChangeType(arguments[i], type, System.Globalization.CultureInfo.InvariantCulture);
			}

			return arguments;
		}

		private static TestResult RunTest(Type t, MethodInfo mi, TestCaseAttribute testCase)
		{
			string name = testCase == null ? mi.Name : CaseName(mi, testCase);

			if (mi.GetCustomAttributes(typeof(IgnoreAttribute), true).Any())
			{
				return new TestResult()
				{
					TestName = name,
					Message = "skipped",
					Type = TestResultType.Skipped
				};
			}

			ExpectedExceptionAttribute expectedEx = mi.GetCustomAttributes(typeof(ExpectedExceptionAttribute), true)
				.OfType<ExpectedExceptionAttribute>()
				.FirstOrDefault();


			Exception ex;
			// MOONSHARP_TEST_LUA=5.2 runs the tests that name no version as Lua 5.2 too: the suite as it ran
			// while that was the default.
			if (Environment.GetEnvironmentVariable("MOONSHARP_TEST_LUA") == "5.2")
				Script.DefaultOptions.LanguageVersion = LuaVersion.Lua52;

			LuaVersion libraryDefault = Script.DefaultOptions.LanguageVersion;
			// What the test says counts before what its fixture says.
			bool lua52 = mi.GetCustomAttributes(typeof(Lua52Attribute), true).Any();
			bool everyVersion = !lua52 && mi.GetCustomAttributes(typeof(EveryLuaVersionAttribute), true).Any();

			if (!lua52 && !everyVersion)
			{
				lua52 = Framework.Do.GetCustomAttributes(t, typeof(Lua52Attribute), true).Any();
				everyVersion = !lua52 && Framework.Do.GetCustomAttributes(t, typeof(EveryLuaVersionAttribute), true).Any();
			}
			string during = "";

			try
			{
				if (everyVersion || lua52)
					Script.DefaultOptions.LanguageVersion = LuaVersion.Lua52;

				if (everyVersion)
					during = "as Lua 5.2: ";

#if NETSTANDARD2_0 && !(EMBEDTEST || UNITY_5_3_OR_NEWER || UNITY_EDITOR || UNITY_STANDALONE)
				// Without a context of its own a test's message also has every failure of the tests before it (since NUnit 3.6).
				using (new NUnit.Framework.Internal.TestExecutionContext.IsolatedContext())
#endif
				{
					object o = Activator.CreateInstance(t);
					object returned = mi.Invoke(o, testCase == null ? new object[0] : CaseArguments(mi, testCase));

					if (everyVersion)
					{
						during = "as Lua 5.5: ";
						Script.DefaultOptions.LanguageVersion = LuaVersion.Lua55;
						returned = mi.Invoke(Activator.CreateInstance(t), testCase == null ? new object[0] : CaseArguments(mi, testCase));
					}

					if (testCase != null && testCase.HasExpectedResult)
						Assert.AreEqual(testCase.ExpectedResult, returned);

					if (expectedEx != null)
					{
						return new TestResult()
						{
							TestName = name,
							Message = string.Format("Exception {0} expected", expectedEx.ExpectedException),
							Type = TestResultType.Fail
						};
					}
					else
					{
						return new TestResult()
						{
							TestName = name,
							Message = "ok",
							Type = TestResultType.Ok
						};
					}
				}
			}
			catch (TargetInvocationException tiex)
			{
				ex = tiex.InnerException;
			}
			catch (Exception notInvoked) when (testCase != null)
			{
				// arguments that do not fit the method, or a result that is not the expected one
				ex = notInvoked;
			}
			finally
			{
				// Also after a test that changed it and failed.
				Script.DefaultOptions.LanguageVersion = libraryDefault;
			}

			// By name: the builds without NUnit have no IgnoreException, and their Assert.Ignore throws the other one.
			if (ex is SkipThisTestException || ex.GetType().Name == "IgnoreException")
			{
				return new TestResult()
				{
					TestName = name,
					Message = "skipped",
					Type = TestResultType.Skipped
				};
			}

			if (expectedEx != null && Framework.Do.IsInstanceOfType(expectedEx.ExpectedException, ex))
			{
				return new TestResult()
				{
					TestName = name,
					Message = "ok",
					Type = TestResultType.Ok
				};
			}
			else
			{
				return new TestResult()
				{
					TestName = name,
					Message = during + BuildExceptionMessage(ex),
					Type = TestResultType.Fail,
					Exception = ex
				};
			}
		}

		private static string BuildExceptionMessage(Exception ex)
		{
			StringBuilder sb = new StringBuilder();

			for (Exception e = ex; e != null; e = e.InnerException)
			{
				sb.Append(">>> ");
				sb.Append(e.Message);
			}

			return sb.ToString();
		}

		internal static void Skip()
		{
			if (TestRunner.IsRunning)
				throw new SkipThisTestException();
		}
	}
}
