using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using MoonSharp.Commands;
using MoonSharp.Commands.Implementations;
using MoonSharp.Interpreter;
using MoonSharp.Interpreter.Execution;
using MoonSharp.Interpreter.Loaders;
using MoonSharp.Interpreter.REPL;
using MoonSharp.Interpreter.Serialization;
using MoonSharp.RemoteDebugger;
using MoonSharp.RemoteDebugger.Network;

namespace MoonSharp
{
	class Program
	{
		static readonly string[] s_Options = { "--luau", "--lua", "--memory-limit", "--time-limit", "--instruction-limit" };
		static int s_MemoryLimit, s_TimeLimit, s_InstructionLimit; // of a script on the command line; 0 for none

		[STAThread]
		static void Main(string[] args)
		{
			CommandManager.Initialize();

			Script.DefaultOptions.ScriptLoader = new ReplInterpreterScriptLoader();

			// Options come first: what follows the script belongs to the script, as for lua.
			while (args.Length > 0 && s_Options.Contains(args[0]))
			{
				int limit = 0;

				// The version of the language for the scripts of this run, those of the shell's commands too.
				if (args[0] == "--lua")
				{
					string version = args.Length > 1 ? args[1] : "";

					if (version != "5.2" && version != "5.5")
					{
						Console.Error.WriteLine("unknown Lua version '{0}' (5.2 or 5.5)", version);
						Environment.ExitCode = 1;
						return;
					}

					Script.DefaultOptions.LanguageVersion = version == "5.5" ? LuaVersion.Lua55 : LuaVersion.Lua52;
					args = args.Skip(2).ToArray();
					continue;
				}

				if (args[0] != "--luau" && (args.Length == 1 || !int.TryParse(args[1], NumberStyles.None, CultureInfo.InvariantCulture, out limit)))
				{
					Console.Error.WriteLine(args[0] + " needs a whole number, at most " + int.MaxValue);
					Environment.ExitCode = 1;
					return;
				}

				if (args[0] == "--luau")
					Script.DefaultOptions.LuauFeatures = LuauFeatures.All; // for the scripts of the shell's commands too
				else if (args[0] == "--memory-limit")
					s_MemoryLimit = limit;
				else if (args[0] == "--time-limit")
					s_TimeLimit = limit;
				else
					s_InstructionLimit = limit;

				args = args.Skip(args[0] == "--luau" ? 1 : 2).ToArray();
			}

			Script script = new Script(CoreModules.Preset_Complete);

			script.Globals["makestatic"] = (Func<string, DynValue>)(MakeStatic);

			if (CheckArgs(args, new ShellContext(script)))
				return;

			Banner(script);

			ReplInterpreter interpreter = new ReplInterpreter(script)
			{
				HandleDynamicExprs = true,
				HandleClassicExprsSyntax = true
			};


			while (true)
			{
				if (!InterpreterLoop(interpreter, new ShellContext(script)))
				{
					break;
				}
			}
		}

		private static DynValue MakeStatic(string type)
		{
			Type tt = Type.GetType(type);
			if (tt == null)
				Console.WriteLine("Type '{0}' not found.", type);
			else
				return UserData.CreateStatic(tt);

			return DynValue.Nil;
		}

		private static bool InterpreterLoop(ReplInterpreter interpreter, ShellContext shellContext)
		{
			// lua 5.5> or lua 5.5>>, since the two versions print and accept different things.
			Console.Write("lua " + VersionOf(shellContext.Script) + interpreter.ClassicPrompt + " ");

			string s = Console.ReadLine();

			if (s == null)
			{
				return false;
			}

			try
			{
				if (!interpreter.HasPendingCommand && s.StartsWith("!"))
				{
					ExecuteCommand(shellContext, s.Substring(1));
					return true;
				}

				DynValue result = interpreter.Evaluate(s);

				if (result != null && result.Type != DataType.Void)
					Print(shellContext.Script, result);
			}
			catch (InterpreterException ex)
			{
				Console.WriteLine("{0}", ex.DecoratedMessage ?? ex.Message);
			}
			catch (Exception ex)
			{
				Console.WriteLine("{0}", ex.Message);
			}

			return true;
		}

		// With the script's print, as the lua command does: 5.0 and not 5 in Lua 5.5, and __tostring is called.
		private static void Print(Script script, DynValue result)
		{
			DynValue print = script.Globals.Get("print");

			if (print.IsNil())
				Console.WriteLine(result.ToPrintString(script));
			else
				script.Call(print, result.Type == DataType.Tuple ? result.Tuple : new[] { result });
		}

		private static string VersionOf(Script script)
		{
			return script.Options.LanguageVersion == LuaVersion.Lua55 ? "5.5" : "5.2";
		}

		private static void Banner(Script script)
		{
			Console.WriteLine(Script.GetBanner("Console"));
			Console.WriteLine();
			Console.WriteLine("This is Lua " + VersionOf(script) + "; start with --lua " + (VersionOf(script) == "5.5" ? "5.2" : "5.5") + " for the other version.");
			Console.WriteLine("Type Lua code to execute it or type !help to see help on commands.\n");
			Console.WriteLine("Welcome.\n");
		}


		private static bool CheckArgs(string[] args, ShellContext shellContext)
		{
			bool hasLimits = s_MemoryLimit + (long)s_TimeLimit + s_InstructionLimit > 0;

			if (args.Length == 0 && !hasLimits)
				return false;

			if (args.Length > 0 && args[0].Length > 0 && args[0][0] != '-' && args[0] != "/?")
			{
				// Without a word, a script would run without the limit that was meant for it.
				foreach (string late in args.Skip(1).Where(a => s_Options.Contains(a)))
					Console.Error.WriteLine("warning: " + late + " after the script is an argument of the script");

				Run(() => RunScript(args));
			}
			else if (hasLimits)
			{
				WrongSyntax(); // the limits are for a script
			}
			else if (args[0] == "-H" || args[0] == "--help" || args[0] == "/?" || args[0] == "-?")
			{
				ShowCmdLineHelpBig();
			}
			else if (args[0] == "-X")
			{
				if (args.Length == 2)
				{
					Run(() => ExecuteCommand(shellContext, args[1]));
				}
				else
				{
					WrongSyntax();
				}
			}
			else if (args[0] == "-W")
			{
				bool internals = false;
				string dumpfile = null;
				string destfile = null;
				string classname = null;
				string namespacename = null;
				bool useVb = false;
				bool fail = true;

				for (int i = 1; i < args.Length; i++)
				{
					if (args[i] == "--internals")
						internals = true;
					else if (args[i] == "--vb")
						useVb = true;
					else if (args[i].StartsWith("--class:"))
						classname = args[i].Substring("--class:".Length);
					else if (args[i].StartsWith("--namespace:"))
						namespacename = args[i].Substring("--namespace:".Length);
					else if (dumpfile == null)
						dumpfile = args[i];
					else if (destfile == null)
					{
						destfile = args[i];
						fail = false;
					}
					else fail = true;
				}

				if (fail)
				{
					WrongSyntax();
				}
				else
				{
					HardWireCommand.Generate(useVb ? "vb" : "cs", dumpfile, destfile, internals, classname, namespacename);
				}
			}
			else
			{
				WrongSyntax();
			}

			return true;
		}

		// Runs a script with its arguments as lua does: in '...' and in the table arg, with the name of the script at 0.
		private static void RunScript(string[] args)
		{
			var script = new Script(CoreModules.Preset_Default); // files and processes: the scripts are the user's own
			var arg = new Table(script);

			for (int i = 0; i < args.Length; i++)
				arg[i] = args[i];

			script.Globals["arg"] = arg;
			script.MemoryLimit = s_MemoryLimit;

			string interruption = null;
			var clock = Stopwatch.StartNew();

			if (s_TimeLimit > 0 || s_InstructionLimit > 0)
				script.Options.InterruptHandler = executed =>
				{
					if (s_InstructionLimit > 0 && executed >= s_InstructionLimit)
						interruption = "instruction limit of " + s_InstructionLimit + " exceeded";
					else if (s_TimeLimit > 0 && clock.ElapsedMilliseconds >= s_TimeLimit)
						interruption = "time limit of " + s_TimeLimit + " ms exceeded";

					return interruption != null;
				};

			try
			{
				script.Call(script.LoadFile(args[0]), args.Skip(1).Select(a => DynValue.NewString(a)).ToArray());
			}
			catch (ScriptInterruptedException)
			{
				throw new TimeoutException(args[0] + ": " + interruption);
			}
		}

		private static void WrongSyntax()
		{
			Console.WriteLine("Wrong syntax.");
			ShowCmdLineHelp();
			Environment.ExitCode = 1;
		}

		private static void Run(Action action)
		{
			try
			{
				action();
			}
			catch (Exception ex)
			{
				Console.Error.WriteLine("{0}", (ex as InterpreterException)?.DecoratedMessage ?? ex.Message);
				Environment.ExitCode = 1;
			}
		}

		private static void ShowCmdLineHelpBig()
		{
			Console.WriteLine("usage: moonsharp [options] [-H | --help | -X \"command\" | -W <dumpfile> <destfile> [--internals] [--vb] [--class:<name>] [--namespace:<name>] | <script> [arguments]]");
			Console.WriteLine();
			Console.WriteLine("-H : shows this help");
			Console.WriteLine("-X : executes the specified command");
			Console.WriteLine("-W : creates hardwire descriptors");
			Console.WriteLine();
			Console.WriteLine("options, before the rest:");
			Console.WriteLine("--luau : accepts Luau's syntax (ScriptOptions.LuauFeatures)");
			Console.WriteLine("--lua <version> : the version of the language, 5.5 (the default) or 5.2");
			Console.WriteLine("--memory-limit <bytes>, --time-limit <ms>, --instruction-limit <n> : stop a <script> that needs more");
			Console.WriteLine();
		}

		private static void ShowCmdLineHelp()
		{
			Console.WriteLine("usage: moonsharp [options] [-H | --help | -X \"command\" | -W <dumpfile> <destfile> [--internals] [--vb] | <script> [arguments]]");
		}

		private static void ExecuteCommand(ShellContext shellContext, string cmdline)
		{
			StringBuilder cmd = new StringBuilder();
			StringBuilder args = new StringBuilder();
			StringBuilder dest = cmd;

			for (int i = 0; i < cmdline.Length; i++)
			{
				if (dest == cmd && cmdline[i] == ' ')
				{
					dest = args;
					continue;
				}

				dest.Append(cmdline[i]);
			}

			string scmd = cmd.ToString().Trim();
			string sargs = args.ToString().Trim();

			ICommand C = CommandManager.Find(scmd);

			if (C == null)
				Console.WriteLine("Invalid command '{0}'.", scmd);
			else
				C.Execute(shellContext, sargs);
		}







	}
}
