using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

namespace MoonSharp.Interpreter.Tests.Units
{
	/// <summary>
	/// The runner of this suite (TestRunner, behind the .NET, Mono, embedded and Unity runners) is not NUnit.
	/// A test that it does not run, or runs in another way than NUnit would, must show up as a failure.
	/// </summary>
	[TestFixture]
	public class TestRunnerTests
	{
		[NotInTheSuite]
		public class Cases
		{
			public static List<string> Ran = new List<string>();

			[Test]
			public void Plain() { Ran.Add("plain"); }

			[TestCase(1, 2, 3)]
			[TestCase(2, 2, 5)]
			public void Sum(int a, int b, int sum) { Ran.Add("sum " + a); Assert.AreEqual(sum, a + b); }

			[TestCase("a", null)]
			public void Strings(string a, string b) { Ran.Add("strings " + a + (b == null)); }

			[TestCase(1, 1.5)]
			public void Converted(long whole, double fraction) { Ran.Add("converted " + (whole + fraction)); }

			[TestCase(2, ExpectedResult = 4)]
			[TestCase(3, ExpectedResult = 10)]
			public int Square(int n) { return n * n; }

			[TestCase(7, TestName = "Named")]
			public void WithAName(int n) { Ran.Add("named " + n); }

			[Test]
			[Ignore("not now")]
			public void Ignored() { Ran.Add("ignored"); }

			[Test]
			public void IgnoresItself() { Assert.Ignore("not here"); }
		}

		[NotInTheSuite]
		public class Wrong
		{
			public static List<string> Ran = new List<string>();

			[Test]
			public void TakesArguments(int n) { Ran.Add("arguments"); }

			[Test]
			public int ReturnsAValue() { Ran.Add("value"); return 1; }

			[TestCase(1)]
			public void TooFewArguments(int a, int b) { Ran.Add("few"); }

#if !(EMBEDTEST || UNITY_5_3_OR_NEWER || UNITY_EDITOR || UNITY_STANDALONE)
			// With the NUnit subset of the builds without NUnit these do not compile, which is as loud.
			[SetUp]
			public void Before() { Ran.Add("setup"); }

			[Test]
			[Category("slow")]
			public void WithACategory() { Ran.Add("category"); }

			[Test]
			public void WithValues([Values(1, 2)] int n) { Ran.Add("values"); }

			[TestCase(1, Ignore = "later")]
			public void IgnoredCase(int n) { Ran.Add("ignored case"); }

			[Test(ExpectedResult = 1)]
			public int ResultOnTest() { Ran.Add("result"); return 2; }
#endif
		}

		static Dictionary<string, TestResult> Run(Type fixture, out TestRunner runner)
		{
			runner = new TestRunner(r => { });
			return runner.IterateOnTests(null, null, new[] { fixture }).Where(r => r.Type != TestResultType.Message)
				.ToDictionary(r => r.TestName);
		}

		[Test]
		public void Runner_RunsEachTestCaseAsATest()
		{
			Cases.Ran.Clear();
			TestRunner runner;
			Dictionary<string, TestResult> results = Run(typeof(Cases), out runner);

			// in the order of the alphabet: reflection promises none
			Assert.AreEqual("converted 2.5, named 7, plain, strings aTrue, sum 1, sum 2",
				string.Join(", ", Cases.Ran.OrderBy(r => r, StringComparer.Ordinal).ToArray()));

			foreach (string passed in new[] { "Plain", "Sum(1, 2, 3)", "Strings(\"a\", null)", "Converted(1, 1.5)", "Square(2)", "Named" })
				Assert.AreEqual(TestResultType.Ok, results[passed].Type, passed);

			// a case that fails is a failed test of its own
			Assert.AreEqual(TestResultType.Fail, results["Sum(2, 2, 5)"].Type);
			Assert.AreEqual(TestResultType.Fail, results["Square(3)"].Type);

			// and says nothing of the other
			foreach (string failed in new[] { "Sum(2, 2, 5)", "Square(3)" })
				Assert.IsFalse(results[failed].Message.Contains("Multiple failures"), results[failed].Message);

			Assert.AreEqual(TestResultType.Skipped, results["Ignored"].Type);
			Assert.AreEqual(TestResultType.Skipped, results["IgnoresItself"].Type);

			Assert.AreEqual(10, runner.Total);
			Assert.AreEqual(6, runner.Ok);
			Assert.AreEqual(2, runner.Fail);
			Assert.AreEqual(2, runner.Skipped);
		}

		[Test]
		public void Runner_FailsWhatItWouldNotRunAsNUnitDoes()
		{
			Wrong.Ran.Clear();
			TestRunner runner;
			Dictionary<string, TestResult> results = Run(typeof(Wrong), out runner);

			Assert.AreEqual(runner.Total, runner.Fail, string.Join("; ", results.Values.Where(r => r.Type != TestResultType.Fail).Select(r => r.TestName).ToArray()));
			Assert.AreEqual(0, Wrong.Ran.Count, string.Join(", ", Wrong.Ran.ToArray()));

			StringAssert.Contains("takes arguments and has no [TestCase]", results["TakesArguments"].Message);
			StringAssert.Contains("returns a value that nothing checks", results["ReturnsAValue"].Message);
			Assert.AreEqual(TestResultType.Fail, results["TooFewArguments(1)"].Type);

#if !(EMBEDTEST || UNITY_5_3_OR_NEWER || UNITY_EDITOR || UNITY_STANDALONE)
			StringAssert.Contains("does not know [SetUp]", results["Before"].Message);
			StringAssert.Contains("does not know [Category]", results["WithACategory"].Message);
			StringAssert.Contains("does not know [Values] on a parameter", results["WithValues"].Message);
			StringAssert.Contains("of [TestCase]", results["IgnoredCase"].Message); // Ignore, or the RunState it sets
			StringAssert.Contains("of [Test]", results["ResultOnTest"].Message);
			Assert.AreEqual(8, runner.Total);
#else
			Assert.AreEqual(3, runner.Total);
#endif
		}

		// A class with tests and no [TestFixture] is found by a run of the whole assembly, which this test cannot
		// start from inside one. What it can show: the two samples above are not fixtures, carry tests, and the
		// run that this test is part of did not report them, because they are marked.
		[Test]
		public void Runner_SamplesAreMarked()
		{
			foreach (Type sample in new[] { typeof(Cases), typeof(Wrong) })
			{
				Assert.AreEqual(0, sample.GetCustomAttributes(typeof(TestFixtureAttribute), true).Length);
				Assert.AreEqual(1, sample.GetCustomAttributes(typeof(NotInTheSuiteAttribute), false).Length);
			}
		}
	}
}
