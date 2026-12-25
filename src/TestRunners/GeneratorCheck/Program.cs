using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using MoonSharp.Interpreter;
using MoonSharp.SourceGenerator;

namespace MoonSharp.GeneratorCheck
{
	static class Program
	{
		// Unity 2021.3's C# with what generated code may use.
		static readonly CSharpParseOptions s_Options = new CSharpParseOptions(LanguageVersion.CSharp9);

		// Every kind of member that a binding has, with the result.
		static readonly string[] s_Calls =
		{
			"m.Hp", "10", "set([[m.Hp = 7]], 'm.Hp')", "7", "m.Name", "orc", "set([[m.Name = 'elf']], 'm.Name')", "elf",
			"m.Alive", "false", "set([[m.Alive = true]], 'm.Alive')", "true", "m.Score", "0", "set([[m.Score = 2^40]], 'm.Score')", "1099511627776",
			"set([[Monster.Count = 3]], 'Monster.Count')", "3", "m.Weapon.Name", "axe", "m.Weapon == m:Drop()", "true",
			"set([[m.Weapon = nil]], 'm.Weapon')", "nil", "m.Position.X", "1", "v.X + v.Y", "3",
			"set([[v.X = 5.5]], 'v.X')", "5.5", "set([[v.Y = -1]], 'v.Y')", "-1", "v:Dot(v)", "31.25", "(v + v).X", "11", "Vec.__new(4, 5).Y", "5",
			"m.Mood == Mood.Calm", "true", "m:Annoy() == Mood.Angry", "true", "m.Mood == Mood.Angry", "true", "set([[m.Mood = 0]], 'm.Mood') == Mood.Calm", "true",
			"m[4]", "8", "set([[m[1] = 20]], 'm.Hp')", "20", "m:Hit(3)", "17", "m:Hit(3, 2)", "11", "m:TryGet('abc')", "true 3", "m:Join(1, 'a', true)", "1 a True",
			"pcall(function() m.Hp = 'x' end)", "false cannot convert a string to a clr type System.Int32",
			"pcall(function() m.Hp = 1e300 end)", "false cannot convert a number to a clr type System.Int32",
		};

		// What only the new binding does: a method that returns a task gives its result.
		static readonly string[] s_NewCalls = { "m:Later() + 1", "42" };

		static int Main(string[] args)
		{
			string api = Read("Api.txt");

			if (args.Length == 2 && args[0] == "write")
			{
				Compilation with = Generate(Compile("Game", api, Library()), out _);
				File.WriteAllText(args[1], string.Join("\n", with.SyntaxTrees.Skip(1).Select(t => "//// " + Path.GetFileName(t.FilePath) + "\n" + t)));
				return 0;
			}

			// Each file is a syntax tree of its own, as in a project.
			string[] previous = Read("Previous.txt").Split("//// ", StringSplitOptions.RemoveEmptyEntries).Select(f => f.Substring(f.IndexOf('\n') + 1)).ToArray();
			int failures = Run("previous binding", Compile("Previous", new[] { api }.Concat(previous).ToArray(), Library()));
			failures += Run("new binding", Generate(Compile("New", api, Library()), out _), s_NewCalls);
			failures += CheckOldLibrary(api);
			failures += CheckOneAtATime();
			failures += CheckHiddenSince();
			failures += CheckSize();

			Console.WriteLine(s_Calls.Length / 2 + " calls through the previous and the new binding, and the new generator with an old library: " + failures + " wrong");
			return failures == 0 ? 0 : 1;
		}

		// "One at a time" of docs/source-generator.md: the same start-up code with a type that takes a delegate and without one.
		static int CheckOneAtATime()
		{
			const string start = @"using MoonSharp.Interpreter; using MoonSharp.Generated;
public static class Start { public static void Up() { UserData.RegisterType(GeneratedUserData.CreateDescriptor(typeof(One))); GeneratedUserData.RegisterDelegateTypes(); } }
[MoonSharpUserData] public class One { ";
			int failures = 0;

			foreach (var (member, factories) in new[] { ("public int Hp;", 0), ("public void Each(System.Action<int> f) { f(1); }", 1) })
			{
				Compilation with = Generate(Compile("One", start + member + " }", Library()), out _);
				var errors = with.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToArray();
				int written = with.SyntaxTrees.Skip(1).Sum(t => t.ToString().Split("UserData.RegisterDelegateType<").Length - 1);

				if (errors.Length > 0 || written != factories)
					failures += Wrong("one at a time, " + member + ": " + written + " delegate types; " + string.Join("\n", errors.Take(3)));
			}

			return failures;
		}

		// A property is hidden, and a binding from before MoonSharp hid its accessors is still there: registering it has to fail.
		// One that says that it knows the rules is not looked at.
		static int CheckHiddenSince()
		{
			const string shown = @"using MoonSharp.Interpreter; [MoonSharpUserData] public class Safe { public int Code { get; set; } }";
			string hidden = shown.Replace("public int", "[MoonSharpHidden] public int");
			string[] made = Generate(Compile("Safe", shown, Library()), out _).SyntaxTrees.Skip(1).Select(t => t.ToString()).ToArray();
			string[] old = made.Select(t => Regex.Replace(t, @"base\(types, \d+, (.*)\)\s*\{", "base(typeof(global::Safe)) { AddMembers($1, types);")).ToArray();

			if (old.SequenceEqual(made))
				return Wrong("the generator does not say which rules it knows");

			var file = new MemoryStream();
			Compile("OldSafe", new[] { hidden }.Concat(old).ToArray(), Library()).Emit(file);

			try
			{
				Assembly.Load(file.ToArray()).GetType("MoonSharp.Generated.GeneratedUserData").GetMethod("RegisterAll").Invoke(null, null);
			}
			catch (TargetInvocationException ex) when (ex.InnerException is InvalidOperationException && ex.InnerException.Message.Contains("shows scripts what is hidden: get_Code, set_Code."))
			{
				return 0;
			}

			return Wrong("an old binding with the accessors of a hidden property registers without a word");
		}

		// A game has up to 300 bound classes. This counts the IL; what IL2CPP makes of it is in docs/research/2026-12-25-binding-size.md.
		static int CheckSize()
		{
			const int classes = 40, limit = 480;
			int perClass = (SizeOf(classes + 1) - SizeOf(1)) / classes;
			Console.WriteLine("one more class with eight members adds " + perClass + " bytes of IL");
			return perClass <= limit ? 0 : Wrong("more than " + limit + ": look at what the generator writes for each class");
		}

		static int SizeOf(int classes)
		{
			var code = new System.Text.StringBuilder("using MoonSharp.Interpreter; [MoonSharpUserData] public struct Place { public float X; }\n");

			for (int i = 0; i < classes; i++)
				code.Append(@"[MoonSharpUserData] public class C# { public int Hp { get; set; } public float Speed { get; set; } public string Name { get; set; }
public Place Position { get; set; } public C# Target { get; set; } public int Hit(int damage) { return Hp -= damage; }
public bool IsNear(Place other, float distance) { return Position.X - other.X < distance; } public void Say(string text) { Name = text; } }
".Replace("#", i.ToString()));

			var file = new MemoryStream();
			Compilation game = Generate(Compile("Size" + classes, code.ToString(), Library()), out _);
			game.WithOptions(game.Options.WithOptimizationLevel(OptimizationLevel.Release)).Emit(file);

			return Assembly.Load(file.ToArray()).GetTypes().Where(t => t.Namespace == "MoonSharp.Generated")
				.SelectMany(t => t.GetMembers(BindingFlags.DeclaredOnly | BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).OfType<MethodBase>()).Sum(m => m.GetMethodBody()?.GetILAsByteArray().Length ?? 0);
		}

		static int Run(string name, Compilation compilation, string[] more = null)
		{
			string[] calls = s_Calls.Concat(more ?? new string[0]).ToArray();

			var file = new MemoryStream();
			var result = compilation.Emit(file);

			if (!result.Success)
				return Wrong(name + " does not compile: " + string.Join("\n", result.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).Take(5)));

			Assembly game = Assembly.Load(file.ToArray());
			game.GetType("MoonSharp.Generated.GeneratedUserData").GetMethod("RegisterAll").Invoke(null, null);
			UserData.RegisterType(game.GetType("Game.Mood"));

			return Run(name, game, LuaVersion.Lua52, calls) + Run(name, game, LuaVersion.Lua55, calls);
		}

		static int Run(string name, Assembly game, LuaVersion version, string[] calls)
		{
			var script = new Script(version);
			object monster = Activator.CreateInstance(game.GetType("Game.Monster")), item = Activator.CreateInstance(game.GetType("Game.Item"));
			object vec = Activator.CreateInstance(game.GetType("Game.Vec"), 1f, 2f);
			item.GetType().GetProperty("Name").SetValue(item, "axe");
			monster.GetType().GetProperty("Weapon").SetValue(monster, item);
			monster.GetType().GetProperty("Position").SetValue(monster, vec);
			script.Globals["m"] = monster;
			script.Globals["v"] = vec;

			foreach (string type in new[] { "Monster", "Vec", "Mood" })
				script.Globals[type] = game.GetType("Game." + type);

			script.DoString("function set(code, value) load(code)() return load('return ' .. value)() end");
			int failures = 0;

			for (int i = 0; i < calls.Length; i += 2)
			{
				string got;

				try
				{
					DynValue v = script.DoString("return " + calls[i], null, "c");
					got = string.Join(" ", (v.Type == DataType.Tuple ? v.Tuple : new[] { v }).Select(x => x.ToPrintString(script)));

					// Lua 5.5 shows that a number is a float; what it is depends on the binding: the previous one gives floats alone.
					if (version == LuaVersion.Lua55)
						got = Regex.Replace(got, @"(\d)\.0(?!\d)", "$1");
				}
				catch (Exception ex)
				{
					got = ex.GetType().Name + ": " + ex.Message;
				}

				// An error is compared without its position.
				if (got != calls[i + 1] && !(got.StartsWith("false ") && got.EndsWith(calls[i + 1].Substring("false ".Length))))
					failures += Wrong(name + ", " + version + ": " + calls[i] + " gives " + got + ", not " + calls[i + 1]);
			}

			return failures;
		}

		// The library before callbacks could return several results through the context, as far as the generator looks at it.
		static int CheckOldLibrary(string api)
		{
			Compilation old = Compile("MoonSharp.Interpreter", @"
				using System;
				namespace MoonSharp.Interpreter
				{
					public class MoonSharpUserDataAttribute : Attribute { } public class MoonSharpHiddenAttribute : Attribute { }
					public class MoonSharpHideMemberAttribute : Attribute { } public class MoonSharpUserDataMetamethodAttribute : Attribute { }
					public class DynValue { } public class Script { } public class CallbackArguments { } public class Table { } public class Closure { }
					public class ScriptExecutionContext { public DynValue Return(double number) { return null; } }
				}
				namespace MoonSharp.Interpreter.Interop { public class MoonSharpVisibleAttribute : Attribute { } public interface IUserDataType { } }
				namespace MoonSharp.Interpreter.Interop.StandardDescriptors.HardwiredDescriptors
				{
					public abstract class HardwiredMemberDescriptor { protected virtual object GetValueImpl(Script script, object obj, ScriptExecutionContext context) { return null; } }
				}", Platform());

			Compilation game = Generate(Compile("Game", api, Platform().Append(old.ToMetadataReference())), out var reported);
			string[] ids = reported.Select(d => d.Id).ToArray();

			return ids.SequenceEqual(new[] { "MSUD004" }) && reported[0].Severity == DiagnosticSeverity.Error && game.SyntaxTrees.Count() == 1
				? 0
				: Wrong("old library: the generator reports " + string.Join(", ", reported) + " and writes " + (game.SyntaxTrees.Count() - 1) + " files, not MSUD004 alone");
		}

		static int Wrong(string message)
		{
			Console.WriteLine(message);
			return 1;
		}

		static string Read(string file)
		{
			return File.ReadAllText(Path.Combine(AppContext.BaseDirectory, file)).Replace("\r\n", "\n");
		}

		static Compilation Generate(Compilation compilation, out System.Collections.Immutable.ImmutableArray<Diagnostic> reported)
		{
			CSharpGeneratorDriver.Create(new ISourceGenerator[] { new UserDataGenerator() }, parseOptions: s_Options)
				.RunGeneratorsAndUpdateCompilation(compilation, out compilation, out reported);
			return compilation;
		}

		static Compilation Compile(string name, string code, IEnumerable<MetadataReference> references)
		{
			return Compile(name, new[] { code }, references);
		}

		static Compilation Compile(string name, string[] code, IEnumerable<MetadataReference> references)
		{
			return CSharpCompilation.Create(name, code.Select(c => CSharpSyntaxTree.ParseText(c, s_Options)), references, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
		}

		static IEnumerable<MetadataReference> Platform()
		{
			return ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")).Split(Path.PathSeparator)
				.Where(p => Path.GetFileName(p).StartsWith("System.") || Path.GetFileName(p) is "netstandard.dll" or "mscorlib.dll").Select(p => MetadataReference.CreateFromFile(p));
		}

		static IEnumerable<MetadataReference> Library()
		{
			return Platform().Append(MetadataReference.CreateFromFile(typeof(Script).Assembly.Location));
		}
	}
}
