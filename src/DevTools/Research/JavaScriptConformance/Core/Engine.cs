using System;

namespace JavaScriptConformance
{
	/// <summary>When an error came.</summary>
	public enum Phase
	{
		/// <summary>While the text was read: nothing of it ran.</summary>
		Parse,
		/// <summary>While the modules that it imports were found and linked.</summary>
		Resolution,
		/// <summary>While it ran.</summary>
		Runtime,
		/// <summary>After the text was read; the engine does not tell linking from running.</summary>
		AfterParse,
	}

	/// <summary>What a script threw, or why it could not start.</summary>
	public sealed class ScriptError : Exception
	{
		/// <param name="phase">When it came.</param>
		/// <param name="name">The "name" of the error object, for example SyntaxError; null for a value that is no error.</param>
		/// <param name="message">For people.</param>
		public ScriptError(Phase phase, string name, string message) : base(message)
		{
			Phase = phase;
			Name = name;
		}

		public Phase Phase { get; }
		public string Name { get; }
	}

	/// <summary>An engine: makes one new realm for each run of a test.</summary>
	public interface IEngine
	{
		/// <summary>Its name and version.</summary>
		string Name { get; }

		/// <param name="test">The test that will run. The modules that it imports are beside it.</param>
		/// <param name="files">Where the texts of the tests are.</param>
		/// <param name="print">What the global function "print" has to call.</param>
		IRealm Open(TestFile test, ITestFiles files, Action<string> print);
	}

	/// <summary>
	/// One realm with the globals "print" and, unless the test is raw, "$262" (INTERPRETING.md of test262 says what is in it). A script
	/// that throws gives a <see cref="ScriptError"/>. Any other exception is a fault of the engine.
	/// </summary>
	public interface IRealm : IDisposable
	{
		/// <summary>Runs a file of the harness. The same text comes for many tests, so an engine can keep what it compiled.</summary>
		void RunHarness(string name, string source);

		void RunScript(string source, string path);

		/// <summary>Runs a module to the end of its evaluation, with top-level await.</summary>
		void RunModule(string source, string path);

		/// <summary>Runs the jobs that are ready. False when none is left and none can come from outside, such as from a timer or an agent.</summary>
		bool RunJobs();
	}
}
