using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace MoonSharp.LibraryLoops
{
	/// <summary>
	/// A script stops in time and within its memory only when each loop of the standard library over the script's data
	/// asks the interrupt handler, and each buffer whose size the script chooses asks the memory limit. This reads the
	/// source of the library and finds those that do not.
	///
	///     dotnet run -c Release --project src/TestRunners/LibraryLoops              fails when one has no reason in reasons.txt
	///     dotnet run -c Release --project src/TestRunners/LibraryLoops -- list      every loop and buffer with what was found
	///
	/// A loop passes when it reports its work itself (<see cref="s_Work"/>, not in a loop inside it), when it is a for
	/// loop up to a constant, or when it goes over the arguments, which the VM has counted. An allocation passes when its size is a constant, or when its function asks the limit
	/// (<see cref="s_Memory"/>) before it. Every other one needs a line "File Function: code | reason" in reasons.txt, and
	/// a line that fits nothing any more fails too. It reads the syntax only: whether the report counts enough is for
	/// the reader of the change, and for the tests of the limits.
	/// </summary>
	static class Program
	{
		static readonly string[] s_Folders = { "CoreLib", "Loaders", "Serialization/Json", "Interop/LuaStateInterop" };

		// Methods that give the interrupt handler its turn, or count for its next one.
		static readonly HashSet<string> s_Work = new HashSet<string> { "LibraryWork", "StringWork", "KeyWork", "AddLibraryWork", "WorkInCall" };

		static readonly HashSet<string> s_Memory = new HashSet<string> { "CheckBuffer", "CheckResults", "CheckPathList", "CountPath", "Charge", "ChargeString" };

		// Methods of one file that call one of those each time, or for every some of their calls.
		static readonly Dictionary<string, string[]> s_WorkIn = new Dictionary<string, string[]>
		{
			["JsonTableConverter.cs"] = new[] { "CountWork" },
			["LoadModule.cs"] = new[] { "CountPath" },
			["LuaFormatter.cs"] = new[] { "Work" },
			["LuaPatternCode.cs"] = new[] { "Report", "Step", "TableWork" },
			["LuaPatterns.cs"] = new[] { "Step", "Match" },
			["ScriptLoaderBase.cs"] = new[] { "CountPath" },
			["TableLibrary55.cs"] = new[] { "LessThan" },
			["TableModule.cs"] = new[] { "LessThan" },
		};

		static string Here([CallerFilePath] string file = null) { return Path.GetDirectoryName(file); }

		sealed class Place
		{
			public string Key, Where, Found; // Found: null when nothing speaks for it
		}

		static int Main(string[] args)
		{
			string library = Path.Combine(Here(), "../../MoonSharp.Interpreter");
			var places = s_Folders.SelectMany(f => Directory.GetFiles(Path.Combine(library, f), "*.cs", SearchOption.AllDirectories))
				.OrderBy(f => f, StringComparer.Ordinal).SelectMany(Read).ToList();

			if (args.Length > 0 && args[0] == "list")
			{
				places.ForEach(p => Console.WriteLine(p.Where + " " + p.Key + " => " + (p.Found ?? "?")));
				return 0;
			}

			var reasons = new Dictionary<string, string>();
			int failed = 0;
			foreach (string line in File.ReadAllLines(Path.Combine(Here(), "reasons.txt")).Where(l => l.Length > 0 && l[0] != '#'))
			{
				int bar = line.LastIndexOf(" | ", StringComparison.Ordinal);
				if (bar < 0 || line.Length - bar < 10 || !reasons.TryAdd(line.Substring(0, bar), line.Substring(bar + 3)))
				{
					Console.WriteLine("no reason, or there twice: " + line);
					failed++;
				}
			}

			var open = places.Where(p => p.Found == null).ToList();
			foreach (Place p in open.Where(p => !reasons.ContainsKey(p.Key)))
			{
				Console.WriteLine(p.Where + ": " + p.Key);
				failed++;
			}
			foreach (string key in reasons.Keys.Except(open.Select(p => p.Key)))
			{
				Console.WriteLine("reasons.txt has what is not there any more: " + key);
				failed++;
			}

			Console.WriteLine(failed == 0 ? "LIBRARY_LOOPS_PASS: " + places.Count + " loops and buffers, " + open.Count + " of them by reasons.txt"
				: "LIBRARY_LOOPS_FAIL: " + failed + ". Can a script make it long or large? Then report the work (LibraryWork) or ask the limit (CheckBuffer,\n"
					+ "Charge) in it, with a test. If not, write why into src/TestRunners/LibraryLoops/reasons.txt.");
			return failed == 0 ? 0 : 1;
		}

		static IEnumerable<Place> Read(string path)
		{
			SyntaxTree tree = CSharpSyntaxTree.ParseText(File.ReadAllText(path));
			var constants = tree.GetRoot().DescendantNodes().OfType<VariableDeclarationSyntax>()
				.Where(d => d.Parent is FieldDeclarationSyntax f && f.Modifiers.Any(SyntaxKind.ConstKeyword)
					|| d.Parent is LocalDeclarationStatementSyntax l && l.IsConst)
				.SelectMany(d => d.Variables).Select(v => v.Identifier.Text).ToHashSet();
			var work = s_WorkIn.TryGetValue(Path.GetFileName(path), out string[] own) ? s_Work.Concat(own).ToHashSet() : s_Work;

			foreach (SyntaxNode node in tree.GetRoot().DescendantNodes())
			{
				string found, code;

				if (Header(node) is string header)
				{
					code = header;
					found = Own(node).Any(n => Called(n, work)) ? "reports"
						: node is ForStatementSyntax f && f.Condition is BinaryExpressionSyntax b && Constant(b.Right, constants) && Constant(Start(f), constants) ? "constant"
						: node is ForStatementSyntax g && Regex.IsMatch(g.Condition + "", @"^\w+ < args\.Count$") ? "arguments" : null;
				}
				else if (Size(node) is ExpressionSyntax size)
				{
					code = node.ToString();
					found = Constant(size, constants) ? "constant" : Regex.IsMatch(size.ToString(), @"^args\.Count( [+-] \w+)?$") ? "arguments"
						: Function(node).DescendantNodes().Any(n => n.SpanStart < node.SpanStart && Called(n, s_Memory)) ? "asks" : null;
				}
				else
				{
					continue;
				}

				yield return new Place
				{
					Key = Path.GetFileName(path) + " " + Name(node) + ": " + Regex.Replace(code, @"\s+", " "),
					Where = Path.GetFileName(path) + ":" + (node.GetLocation().GetLineSpan().StartLinePosition.Line + 1),
					Found = found,
				};
			}
		}

		// What a loop says before its body, or null for another node.
		static string Header(SyntaxNode node)
		{
			switch (node)
			{
				case ForStatementSyntax f: return "for (" + (f.Declaration?.ToString() ?? f.Initializers.ToString()) + "; " + f.Condition + "; " + f.Incrementors + ")";
				case CommonForEachStatementSyntax e: return e.ToString().Substring(0, e.CloseParenToken.Span.End - e.SpanStart);
				case WhileStatementSyntax w: return "while (" + w.Condition + ")";
				case DoStatementSyntax d: return "do while (" + d.Condition + ")";
				case GotoStatementSyntax g when g.IsKind(SyntaxKind.GotoStatement) && Label(g) < g.SpanStart: return g.ToString();
				default: return null;
			}
		}

		static int Label(GotoStatementSyntax g)
		{
			LabeledStatementSyntax label = Function(g).DescendantNodes().OfType<LabeledStatementSyntax>().FirstOrDefault(l => l.Identifier.Text == g.Expression?.ToString());
			return label != null ? label.SpanStart : int.MaxValue;
		}

		// The nodes of a loop without those of the loops and functions inside it, which may not run.
		static IEnumerable<SyntaxNode> Own(SyntaxNode loop)
		{
			return loop.DescendantNodes(n => n == loop || Header(n) == null && !(n is AnonymousFunctionExpressionSyntax) && !(n is LocalFunctionStatementSyntax));
		}

		static bool Called(SyntaxNode node, HashSet<string> names)
		{
			return node is InvocationExpressionSyntax call && names.Contains(call.Expression is MemberAccessExpressionSyntax m ? m.Name.Identifier.Text : call.Expression.ToString());
		}

		// The size that an allocation is given, or null for another node.
		static ExpressionSyntax Size(SyntaxNode node)
		{
			if (node is ArrayCreationExpressionSyntax a && a.Initializer == null)
				return a.Type.RankSpecifiers[0].Sizes[0];

			if (node is ObjectCreationExpressionSyntax o && o.ArgumentList != null)
			{
				string type = Regex.Replace(o.Type.ToString(), "<.*", "").Split('.').Last();
				if (type == "string" || type == "String")
					return o.ArgumentList.Arguments.Last().Expression;
				if (type == "StringBuilder" || type == "List" || type == "Dictionary" || type == "HashSet" || type == "KeySet" || type == "MemoryStream" || type == "Stack" || type == "Queue")
					return o.ArgumentList.Arguments.FirstOrDefault()?.Expression;
			}

			if (node is InvocationExpressionSyntax call && call.Expression is MemberAccessExpressionSyntax m)
			{
				string name = m.Name.Identifier.Text;
				if (name == "PadLeft" || name == "PadRight" || name == "Resize" || name == "EnsureCapacity" || name == "Repeat"
					|| name == "Append" && call.ArgumentList.Arguments.Count == 2 && m.Expression.ToString() != "LongText")
					return call.ArgumentList.Arguments.OrderBy(x => name == "Append" || name == "Repeat" || name == "Resize" ? 1 : 0).Select(x => x.Expression)
						.ElementAt(name == "Append" || name == "Repeat" || name == "Resize" ? 1 : 0);
			}

			return null;
		}

		static bool Constant(SyntaxNode node, HashSet<string> constants)
		{
			switch (node)
			{
				case LiteralExpressionSyntax _: return true;
				case IdentifierNameSyntax i: return constants.Contains(i.Identifier.Text);
				case BinaryExpressionSyntax b: return Constant(b.Left, constants) && Constant(b.Right, constants);
				case PrefixUnaryExpressionSyntax u: return Constant(u.Operand, constants);
				default: return false;
			}
		}

		static SyntaxNode Start(ForStatementSyntax f)
		{
			return f.Declaration != null && f.Declaration.Variables.Count == 1 ? f.Declaration.Variables[0].Initializer?.Value : null;
		}

		static SyntaxNode Function(SyntaxNode node)
		{
			return node.Ancestors().First(n => n is BaseMethodDeclarationSyntax || n is AccessorDeclarationSyntax || n is LocalFunctionStatementSyntax || n is BaseTypeDeclarationSyntax || n is PropertyDeclarationSyntax);
		}

		static string Name(SyntaxNode node)
		{
			return string.Join(".", node.Ancestors().Reverse().Select(n =>
				n is MethodDeclarationSyntax m ? m.Identifier.Text : n is ConstructorDeclarationSyntax c ? c.Identifier.Text : n is PropertyDeclarationSyntax p ? p.Identifier.Text
				: n is LocalFunctionStatementSyntax l ? l.Identifier.Text : n is ConversionOperatorDeclarationSyntax || n is OperatorDeclarationSyntax ? "operator"
				: n is TypeDeclarationSyntax t && t.Parent is TypeDeclarationSyntax ? t.Identifier.Text : null).Where(n => n != null).DefaultIfEmpty("(field)"));
		}
	}
}
