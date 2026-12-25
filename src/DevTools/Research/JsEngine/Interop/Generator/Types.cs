using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace JsEngine.Generator
{
	enum Kind { None, Number, Whole, Long, Boolean, Text, Enum, Struct, Class, Delegate, List, Nullable, Task, Value }

	// Which types a script can have, and how the generated code writes them.
	sealed class Types
	{
		public readonly List<INamedTypeSymbol> Exported = new List<INamedTypeSymbol>();
		public readonly List<INamedTypeSymbol> Structs = new List<INamedTypeSymbol>(); // that generated code reads or writes
		public readonly List<INamedTypeSymbol> Delegates = new List<INamedTypeSymbol>();
		public readonly List<ITypeSymbol> Lists = new List<ITypeSymbol>(); // arrays too

		public readonly HashSet<ITypeSymbol> Elsewhere = new HashSet<ITypeSymbol>(SymbolEqualityComparer.Default); // exported by an assembly that this one refers to
		public readonly Dictionary<ITypeSymbol, string> Names = new Dictionary<ITypeSymbol, string>(SymbolEqualityComparer.Default); // by JsExport.Name
		public readonly Dictionary<ITypeSymbol, HashSet<string>> Only = new Dictionary<ITypeSymbol, HashSet<string>>(SymbolEqualityComparer.Default);

		// [assembly: JsExport(..)] of an assembly.
		public void ReadAssembly(IAssemblySymbol assembly, bool isOwn)
		{
			foreach (AttributeData a in assembly.GetAttributes())
			{
				if (a.AttributeClass == null || a.AttributeClass.ToDisplayString() != "JsEngine.JsExportAttribute" || a.ConstructorArguments.Length != 1)
					continue;

				foreach (TypedConstant given in a.ConstructorArguments[0].Values)
				{
					if (!(given.Value is INamedTypeSymbol t))
						continue;

					if (!isOwn)
						Elsewhere.Add(t);
					else if (!Exported.Contains(t, SymbolEqualityComparer.Default))
						Exported.Add(t);

					foreach (KeyValuePair<string, TypedConstant> option in a.NamedArguments)
						if (option.Key == "Name" && option.Value.Value is string name)
							Names[t] = name;
						else if (option.Key == "Only" && isOwn && !option.Value.IsNull)
							Only[t] = new HashSet<string>(option.Value.Values.Select(v => v.Value as string));
				}
			}
		}

		static readonly SymbolDisplayFormat s_Full = SymbolDisplayFormat.FullyQualifiedFormat;

		public static string Full(ITypeSymbol t) { return t.ToDisplayString(s_Full); }

		public static AttributeData Attribute(ISymbol s, string name)
		{
			return s.GetAttributes().FirstOrDefault(a => a.AttributeClass != null && a.AttributeClass.Name == name && a.AttributeClass.ContainingNamespace.Name == "JsEngine");
		}

		public bool IsExported(ITypeSymbol t)
		{
			return t is INamedTypeSymbol && (Exported.Contains(t, SymbolEqualityComparer.Default) || Elsewhere.Contains(t) || Attribute(t, "JsExportAttribute") != null);
		}

		// The name for scripts: that of the attribute, or the C# name; members begin with a small letter.
		public string NameOf(ISymbol s)
		{
			if (s is ITypeSymbol type && Names.TryGetValue(type, out string chosen))
				return chosen;

			AttributeData a = Attribute(s, "JsNameAttribute");

			if (a != null && a.ConstructorArguments.Length == 1 && a.ConstructorArguments[0].Value is string given)
				return given;

			if (s is ITypeSymbol)
				return s.Name;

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

			if (t.Name == "JsValue" && t.ContainingNamespace != null && t.ContainingNamespace.ToDisplayString() == "JsEngine")
				return Kind.Value;

			var named = t as INamedTypeSymbol;
			ITypeSymbol element = ElementOf(t);

			if (element != null || t.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T)
			{
				Kind kind = KindOf(element ?? named.TypeArguments[0], out reason);

				if (kind == Kind.Delegate || kind == Kind.Task)
				{
					reason = "a list of functions or tasks is not there yet";
					kind = Kind.None;
				}

				if (kind != Kind.None && element != null && !Lists.Contains(t, SymbolEqualityComparer.Default))
					Lists.Add(t);

				return kind == Kind.None ? Kind.None : element != null ? Kind.List : Kind.Nullable;
			}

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

			ITypeSymbol result = AwaitedOf(t);

			if (result != null)
			{
				Kind kind = result.SpecialType == SpecialType.System_Void ? Kind.Number : KindOf(result, out reason);

				if (kind == Kind.Delegate || kind == Kind.Task)
					reason = "a function or a task as the result of a task is not there yet";

				return reason == null ? Kind.Task : Kind.None;
			}

			reason = t.ToDisplayString() + " is not exported to scripts";
			return Kind.None;
		}

		// T of T[], List<T> and the interfaces that both have; null for other types.
		public static ITypeSymbol ElementOf(ITypeSymbol t)
		{
			if (t is IArrayTypeSymbol array)
				return array.Rank == 1 ? array.ElementType : null;

			if (!(t is INamedTypeSymbol named) || named.TypeArguments.Length != 1)
				return null;

			switch (t.OriginalDefinition.SpecialType)
			{
				case SpecialType.System_Collections_Generic_IEnumerable_T:
				case SpecialType.System_Collections_Generic_ICollection_T:
				case SpecialType.System_Collections_Generic_IList_T:
				case SpecialType.System_Collections_Generic_IReadOnlyList_T:
				case SpecialType.System_Collections_Generic_IReadOnlyCollection_T:
					return named.TypeArguments[0];
				default:
					return IsList(t) ? named.TypeArguments[0] : null;
			}
		}

		// What await gives for a Task, a ValueTask, Unity's Awaitable ..: anything with GetAwaiter. Null for other types.
		public static ITypeSymbol AwaitedOf(ITypeSymbol t)
		{
			IMethodSymbol get = t.GetMembers("GetAwaiter").OfType<IMethodSymbol>().FirstOrDefault(m => !m.IsStatic && m.Parameters.Length == 0 && m.DeclaredAccessibility == Accessibility.Public);

			for (ITypeSymbol b = t.BaseType; get == null && b != null; b = b.BaseType)
				get = b.GetMembers("GetAwaiter").OfType<IMethodSymbol>().FirstOrDefault(m => !m.IsStatic && m.Parameters.Length == 0 && m.DeclaredAccessibility == Accessibility.Public);

			if (get == null || !get.ReturnType.GetMembers("IsCompleted").Any() || !get.ReturnType.GetMembers("OnCompleted").Any())
				return null;

			return get.ReturnType.GetMembers("GetResult").OfType<IMethodSymbol>().FirstOrDefault(m => m.Parameters.Length == 0)?.ReturnType;
		}

		public static bool IsList(ITypeSymbol t) { return t.Name == "List" && t.ContainingNamespace != null && t.ContainingNamespace.ToDisplayString() == "System.Collections.Generic"; }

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
					else if (KindOf(t, out reason) == Kind.Task)
						reason = d.ToDisplayString() + " has a task in its signature";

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
