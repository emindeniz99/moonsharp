using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MoonSharp.Hardwire;
using MoonSharp.Hardwire.Languages;
using MoonSharp.Interpreter;
using MoonSharp.Interpreter.Tests.EndToEnd;

namespace MoonSharp.HardwireCheck
{
	static class Program
	{
		static readonly Type[] Types = new[] { typeof(Defaults), typeof(Money), typeof(Level), typeof(Circle), typeof(Person), typeof(Point), typeof(Room), typeof(Tile), typeof(Kit) }.Concat(NumberTargets.Types).ToArray();

		// Each call with the result C# gives.
		static readonly string[] Calls =
		{
			"o:Middle(1)", "1textHigh",
			"o:Middle(1, nil, 0)", "1Low", // null for a string that is nil
			"o:Middle(1, 's')", "1sHigh",
			"o:Kinds()", "True True c True High True True",
			"o:Kinds(nil, nil, 'd')", "True True d True High True True",
			"o:Empty()", "0null0True",
			"o:Which(1, 2, 3)", "float",
			"o:Same('y')", "y1",
			"o:Out()", "5 4",
			"o:Out(6)", "7 6",
			"o:Span('s')", "s",
			"o:Weigh(1000), o:Weigh(Defaults.Unit.Gram)", "Kilo Gram", // nested types come with their type
			"Money.__toInt32(m)", "12",
			"Money.__toString(m)", "12c",
			"(m + m).Cents, (-m).Cents", "24 -12",
			"Money.op_Increment(m).Cents, Money.op_Decrement(m).Cents, m.Cents", "13 11 12",
			"c:Size(1)", "int 1",
			"Person.__new('n').Name, Person.__new('n').Age", "n 3",
			"(p + p).X, (-p).X, (p:Plus(p))", "4 -2 4",
			"select(3, p:PlusAll(p, 5))", "6",
			"Money.op_True(m), Money.op_False(m)", "true false",
			"o:Later('x'), o:Soon(), select('#', o:Nothing())", "x! 7 0", // tasks that are done
		};

#if GENERATE
		sealed class Logger : ICodeGenerationLogger
		{
			public readonly List<string> Copies = new List<string>();
			public void LogError(string message) { Console.WriteLine(message); }
			public void LogWarning(string message)
			{
				Console.WriteLine(message);

				if (message.Contains("work on a copy"))
					Copies.Add(message);
			}
			public void LogMinor(string message) { }
		}

		static int Main()
		{
			foreach (Type t in Types)
				UserData.RegisterType(t, InteropAccessMode.Reflection);

			HardwireGeneratorRegistry.RegisterPredefined();
			var logger = new Logger();
			var generator = new HardwireGenerator("MoonSharp.HardwireCheck", "Hardwired", logger, HardwireCodeGenerationLanguage.CSharp);
			generator.BuildCodeModel(UserData.GetDescriptionOfRegisteredTypes());
			File.WriteAllText("obj/Hardwired.cs", generator.GenerateSourceCode());

			// Without the rules that it knows a binding is taken for an old one.
			if (!File.ReadAllText("obj/Hardwired.cs").Contains("base(typeof(MoonSharp.Interpreter.Tests.EndToEnd.Room), 1)"))
			{
				Console.WriteLine("the binding of Room does not say which rules it knows");
				return 1;
			}

			// Of the structs only Money, and Tile of the sandbox's types, have methods that could change it.
			if (logger.Copies.Count == 2 && logger.Copies.Exists(c => c.Contains(typeof(Money).FullName)) && logger.Copies.Exists(c => c.Contains(typeof(Tile).FullName)))
				return 0;

			Console.WriteLine(logger.Copies.Count + " warnings about copies, not one for Money and one for Tile");
			return 1;
		}
#else
		static int Main()
		{
			int failures = 0;
			string reached = null;

			foreach (string mode in new[] { "reflection", "hardwired" })
			{
				foreach (Type t in UserData.GetRegisteredTypes().Where(t => t.Assembly == typeof(Program).Assembly).ToList())
					UserData.UnregisterType(t);

				if (mode == "hardwired")
					Hardwired.Initialize();
				else
					foreach (Type t in Types)
						UserData.RegisterType(t, InteropAccessMode.Reflection);

				UserData.RegisterType<Oracle>();

				if (reached == null)
					UserData.RegisterExtensionType(typeof(RoomExtensions));

				// What a sandboxed script reaches (SandboxBindingTests): the same, no secret, and no exception of the library.
				string found = SandboxCrawler.Crawl(Script.CreateSandboxed());

				if (!found.EndsWith("\nSECRETS \nSPRUNG ") || !found.Contains(" room.Name ") || (reached ?? (reached = found)) != found)
				{
					failures++;
					Console.WriteLine(mode + ": a sandboxed script reaches " + found);
				}

				foreach (string wrong in SandboxCrawler.Misuse(() => Script.CreateSandboxed(), 20000).Take(5))
				{
					failures++;
					Console.WriteLine(mode + ": " + wrong);
				}

				Script s = new Script();
				s.Globals["o"] = new Defaults();
				s.Globals["m"] = new Money(12);
				s.Globals["c"] = new Circle();
				s.Globals["p"] = new Point(2);
				s.Globals["Person"] = typeof(Person);
				s.Globals["Money"] = typeof(Money);
				s.Globals["Defaults"] = typeof(Defaults);

				for (int i = 0; i < Calls.Length; i += 2)
				{
					string result;

					try { result = string.Join(" ", s.DoString("return " + Calls[i]).Tuple?.Select(v => v.ToPrintString()) ?? new[] { s.DoString("return " + Calls[i]).ToPrintString() }); }
					catch (Exception ex) { result = ex.GetType().Name + ": " + ex.Message; }

					if (result != Calls[i + 1])
					{
						failures++;
						Console.WriteLine(mode + ": " + Calls[i] + " gives " + result + ", not " + Calls[i + 1]);
					}
				}

				// A task that is not done: the script waits and goes on with its result.
				Defaults waiting = new Defaults();
				s.Globals["w"] = waiting;
				System.Threading.Tasks.Task<DynValue> run = s.DoStringAsync("return w:Wait() .. '?'");
				bool waited = !run.IsCompleted;
				waiting.Pending.SetResult("late");

				if (!waited || !run.IsCompleted || run.Result.String != "late?")
				{
					failures++;
					Console.WriteLine(mode + ": w:Wait() did not wait, or gave " + (run.IsCompleted ? run.Result.ToPrintString() : "nothing"));
				}

				foreach (string wrong in NumberTargets.Check().Concat(NumberTargets.Check(LuaVersion.Lua55)).Concat(NumberTargets.CheckBack(LuaVersion.Lua52)).Concat(NumberTargets.CheckBack(LuaVersion.Lua55)))
				{
					failures++;
					Console.WriteLine(mode + ": " + wrong);
				}
			}

			Console.WriteLine(Calls.Length / 2 + " calls and " + (NumberTargets.Expected.Length + NumberTargets.Expected55.Length) / 2 + " numbers through reflection and Hardwire, " + failures + " wrong");
			return failures == 0 ? 0 : 1;
		}
#endif
	}
}
