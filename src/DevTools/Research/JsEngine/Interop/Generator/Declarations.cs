using System.Collections.Generic;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;

namespace JsEngine.Generator
{
	// The exported types for a code editor, as a .d.ts file has them. In Unity's editor they are JsExports.Declarations; a player does not have the text.
	sealed partial class Writer
	{
		static readonly HashSet<string> s_Reserved = new HashSet<string>
		{
			"arguments", "await", "case", "catch", "class", "const", "continue", "debugger", "default", "delete", "do", "else", "enum", "eval", "export", "extends", "finally", "for", "function", "if", "import",
			"in", "instanceof", "new", "return", "super", "switch", "this", "throw", "try", "typeof", "var", "void", "while", "with", "yield", "let", "static", "implements", "interface", "package", "private",
			"protected", "public", "null", "true", "false", "break"
		};

		readonly StringBuilder m_Declared = new StringBuilder();

		static bool IsForEditor(Compilation compilation)
		{
			return compilation.SyntaxTrees.Any(t => t.Options.PreprocessorSymbolNames.Contains("UNITY_EDITOR"));
		}

		// Types with an empty line between them: who puts those of several assemblies together leaves out what is there twice.
		string Declarations(List<INamedTypeSymbol> exported)
		{
			foreach (INamedTypeSymbol e in exported.Where(t => t.TypeKind == TypeKind.Enum))
			{
				string name = Types.NameOf(e);
				m_Declared.Append("declare const ").Append(name).Append(": {\n");

				foreach (IFieldSymbol f in e.GetMembers().OfType<IFieldSymbol>().Where(f => f.HasConstantValue))
					m_Declared.Append("    readonly ").Append(Types.Attribute(f, "JsNameAttribute") != null ? Types.NameOf(f) : f.Name).Append(": ").Append(f.ConstantValue).Append(";\n");

				m_Declared.Append("};\ntype ").Append(name).Append(" = number;\n\n");
			}

			return m_Declared.ToString();
		}

		void BeginDeclaration(INamedTypeSymbol t)
		{
			string name = Types.NameOf(t);

			if (t.TypeKind == TypeKind.Struct)
			{
				// What a script may pass for the struct.
				string fields = string.Concat(Types.FieldsOf(t, out _).Select(f => " " + Types.NameOf(f) + ": number;"));
				m_Declared.Append("interface ").Append(name).Append("Fields {").Append(fields).Append(" }\n\n");
				m_Declared.Append("declare class ").Append(name).Append(" {\n").Append("   ").Append(fields).Append('\n');
				return;
			}

			INamedTypeSymbol above = t.BaseType;

			while (above != null && !m_Types.IsExported(above))
				above = above.BaseType;

			m_Declared.Append("declare class ").Append(name).Append(above == null ? "" : " extends " + Types.NameOf(above)).Append(" {\n");
		}

		void EndDeclaration() { m_Declared.Append("}\n\n"); }

		void DeclareNoConstructor() { m_Declared.Append("    protected constructor();\n"); }

		void Declare(string name, List<Overload> overloads)
		{
			foreach (Overload o in overloads)
			{
				IMethodSymbol m = o.Method;
				m_Declared.Append("    ").Append(m.IsStatic ? "static " : "").Append(name).Append('(').Append(string.Join(", ", m.Parameters.Select((p, k) => NameOf(p) + (k < o.Least ? ": " : "?: ") + Given(p.Type)))).Append(')')
					.Append(m.MethodKind == MethodKind.Constructor ? "" : ": " + Result(m.ReturnType)).Append(";\n");
			}
		}

		void DeclareProperty(ISymbol m, string name, ITypeSymbol type, bool reads, bool writes)
		{
			string start = "    " + (m.IsStatic ? "static " : ""), given = Given(type), result = reads ? Result(type) : null;

			if (reads && writes && given == result)
				m_Declared.Append(start).Append(name).Append(": ").Append(result).Append(";\n");
			else
			{
				// Accessors and not readonly, because the class that extends this one may have accessors too.
				if (reads)
					m_Declared.Append(start).Append("get ").Append(name).Append("(): ").Append(result).Append(";\n");

				if (writes)
					m_Declared.Append(start).Append("set ").Append(name).Append("(value: ").Append(given).Append(");\n");
			}
		}

		void DeclareEvent(IEventSymbol e, string name)
		{
			m_Declared.Append("    ").Append(e.IsStatic ? "static " : "").Append(name).Append("(listener: ").Append(Function(e.Type)).Append("): () => void;\n");
		}

		static string NameOf(IParameterSymbol p) { return s_Reserved.Contains(p.Name) ? p.Name + "_" : p.Name; }

		// What a script may pass.
		string Given(ITypeSymbol t)
		{
			switch (m_Types.KindOf(t, out _))
			{
				case Kind.Text: return "string | null";
				case Kind.Class: return Types.NameOf(t) + " | null";
				case Kind.Struct: return Types.NameOf(t) + "Fields";
				case Kind.Delegate: return "(" + Function(t) + ") | null";
				default: return Result(t);
			}
		}

		// What a script gets. That a text or an object can be null C# does not say either.
		string Result(ITypeSymbol t)
		{
			if (t.SpecialType == SpecialType.System_Void)
				return "void";

			switch (m_Types.KindOf(t, out _))
			{
				case Kind.Boolean: return "boolean";
				case Kind.Text: return "string";
				case Kind.Class:
				case Kind.Struct: return Types.NameOf(t);
				default: return "number";
			}
		}

		string Function(ITypeSymbol t)
		{
			IMethodSymbol invoke = ((INamedTypeSymbol)t).DelegateInvokeMethod;
			return "(" + string.Join(", ", invoke.Parameters.Select(p => NameOf(p) + ": " + Result(p.Type))) + ") => " + (invoke.ReturnsVoid ? "void" : Given(invoke.ReturnType));
		}
	}
}
