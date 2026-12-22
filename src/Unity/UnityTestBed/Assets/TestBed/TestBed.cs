using System;
using System.Collections.Generic;
using System.IO;
using MoonSharp.Benchmarks;
using MoonSharp.Interpreter;
using MoonSharp.Interpreter.Loaders;
using MoonSharp.Interpreter.Tests;
using UnityEngine;

namespace MoonSharp.UnityTestBed
{
	/// <summary>
	/// Runs the MoonSharp test suite inside Unity and writes the results file that CI compares
	/// with the .NET run (src/TestRunners/EmbeddedTestRunner). Used by the Editor entry point
	/// (Editor/BatchRunner.cs) and by the player, which runs it on start and quits; with
	/// -moonsharpBench the player runs the Lua workloads instead.
	/// </summary>
	public static class TestBed
	{
		/// <summary>Command-line argument naming the results file.</summary>
		public const string ResultsArg = "-moonsharpResults";

		/// <summary>Command-line argument naming the benchmark results file.</summary>
		public const string BenchArg = "-moonsharpBench";

		// Timed runs per workload, after one warm-up run. CI runs the player several times and takes
		// the median of the processes (.github/workflows/unity.yml).
		const int BenchRuns = 5;

		/// <returns>The process exit code: 0 when every test and check passed.</returns>
		public static int Run()
		{
			Application.SetStackTraceLogType(LogType.Log, StackTraceLogType.None);

			string path = GetArg(ResultsArg) ?? Path.Combine(Application.persistentDataPath, "moonsharp-results.tsv");
			Debug.Log("MoonSharp test bed: Unity " + Application.unityVersion + ", platform "
				+ Script.GlobalOptions.Platform.GetPlatformName() + ", results in " + path);

			var scripts = new Dictionary<string, string>();
			foreach (TextAsset asset in Resources.LoadAll<TextAsset>(UnityAssetsScriptLoader.DEFAULT_PATH))
				scripts.Add(asset.name, asset.text);

			using (var results = new StreamWriter(path))
			{
				int code = SuiteReport.Run(scripts, results, Debug.Log);

				// What a game gets without configuring anything: the platform is recognised and the
				// default loader reads scripts from Resources/MoonSharp/Scripts.
				// IL2CPP must be seen as AOT, or interop would try to compile expression trees.
				string platform = Script.GlobalOptions.Platform.GetPlatformName();
				bool aot = platform.EndsWith(".aot");
#if ENABLE_IL2CPP
				bool expectAot = true;
#else
				bool expectAot = false;
#endif
				code |= Check(results, "Unity.PlatformName", platform.StartsWith("limited.unity.") && aot == expectAot, platform);
				code |= Check(results, "Unity.DefaultScriptLoader", new UnityAssetsScriptLoader().ScriptFileExists("000-sanity.t"),
					"new UnityAssetsScriptLoader() finds 000-sanity.t");
				code |= CheckLuaImporter(results);
				return code;
			}
		}

		// The package's importer (src/MoonSharp.UnityImporter): sync.sh writes two .lua files, which are
		// text assets only when it ran.
		static int CheckLuaImporter(TextWriter results)
		{
			const string expected = "#!/usr/bin/env lua\r\nreturn require(\"lua-importer-module\") .. \" g\u00fcn\"\r\n";
			TextAsset asset = Resources.Load<TextAsset>(UnityAssetsScriptLoader.DEFAULT_PATH + "/lua-importer");
			int code = Check(results, "Unity.LuaImporter.Text", asset != null && asset.text == expected,
				asset == null ? "lua-importer.lua is not a TextAsset" : "lua-importer.lua has the text of the file");

			string result;
			try
			{
				var script = new Script();
				script.Options.ScriptLoader = new UnityAssetsScriptLoader { ModulePaths = new[] { "?.lua" } };
				result = script.DoFile("lua-importer.lua").String;
			}
			catch (Exception ex)
			{
				result = ex.Message.Replace('\n', ' ');
			}
			return code | Check(results, "Unity.LuaImporter.Require", result == "imported g\u00fcn", result);
		}

		/// <summary>
		/// Runs the workloads of the register VM measurement (src/DevTools/Benchmarks/WorkloadTsv.cs, copied
		/// in by sync.sh) and writes one row per workload to <paramref name="path"/>.
		/// </summary>
		/// <returns>The process exit code: 0 when every workload returned its check value.</returns>
		public static int RunBenchmarks(string path)
		{
			Application.SetStackTraceLogType(LogType.Log, StackTraceLogType.None);
			Debug.Log("MoonSharp benchmarks: Unity " + Application.unityVersion + ", platform "
				+ Script.GlobalOptions.Platform.GetPlatformName() + ", results in " + path);

			using (var results = new StreamWriter(path))
				return WorkloadTsv.Run(results, BenchRuns, WorkloadTsv.RegisterVmCases, Debug.Log);
		}

		static int Check(TextWriter results, string name, bool ok, string message)
		{
			results.WriteLine("{0}\t{1}\t{2}", ok ? "OK" : "FAIL", name, message);
			if (!ok)
				Debug.Log("[FAIL] " + name + " - " + message);
			return ok ? 0 : 1;
		}

		public static string GetArg(string name)
		{
			string[] args = Environment.GetCommandLineArgs();
			for (int i = 0; i < args.Length - 1; i++)
				if (args[i] == name)
					return args[i + 1];
			return null;
		}
	}

#if !UNITY_EDITOR
	static class PlayerEntry
	{
		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
		static void RunAndQuit()
		{
			int code = 2;
			try
			{
				string bench = TestBed.GetArg(TestBed.BenchArg);
				code = bench != null ? TestBed.RunBenchmarks(bench) : TestBed.Run();
			}
			catch (Exception ex)
			{
				Debug.LogException(ex);
			}
			Application.Quit(code);
		}
	}
#endif
}
