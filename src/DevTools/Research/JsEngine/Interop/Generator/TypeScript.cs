using System.Collections.Generic;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;

namespace JsEngine.Generator
{
	// The types of what is exported, for who writes scripts in TypeScript: the text of a .d.ts file.
	sealed class TypeScript
	{
		readonly Types m_Types;
		readonly StringBuilder m_Out = new StringBuilder();

		public TypeScript(Types types) { m_Types = types; }

		public override string ToString() { return m_Out.ToString(); }

		static readonly HashSet<string> s_Reserved = new HashSet<string>
		{
			"function", "var", "let", "with", "yield", "await", "arguments", "eval", "delete", "export", "import", "instanceof", "debugger", "super", "extends", "package", "implements",
			"in", "new", "typeof", "default", "this", "class", "enum", "null", "void", "case", "switch", "for", "if", "else", "do", "while", "return", "try", "catch", "finally", "throw", "break", "continue", "const",
			"true", "false", "static", "interface", "private", "protected", "public"
		};

		static string Name(IParameterSymbol p) { return s_Reserved.Contains(p.Name) ? p.Name + "_" : p.Name; }

		// A member can have any name.
		static string Key(string name) { return name.All(c => char.IsLetterOrDigit(c) || c == '_' || c == '$') && !char.IsDigit(name[0]) ? name : Types.Quote(name); }

		static string Static(ISymbol m) { return m.IsStatic ? "static " : ""; }

		void Line(string text) { m_Out.Append(text).Append('\n'); }

		// given: what a script gives to C#, which can be more than what it gets: a list that nobody changes, an object with the fields of a struct.
		string Of(ITypeSymbol t, bool given)
		{
			ITypeSymbol element = Types.ElementOf(t);

			switch (m_Types.KindOf(t, out _))
			{
				case Kind.Number:
				case Kind.Whole:
				case Kind.Long: return "number";
				case Kind.Boolean: return "boolean";
				case Kind.Text: return "string";
				case Kind.Value: return "any";
				case Kind.Struct: return m_Types.NameOf(t) + (given ? "Like" : "");
				case Kind.Enum: return m_Types.IsExported(t) ? m_Types.NameOf(t) : "number";
				case Kind.Class: return m_Types.NameOf(t) + (given && t.NullableAnnotation != NullableAnnotation.NotAnnotated || t.NullableAnnotation == NullableAnnotation.Annotated ? " | null" : "");
				case Kind.Nullable: return Of(((INamedTypeSymbol)t).TypeArguments[0], given) + " | null";
				case Kind.List:
					string one = Of(element, given);
					return (given ? "readonly " : "") + (one.Contains(" ") ? "(" + one + ")" : one) + "[]";
				case Kind.Task:
					ITypeSymbol result = Types.AwaitedOf(t);
					return "Promise<" + (result.SpecialType == SpecialType.System_Void ? "void" : Of(result, false)) + ">";
				case Kind.Delegate:
					// What C# gives to the function is what the function gets.
					IMethodSymbol invoke = ((INamedTypeSymbol)t).DelegateInvokeMethod;
					return "(" + string.Join(", ", invoke.Parameters.Select(p => Name(p) + ": " + Of(p.Type, false))) + ") => " + (invoke.ReturnsVoid ? "void" : Of(invoke.ReturnType, true));
				default: return "unknown";
			}
		}

		public void Begin(INamedTypeSymbol t)
		{
			string name = m_Types.NameOf(t), above = "";

			for (INamedTypeSymbol b = t.BaseType; b != null && above == ""; b = b.BaseType)
				if (m_Types.IsExported(b))
					above = " extends " + m_Types.NameOf(b);

			if (t.TypeKind == TypeKind.Struct)
				Like(t);

			Line("declare class " + name + above + " {");

			if (t.TypeKind == TypeKind.Struct)
				foreach (IFieldSymbol f in Types.FieldsOf(t, out _))
					Line("\t" + Key(m_Types.NameOf(f)) + ": number;");
		}

		// What C# takes for the struct.
		void Like(INamedTypeSymbol t)
		{
			Line("interface " + m_Types.NameOf(t) + "Like { " + string.Join(" ", Types.FieldsOf(t, out _).Select(f => "readonly " + Key(m_Types.NameOf(f)) + ": number;")) + " }");
		}

		// The lines of JsExport.TypeScript.
		public void End(INamedTypeSymbol t)
		{
			AttributeData export = Types.Attribute(t, "JsExportAttribute");

			if (export != null)
				foreach (KeyValuePair<string, TypedConstant> option in export.NamedArguments)
					if (option.Key == "TypeScript" && option.Value.Value is string more)
						foreach (string line in more.Split('\n'))
							Line("\t" + line);

			Line("}\n");
		}

		string Parameters(IEnumerable<IParameterSymbol> given, int least, string more = "")
		{
			return string.Join(", ", given.Select((p, k) => Name(p) + (k >= least ? "?" : "") + ": " + Of(p.Type, true))) + (more.Length > 0 && given.Any() ? ", " : "") + more;
		}

		public void Constructor(IEnumerable<IParameterSymbol> given, int least) { Line("\tconstructor(" + Parameters(given, least) + ");"); }
		public void NoConstructor() { Line("\tprotected constructor();"); }

		// more: ref and out.
		public void Method(IMethodSymbol m, string name, IEnumerable<IParameterSymbol> given, int least, IEnumerable<ITypeSymbol> more)
		{
			var results = more.ToList();

			if (!m.ReturnsVoid)
				results.Insert(0, m.ReturnType);

			string result = results.Count == 0 ? "void" : results.Count == 1 ? Of(results[0], false) : "[" + string.Join(", ", results.Select(r => Of(r, false))) + "]";
			bool isStruct = results.Count == 1 && m_Types.KindOf(results[0], out _) == Kind.Struct;
			// The object for the result is the argument after all others, so it can be left out only if they cannot.
			Line("\t" + Static(m) + Key(name) + "(" + Parameters(given, least, isStruct && least == given.Count() ? "into?: " + result : "") + "): " + result + ";");
		}

		public void Property(ISymbol m, string name, ITypeSymbol type, bool reads, bool writes, string into)
		{
			string get = Of(type, false), set = Of(type, true), key = Key(name);

			if (m_Types.KindOf(type, out _) == Kind.List)
				get = "readonly " + get;

			if (reads && (!writes || get == set))
				Line("\t" + Static(m) + (writes ? "" : "readonly ") + key + ": " + get + ";");
			else
			{
				if (reads)
					Line("\t" + Static(m) + "get " + key + "(): " + get + ";");

				Line("\t" + Static(m) + "set " + key + "(value: " + set + ");");
			}

			if (into != null)
				Line("\t" + Static(m) + into + "(into?: " + get + "): " + get + ";");
		}

		public void Event(ISymbol e, string name, ITypeSymbol type) { Line("\t/** Gives the function that takes f away again. */\n\t" + Static(e) + Key(name) + "(f: " + Of(type, true) + "): () => void;"); }

		public void Enum(INamedTypeSymbol e, IEnumerable<KeyValuePair<string, object>> values)
		{
			Line("declare enum " + m_Types.NameOf(e) + " { " + string.Join(", ", values.Select(v => Key(v.Key) + " = " + v.Value)) + " }\n");
		}
	}
}
