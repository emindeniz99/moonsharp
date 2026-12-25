using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace JavaScriptConformance
{
	/// <summary>
	/// Runs tests in this process, for a program that cannot start others, such as an app on a phone. A journal says what is running, so a
	/// test that ends the process costs one start of the program: the next one notes the crash and goes on behind it.
	/// </summary>
	public sealed class OnDevice
	{
		readonly IEngine m_Engine;
		readonly ITestFiles m_Files;
		readonly string m_Journal;

		/// <param name="journal">A file that stays between two starts. It has one line for each result: outcome, mode, path, message.</param>
		public OnDevice(IEngine engine, ITestFiles files, string journal)
		{
			m_Engine = engine;
			m_Files = files;
			m_Journal = journal;
		}

		/// <summary>After this a test counts as hung. No code can end it, so the program has to.</summary>
		public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(20);

		public int StackSize { get; set; } = 16 << 20;

		/// <summary>True when all tests have a result. False after a hung test: end the program and start it again, with the same journal.</summary>
		public bool Run()
		{
			var done = new HashSet<string>(StringComparer.Ordinal);
			string running = null;

			if (File.Exists(m_Journal))
			{
				foreach (string line in File.ReadAllLines(m_Journal))
				{
					string[] parts = line.Split('\t');

					if (parts[0] == "start" && parts.Length == 3)
						running = parts[1] + "\t" + parts[2];
					else if (parts.Length == 4)
					{
						done.Add(parts[1] + "\t" + parts[2]);
						running = null;
					}
				}
			}

			using (var writer = new StreamWriter(m_Journal, true, new UTF8Encoding(false)) { AutoFlush = true })
			{
				if (running != null)
				{
					writer.WriteLine();
					writer.WriteLine(Outcome.Crashed + "\t" + running + "\tthe program ended");
					done.Add(running);
				}

				var runner = new TestRunner(m_Engine, m_Files);
				var gate = new object();
				DateTime since = DateTime.MaxValue;
				Exception error = null;

				var thread = new Thread(() =>
				{
					try
					{
						foreach (string path in m_Files.Tests())
						{
							TestFile test = TestFile.Read(m_Files, path);

							foreach (Mode mode in test.Modes)
							{
								string key = mode + "\t" + path;

								if (done.Contains(key))
									continue;

								lock (gate)
								{
									writer.WriteLine("start\t" + key);
									running = key;
									since = DateTime.UtcNow;
								}

								Result result = runner.Run(test, mode);

								lock (gate)
								{
									since = DateTime.MaxValue;
									writer.WriteLine(result.Outcome + "\t" + key + "\t" + result.Message.Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' '));
								}
							}
						}
					}
					catch (Exception e)
					{
						error = e;
					}
				}, StackSize) { IsBackground = true };
				thread.Start();

				while (!thread.Join(100))
				{
					lock (gate)
					{
						if (since == DateTime.MaxValue || DateTime.UtcNow - since < Timeout)
							continue;

						writer.WriteLine(Outcome.Hung + "\t" + running + "\tafter " + Timeout.TotalSeconds + " s");
						return false;
					}
				}

				if (error != null)
					throw new InvalidOperationException("the tests could not be read", error);

				return true;
			}
		}

		/// <summary>The journal in few lines: how many of each outcome, and what did not pass.</summary>
		public static string Summary(string journal, int show)
		{
			List<string[]> results = File.ReadAllLines(journal).Select(x => x.Split('\t')).Where(x => x.Length == 4).ToList();
			var text = new StringBuilder();
			text.Append(string.Join(", ", results.GroupBy(x => x[0]).Select(x => x.Count() + " " + x.Key)));

			foreach (string[] one in results.Where(x => x[0] != Outcome.Passed.ToString()).Take(show))
				text.Append('\n').Append(string.Join(" ", one));

			return text.ToString();
		}
	}
}
