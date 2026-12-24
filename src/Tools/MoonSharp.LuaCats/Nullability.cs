using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace MoonSharp.LuaCats
{
	/// <summary>
	/// Whether C# marks a reference as nullable (<c>string?</c> under <c>#nullable enable</c>). The compiler writes that as
	/// attributes: 2 for "may be null", for each reference in a type from the outside in, or once for a whole method or type.
	/// NullabilityInfoContext reads them too, but not on netstandard2.0. Only the type itself counts here, not what is inside
	/// it: <c>List&lt;string?&gt;</c> is not nullable.
	/// </summary>
	static class Nullability
	{
		public static bool Of(ParameterInfo p)
		{
			// For the result of a method, Position is -1 and Member the method.
			return Of(p.ParameterType, p.CustomAttributes, p.Member);
		}

		public static bool Of(MemberInfo m)
		{
			Type type = m is PropertyInfo ? ((PropertyInfo)m).PropertyType : m is FieldInfo ? ((FieldInfo)m).FieldType : null;
			return type != null && Of(type, m.CustomAttributes, m);
		}

		static bool Of(Type type, IEnumerable<CustomAttributeData> attributes, MemberInfo member)
		{
			if (type.IsByRef)
				type = type.GetElementType();
			if (type.IsValueType)
				return false; // Nullable<T> is another type
			if (member.DeclaringType != null && member.DeclaringType.Assembly == typeof(object).Assembly)
				return false; // object.ToString may give null in .NET 10 and not in Unity, which has no marks there

			int? mark = Mark(attributes, "System.Runtime.CompilerServices.NullableAttribute");

			for (; mark == null && member != null; member = member.DeclaringType)
				mark = Mark(member.CustomAttributes, "System.Runtime.CompilerServices.NullableContextAttribute");

			return mark == 2;
		}

		static int? Mark(IEnumerable<CustomAttributeData> attributes, string name)
		{
			CustomAttributeData a = attributes.FirstOrDefault(x => x.AttributeType.FullName == name);
			if (a == null || a.ConstructorArguments.Count == 0)
				return null;

			object value = a.ConstructorArguments[0].Value;
			var several = value as IList<CustomAttributeTypedArgument>;
			return several == null ? (byte)value : several.Count > 0 ? (byte)several[0].Value : (int?)null;
		}
	}
}
