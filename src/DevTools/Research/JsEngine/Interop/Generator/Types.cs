using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace JsEngine.Generator
{
	enum Kind { None, Number, Whole, Long, Boolean, Text, Enum, Struct, Class, Delegate }

	// Which types a script can have, and how the generated code writes them.
	sealed class Types
	{
		public readonly List<INamedTypeSymbol> Exported = new List<INamedTypeSymbol>();
		public readonly HashSet<INamedTypeSymbol> Elsewhere = new HashSet<INamedTypeSymbol>(SymbolEqualityComparer.Default); // that an assembly we refer to exports
		public readonly List<INamedTypeSymbol> Structs = new List<INamedTypeSymbol>(); // that generated code reads or writes
		public readonly List<INamedTypeSymbol> Delegates = new List<INamedTypeSymbol>();

		static readonly SymbolDisplayFormat s_Full = SymbolDisplayFormat.FullyQualifiedFormat;

		public static string Full(ITypeSymbol t) { return t.ToDisplayString(s_Full); }

		public static AttributeData Attribute(ISymbol s, string name)
		{
			return s.GetAttributes().FirstOrDefault(a => a.AttributeClass != null && a.AttributeClass.Name == name && a.AttributeClass.ContainingNamespace.Name == "JsEngine");
		}

		public bool IsExported(ITypeSymbol t)
		{
			return t is INamedTypeSymbol && (Exported.Contains(t, SymbolEqualityComparer.Default) || Elsewhere.Contains((INamedTypeSymbol)t) || Attribute(t, "JsExportAttribute") != null);
		}

		// The name for scripts: that of the attribute, or the C# name; members begin with a small letter.
		// The names that scripts would lose.
		public static readonly HashSet<string> OfJavaScript = new HashSet<string>
		{
			"Object", "Function", "Array", "String", "Number", "Boolean", "Symbol", "BigInt", "Math", "JSON", "Reflect", "Proxy", "Promise", "Date", "RegExp", "Map", "Set", "WeakMap", "WeakSet", "WeakRef",
			"Iterator", "Error", "TypeError", "RangeError", "SyntaxError", "ReferenceError", "EvalError", "URIError", "AggregateError", "FinalizationRegistry", "ArrayBuffer", "DataView", "Infinity", "NaN"
		};

		public static string NameOf(ISymbol s)
		{
			AttributeData a = Attribute(s, "JsNameAttribute");

			if (a != null && a.ConstructorArguments.Length == 1 && a.ConstructorArguments[0].Value is string given)
				return given;

			if (s is ITypeSymbol)
				return s.Name == "Object" && s.ContainingNamespace.Name == "UnityEngine" ? "UnityObject" : s.Name; // JavaScript has an Object

			// HP is hp, HPMax is hpMax, IsAlive is isAlive.
			string n = s.Name;
			int upper = 0;

			while (upper < n.Length && char.IsUpper(n[upper]))
				upper++;

			if (upper > 1 && upper < n.Length && char.IsLower(n[upper]))
				upper--;

			return n.Substring(0, upper).ToLowerInvariant() + n.Substring(upper);
		}

		public Kind KindOf(ITypeSymbol t, out string reason)
		{
			reason = null;

			switch (t.SpecialType)
			{
				case SpecialType.System_Double:
				case SpecialType.System_Single:
					return Kind.Number;
				case SpecialType.System_Int32:
				case SpecialType.System_UInt32:
				case SpecialType.System_Int16:
				case SpecialType.System_UInt16:
				case SpecialType.System_Byte:
				case SpecialType.System_SByte:
					return Kind.Whole;
				case SpecialType.System_Int64:
				case SpecialType.System_UInt64:
					return Kind.Long;
				case SpecialType.System_Boolean:
					return Kind.Boolean;
				case SpecialType.System_String:
					return Kind.Text;
			}

			var named = t as INamedTypeSymbol;

			if (named != null && t.TypeKind == TypeKind.Enum)
				return Kind.Enum;

			if (named != null && t.TypeKind == TypeKind.Delegate)
				return UsesDelegate(named, out reason) ? Kind.Delegate : Kind.None;

			if (IsExported(t))
			{
				if (t.TypeKind != TypeKind.Struct)
					return Kind.Class;

				if (FieldsOf(named, out reason) != null)
				{
					Remember(Structs, named);
					return Kind.Struct;
				}

				return Kind.None;
			}

			reason = t.ToDisplayString() + " is not exported to scripts";
			return Kind.None;
		}

		static void Remember(List<INamedTypeSymbol> list, INamedTypeSymbol t)
		{
			if (!list.Contains(t, SymbolEqualityComparer.Default))
				list.Add(t);
		}

		bool UsesDelegate(INamedTypeSymbol d, out string reason)
		{
			IMethodSymbol invoke = d.DelegateInvokeMethod;
			reason = null;

			if (Delegates.Contains(d, SymbolEqualityComparer.Default))
				return true;

			if (d.IsUnboundGenericType || invoke == null || invoke.ReturnsByRef || invoke.ReturnsByRefReadonly || invoke.Parameters.Any(p => p.RefKind != RefKind.None))
				reason = d.ToDisplayString() + " has a parameter or a result by reference";
			else
			{
				foreach (ITypeSymbol t in invoke.Parameters.Select(p => p.Type).Concat(new[] { invoke.ReturnType }))
				{
					if (t.SpecialType == SpecialType.System_Void)
						continue;

					if (t.TypeKind == TypeKind.Delegate)
						reason = d.ToDisplayString() + " has a delegate in its signature";
					else
						KindOf(t, out reason);

					if (reason != null)
						break;
				}
			}

			if (reason == null)
				Delegates.Add(d);

			return reason == null;
		}

		// The fields of a struct of numbers, or null and why not.
		public static List<IFieldSymbol> FieldsOf(INamedTypeSymbol s, out string reason)
		{
			var fields = s.GetMembers().OfType<IFieldSymbol>().Where(f => !f.IsStatic && !f.IsConst).ToList();
			reason = null;

			if (fields.Count == 0 || fields.Any(f => f.DeclaredAccessibility != Accessibility.Public || f.IsReadOnly || !IsNumeric(f.Type)))
				reason = s.ToDisplayString() + " is a struct with something else than public fields of number types";

			return reason == null ? fields : null;
		}

		static bool IsNumeric(ITypeSymbol t)
		{
			return t.SpecialType >= SpecialType.System_SByte && t.SpecialType <= SpecialType.System_Double && t.SpecialType != SpecialType.System_Decimal;
		}

		// "least, most" of a whole number type, as far as a double holds them.
		public static string Range(ITypeSymbol t)
		{
			if (t is INamedTypeSymbol named && named.TypeKind == TypeKind.Enum)
				t = named.EnumUnderlyingType;

			switch (t.SpecialType)
			{
				case SpecialType.System_Byte: return "0, 255";
				case SpecialType.System_SByte: return "-128, 127";
				case SpecialType.System_Int16: return "-32768, 32767";
				case SpecialType.System_UInt16: return "0, 65535";
				case SpecialType.System_Int32: return "-2147483648.0, 2147483647";
				case SpecialType.System_UInt32: return "0, 4294967295.0";
				case SpecialType.System_UInt64: return "0, 9007199254740991.0";
				default: return "-9007199254740991.0, 9007199254740991.0";
			}
		}

		public static bool IsUnsigned64(ITypeSymbol t)
		{
			return (t is INamedTypeSymbol named && named.TypeKind == TypeKind.Enum ? named.EnumUnderlyingType : t).SpecialType == SpecialType.System_UInt64;
		}

		public static string Default(IParameterSymbol p)
		{
			object v = p.ExplicitDefaultValue;

			if (v == null)
				return "default(" + Full(p.Type) + ")";

			string text = v is float f && (float.IsNaN(f) || float.IsInfinity(f)) || v is double d && (double.IsNaN(d) || double.IsInfinity(d))
				? "double." + (System.Convert.ToDouble(v) > 0 ? "PositiveInfinity" : System.Convert.ToDouble(v) < 0 ? "NegativeInfinity" : "NaN")
				: SymbolDisplay.FormatPrimitive(v, true, false);

			return v is string || v is bool ? text : "(" + Full(p.Type) + ")(" + text + ")";
		}

		public static string Quote(string s) { return SymbolDisplay.FormatLiteral(s, true); }
	}
}
