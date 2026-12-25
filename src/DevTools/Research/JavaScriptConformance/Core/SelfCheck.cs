using System;
using System.Collections.Generic;
using System.Linq;

namespace JavaScriptConformance
{
	/// <summary>
	/// Most tests pass when nothing is thrown, so an engine that loses errors, or a host that does not call print, looks good. These small
	/// tests have to give the outcome that is written beside them before a result means anything.
	/// </summary>
	public static class SelfCheck
	{
		static readonly string[][] s_Cases =
		{
			new[] { "", "1 + 1;", "Passed" },
			new[] { "", "throw new Test262Error('x');", "Failed" },
			new[] { "", "assert.sameValue(1, 2);", "Failed" },
			new[] { "", "throw 1;", "Failed" },
			new[] { "", "var = 1;", "Failed" },
			new[] { "flags: [noStrict]", "assert.sameValue((function () { return this === undefined; })(), false);", "Passed" },
			new[] { "flags: [onlyStrict]", "assert.sameValue((function () { return this === undefined; })(), true);", "Passed" },
			new[] { "flags: [raw]", "assert;", "Failed" },
			new[] { "flags: [async]", "$DONE();", "Passed" },
			new[] { "flags: [async]", "$DONE('x');", "Failed" },
			new[] { "flags: [async]", "Promise.resolve().then($DONE);", "Passed" },
			new[] { "flags: [async]", "Promise.reject(1).then($DONE, $DONE);", "Failed" },
			new[] { "flags: [async]", "$DONE(); $DONE();", "Failed" },
			new[] { "flags: [async]", "", "Failed" },
			new[] { "flags: [module]", "export var a = 1; assert.sameValue(this, undefined);", "Passed" },
			new[] { "flags: [module]", "throw new TypeError();", "Failed" },
			new[] { "flags: [module]", "await 1; assert.sameValue(1, 2);", "Failed" },
			new[] { "negative:\n  phase: parse\n  type: SyntaxError", "$DONOTEVALUATE();\nvar = 1;", "Passed" },
			new[] { "negative:\n  phase: parse\n  type: SyntaxError", "1;", "Failed" },
			new[] { "negative:\n  phase: parse\n  type: SyntaxError", "throw new SyntaxError();", "Failed" },
			new[] { "negative:\n  phase: runtime\n  type: TypeError", "throw new TypeError();", "Passed" },
			new[] { "negative:\n  phase: runtime\n  type: TypeError", "throw new RangeError();", "Failed" },
			new[] { "negative:\n  phase: runtime\n  type: SyntaxError", "var = 1;", "Failed" },
		};

		/// <summary>What is wrong with the engine as the bench uses it. A new engine can leave out async tests and modules, which it says here.</summary>
		public static List<string> Run(IEngine engine, ITestFiles files, bool async, bool modules)
		{
			var runner = new TestRunner(engine, files) { AsyncTimeout = TimeSpan.FromMilliseconds(200) };
			var wrong = new List<string>();

			foreach (string[] one in s_Cases)
			{
				if (one[0].Contains("async") && !async || one[0].Contains("module") && !modules)
					continue;

				TestFile test = TestFile.Parse("test/self-check.js", "/*---\n" + one[0] + "\n---*/\n" + one[1]);
				Result result = runner.Run(test, test.Modes.First());

				if (result.Outcome != Outcome.NotYet && result.Outcome.ToString() != one[2])
					wrong.Add(one[0].Replace("\n", " ") + " | " + one[1].Replace("\n", " ") + " | expected " + one[2] + ", got " + result.Outcome + ": " + result.Message);
			}

			return wrong;
		}
	}
}
