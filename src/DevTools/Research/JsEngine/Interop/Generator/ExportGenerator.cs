using System.Collections.Generic;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace JsEngine.Generator
{
	// Writes the class JsExports and a JsClass for each exported type (README.md).
	[Generator]
	public sealed class ExportGenerator : ISourceGenerator
	{
		static readonly DiagnosticDescriptor s_Member = new DiagnosticDescriptor("JSX001", "A member is not there for scripts",
			"'{0}' is not there for scripts: {1}; [JsHidden] says that this is meant", "JsEngine", DiagnosticSeverity.Warning, true);
		static readonly DiagnosticDescriptor s_Type = new DiagnosticDescriptor("JSX002", "A type cannot be exported", "'{0}' cannot be exported: {1}", "JsEngine", DiagnosticSeverity.Error, true);
		static readonly DiagnosticDescriptor s_Foreign = new DiagnosticDescriptor("JSX003", "Members of a type of another assembly are not there for scripts",
			"{0} has members that are not there for scripts: {1}", "JsEngine", DiagnosticSeverity.Info, true);

		// Global names of JavaScript that a type with the same name would hide.
		static readonly HashSet<string> s_Taken = new HashSet<string>
		{
			"Object", "Function", "Array", "String", "Number", "Boolean", "Symbol", "BigInt", "Date", "Math", "JSON", "Reflect", "Proxy", "Promise", "RegExp", "Map", "Set", "WeakMap", "WeakSet", "WeakRef",
			"FinalizationRegistry", "Iterator", "Error", "TypeError", "RangeError", "SyntaxError", "ReferenceError", "EvalError", "URIError", "AggregateError", "ArrayBuffer", "DataView", "NaN", "Infinity", "console"
		};

		public void Initialize(GeneratorInitializationContext context) { }

		public void Execute(GeneratorExecutionContext context)
		{
			Compilation compilation = context.Compilation;

			if (compilation.GetTypeByMetadataName("JsEngine.Generated.JsClass") == null)
				return;

			var types = new Types();

			types.ReadAssembly(compilation.Assembly, true);

			foreach (IAssemblySymbol other in compilation.SourceModule.ReferencedAssemblySymbols)
				types.ReadAssembly(other, false);

			Find(compilation.Assembly.GlobalNamespace, types.Exported);

			if (types.Exported.Count == 0)
				return;

			var writer = new Writer(types, (member, reason) => Report(context, member, reason));
			var ready = new List<INamedTypeSymbol>();
			var names = new Dictionary<string, INamedTypeSymbol>();

			foreach (INamedTypeSymbol t in types.Elsewhere)
				if (t.TypeKind != TypeKind.Delegate)
					names[types.NameOf(t)] = t;

			foreach (INamedTypeSymbol t in types.Exported.OrderBy(t => t.ToDisplayString(), System.StringComparer.Ordinal).ToList())
			{
				string reason = null;

				if (t.IsGenericType && t.TypeKind != TypeKind.Delegate)
					reason = "generic types are not there yet";
				else if (!compilation.IsSymbolAccessibleWithin(t, compilation.Assembly))
					reason = "generated code cannot reach it";
				else if (t.TypeKind == TypeKind.Struct || t.TypeKind == TypeKind.Delegate)
					types.KindOf(t, out reason);

				if (reason == null && t.TypeKind != TypeKind.Delegate && s_Taken.Contains(types.NameOf(t)))
					reason = "scripts have a " + types.NameOf(t) + " of JavaScript; give it another name with [JsName] or JsExport's Name";

				if (reason == null && t.TypeKind != TypeKind.Delegate)
				{
					if (names.TryGetValue(types.NameOf(t), out INamedTypeSymbol first) && !SymbolEqualityComparer.Default.Equals(first, t))
					{
						// At both, since nobody knows which one is to change.
						reason = Twice(types.NameOf(t), t, first);

						if (Place(first) != null)
							context.ReportDiagnostic(Diagnostic.Create(s_Type, Place(first), first.ToDisplayString(), Twice(types.NameOf(t), first, t)));
					}
					else
						names[types.NameOf(t)] = t;
				}

				if (reason == null && types.Only.TryGetValue(t, out HashSet<string> only))
				{
					string missing = only.FirstOrDefault(name => !t.GetMembers(name ?? "").Any());

					if (missing != null)
						reason = "Only names '" + missing + "', which it does not declare itself";
				}

				if (reason != null)
					context.ReportDiagnostic(Diagnostic.Create(s_Type, Place(t), t.ToDisplayString(), reason));
				else if (t.TypeKind != TypeKind.Delegate)
					ready.Add(t);
			}

			// A base class before those that extend it.
			ready = ready.OrderBy(Depth).ToList();
			context.AddSource("JsExports.g.cs", SourceText.From(writer.Write(ready, compilation), Encoding.UTF8));

			foreach (KeyValuePair<string, List<string>> left in m_Foreign)
				context.ReportDiagnostic(Diagnostic.Create(s_Foreign, null, left.Key, string.Join("; ", left.Value)));

			m_Foreign.Clear();
		}

		static string Twice(string name, INamedTypeSymbol here, INamedTypeSymbol other)
		{
			string file = Place(other) != null ? Place(other).SourceTree.FilePath.Replace('\\', '/') : "the assembly " + other.ContainingAssembly.Name;
			return other.ToDisplayString() + " in " + file + " also has the name " + name + " for scripts: put [JsName(\"..\")] with another name at one of the two";
		}

		readonly Dictionary<string, List<string>> m_Foreign = new Dictionary<string, List<string>>();

		static int Depth(INamedTypeSymbol t)
		{
			int depth = 0;

			for (INamedTypeSymbol b = t.BaseType; b != null; b = b.BaseType)
				depth++;

			return depth;
		}

		static void Add(List<INamedTypeSymbol> list, INamedTypeSymbol t)
		{
			if (!list.Contains(t, SymbolEqualityComparer.Default))
				list.Add(t);
		}

		static void Find(INamespaceOrTypeSymbol where, List<INamedTypeSymbol> found)
		{
			foreach (ISymbol s in where.GetMembers())
			{
				if (s is INamedTypeSymbol t && Types.Attribute(t, "JsExportAttribute") != null)
					Add(found, t);

				if (s is INamespaceOrTypeSymbol inner)
					Find(inner, found);
			}
		}

		void Report(GeneratorExecutionContext context, ISymbol member, string reason)
		{
			if (Place(member) != null)
			{
				context.ReportDiagnostic(Diagnostic.Create(s_Member, Place(member), member.ToDisplayString(), reason));
				return;
			}

			// Nobody can change a type of another assembly: one line for all.
			string type = member.ContainingType.ToDisplayString();

			if (!m_Foreign.TryGetValue(type, out List<string> lines))
				m_Foreign[type] = lines = new List<string>();

			lines.Add(member.Name + " (" + reason + ")");
		}

		static Location Place(ISymbol s) { return s.Locations.FirstOrDefault(l => l.IsInSource); }
	}
}
