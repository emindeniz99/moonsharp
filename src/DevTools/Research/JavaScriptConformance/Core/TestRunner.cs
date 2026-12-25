using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;

namespace JavaScriptConformance
{
	public enum Outcome
	{
		Passed,
		/// <summary>The test says that the engine is wrong.</summary>
		Failed,
		/// <summary>The engine says that it does not have something yet, with a NotSupportedException.</summary>
		NotYet,
		/// <summary>The engine threw an exception of its own instead of a JavaScript error.</summary>
		Broken,
		/// <summary>It did not end. Only a process around this one, or the engine, can stop such a test.</summary>
		Hung,
		/// <summary>The process ended.</summary>
		Crashed,
		/// <summary>The process took more memory than it was given.</summary>
		OutOfMemory,
	}

	public sealed class Result
	{
		public Result(string path, Mode mode, Outcome outcome, string message)
		{
			Path = path;
			Mode = mode;
			Outcome = outcome;
			Message = message ?? "";
		}

		public string Path { get; }
		public Mode Mode { get; }
		public Outcome Outcome { get; }
		public string Message { get; }
		public double Milliseconds { get; set; }
	}

	/// <summary>Runs one test in one mode and says whether it passed.</summary>
	public sealed class TestRunner
	{
		const string COMPLETE = "Test262:AsyncTestComplete", FAILURE = "Test262:AsyncTestFailure:";

		readonly IEngine m_Engine;
		readonly ITestFiles m_Files;
		readonly Dictionary<string, string> m_Harness = new Dictionary<string, string>(StringComparer.Ordinal);

		public TestRunner(IEngine engine, ITestFiles files)
		{
			m_Engine = engine;
			m_Files = files;
		}

		/// <summary>How long an async test may wait for something from outside, such as a timer.</summary>
		public TimeSpan AsyncTimeout { get; set; } = TimeSpan.FromSeconds(10);

		public Result Run(TestFile test, Mode mode)
		{
			var watch = Stopwatch.StartNew();
			Outcome outcome;
			string message = null;

			try
			{
				message = Try(test, mode);
				outcome = message == null ? Outcome.Passed : Outcome.Failed;
			}
			catch (NotSupportedException e)
			{
				// A text that has to be refused was read, whatever would come after it.
				outcome = test.NegativePhase == Phase.Parse && test.NegativeType != null ? Outcome.Failed : Outcome.NotYet;
				message = outcome == Outcome.Failed ? "no error, expected " + test.NegativeType : e.Message;
			}
			catch (Exception e) when (!(e is OutOfMemoryException))
			{
				outcome = Outcome.Broken;
				message = e.GetType().Name + ": " + e.Message;
			}
			catch (OutOfMemoryException e)
			{
				outcome = Outcome.OutOfMemory;
				message = e.Message;
			}

			return new Result(test.Path, mode, outcome, message) { Milliseconds = watch.Elapsed.TotalMilliseconds };
		}

		// Null, or what is wrong.
		string Try(TestFile test, Mode mode)
		{
			string done = null; // the first failure, or else that it is complete
			int calls = 0;
			ScriptError error = null;

			Action<string> print = text =>
			{
				if (text.StartsWith(FAILURE, StringComparison.Ordinal))
				{
					if (done == null || done == COMPLETE)
						done = text;
				}
				else if (text == COMPLETE)
				{
					calls++;
					done = done ?? COMPLETE;
				}
			};

			using (IRealm realm = m_Engine.Open(test, m_Files, print))
			{
				if (!test.IsRaw)
				{
					try
					{
						Include(realm, "assert.js");
						Include(realm, "sta.js");

						if (test.IsAsync)
							Include(realm, "doneprintHandle.js");

						foreach (string name in test.Includes)
							Include(realm, name);
					}
					catch (ScriptError e)
					{
						return "harness: " + Text(e);
					}
				}

				try
				{
					if (mode == Mode.Module)
						realm.RunModule(test.Source, test.Path);
					else
						realm.RunScript(mode == Mode.Strict ? "\"use strict\";\n" + test.Source : test.Source, test.Path);

					if (test.IsAsync)
					{
						var watch = Stopwatch.StartNew();

						while (realm.RunJobs() && done == null && watch.Elapsed < AsyncTimeout)
							Thread.Sleep(1);
					}
				}
				catch (ScriptError e)
				{
					error = e;
				}
			}

			if (test.NegativeType != null)
			{
				if (error == null)
					return "no error, expected " + test.NegativeType;

				if (error.Name != test.NegativeType)
					return "expected " + test.NegativeType + ", got " + Text(error);

				if ((error.Phase == Phase.Parse) != (test.NegativePhase == Phase.Parse) || error.Phase != Phase.AfterParse && error.Phase != test.NegativePhase)
					return "expected " + test.NegativeType + " in the phase " + test.NegativePhase + ", got it in " + error.Phase + ": " + error.Message;

				return null;
			}

			if (error != null)
				return Text(error);

			if (!test.IsAsync)
				return null;

			return done == null ? "$DONE was not called" : done != COMPLETE ? done : calls > 1 ? "$DONE was called " + calls + " times" : null;
		}

		void Include(IRealm realm, string name)
		{
			string source;

			if (!m_Harness.TryGetValue(name, out source))
			{
				source = m_Files.ReadText("harness/" + name);

				if (source == null)
					throw new ScriptError(Phase.Parse, null, "no such file: harness/" + name);

				m_Harness[name] = source;
			}

			realm.RunHarness(name, source);
		}

		static string Text(ScriptError e)
		{
			return e.Name == null || e.Message.StartsWith(e.Name, StringComparison.Ordinal) ? e.Message : e.Name + ": " + e.Message;
		}
	}
}
