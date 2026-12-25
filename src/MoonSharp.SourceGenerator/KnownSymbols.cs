using System.Linq;
using Microsoft.CodeAnalysis;

namespace MoonSharp.SourceGenerator
{
	/// <summary>The MoonSharp and BCL symbols the generator compares against.</summary>
	sealed class KnownSymbols
	{
		public INamedTypeSymbol UserDataAttribute, UserDataTypesAttribute, HiddenAttribute, VisibleAttribute,
			HideMemberAttribute, ShowMemberAttribute, MetamethodAttribute, UserDataType;
		public INamedTypeSymbol DynValue, Script, ScriptExecutionContext, CallbackArguments, Table, Closure;
		public INamedTypeSymbol Object, ValueType, Delegate, ExtensionAttribute;
		// Null in a library that is too old for a script to wait, or without these types.
		public INamedTypeSymbol ScriptAwaitable, NotifyCompletion, CriticalNotifyCompletion;

		/// <summary>
		/// Whether the library has what generated code uses: the members that generated properties and fields override,
		/// <c>ScriptExecutionContext.Return</c> for several results, the constructor of events, and
		/// <c>CallbackArguments.TryGetObject</c> for arguments read where they lie, and
		/// <c>GeneratedUserDataDescriptor.AddMembers</c>, the last that was added.
		/// </summary>
		public bool LibraryIsNewEnough;

		public static KnownSymbols Create(Compilation c)
		{
			var k = new KnownSymbols
			{
				UserDataAttribute = c.GetTypeByMetadataName("MoonSharp.Interpreter.MoonSharpUserDataAttribute"),
				UserDataTypesAttribute = c.GetTypeByMetadataName("MoonSharp.Interpreter.MoonSharpUserDataTypesAttribute"),
				HiddenAttribute = c.GetTypeByMetadataName("MoonSharp.Interpreter.MoonSharpHiddenAttribute"),
				VisibleAttribute = c.GetTypeByMetadataName("MoonSharp.Interpreter.Interop.MoonSharpVisibleAttribute"),
				HideMemberAttribute = c.GetTypeByMetadataName("MoonSharp.Interpreter.MoonSharpHideMemberAttribute"),
				ShowMemberAttribute = c.GetTypeByMetadataName("MoonSharp.Interpreter.MoonSharpShowMemberAttribute"), // null in an older interpreter
				MetamethodAttribute = c.GetTypeByMetadataName("MoonSharp.Interpreter.MoonSharpUserDataMetamethodAttribute"),
				UserDataType = c.GetTypeByMetadataName("MoonSharp.Interpreter.Interop.IUserDataType"),
				DynValue = c.GetTypeByMetadataName("MoonSharp.Interpreter.DynValue"),
				Script = c.GetTypeByMetadataName("MoonSharp.Interpreter.Script"),
				ScriptExecutionContext = c.GetTypeByMetadataName("MoonSharp.Interpreter.ScriptExecutionContext"),
				CallbackArguments = c.GetTypeByMetadataName("MoonSharp.Interpreter.CallbackArguments"),
				Table = c.GetTypeByMetadataName("MoonSharp.Interpreter.Table"),
				Closure = c.GetTypeByMetadataName("MoonSharp.Interpreter.Closure"),
				Object = c.GetSpecialType(SpecialType.System_Object),
				ValueType = c.GetSpecialType(SpecialType.System_ValueType),
				Delegate = c.GetSpecialType(SpecialType.System_Delegate),
				ExtensionAttribute = c.GetTypeByMetadataName("System.Runtime.CompilerServices.ExtensionAttribute"),
				ScriptAwaitable = c.GetTypeByMetadataName("MoonSharp.Interpreter.ScriptAwaitable"),
				NotifyCompletion = c.GetTypeByMetadataName("System.Runtime.CompilerServices.INotifyCompletion"),
				CriticalNotifyCompletion = c.GetTypeByMetadataName("System.Runtime.CompilerServices.ICriticalNotifyCompletion"),
			};

			INamedTypeSymbol member = c.GetTypeByMetadataName("MoonSharp.Interpreter.Interop.StandardDescriptors.HardwiredDescriptors.HardwiredMemberDescriptor");
			k.LibraryIsNewEnough = member != null && k.CallbackArguments != null && k.CallbackArguments.GetMembers("TryGetObject").Length > 0;

			INamedTypeSymbol descriptor = c.GetTypeByMetadataName("MoonSharp.Interpreter.Interop.BasicDescriptors.GeneratedUserDataDescriptor");
			k.LibraryIsNewEnough &= descriptor != null && descriptor.GetMembers("AddMembers").Length > 0;

			INamedTypeSymbol events = c.GetTypeByMetadataName("MoonSharp.Interpreter.Interop.EventMemberDescriptor");
			k.LibraryIsNewEnough &= events != null && events.Constructors.Any(m => m.Parameters.Length == 6);
			k.LibraryIsNewEnough &= k.ScriptExecutionContext != null && k.ScriptExecutionContext.GetMembers("ReturnEnum").Length > 0;

			INamedTypeSymbol generated = c.GetTypeByMetadataName("MoonSharp.Interpreter.Interop.BasicDescriptors.GeneratedUserDataDescriptor");
			k.LibraryIsNewEnough &= generated != null && generated.Constructors.Any(m => m.Parameters.Length == 2);

			// Without the interpreter (or with one that lacks these types) there is nothing to generate
			// against. MoonSharpUserDataTypesAttribute is optional: older interpreters do not have it.
			INamedTypeSymbol[] required = { k.UserDataAttribute, k.HiddenAttribute, k.VisibleAttribute, k.HideMemberAttribute,
				k.MetamethodAttribute, k.UserDataType, k.DynValue, k.Script, k.ScriptExecutionContext, k.CallbackArguments, k.Table, k.Closure };

			foreach (INamedTypeSymbol s in required)
				if (s == null)
					return null;

			return k;
		}

		/// <summary>
		/// Whether using the symbol is a compile error ([Obsolete("...", true)]). Generated descriptors may use it,
		/// as they are marked obsolete; the helpers they share are not.
		/// </summary>
		public static bool IsObsoleteError(ISymbol s)
		{
			return s.GetAttributes().Any(a => a.AttributeClass != null && a.AttributeClass.ToDisplayString() == "System.ObsoleteAttribute"
				&& a.ConstructorArguments.Length == 2 && true.Equals(a.ConstructorArguments[1].Value));
		}

		/// <summary>
		/// The awaiter of a type with the awaiter pattern, as C#'s await finds it without extension methods: a public
		/// <c>GetAwaiter()</c> whose result has <c>IsCompleted</c>, <c>GetResult()</c> and INotifyCompletion. Null for
		/// any other type: a method that returns it gives the script the object.
		/// </summary>
		public IMethodSymbol AwaiterResult(ITypeSymbol t)
		{
			if (ScriptAwaitable == null || NotifyCompletion == null || t.SpecialType != SpecialType.None
				|| (t.TypeKind != TypeKind.Class && t.TypeKind != TypeKind.Struct))
				return null;

			IMethodSymbol getAwaiter = Member<IMethodSymbol>(t, "GetAwaiter", m => m.Parameters.Length == 0 && !m.IsStatic && !m.ReturnsVoid);

			if (getAwaiter == null)
				return null;

			ITypeSymbol awaiter = getAwaiter.ReturnType;

			if (!awaiter.AllInterfaces.Any(i => Is(i, NotifyCompletion))
				|| Member<IPropertySymbol>(awaiter, "IsCompleted", p => p.Type.SpecialType == SpecialType.System_Boolean && p.GetMethod != null) == null)
				return null;

			return Member<IMethodSymbol>(awaiter, "GetResult", m => m.Parameters.Length == 0 && !m.IsStatic);
		}

		static T Member<T>(ITypeSymbol t, string name, System.Func<T, bool> fits) where T : class, ISymbol
		{
			for (ITypeSymbol b = t; b != null; b = b.BaseType)
			{
				T found = b.GetMembers(name).OfType<T>().FirstOrDefault(m => m.DeclaredAccessibility == Accessibility.Public && fits(m));

				if (found != null)
					return found;
			}

			return null;
		}

		public static bool Is(ITypeSymbol a, ITypeSymbol b)
		{
			return b != null && SymbolEqualityComparer.Default.Equals(a, b);
		}
	}
}
