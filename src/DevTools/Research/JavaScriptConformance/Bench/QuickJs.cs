using System.Runtime.InteropServices;
using System.Text;

namespace JavaScriptConformance;

/// <summary>QuickJS-ng 0.19.0 through quickjs/bench.c.</summary>
sealed class QuickJs : IEngine
{
	const string LIBRARY = "quickjs-bench";
	[DllImport(LIBRARY)] static extern IntPtr bench_open([MarshalAs(UnmanagedType.LPUTF8Str)] string filename, int canBlock, int raw);
	[DllImport(LIBRARY)] static extern IntPtr bench_run(IntPtr realm, byte[] source, nint length, [MarshalAs(UnmanagedType.LPUTF8Str)] string filename, int module);
	[DllImport(LIBRARY)] static extern IntPtr bench_jobs(IntPtr realm);
	[DllImport(LIBRARY)] static extern IntPtr bench_printed(IntPtr realm);
	[DllImport(LIBRARY)] static extern void bench_forget(IntPtr realm);
	[DllImport(LIBRARY)] static extern void bench_free(IntPtr text);
	[DllImport(LIBRARY)] static extern void bench_close(IntPtr realm);
	[DllImport("libc")] static extern int chdir(string folder);

	readonly Dictionary<string, byte[]> m_Harness = new();

	/// <param name="work">The folder of setup.sh.</param>
	/// <param name="tests">The checkout of test262: QuickJS loads modules itself, by paths from there.</param>
	public QuickJs(string work, string tests)
	{
		NativeLibrary.SetDllImportResolver(typeof(QuickJs).Assembly, (name, assembly, path) => name == LIBRARY ? NativeLibrary.Load(Path.Combine(work, "libquickjs-bench.so")) : IntPtr.Zero);

		if (chdir(tests) != 0)
			throw new DirectoryNotFoundException(tests);
	}

	public string Name => "QuickJS-ng 0.19.0";

	public IRealm Open(TestFile test, ITestFiles files, Action<string> print)
	{
		return new Realm { Handle = bench_open(test.Path, test.CanBlock ? 1 : 0, test.IsRaw ? 1 : 0), Print = print, Harness = m_Harness };
	}

	sealed class Realm : IRealm
	{
		public IntPtr Handle;
		public Action<string> Print;
		public Dictionary<string, byte[]> Harness;

		public void RunHarness(string name, string source)
		{
			if (!Harness.TryGetValue(name, out byte[] bytes))
				Harness[name] = bytes = Text(source);

			Check(bench_run(Handle, bytes, bytes.Length - 1, name, 0));
		}

		public void RunScript(string source, string path) => Run(source, path, 0);
		public void RunModule(string source, string path) => Run(source, path, 1);

		void Run(string source, string path, int module)
		{
			byte[] bytes = Text(source);
			Check(bench_run(Handle, bytes, bytes.Length - 1, path, module));
		}

		// Agents and Atomics.waitAsync: this build has no way to wake a realm that has no job.
		public bool RunJobs()
		{
			Check(bench_jobs(Handle));
			return false;
		}

		public void Dispose() => bench_close(Handle);

		static byte[] Text(string source)
		{
			byte[] bytes = new byte[Encoding.UTF8.GetByteCount(source) + 1]; // QuickJS reads the 0 behind the end
			Encoding.UTF8.GetBytes(source, 0, source.Length, bytes, 0);
			return bytes;
		}

		void Check(IntPtr error)
		{
			string printed = Marshal.PtrToStringUTF8(bench_printed(Handle));

			if (printed.Length > 0)
			{
				bench_forget(Handle);

				foreach (string line in printed.Split('\n'))
					Print(line);
			}

			if (error == IntPtr.Zero)
				return;

			string[] parts = Marshal.PtrToStringUTF8(error).Split('|', 3);
			bench_free(error);
			throw new ScriptError(parts[0] switch { "P" => Phase.Parse, "S" => Phase.Resolution, "R" => Phase.Runtime, _ => Phase.AfterParse }, parts[1].Length == 0 ? null : parts[1], parts[2]);
		}
	}
}
