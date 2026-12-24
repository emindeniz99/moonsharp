using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Text;
using MoonSharp.Interpreter.Compatibility;

namespace MoonSharp.Interpreter.Interop
{
	/// <summary>
	/// Helper extension methods used to simplify some parts of userdata descriptor implementations
	/// </summary>
	public static class DescriptorHelpers
	{
		/// <summary>
		/// Calls a method or constructor by reflection and rethrows what it threw, with its stack trace,
		/// instead of the TargetInvocationException that wraps it, as the compiled access modes do.
		/// </summary>
		internal static object InvokeUnwrapped(this MethodBase method, object obj, object[] args)
		{
			Exception thrown;

			try
			{
				ConstructorInfo ctor = method as ConstructorInfo;
				return ctor != null ? ctor.Invoke(args) : method.Invoke(obj, args);
			}
			catch (TargetInvocationException ex)
			{
				thrown = ex.InnerException ?? ex;
			}

			// After the catch block: see Processor.HasNoLuaPosition.
			ExceptionDispatchInfo.Capture(thrown).Throw();
			return null;
		}

		/// <summary>
		/// Determines whether a
		/// <see cref="MoonSharpVisibleAttribute" /> or a <see cref="MoonSharpHiddenAttribute" />  is changing visibility of a member
		/// to scripts.
		/// </summary>
		/// <param name="mi">The member to check.</param>
		/// <returns>
		/// <c>true</c> if visibility is forced visible,
		/// <c>false</c> if visibility is forced hidden or the specified MemberInfo is null,
		/// <c>if no attribute was found</c>
		/// </returns>
		/// <exception cref="System.InvalidOperationException">If both MoonSharpHiddenAttribute and MoonSharpVisibleAttribute are specified and they convey different messages.</exception>
		public static bool? GetVisibilityFromAttributes(this MemberInfo mi)
		{
			if (mi == null)
				return false;

			// What the member itself has, or else what it overrides has. IsDefined creates no attributes, and
			// nearly every member has none.
			bool inherited = !HasVisibility(mi, false);

			if (inherited && mi is PropertyInfo)
			{
				// Reflection does not look at overridden properties, or on Mono not at internal ones.
				PropertyInfo overridden = ((PropertyInfo)mi).GetOverriddenProperty();
				return overridden == null ? null : overridden.GetVisibilityFromAttributes();
			}

			if (inherited && !(MayInheritAttributes(mi) && HasVisibility(mi, true)))
				return null;

			Attribute[] attributes = Attribute.GetCustomAttributes(mi, inherited);
			MoonSharpVisibleAttribute va = attributes.Only<MoonSharpVisibleAttribute>();
			MoonSharpHiddenAttribute ha = attributes.Only<MoonSharpHiddenAttribute>();

			if (va != null && ha != null && va.Visible)
				throw new InvalidOperationException(string.Format("A member ('{0}') can't have discording MoonSharpHiddenAttribute and MoonSharpVisibleAttribute.", mi.Name));
			else if (ha != null)
				return false;
			else if (va != null)
				return va.Visible;
			else
				return null;
		}

		/// <summary>
		/// The attribute of a type, or null: OfType and SingleOrDefault. What the registration of a type runs uses no
		/// LINQ, which was a third of the code that the JIT compiles for the first one, in Unity's editor too.
		/// </summary>
		internal static T Only<T>(this object[] attributes) where T : Attribute
		{
			T found = null;

			foreach (object attribute in attributes)
			{
				T t = attribute as T;

				if (t != null && found != null)
					throw new InvalidOperationException("Sequence contains more than one element");

				found = t ?? found;
			}

			return found;
		}

		/// <summary>
		/// Whether a member may override another, so that a question about inherited attributes can have another answer
		/// than one about its own. Each question is a search, and a type has many members.
		/// </summary>
		private static bool MayInheritAttributes(MemberInfo mi)
		{
			MethodInfo method = mi as MethodInfo;

			if (method != null)
				return method.IsVirtual && (method.Attributes & MethodAttributes.NewSlot) == 0;

			return !(mi is FieldInfo) && !(mi is ConstructorInfo);
		}

		private static bool HasVisibility(MemberInfo mi, bool inherit)
		{
			// An event does not look at the one it overrides, unless Attribute asks.
			if (inherit && mi is EventInfo)
				return Attribute.IsDefined(mi, typeof(MoonSharpVisibleAttribute), true) || Attribute.IsDefined(mi, typeof(MoonSharpHiddenAttribute), true);

			return mi.IsDefined(typeof(MoonSharpVisibleAttribute), inherit) || mi.IsDefined(typeof(MoonSharpHiddenAttribute), inherit);
		}

		/// <summary>
		/// The property that a property overrides, or null.
		/// </summary>
		internal static PropertyInfo GetOverriddenProperty(this PropertyInfo pi)
		{
			MethodInfo accessor = Framework.Do.GetGetMethod(pi) ?? Framework.Do.GetSetMethod(pi);

			if (accessor == null || accessor.GetBaseDefinition().DeclaringType == pi.DeclaringType)
				return null;

			Type[] indexes = Array.ConvertAll(pi.GetIndexParameters(), p => p.ParameterType);
			PropertyInfo overridden = null;

			for (Type t = pi.DeclaringType.BaseType; t != null && overridden == null; t = t.BaseType)
				overridden = t.GetProperty(pi.Name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly, null, pi.PropertyType, indexes, null);

			return overridden;
		}

		public static bool IsDelegateType(this Type t)
		{
			return Framework.Do.IsAssignableFrom(typeof(Delegate), t);
		}

		/// <summary>
		/// Gets the visibility of the type as a string
		/// </summary>
		public static string GetClrVisibility(this Type type)
		{
			Type t = type;
			if (t.IsPublic || t.IsNestedPublic)
				return "public";
			if ((t.IsNotPublic && (!t.IsNested)) || (t.IsNestedAssembly))
				return "internal";
			if (t.IsNestedFamORAssem)
				return "protected-internal";
			if (t.IsNestedFamANDAssem || t.IsNestedFamily)
				return "protected";
			if (t.IsNestedPrivate)
				return "private";
			return "unknown";
		}

		/// <summary>
		/// Gets a string representing visibility of the given member type
		/// </summary>
		public static string GetClrVisibility(this FieldInfo info)
		{
			if (info.IsPublic)
				return "public";
			if (info.IsAssembly)
				return "internal";
			if (info.IsFamilyOrAssembly)
				return "protected-internal";
			if (info.IsFamilyAndAssembly || info.IsFamily)
				return "protected";
			if (info.IsPrivate)
				return "private";

			return "unknown";
		}

		/// <summary>
		/// Gets a string representing visibility of the given member type
		/// </summary>
		public static string GetClrVisibility(this PropertyInfo info)
		{
			MethodInfo gm = Framework.Do.GetGetMethod(info);
			MethodInfo sm = Framework.Do.GetSetMethod(info);

			string gv = (gm != null) ? GetClrVisibility(gm) : "private";
			string sv = (sm != null) ? GetClrVisibility(sm) : "private";

			if (gv == "public" || sv == "public")
				return "public";
			else if (gv == "internal" || sv == "internal")
				return "internal";
			else
				return gv;
		}

		/// <summary>
		/// Gets a string representing visibility of the given member type
		/// </summary>
		public static string GetClrVisibility(this MethodBase info)
		{
			if (info.IsPublic)
				return "public";
			if (info.IsAssembly)
				return "internal";
			if (info.IsFamilyOrAssembly)
				return "protected-internal";
			if (info.IsFamilyAndAssembly || info.IsFamily)
				return "protected";
			if (info.IsPrivate)
				return "private";

			return "unknown";
		}




		/// <summary>
		/// Determines whether the specified PropertyInfo is visible publicly (either the getter or the setter is public).
		/// </summary>
		/// <param name="pi">The PropertyInfo.</param>
		/// <returns></returns>
		public static bool IsPropertyInfoPublic(this PropertyInfo pi)
		{
			MethodInfo getter = Framework.Do.GetGetMethod(pi);
			MethodInfo setter = Framework.Do.GetSetMethod(pi);

			return (getter != null && getter.IsPublic) || (setter != null && setter.IsPublic);
		}

		/// <summary>
		/// Gets the list of metamethod names from attributes - in practice the list of metamethods declared through
		/// <see cref="MoonSharpUserDataMetamethodAttribute" /> .
		/// </summary>
		/// <param name="mi">The mi.</param>
		/// <returns></returns>
		public static List<string> GetMetaNamesFromAttributes(this MethodInfo mi)
		{
			var names = new List<string>();

			if (!MayInheritAttributes(mi) && !mi.IsDefined(typeof(MoonSharpUserDataMetamethodAttribute), false))
				return names;

			foreach (object attribute in mi.GetCustomAttributes(typeof(MoonSharpUserDataMetamethodAttribute), true))
				names.Add(((MoonSharpUserDataMetamethodAttribute)attribute).Name);

			return names;
		}

		/// <summary>
		/// Gets the Types implemented in the assembly, catching the ReflectionTypeLoadException just in case..
		/// </summary>
		/// <param name="asm">The assebly</param>
		/// <returns></returns>
		public static Type[] SafeGetTypes(this Assembly asm)
		{
			try
			{
				return Framework.Do.GetAssemblyTypes(asm);
			}
			catch (ReflectionTypeLoadException)
			{
				return new Type[0];
			}
		}




		/// <summary>
		/// Gets the name of a conversion method to be exposed to Lua scripts
		/// </summary>
		/// <param name="type">The type.</param>
		/// <returns></returns>
		public static string GetConversionMethodName(this Type type)
		{
			StringBuilder sb = new StringBuilder(type.Name);

			for (int i = 0; i < sb.Length; i++)
				if (!char.IsLetterOrDigit(sb[i])) sb[i] = '_';

			return "__to" + sb.ToString();
		}


		/// <summary>
		/// Gets all implemented types by a given type
		/// </summary>
		/// <param name="t">The t.</param>
		/// <returns></returns>
		public static IEnumerable<Type> GetAllImplementedTypes(this Type t)
		{
			for (Type ot = t; ot != null; ot = Framework.Do.GetBaseType(ot))
				yield return ot;

			foreach (Type it in Framework.Do.GetInterfaces(t))
				yield return it;
		}


		/// <summary>
		/// Determines whether the string is a valid simple identifier (starts with letter or underscore
		/// and contains only letters, digits and underscores).
		/// </summary>
		public static bool IsValidSimpleIdentifier(string str)
		{
			if (string.IsNullOrEmpty(str))
				return false;

			if (str[0] != '_' && !char.IsLetter(str[0]))
				return false;

			for (int i = 1; i < str.Length; i++)
				if (str[i] != '_' && !char.IsLetterOrDigit(str[i]))
					return false;

			return true;
		}

		/// <summary>
		/// Converts the string to a valid simple identifier (starts with letter or underscore
		/// and contains only letters, digits and underscores).
		/// </summary>
		public static string ToValidSimpleIdentifier(string str)
		{
			if (string.IsNullOrEmpty(str))
				return "_";

			if (str[0] != '_' && !char.IsLetter(str[0]))
				str = "_" + str;

			StringBuilder sb = new StringBuilder(str);

			for (int i = 0; i < sb.Length; i++)
				if (sb[i] != '_' && !char.IsLetterOrDigit(sb[i]))
					sb[i] = '_';

			return sb.ToString();
		}

		/// <summary>
		/// Converts the specified name from underscore_case to camelCase.
		/// </summary>
		/// <param name="name">The name.</param>
		/// <returns></returns>
		public static string Camelify(string name)
		{
			StringBuilder sb = new StringBuilder(name.Length);

			bool lastWasUnderscore = false;
			for (int i = 0; i < name.Length; i++)
			{
				if (name[i] == '_' && i != 0)
				{
					lastWasUnderscore = true;
				}
				else
				{
					if (lastWasUnderscore)
						sb.Append(char.ToUpperInvariant(name[i]));
					else
						sb.Append(name[i]);

					lastWasUnderscore = false;
				}
			}

			return sb.ToString();
		}

		/// <summary>
		/// Converts the specified name to one with an uppercase first letter (something to Something).
		/// </summary>
		/// <param name="name">The name.</param>
		/// <returns></returns>
		public static string UpperFirstLetter(string name)
		{
			if (!string.IsNullOrEmpty(name))
				return char.ToUpperInvariant(name[0]) + name.Substring(1);

			return name;
		}




	}
}
