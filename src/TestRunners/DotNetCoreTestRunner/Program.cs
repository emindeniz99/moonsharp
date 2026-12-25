// Disable warning 429 (Unreachable code) because of the RESTRICT_TEST condition below.
#pragma warning disable 429

using System;
using System.Collections.Generic;
using MoonSharp.Interpreter.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Text;
using MoonSharp.Interpreter.Tests;
using MoonSharp.Interpreter.Tests.EndToEnd;
using NUnit.Framework;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Text.RegularExpressions;
using MoonSharp.Interpreter;
using MoonSharp.Interpreter.Serialization;
using MoonSharp.VsCodeDebugger;

namespace DotNetCoreTestRunner
{
	class Program
	{
		public const string RESTRICT_TEST = null; //"VInterop_ConstructorAndConcatMethodSemicolon_None";
		public const string LOG_ON_FILE = "moonsharp_tests.log";

		// Tests skipped on all platforms
		static List<string> SKIPLIST = new List<string>()
		{
			"TestMore_308_io",	// avoid interactions with low level system
			"TestMore_309_os",  // avoid interactions with low level system
		};

		static List<string> HARDWIRE_SKIPLIST = new List<string>()
		{
			// events
			"Interop_Event_Simple",
			"Interop_Event_TwoObjects",
			"Interop_Event_Multi",
			"Interop_Event_MultiAndDetach",
			"Interop_Event_DetachAndDeregister",
			"Interop_SEvent_DetachAndDeregister",
			"Interop_SEvent_DetachAndReregister",

			// tests dependent on type dereg
			"Interop_ListMethod_None",
			"Interop_ListMethod_Lazy",
			"Interop_ListMethod_Precomputed",
			"VInterop_ListMethod_None",
			"VInterop_ListMethod_Lazy",
			"VInterop_ListMethod_Precomputed",

			// private members
			"Interop_NestedTypes_Private_Ref",
			"Interop_NestedTypes_Private_Val",

			// value type property setters
			"VInterop_IntPropertySetter_None",
			"VInterop_IntPropertySetter_Lazy",
			"VInterop_IntPropertySetter_Precomputed",
			"VInterop_NIntPropertySetter_None",
			"VInterop_NIntPropertySetter_Lazy",
			"VInterop_NIntPropertySetter_Precomputed",
			"VInterop_WoIntPropertySetter_None",
			"VInterop_WoIntPropertySetter_Lazy",
			"VInterop_WoIntPropertySetter_Precomputed",
			"VInterop_WoIntProperty2Setter_None",
			"VInterop_WoIntProperty2Setter_Lazy",
			"VInterop_WoIntProperty2Setter_Precomputed",
			"VInterop_IntPropertySetterWithSimplifiedSyntax",
			"VInterop_IntFieldSetter_None",
			"VInterop_IntFieldSetter_Lazy",
			"VInterop_IntFieldSetter_Precomputed",
			"VInterop_NIntFieldSetter_None",
			"VInterop_NIntFieldSetter_Lazy",
			"VInterop_NIntFieldSetter_Precomputed",
			"VInterop_IntFieldSetterWithSimplifiedSyntax",
		};


		// Tests skipped on AOT platforms - known not workings :(
		static List<string> AOT_SKIPLIST = new List<string>()
		{
			// Reads the names of internal enums and a constant by reflection.
			"BinDump_TheFormatHasANewNumberWhenTheInstructionsChange",

			// They read the embedded ILLink.Descriptors.xml, which the trimmer applies and then removes,
			// so they cannot pass in any trimmed build. The trimmed builds themselves prove the file.
			"Descriptor_PreservesEveryModuleType",
			"Descriptor_PreservesSelfRegisteredUserData",
			"Descriptor_NamesOnlyTypesThatExist",
			// The same for ILLink.Substitutions.xml, and NativeAOT keeps no reflection metadata for the
			// private methods it checks.
			"Substitutions_StubOnlyMembersThatExist",
			// It sets the generator's private state by reflection. The sequence tests beside it run everywhere.
			"MathRandom_GeneratorMatchesReferenceImplementation",
			// They change dumps one field at a time, and read which fields an instruction has from the interpreter's
			// internal types. Checked_AChangedByteIsALoadErrorAScriptErrorOrAProgram, which needs none, runs everywhere.
			"Checked_OneChangedByteDoesNotLeaveTheSandbox",
			"Checked_OnlyTheHostsVerifiedBytesGoUnchecked",
			"Checked_VarArgsDoNotOutliveTheirFunction",
			"Checked_JumpsStayInTheirFunction",
			"Checked_OperandsExist",
			"Checked_ConstantsAreWhatAScriptWrites",
			"Checked_TheStackIsTheSameOnEveryWay",
			"Checked_ValuesAreOfTheKindAnInstructionChangesInPlace",
			"Checked_WhatIsKnownByItsMarkOrPlaceIsWhereTheCompilerPutsIt",
			"Checked_NamesHaveNoMeaning",
			"Checked_InstructionsBelongToTheFormatOfTheDump",
			"Checked_Lua55",
			"Checked_CountsAreNotBelievedBeforeTheyAreUsed",
			"Checked_WhatWaitsToBeClosedCountsAsMemory",
			"Checked_AFunctionInsideManyIsLookedAtOnce",
			"Checked_TheCheckAsksTheInterruptHandler",
			"Checked_TheCheckTakesNoMoreMemoryThanTheCodeIsLong",
			"Checked_TheTableOfSymbolsCountsAsMemory",
			"Checked_AFunctionClosesWhatItMadeWait",
			"Checked_FusedInstructionsDoWhatTheirPartsDo",
			"Checked_WhatTheEngineTakesForGrantedOfAFunctionsStartAndEnd",
			"Checked_OnlyItsLoopHasTheIteratorOfATable",
			"Checked_ADumpIsTheWholeStream",
			"CheckedRegisters_ADumpWrittenAgainRunsAsItsSource",
			"CheckedRegisters_CodeOfTheCompilerKeepsTheRules",
			"CheckedRegisters_AGenericForCallsItsIterator",
			"CheckedRegisters_AJoinOfConcatsIsOneJoin",
			"CheckedRegisters_AFunctionTooCostlyToCheckIsRefused",
			"CheckedRegisters_ALocalIsReadInItsScope",
			"CheckedRegisters_ARegisterHasAValueBeforeItIsRead",
			"CheckedRegisters_ARegisterIsInTheFrame",
			"CheckedRegisters_AValueThatWaitsIsClosed",
			"CheckedRegisters_AllValuesGoToTheNextInstruction",
			"CheckedRegisters_ConstantsAndUpvaluesExist",
			"CheckedRegisters_OnlyANewTableIsFilledAsOne",
			"CheckedRegisters_TheCodeStaysInside",
			"CheckedRegisters_AStatementStartsWithTheRegistersThatItSays",
			"CheckedRegisters_CachesAndPositionsAreOfTheFunction",
			"CheckedRegisters_FunctionsLieInsideEachOther",
			"CheckedRegisters_TheCheckAsksTheInterruptHandler",
			"CheckedRegisters_TheCountsOfAFunctionCountAsMemory",
			"CheckedRegisters_VarArgsStayWhatTheyAre",
			"CheckedRegisters_WhatIsReadAsANumberIsOne",
			// They read or call private members of the interpreter by reflection.
			"Weak_ATableIsListedOnce",
			"Weak_TheListStaysInProportion",
			"FirstUse_DescriptorsOverrideWhatTheySayTheyDo",
			"TimeLimit_TheFirstCallOfAProcessGetsItOnceMore",
			"SourceLines_AreSplitWhenSomebodyAsks",
			"Interop_Event_DroppedSendersLeaveNoEntries",
			"RegisterVm_KeepsNoObjectAfterTheCall",
			"RegisterVm_LetsGoOfObjectsWhileTheCallRuns", "RegisterVm_LetsGoOfWhatBlocksHeld", "RegisterVm_LetsGoOfTheRegistersOfTheCallerToo", "RegisterVm_LetsGoOfTheRegistersOfACallerFarAway", "RegisterVm_TheViewOfTheStackShowsWhatCallsLeft", "RegisterVm_AnIntegerAndAFloatNeedNoStackCode",
			"RegisterVm_CompilesEveryConstruct",
			"RegisterVm_ADumpHoldsTheRegisterCode", "RegisterVm_ADumpChangesNoInstruction",
			"RegisterVm_CompilesLua55",
			"MemoryLimit_PairsAndIpairsCountNoFunction",
			// It builds assemblies at run time.
			"PlatformDetection_AsksForTheNamesOfAssembliesOnly",

			//"RegCollGen_List_ExtMeth_Last",
			//"VInterop_NIntPropertySetter_None",
			//"VInterop_NIntPropertySetter_Lazy",
			//"VInterop_NIntPropertySetter_Precomputed",
			//"VInterop_Overloads_NumDowncast",
			//"VInterop_Overloads_NilSelectsNonOptional",
			//"VInterop_Overloads_FullDecl",
			//"VInterop_Overloads_Static2",
			//"VInterop_Overloads_Cache1",
			//"VInterop_Overloads_Cache2",
			//"VInterop_ConcatMethod_None",
			//"VInterop_ConcatMethod_Lazy",
			//"VInterop_ConcatMethod_Precomputed",
			//"VInterop_ConcatMethodSemicolon_None",
			//"VInterop_ConcatMethodSemicolon_Lazy",
			//"VInterop_ConcatMethodSemicolon_Precomputed",
			//"VInterop_ConstructorAndConcatMethodSemicolon_None",
			//"VInterop_ConstructorAndConcatMethodSemicolon_Lazy",
			//"VInterop_ConstructorAndConcatMethodSemicolon_Precomputed",
		};

		static int Main(string[] args)
		{
			// REGISTER_VM=1 or 0 runs everything with register code or without (ScriptOptions.RegisterVm).
			string registerVm = System.Environment.GetEnvironmentVariable("REGISTER_VM");

			if (!string.IsNullOrEmpty(registerVm))
				Script.DefaultOptions.RegisterVm = registerVm == "1";

			if (args.Length == 2 && args[0] == "/recursions")
			{
				string failure = EndlessRecursions.Run(int.Parse(args[1]), Console.WriteLine);
				Console.WriteLine(failure);
				return failure == null ? 0 : 1;
			}

			NativeStackGuardTests.RunRecursionsInAProcess = RunRecursions;

			Console.WriteLine("1 - Unit tests");
			Console.WriteLine("2 - Debugger");

			Regex unitRegex = new Regex(@"^(--?|/)unit$", RegexOptions.IgnoreCase);
			Regex debuggerRegex = new Regex(@"^(--?|/)debugger$", RegexOptions.IgnoreCase);
			Regex dumpTypesRegex = new Regex(@"^(--?|/)dump-types$", RegexOptions.IgnoreCase);

			if (args.Any(a => unitRegex.IsMatch(a)))
			{
				return TestMain(args);
			}

			if (args.Any(a => debuggerRegex.IsMatch(a)))
			{
				DebuggerMain(args);
				return 0;
			}

			if (args.Any(a => dumpTypesRegex.IsMatch(a)))
			{
				string dumpTypesPath = GetDumpTypesPath(args);

				if (dumpTypesPath == null)
				{
					throw new ArgumentException("/dump-types requires --dump-types <path> or --dump-types=<path>.");
				}

				WriteTypeDump(dumpTypesPath);
				return 0;
			}

			while (true)
			{
				Console.Write(" ? ");
				var key = Console.ReadKey();
				if (key.Key == ConsoleKey.D1)
					TestMain(args);
				else if (key.Key == ConsoleKey.D2)
					DebuggerMain(args);
			}
		}

		private static string RunRecursions(int kilobytes)
		{
			var start = new ProcessStartInfo(Environment.ProcessPath) { RedirectStandardOutput = true, RedirectStandardError = true };

			if (Path.GetFileNameWithoutExtension(Environment.ProcessPath) == "dotnet")
				start.ArgumentList.Add(Environment.GetCommandLineArgs()[0]);

			start.ArgumentList.Add("/recursions");
			start.ArgumentList.Add(kilobytes.ToString());

			using (Process p = Process.Start(start))
			{
				// "Stack overflow." and thousands of lines
				System.Threading.Tasks.Task<string> error = p.StandardError.ReadToEndAsync();
				System.Threading.Tasks.Task<string> output = p.StandardOutput.ReadToEndAsync();

				if (!p.WaitForExit(120000))
				{
					p.Kill();
					return "no end after 120 s, in " + LastLine(output.Result);
				}

				return p.ExitCode == 0 ? null
					: string.Format("exit code {0}, in {1}. {2}", p.ExitCode, LastLine(output.Result), error.Result.Split('\n')[0]);
			}
		}

		private static string LastLine(string text)
		{
			return text.TrimEnd().Split('\n').Last();
		}

		private static void DebuggerMain(string[] args)
		{
			MoonSharpVsCodeDebugServer server = new MoonSharpVsCodeDebugServer().Start();
			Script s = new Script();

			server.AttachToScript(s, "xxx");

			DynValue func = s.DoString("return function()\nprint 'x';\nend;");

			while (!Console.KeyAvailable)
			{
				func.Function.Call();
				System.Threading.Tasks.Task.Delay(100).Wait();
			}
		}

		// NumberTargetsTests reaches these members by name only. NativeAOT compiles a generic base class for a value
		// type only where the code names it; a game that registers such a class needs the same line.
		[DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(NumberTargets.Target<sbyte>))]
		[DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(NumberTargets.Target<byte>))]
		[DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(NumberTargets.Target<short>))]
		[DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(NumberTargets.Target<ushort>))]
		[DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(NumberTargets.Target<int>))]
		[DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(NumberTargets.Target<uint>))]
		[DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(NumberTargets.Target<long>))]
		[DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(NumberTargets.Target<ulong>))]
		[DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(NumberTargets.Target<float>))]
		[DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(NumberTargets.Target<decimal>))]
		[DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(NumberTargets.Target<double>))]
		[DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(NumberTargets.Target<NumberTargets.SByteEnum>))]
		[DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(NumberTargets.Target<NumberTargets.ByteEnum>))]
		[DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(NumberTargets.Target<NumberTargets.Int16Enum>))]
		[DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(NumberTargets.Target<NumberTargets.UInt16Enum>))]
		[DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(NumberTargets.Target<NumberTargets.Int32Enum>))]
		[DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(NumberTargets.Target<NumberTargets.UInt32Enum>))]
		[DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(NumberTargets.Target<NumberTargets.Int64Enum>))]
		[DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(NumberTargets.Target<NumberTargets.UInt64Enum>))]
		static int TestMain(string[] args)
		{
			Console.ForegroundColor = ConsoleColor.Magenta;

			Console.WriteLine("====================================================================================");
			Console.WriteLine("====================================================================================");
			Console.WriteLine("====================================================================================");
			Console.WriteLine();
			Console.WriteLine();
			Console.WriteLine();


			//MyNamespace.MyClass.Initialize();
			//SKIPLIST.AddRange(HARDWIRE_SKIPLIST);
			//UserData.RegistrationPolicy = new HardwireAndLogPolicy();


			try
			{
				TestRunner T = new TestRunner(Log);

				if (LOG_ON_FILE != null)
					File.WriteAllText(LOG_ON_FILE, "");

				Console.ForegroundColor = ConsoleColor.Cyan;
				Console.WriteLine("Running on AOT : {0}", Script.GlobalOptions.Platform.IsRunningOnAOT());


				if (Script.GlobalOptions.Platform.IsRunningOnAOT())
				{
					SKIPLIST.AddRange(AOT_SKIPLIST);
				}

				Console.WriteLine();
				Console.WriteLine();

				// The tests of the debug server are in this project: the shared ones also run where it does not exist.
				System.Reflection.Assembly[] assemblies = { typeof(TestRunner).Assembly, typeof(Program).Assembly };
				Type[] types = null; // all fixtures of both, and a failure for a test outside a fixture

				// /test:Fixture.Name runs one test (tools/controls).
				string one = args.Where(a => a.StartsWith("/test:", StringComparison.OrdinalIgnoreCase)).Select(a => a.Substring(6)).FirstOrDefault();

				if (one != null)
				{
					types = assemblies.SelectMany(a => a.GetTypes()).Where(t => t.IsDefined(typeof(TestFixtureAttribute), true)
						&& one.StartsWith(t.Name + ".", StringComparison.Ordinal)).ToArray();
				}

				foreach (TestResult result in T.IterateOnTests(one != null ? one.Substring(one.IndexOf('.') + 1) : RESTRICT_TEST, SKIPLIST.ToArray(), types, assemblies))
					Log(result);

				if (Debugger.IsAttached)
				{
					Console.WriteLine("Press any key...");
					Console.ReadKey();
				}

				string dumpTypesPath = GetDumpTypesPath(args);

				if (dumpTypesPath != null)
				{
					WriteTypeDump(dumpTypesPath);
				}

				// A run in which no test passed is a failure, and Linux keeps only the low byte of the
				// exit code: 256 failures would read as 0.
				return T.Ok == 0 ? 1 : Math.Min(T.Fail, 100);
			}
			catch (Exception ex)
			{
				Console.WriteLine(ex.ToString());
				return 999;
			}

		}

		private static string GetDumpTypesPath(string[] args)
		{
			for (int i = 0; i < args.Length; i++)
			{
				string arg = args[i];

				if (arg.StartsWith("--dump-types=", StringComparison.OrdinalIgnoreCase) ||
					arg.StartsWith("/dump-types=", StringComparison.OrdinalIgnoreCase))
				{
					int idx = arg.IndexOf('=');
					string inlinePath = idx >= 0 ? arg.Substring(idx + 1) : "";

					if (!string.IsNullOrWhiteSpace(inlinePath))
					{
						return inlinePath;
					}

					throw new ArgumentException("--dump-types requires a non-empty path.");
				}

				if (string.Equals(arg, "--dump-types", StringComparison.OrdinalIgnoreCase) ||
					string.Equals(arg, "/dump-types", StringComparison.OrdinalIgnoreCase))
				{
					if (i + 1 < args.Length && !string.IsNullOrWhiteSpace(args[i + 1]))
					{
						return args[i + 1];
					}

					throw new ArgumentException("--dump-types requires a path argument.");
				}
			}

			return null;
		}

		private static void WriteTypeDump(string outputPath)
		{
			SeedTypeDumpRegistrations();

			Table dump = UserData.GetDescriptionOfRegisteredTypes(true);
			File.WriteAllText(outputPath, dump.Serialize());
		}

		private static void SeedTypeDumpRegistrations()
		{
			// Ensure dump contains at least one known descriptor for CI hardwire verification.
			UserData.RegisterType<StringBuilder>();
		}

		private static void Log(TestResult r)
		{
			if (r.Type == TestResultType.Fail)
			{
				Console.ForegroundColor = ConsoleColor.Red;

				Console.WriteLine();
				if (r.Exception != null)
					Console_WriteLine("{0} - {1}", r.TestName, r.Exception);
				else
					Console_WriteLine("{0} - {1}", r.TestName, r.Message);
				Console.WriteLine();

				HARDWIRE_SKIPLIST.Add(r.TestName);
			}
			else if (r.Type == TestResultType.Ok)
			{
				Console.ForegroundColor = ConsoleColor.DarkGreen;
				Console_WriteLine("{0} - {1}", r.TestName, r.Message);
			}
			else if (r.Type == TestResultType.Skipped)
			{
				Console.ForegroundColor = ConsoleColor.Yellow;
				Console_WriteLine("{0} - {1}", r.TestName, r.Message);
			}
			else
			{
				Console.ForegroundColor = ConsoleColor.Gray;
				Console_WriteLine("{0}", r.Message);
			}
		}

		private static void Console_WriteLine(string format, params object[] args)
		{
			string txt = string.Format(format, args);

			Console.WriteLine(txt);

			if (LOG_ON_FILE != null)
			{
				File.AppendAllText(LOG_ON_FILE, txt);
				File.AppendAllText(LOG_ON_FILE, "\n\n");
			}
		}


	}
}
