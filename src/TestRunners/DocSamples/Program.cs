using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using MoonSharp.Interpreter;

namespace DocSamples
{
	/// <summary>
	/// Compiles and runs the samples of README.md and docs/*.md. Each runs in a process of its own, since the types
	/// that one registers stay registered. What a sample leaves out (a variable, a class of the reader's, a file) is in
	/// Contexts.cs, under the name of its document and its number among the samples of that language there.
	///
	/// - C#: compiled with the references of this project and the source generator, and run.
	/// - Both C# and Lua run twice, with Lua 5.5 and with Lua 5.2 as the default of the process: a reader has one or the other.
	/// - Lua: run. A line "print(...)   -- now: x" or "--> x" must print x.
	/// - JSON: read. Shell: the files of the repository that it names must exist.
	/// - A text that shows what a program prints: a program of Contexts.cs must print it. The others are listed.
	/// </summary>
	static class Program
	{
		static readonly Dictionary<string, string> s_Samples = new Dictionary<string, string>(); // by the names of Contexts.cs

		static int Main(string[] args)
		{
			if (args.Length == 3)
			{
				Script.DefaultOptions.LanguageVersion = args[2] == "5.2" ? LuaVersion.Lua52 : LuaVersion.Lua55;
				return args[0] == "--run-cs" ? RunAssembly(args[1]) : RunLua(args[1], args[0]);
			}

			string root = AppContext.BaseDirectory;
			while (!File.Exists(Path.Combine(root, "AGENTS.md")))
				root = Path.GetDirectoryName(root) ?? throw new InvalidOperationException("run it inside the repository");

			string work = Directory.CreateTempSubdirectory("doc-samples").FullName;
			int ok = 0, failed = 0;
			var others = new List<string>();
			var unused = new HashSet<string>(Contexts.All.Keys);

			foreach (string file in Directory.GetFiles(Path.Combine(root, "docs"), "*.md").Append(Path.Combine(root, "README.md")).OrderBy(f => f, StringComparer.Ordinal))
			{
				string doc = Path.GetFileName(file);
				string text = File.ReadAllText(file).Replace("\r\n", "\n");
				var count = new Dictionary<string, int>();

				foreach (Match m in Regex.Matches(text, @"^(?<indent> *)```(?<lang>[^\n]*)\n(?<code>.*?)^\k<indent>```", RegexOptions.Multiline | RegexOptions.Singleline))
				{
					string lang = m.Groups["lang"].Value.ToLowerInvariant() switch { "c#" => "csharp", "bash" => "sh", var l => l };
					count[lang] = count.GetValueOrDefault(lang) + 1;
					string key = doc + " " + lang + " " + count[lang];
					unused.Remove(key);

					string code = Regex.Replace(m.Groups["code"].Value, "^" + m.Groups["indent"].Value, "", RegexOptions.Multiline);
					s_Samples[key] = code;

					if (args.Length > 0 && !doc.Contains(args[0]))
						continue;

					string where = "docs/".Substring(doc == "README.md" ? 5 : 0) + doc + ":" + (text.Take(m.Index).Count(c => c == '\n') + 1) + " (" + key + ")";
					Context context = Contexts.All.GetValueOrDefault(key) ?? new Context();
					string error;

					if (context.Skip != null || !(lang is "csharp" or "lua" or "json" or "sh" || context.Program != null))
					{
						others.Add(where + ": " + (context.Skip ?? "no check for " + (lang.Length > 0 ? lang : "plain text")));
						continue;
					}

					try
					{
						error = lang switch
						{
							_ when context.Program != null => CheckText(code, context, work),
							_ when context.Generated != null => CheckGenerated(code, context),
							"csharp" => CheckCSharp(code, context, work),
							"lua" => CheckLua(code, context, work),
							"json" => CheckJson(code),
							_ => CheckShell(code, root),
						};
					}
					catch (Exception ex)
					{
						error = ex.ToString();
					}

					if (error == null)
						ok++;
					else
					{
						failed++;
						Console.WriteLine("FAIL  " + where + "\n" + error.TrimEnd() + "\n");
					}
				}
			}

			if (args.Length == 0)
				foreach (string key in unused)
				{
					failed++;
					Console.WriteLine("FAIL  Contexts.cs has a context for " + key + ", which does not exist");
				}

			Directory.Delete(work, true);

			foreach (string line in others)
				Console.WriteLine("not run: " + line);

			Console.WriteLine("doc samples: " + ok + " ok, " + failed + " failed, " + others.Count + " not run");
			return failed == 0 && ok > 0 ? 0 : 1;
		}

		// A text that a program prints, up to "...". Of "before: x now: y" that is y.
		static string CheckText(string code, Context context, string work)
		{
			int now = code.IndexOf("now:"), rest = code.IndexOf("...");
			context.Output = Unspaced(code.Substring(Math.Max(now, 0), (rest < 0 ? code.Length : rest) - Math.Max(now, 0)));
			return CheckCSharp(context.Program, context, work);
		}

		static string Unspaced(string s)
		{
			return string.Join("\n", s.Trim().Split('\n').Select(Words)) + (s.EndsWith("\n") ? "\n" : "");
		}

		static string CheckGenerated(string code, Context context)
		{
			var types = CSharpSyntaxTree.ParseText("using MoonSharp.Interpreter; " + context.Generated, new CSharpParseOptions(LanguageVersion.CSharp9));
			Compilation compilation = CSharpCompilation.Create("Sample", new[] { types }, References(), new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
			CSharpGeneratorDriver.Create(new ISourceGenerator[] { new MoonSharp.SourceGenerator.UserDataGenerator() }, parseOptions: (CSharpParseOptions)types.Options)
				.RunGeneratorsAndUpdateCompilation(compilation, out compilation, out _);

			// Without the comments of the sample, and "global::" in what it leaves short.
			Func<string, string> bare = s => Regex.Replace(Regex.Replace(s, "//[^\n]*", "").Replace("global::", ""), @"\s+|case \d+:", "");
			string written = string.Join("\n", compilation.SyntaxTrees.Skip(1));
			return bare(written).Contains(bare(code)) ? null : "the generator writes something else:\n" + written;
		}

		static IEnumerable<MetadataReference> References()
		{
			return ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")).Split(Path.PathSeparator)
				.Where(p => !p.Contains("CodeAnalysis")).Select(p => MetadataReference.CreateFromFile(p));
		}

		static string CheckCSharp(string code, Context context, string work)
		{
			var options = new CSharpParseOptions(LanguageVersion.CSharp9);

			// A sample is statements, types or both, with or without usings. A program has them in one order.
			var usings = new StringBuilder();
			foreach (string ns in new[] { "System", "System.Collections.Generic", "System.IO", "System.Linq", "MoonSharp.Interpreter" })
				usings.AppendLine("using " + ns + ";");

			string text = context.WithText == null ? "" : "string text = " + SyntaxFactory.Literal(s_Samples[context.WithText]) + ";\n";
			var statements = new StringBuilder(text + context.Before + "\n");
			var types = new StringBuilder();
			var attributes = new StringBuilder();

			foreach (string part in new[] { s_Samples.GetValueOrDefault(context.With ?? "") ?? "", code })
			{
				var unit = CSharpSyntaxTree.ParseText(part, options).GetCompilationUnitRoot();

				foreach (var u in unit.Usings)
					if (!usings.ToString().Contains(u.WithoutTrivia().ToString()))
						usings.AppendLine(u.WithoutTrivia().ToString());

				foreach (var a in unit.AttributeLists)
					attributes.AppendLine(a.ToFullString());

				foreach (var m in unit.Members)
					(m is GlobalStatementSyntax ? statements : types).AppendLine(m.ToFullString());
			}

			string source = usings + context.Usings + "\n" + attributes + statements + "\n" + context.After + "\n;\n" + types + "\n" + context.Types;

			if (context.Port != null)
			{
				if (!source.Contains("(" + context.Port + ")"))
					return "does not open port " + context.Port;

				source = source.Replace("(" + context.Port + ")", "(0)");
			}

			Compilation compilation = CSharpCompilation.Create("Sample", new[] { CSharpSyntaxTree.ParseText(source, options) }, References(),
				new CSharpCompilationOptions(OutputKind.ConsoleApplication));
			CSharpGeneratorDriver.Create(new ISourceGenerator[] { new MoonSharp.SourceGenerator.UserDataGenerator() }, parseOptions: options)
				.RunGeneratorsAndUpdateCompilation(compilation, out compilation, out var warnings);

			string path = Path.Combine(work, "Sample.dll");
			var result = compilation.Emit(path);

			if (!result.Success)
				return string.Join("\n", result.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).Take(5)) + "\n" + source;

			if (context.Warning != null && (warnings.Length != 1 || !warnings[0].GetMessage().Contains(context.Warning)))
				return "expected one warning, \"" + context.Warning + "\", got " + warnings.Length + ":\n" + string.Join("\n", warnings);

			return Execute("--run-cs", path, context, work, null);
		}

		static string CheckLua(string code, Context context, string work)
		{
			// "f(x)   -- before: ... now: y" is a call that gives y, or an error.
			string shown = Regex.Replace(code, @"^(?!print\()([\w.:]+\(.*?\)) *(?=-- ?before:.*now:)", "show(function() return $1 end) ", RegexOptions.Multiline);
			string path = Path.Combine(work, "sample.lua");
			File.WriteAllText(path, context.Before + shown + context.After);

			var expected = Regex.Matches(code, @"(?:-->|\bnow:)(?<out>[^\n]*)").Select(m => Words(m.Groups["out"].Value)).ToList();
			return Execute(context.Luau ? "--run-luau" : context.Objects ? "--run-objects" : "--run-lua", path, context, work, context.Unchecked ? null : expected);
		}

		// An error is compared without its position.
		static bool Same(string expected, string printed)
		{
			return expected.StartsWith("error ") ? printed.StartsWith("error ") && printed.Contains(expected.Substring(6)) : printed == expected;
		}

		static string Words(string s)
		{
			return Regex.Replace(s.Replace("\"", ""), @"\s+", " ").Trim();
		}

		static string Execute(string mode, string path, Context context, string work, List<string> expected)
		{
			return (context.Only == "5.2" ? null : Execute(mode, path, "5.5", context.Output, context, work, expected))
				?? (context.Only == "5.5" ? null : Execute(mode, path, "5.2", context.Output52 ?? context.Output, context, work, expected));
		}

		static string Execute(string mode, string path, string version, string wanted, Context context, string work, List<string> expected)
		{
			foreach (var file in context.Files)
			{
				string target = Path.Combine(work, file.Key);
				Directory.CreateDirectory(Path.GetDirectoryName(target));
				File.WriteAllText(target, file.Value);
			}

			var start = new ProcessStartInfo("dotnet") { WorkingDirectory = work, RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true };
			start.ArgumentList.Add(typeof(Program).Assembly.Location);
			start.ArgumentList.Add(mode);
			start.ArgumentList.Add(path);
			start.ArgumentList.Add(version);

			using (Process p = Process.Start(start))
			{
				p.StandardInput.Close();
				var error = p.StandardError.ReadToEndAsync();
				var output = p.StandardOutput.ReadToEndAsync();

				if (!p.WaitForExit(30000))
				{
					p.Kill(true);
					return "still running after 30 s, Lua " + version;
				}

				if (p.ExitCode != 0)
					return "Lua " + version + ": " + error.Result + output.Result;

				if (wanted != null && !(context.Program != null ? Unspaced(output.Result) : output.Result).Contains(wanted))
					return "Lua " + version + ": expected the output \"" + wanted + "\", got:\n" + output.Result;

				if (expected == null)
					return null;

				expected.RemoveAll(l => l.Length == 0);
				List<string> lines = output.Result.Split('\n').Select(Words).Where(l => l.Length > 0).ToList();
				return lines.Count == expected.Count && lines.Zip(expected, (l, e) => Same(e, l)).All(same => same) ? null : "Lua " + version + ": the comments say:\n  " + string.Join("\n  ", expected) + "\nit prints:\n  " + string.Join("\n  ", lines);
			}
		}

		static int RunAssembly(string path)
		{
			MethodInfo main = Assembly.LoadFrom(path).EntryPoint;
			main.Invoke(null, BindingFlags.DoNotWrapExceptions, null, main.GetParameters().Length == 0 ? null : new object[] { new string[0] }, null);
			return 0;
		}

		static int RunLua(string path, string mode)
		{
			var script = new Script(CoreModules.Preset_Complete);
			script.DoString(@"function show(f)
				local r = table.pack(pcall(f))
				if r[1] then print(table.unpack(r, 2, r.n)) else print('error ' .. r[2]) end
			end");

			if (mode == "--run-objects")
				Objects.AddTo(script);

			if (mode == "--run-luau")
				script.Options.LuauFeatures = LuauFeatures.All;

			script.DoString(File.ReadAllText(path), null, "main");
			return 0;
		}

		static string CheckJson(string code)
		{
			// A fence may hold several values, one after another. "..." stands for the reader's own.
			var reader = new Utf8JsonReader(Encoding.UTF8.GetBytes("[" + Regex.Replace(code.Trim(), @"\}\s*\n\{", "},{").Replace("[...]", "[]") + "]"));
			while (reader.Read()) { }
			return null;
		}

		static string CheckShell(string code, string root)
		{
			// Paths from the root or, after "cd", from there.
			string folder = root;
			var missing = new List<string>();

			foreach (string line in code.Split('\n').Where(l => !l.TrimStart().StartsWith("#")))
			{
				Match cd = Regex.Match(line, @"^\s*\(?cd ([^\s&;)]+)");
				string at = folder;

				foreach (Match m in Regex.Matches(line, @"(?<![\w/.-])(?:src|tools|docs)/[\w./-]+"))
					if (!Regex.IsMatch(m.Value, @"/(bin|obj|build|target)(/|$)") && !File.Exists(Path.Combine(at, m.Value)) && !Directory.Exists(Path.Combine(at, m.Value)))
						missing.Add(m.Value);

				if (cd.Success && !line.TrimStart().StartsWith("("))
					folder = Path.Combine(folder, cd.Groups[1].Value);
			}

			return missing.Count == 0 ? null : "not in the repository: " + string.Join(", ", missing);
		}
	}
}
