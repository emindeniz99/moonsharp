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

		public void Initialize(GeneratorInitializationContext context) { }

		public void Execute(GeneratorExecutionContext context)
		{
			Compilation compilation = context.Compilation;

			if (compilation.GetTypeByMetadataName("JsEngine.Generated.JsClass") == null)
				return;

			var types = new Types();

			foreach (INamedTypeSymbol t in TypesOf(compilation.Assembly))
				Add(types.Exported, t);

			// Such as those of Unity, which JsEngine.Unity exports: our members may have them, and AddTo of that assembly adds them.
			foreach (IAssemblySymbol other in compilation.SourceModule.ReferencedAssemblySymbols)
				if (other.Modules.Any(m => m.ReferencedAssemblies.Any(r => r.Name == "JsEngine")))
					types.Elsewhere.UnionWith(TypesOf(other));

			Find(compilation.Assembly.GlobalNamespace, types.Exported);

			if (types.Exported.Count == 0)
				return;

			var writer = new Writer(types, (member, reason) => Report(context, member, reason));
			var ready = new List<INamedTypeSymbol>();
			var names = new Dictionary<string, INamedTypeSymbol>();

			foreach (INamedTypeSymbol t in types.Exported.OrderBy(t => t.ToDisplayString(), System.StringComparer.Ordinal).ToList())
			{
				string reason = null;

				if (t.IsGenericType && t.TypeKind != TypeKind.Delegate)
					reason = "generic types are not there yet";
				else if (!compilation.IsSymbolAccessibleWithin(t, compilation.Assembly))
					reason = "generated code cannot reach it";
				else if (t.TypeKind != TypeKind.Delegate && Types.OfJavaScript.Contains(Types.NameOf(t)))
					reason = "JavaScript has a " + Types.NameOf(t) + " of its own; [JsName] gives it another name";
				else if (t.TypeKind == TypeKind.Struct || t.TypeKind == TypeKind.Delegate)
					types.KindOf(t, out reason);

				if (reason == null && t.TypeKind != TypeKind.Delegate)
				{
					if (names.TryGetValue(Types.NameOf(t), out INamedTypeSymbol first))
						reason = first.ToDisplayString() + " has the same name for scripts; [JsName] gives it another one";
					else
						names[Types.NameOf(t)] = t;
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

		readonly Dictionary<string, List<string>> m_Foreign = new Dictionary<string, List<string>>();

		// The types that an assembly names in its attributes.
		static IEnumerable<INamedTypeSymbol> TypesOf(IAssemblySymbol assembly)
		{
			return assembly.GetAttributes().Where(a => a.AttributeClass != null && a.AttributeClass.ToDisplayString() == "JsEngine.JsExportAttribute" && a.ConstructorArguments.Length == 1)
				.SelectMany(a => a.ConstructorArguments[0].Values).Select(v => v.Value).OfType<INamedTypeSymbol>();
		}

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
