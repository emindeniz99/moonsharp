using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json.Nodes;
using MoonSharp.Interpreter;
using MoonSharp.Interpreter.CoreLib;

namespace MoonSharp.Hosting.Cli
{
	/// <summary>
	/// moonsharp-host: validate scripts, run them, check fixture suites, or serve the JVM worker protocol.
	/// </summary>
	public static class Program
	{
		const string Usage = @"usage:
  moonsharp-host validate [--lua 5.2] <file.lua>...
                                                  compile without running; exit 1 on any syntax error
  moonsharp-host compile [--lua 5.2] <file.lua> -o <out>
                                                  compile to a binary chunk that keeps source locations
  moonsharp-host run [--lua 5.2] <file> [input.json]
                                                  run a chunk (source or compiled); if it returns a function, call it with the input
  moonsharp-host test [--bytecode] [--host name] [--report out.json] <suite.json | directory>...
                                                  run fixture suites against known-failures/<host>.json; exit 1 on any difference
  moonsharp-host worker                           serve JSON requests on stdin, one per line (see docs/hosting.md)
  moonsharp-host version
validate, compile and run take --luau, for scripts with Luau's syntax (docs/lua-differences.md), and --lua <version>,
5.5 (the default) or 5.2; a compiled chunk runs only in the version it was compiled for
run takes --memory-limit <bytes>, --time-limit <ms> and --instruction-limit <n> (docs/hosting.md, ""Limits"")";

		// JSON is UTF-8. Console.In and Console.Out have the encoding of the locale or the Windows code page.
		static readonly Encoding Utf8 = new UTF8Encoding(false);

		public static int Main(string[] args)
		{
			// Not silence for a job that still asks for the stack engine. This can go with ScriptOptions.RegisterVm.
			if (System.Environment.GetEnvironmentVariable("REGISTER_VM") == "0")
			{
				Console.Error.WriteLine("REGISTER_VM=0 chose the stack engine, which is gone: everything runs as register code. Take the variable out.");
				return 2;
			}

			try
			{
				return Execute(args);
			}
			catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
			{
				Console.Error.WriteLine(ex.Message); // a file that is not there, for example
				return 2;
			}
		}

		// What --lua named.
		static LuaVersion s_Version = LuaVersion.Lua55;

		static int Execute(string[] args)
		{
			if (args.Length == 0)
			{
				Console.Error.WriteLine(Usage);
				return 2;
			}

			if (args[0] == "--help" || args[0] == "-h" || args[0] == "help")
			{
				Console.WriteLine(Usage);
				return 0;
			}

			bool takesLuau = args[0] == "validate" || args[0] == "compile" || args[0] == "run";
			bool luau = takesLuau && args.Contains("--luau");

			if (luau)
				args = args.Where(a => a != "--luau").ToArray();

			var limits = new Dictionary<string, long> { ["--memory-limit"] = 0, ["--time-limit"] = 0, ["--instruction-limit"] = 0 };

			for (int i = 1; args[0] == "run" && i < args.Length; i++)
			{
				if (!limits.ContainsKey(args[i]))
					continue;

				if (i + 1 == args.Length || !int.TryParse(args[i + 1], NumberStyles.None, CultureInfo.InvariantCulture, out int limit))
				{
					Console.Error.WriteLine(args[i] + " needs a whole number, at most " + int.MaxValue);
					return 2;
				}

				limits[args[i]] = limit;
				args = args.Where((a, at) => at != i && at != i + 1).ToArray();
				i--;
			}

			int lua = takesLuau ? Array.IndexOf(args, "--lua") : -1;

			if (lua > 0)
			{
				try
				{
					s_Version = ScriptHost.ParseLuaVersion(lua + 1 < args.Length ? args[lua + 1] : "");
				}
				catch (ArgumentException ex)
				{
					Console.Error.WriteLine(ex.Message);
					return 2;
				}

				args = args.Where((a, at) => at != lua && at != lua + 1).ToArray();
			}

			// A misspelled option is not the name of a file.
			string unknown = takesLuau ? args.Skip(1).FirstOrDefault(a => a.StartsWith("--", StringComparison.Ordinal)) : null;

			if (unknown != null)
			{
				Console.Error.WriteLine(args[0] + " has no option " + unknown);
				Console.Error.WriteLine(Usage);
				return 2;
			}

			switch (args[0])
			{
				case "validate":
					return Validate(args.Skip(1).ToArray(), luau);
				case "compile":
					return Compile(args.Skip(1).ToArray(), luau);
				case "run":
					return Run(args.Skip(1).ToArray(), luau, limits);
				case "test":
					return FixtureRunner.Run(args.Skip(1).ToArray());
				case "worker":
					return new Worker(new StreamReader(Console.OpenStandardInput(), Utf8), new StreamWriter(Console.OpenStandardOutput(), Utf8)).Serve();
				case "version":
					Console.WriteLine(ScriptHost.EngineVersion);
					return 0;
				default:
					Console.Error.WriteLine(Usage);
					return 2;
			}
		}

		static int Validate(string[] files, bool luau)
		{
			if (files.Length == 0)
			{
				Console.Error.WriteLine(Usage);
				return 2;
			}

			int failures = 0;

			foreach (string file in files)
			{
				JsonNode result = JsonNode.Parse(new ScriptHost(new ScriptHostOptions { Luau = luau, LanguageVersion = s_Version }).Validate(Path.GetFileName(file), File.ReadAllText(file)));

				if ((bool)result["ok"])
				{
					Console.WriteLine("ok    " + file);
				}
				else
				{
					++failures;
					Console.WriteLine("FAIL  " + file + ": " + (string)result["error"]["message"]);
				}
			}

			return failures == 0 ? 0 : 1;
		}

		static int Run(string[] args, bool luau, Dictionary<string, long> limits)
		{
			if (args.Length < 1 || args.Length > 2)
			{
				Console.Error.WriteLine(Usage);
				return 2;
			}

			string input = args.Length == 2 ? File.ReadAllText(args[1]) : null;
			// The file is the caller's own, so it may be one that compile wrote.
			ScriptHost host = new ScriptHost(new ScriptHostOptions { Luau = luau, LanguageVersion = s_Version, AllowBytecode = true });
			host.MemoryLimit = limits["--memory-limit"];
			host.TimeLimitMs = (int)limits["--time-limit"];
			host.InstructionLimit = limits["--instruction-limit"];
			string result = host.Run(Path.GetFileName(args[0]), ReadScript(args[0]), input);

			using (var output = new StreamWriter(Console.OpenStandardOutput(), Utf8))
				output.WriteLine(result);

			return (bool)JsonNode.Parse(result)["ok"] ? 0 : 1;
		}

		static int Compile(string[] args, bool luau)
		{
			if (args.Length != 3 || args[1] != "-o")
			{
				Console.Error.WriteLine(Usage);
				return 2;
			}

			byte[] dump;

			try
			{
				dump = Compile(Path.GetFileName(args[0]), File.ReadAllText(args[0]), luau ? LuauFeatures.All : LuauFeatures.None, s_Version);
			}
			catch (SyntaxErrorException ex)
			{
				Console.WriteLine("FAIL  " + args[0] + ": " + (ex.DecoratedMessage ?? ex.Message));
				return 1;
			}

			File.WriteAllBytes(args[2], dump);
			Console.WriteLine("ok    " + args[0] + " -> " + args[2] + " (" + dump.Length + " bytes)");
			return 0;
		}

		/// <summary>
		/// Compiles a chunk to a binary dump (Script.Dump) that keeps source locations, so runtime errors still
		/// name the line. Load it with Script.LoadStream or LoadFile, or pass <see cref="DumpText"/> to a host.
		/// </summary>
		public static byte[] Compile(string chunkName, string source, LuauFeatures luau = LuauFeatures.None)
		{
			return Compile(chunkName, source, luau, LuaVersion.Lua55);
		}

		/// <summary><see cref="Compile(string, string, LuauFeatures)"/> for a version of the language; the chunk loads only in that one.</summary>
		public static byte[] Compile(string chunkName, string source, LuauFeatures luau, LuaVersion languageVersion)
		{
			var script = new Script(CoreModules.None, languageVersion);
			script.Options.LuauFeatures = luau;
			DynValue chunk = script.LoadString(source, null, chunkName);

			using (var stream = new MemoryStream())
			{
				script.Dump(chunk, stream, true);
				return stream.ToArray();
			}
		}

		/// <summary>A dump as text: Script.LoadString, and so every ScriptHost operation that takes source, accepts this form.</summary>
		public static string DumpText(byte[] dump)
		{
			return StringModule.BASE64_DUMP_HEADER + Convert.ToBase64String(dump);
		}

		// The first eight bytes of a dump (DUMP_CHUNK_MAGIC in Processor_BinaryDump.cs, little-endian).
		const ulong DumpMagic = 0x1A0D234E4F4F4D1D;

		static string ReadScript(string path)
		{
			byte[] bytes = File.ReadAllBytes(path);
			return bytes.Length >= 8 && BinaryPrimitives.ReadUInt64LittleEndian(bytes) == DumpMagic ? DumpText(bytes) : File.ReadAllText(path);
		}
	}
}
