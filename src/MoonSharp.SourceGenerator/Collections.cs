using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;

namespace MoonSharp.SourceGenerator
{
	/// <summary>
	/// The lists and dictionaries of value types that the interpreter makes by reflection for a table that goes to a
	/// generated member. NativeAOT, and IL2CPP before Unity 2022.1, have code only for those that the app makes itself,
	/// and a member that takes an IEnumerable&lt;Vector3&gt; makes no List&lt;Vector3&gt;.
	/// </summary>
	static class Collections
	{
		/// <summary>The types to make once, as C# writes them.</summary>
		public static IEnumerable<string> UsedBy(IEnumerable<TypePlan> plans, Compilation compilation)
		{
			foreach (TypePlan plan in plans)
			{
				IEnumerable<ITypeSymbol> taken = plan.Constructors.Concat(plan.Methods).Where(m => m.Fallback == null)
					.SelectMany(m => m.Symbol.Parameters).Select(p => p.Type)
					.Concat(plan.Properties.Concat(plan.Fields).Where(v => v.Fallback == null && v.CanWrite && v.SetFallback == null).Select(v => v.ValueType));

				foreach (INamedTypeSymbol type in taken.OfType<INamedTypeSymbol>())
				{
					string made = MadeFor(type.OriginalDefinition.ToDisplayString());

					if (made != null && type.TypeArguments.Any(a => a.IsValueType) && type.TypeArguments.All(a => a.TypeKind != TypeKind.TypeParameter)
						&& compilation.IsSymbolAccessibleWithin(type, compilation.Assembly))
						yield return "global::System.Collections.Generic." + made + "<" + string.Join(", ", type.TypeArguments.Select(Names.Of)) + ">";
				}
			}
		}

		// As TableConversions.ConvertTableToType.
		static string MadeFor(string definition)
		{
			switch (definition)
			{
				case "System.Collections.Generic.List<T>":
				case "System.Collections.Generic.IList<T>":
				case "System.Collections.Generic.ICollection<T>":
				case "System.Collections.Generic.IEnumerable<T>":
					return "List";
				case "System.Collections.Generic.Dictionary<TKey, TValue>":
				case "System.Collections.Generic.IDictionary<TKey, TValue>":
					return "Dictionary";
				default:
					return null;
			}
		}
	}
}
