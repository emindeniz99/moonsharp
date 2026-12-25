using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace JavaScriptConformance
{
	/// <summary>
	/// devicecheck FILE.zip JOURNAL: the self-check and the tests of the zip file ("bench pack") on QuickJS-ng, in this one process. Start it
	/// in the checkout of test262, with the library of setup.sh where the system finds it. An app has the same lines around its own engine.
	/// </summary>
	static class Program
	{
		static int Main(string[] args)
		{
			using (FileStream zip = File.OpenRead(args[0]))
			{
				var files = new ZipFiles(zip);
				List<string> wrong = SelfCheck.Run(new QuickJs(), files, true, true);
				wrong.ForEach(Console.WriteLine);

				if (wrong.Count > 0)
					return 2;

				bool complete = new OnDevice(new QuickJs(), files, args[1]).Run();
				Console.WriteLine(OnDevice.Summary(args[1], 5));
				return complete ? 0 : 3;
			}
		}
	}

	/// <summary>As the one of the bench, with what .NET Framework has.</summary>
	sealed class QuickJs : IEngine
	{
		const string LIBRARY = "quickjs-bench";
		[DllImport(LIBRARY)] static extern IntPtr bench_open(byte[] filename, int canBlock, int raw);
		[DllImport(LIBRARY)] static extern IntPtr bench_run(IntPtr realm, byte[] source, IntPtr length, byte[] filename, int module);
		[DllImport(LIBRARY)] static extern IntPtr bench_jobs(IntPtr realm);
		[DllImport(LIBRARY)] static extern IntPtr bench_printed(IntPtr realm);
		[DllImport(LIBRARY)] static extern void bench_forget(IntPtr realm);
		[DllImport(LIBRARY)] static extern void bench_free(IntPtr text);
		[DllImport(LIBRARY)] static extern void bench_close(IntPtr realm);

		public string Name { get { return "QuickJS-ng 0.19.0"; } }

		public IRealm Open(TestFile test, ITestFiles files, Action<string> print)
		{
			return new Realm { Handle = bench_open(Text(test.Path), test.CanBlock ? 1 : 0, test.IsRaw ? 1 : 0), Print = print };
		}

		static byte[] Text(string text) { return Encoding.UTF8.GetBytes(text + "\0"); }

		static string Text(IntPtr text)
		{
			var bytes = new List<byte>();

			for (int i = 0; Marshal.ReadByte(text, i) != 0; i++)
				bytes.Add(Marshal.ReadByte(text, i));

			return Encoding.UTF8.GetString(bytes.ToArray());
		}

		sealed class Realm : IRealm
		{
			public IntPtr Handle;
			public Action<string> Print;

			public void RunHarness(string name, string source) { Run(source, name, 0); }
			public void RunScript(string source, string path) { Run(source, path, 0); }
			public void RunModule(string source, string path) { Run(source, path, 1); }
			public void Dispose() { bench_close(Handle); }

			public bool RunJobs()
			{
				Check(bench_jobs(Handle));
				return false;
			}

			void Run(string source, string path, int module)
			{
				byte[] bytes = Text(source);
				Check(bench_run(Handle, bytes, new IntPtr(bytes.Length - 1), Text(path), module));
			}

			void Check(IntPtr error)
			{
				string printed = Text(bench_printed(Handle));
				bench_forget(Handle);

				foreach (string line in printed.Split('\n'))
					Print(line);

				if (error == IntPtr.Zero)
					return;

				string[] parts = Text(error).Split(new[] { '|' }, 3);
				bench_free(error);
				throw new ScriptError(parts[0] == "P" ? Phase.Parse : parts[0] == "S" ? Phase.Resolution : parts[0] == "R" ? Phase.Runtime : Phase.AfterParse, parts[1].Length == 0 ? null : parts[1], parts[2]);
			}
		}
	}
}
