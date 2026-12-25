using System.Collections.Concurrent;
using System.Diagnostics;

namespace JavaScriptConformance;

/// <summary>
/// Runs tests in processes of this same program, one test at a time in each. A test that does not end, ends its process or takes too
/// much memory costs one process, not the run.
/// </summary>
sealed class Workers
{
	public string[] Arguments;
	public int Count = Environment.ProcessorCount;
	public TimeSpan Timeout = TimeSpan.FromSeconds(30);
	public long Memory = 2L << 30;
	public int Restarts;

	public Result[] Run(IReadOnlyList<(string Path, Mode Mode)> tests, Action<int> progress)
	{
		var results = new Result[tests.Count];
		int next = -1, done = 0;
		var threads = Enumerable.Range(0, Math.Min(Count, Math.Max(1, tests.Count))).Select(_ => new Thread(() =>
		{
			Process process = null;

			for (int i; (i = Interlocked.Increment(ref next)) < tests.Count;)
			{
				results[i] = One(ref process, tests[i].Path, tests[i].Mode);
				progress(Interlocked.Increment(ref done));
			}

			Stop(process);
		})).ToList();

		threads.ForEach(x => x.Start());
		threads.ForEach(x => x.Join());
		return results;
	}

	Result One(ref Process process, string path, Mode mode)
	{
		process ??= Start();
		var watch = Stopwatch.StartNew();

		try
		{
			process.StandardInput.WriteLine(mode + " " + path);
			process.StandardInput.Flush();
		}
		catch (IOException) { } // it has just ended: the read says so

		var answer = process.StandardOutput.ReadLineAsync();

		while (!answer.Wait(watch.ElapsedMilliseconds < 200 ? 200 : 100))
		{
			bool isLate = watch.Elapsed > Timeout;
			long size = Size(process);

			if (!isLate && size <= Memory)
				continue;

			Stop(process);
			process = null;
			Interlocked.Increment(ref Restarts);
			return new Result(path, mode, isLate ? Outcome.Hung : Outcome.OutOfMemory, isLate ? "after " + Timeout.TotalSeconds + " s" : "more than " + (Memory >> 20) + " MB") { Milliseconds = watch.Elapsed.TotalMilliseconds };
		}

		string line = answer.Result;

		if (line == null)
		{
			process.WaitForExit(5000);
			string code = process.HasExited ? "exit code " + process.ExitCode : "it closed its output";
			Stop(process);
			process = null;
			Interlocked.Increment(ref Restarts);
			return new Result(path, mode, Outcome.Crashed, code) { Milliseconds = watch.Elapsed.TotalMilliseconds };
		}

		string[] parts = line.Split('\t', 3);
		return new Result(path, mode, Enum.Parse<Outcome>(parts[0]), parts[2]) { Milliseconds = double.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture) };
	}

	static long Size(Process process)
	{
		try
		{
			process.Refresh();
			return process.HasExited ? 0 : process.WorkingSet64;
		}
		catch (InvalidOperationException) { return 0; }
	}

	/// <summary>Runs another command of this program with the same arguments.</summary>
	public int Call(string command, out string output)
	{
		using Process process = Start(command);
		output = process.StandardOutput.ReadToEnd();
		process.WaitForExit();
		return process.ExitCode;
	}

	Process Start(string command = "worker")
	{
		var info = new ProcessStartInfo(Environment.ProcessPath) { RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true };

		// "dotnet bench.dll" or the program itself.
		if (Path.GetFileNameWithoutExtension(Environment.ProcessPath) == "dotnet")
			info.ArgumentList.Add(typeof(Workers).Assembly.Location);

		info.ArgumentList.Add(command);

		foreach (string a in Arguments)
			info.ArgumentList.Add(a);

		info.Environment["TZ"] = "America/Los_Angeles"; // as QuickJS-ng's runner: a few tests need a zone with summer time
		info.Environment["DOTNET_TieredPGO"] = "0";
		Process process = Process.Start(info);
		process.ErrorDataReceived += (_, _) => { }; // read, or it blocks
		process.BeginErrorReadLine();
		return process;
	}

	static void Stop(Process process)
	{
		if (process == null)
			return;

		try { process.Kill(); } catch (InvalidOperationException) { }
		process.WaitForExit(5000);
		process.Dispose();
	}

	/// <summary>The other side: reads tests from the input until it closes.</summary>
	public static int Work(IEngine engine, ITestFiles files)
	{
		var runner = new TestRunner(engine, files);
		var output = new StreamWriter(Console.OpenStandardOutput()) { AutoFlush = true };
		Console.SetOut(TextWriter.Null);
		TestFile test = null;

		// A deep recursion of a test should be the engine's error, not the end of the process: a stack as large as a program could give.
		var thread = new Thread(() =>
		{
			for (string line; (line = Console.In.ReadLine()) != null;)
			{
				int space = line.IndexOf(' ');
				string path = line.Substring(space + 1);

				if (test?.Path != path)
					test = TestFile.Read(files, path);

				Result r = runner.Run(test, Enum.Parse<Mode>(line.Substring(0, space)));
				output.WriteLine(r.Outcome + "\t" + r.Milliseconds.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + "\t" + Escape(r.Message));
			}
		}, 64 << 20);
		thread.Start();
		thread.Join();
		return 0;
	}

	/// <summary>One line, for the pipe and for the lists.</summary>
	public static string Escape(string text)
	{
		if (text.Length > 500)
			text = text.Substring(0, 500);

		return text.Replace("\\", "\\\\").Replace("\n", "\\n").Replace("\r", "\\r").Replace("\t", "\\t").Replace("\0", "\\0");
	}
}
