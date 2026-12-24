using System;
using System.Collections.Generic;
using System.Reflection;

namespace MoonSharp.Interpreter.Interop
{
	/// <summary>
	/// Leaves out of a registered type what it inherits from the classes of a game engine and what scripts must not get
	/// with it: methods that reach C# by a name in text, and static members. What a type declares itself stays, so a host
	/// that registers UnityEngine.Component shows its SendMessage. [MoonSharpShowMember] shows an inherited one.
	/// </summary>
	internal static class EngineMembers
	{
		internal static bool DerivesFromEngine(Type type)
		{
			for (Type t = type.BaseType; t != null; t = t.BaseType)
			{
				if (EngineMemberNames.IsEngine(t.Namespace))
					return true;
			}

			return false;
		}

		/// <summary>
		/// The members without those that scripts do not see. For a type that derives from an engine's class.
		/// </summary>
		internal static T[] WithoutHidden<T>(Type type, T[] members, List<string> shown) where T : MemberInfo
		{
			return Array.FindAll(members, m => !IsHidden(type, m) || shown.Contains(m.Name));
		}

		private static bool IsHidden(Type type, MemberInfo member)
		{
			Type declaring = member.DeclaringType;

			if (declaring == type || !EngineMemberNames.IsEngine(declaring.Namespace))
				return false;

			if (IsStatic(member))
				return !EngineMemberNames.IsOperator(member.Name);

			MethodInfo method = member as MethodInfo;

			if (method == null || !EngineMemberNames.ReachesByName(declaring.FullName, method.Name, null))
				return false;

			ParameterInfo[] parameters = method.GetParameters();
			return parameters.Length > 0 && EngineMemberNames.ReachesByName(declaring.FullName, method.Name, parameters[0].ParameterType.FullName ?? "");
		}

		private static bool IsStatic(MemberInfo member)
		{
			FieldInfo field = member as FieldInfo;

			if (field != null)
				return field.IsStatic;

			PropertyInfo property = member as PropertyInfo;
			EventInfo ev = member as EventInfo;
			MethodInfo method = property != null ? property.GetGetMethod(true) ?? property.GetSetMethod(true)
				: ev != null ? ev.GetAddMethod(true) : member as MethodInfo;

			return method != null && method.IsStatic;
		}

		/// <summary>
		/// Why a script does not find a member of a type, for the error message, or null when it was not hidden here.
		/// </summary>
		internal static string WhyHidden(Type type, string name)
		{
			if (type == null || string.IsNullOrEmpty(name) || !DerivesFromEngine(type))
				return null;

			for (Type t = type.BaseType; t != null; t = t.BaseType)
			{
				if (!EngineMemberNames.IsEngine(t.Namespace))
					continue;

				foreach (MemberInfo member in t.GetMembers(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly))
				{
					// Scripts find Destroy as destroy too.
					if (!string.Equals(member.Name, name, StringComparison.OrdinalIgnoreCase) || member is ConstructorInfo || member is Type || !IsHidden(type, member))
						continue;

					return string.Format(IsStatic(member)
						? "{0} is a static member of {1}, and scripts see those only on {1} itself. Register it, or put [MoonSharpShowMember(\"{0}\")] on the class"
						: "{0} is a method of {1} that reaches C# by a name in text. [MoonSharpShowMember(\"{0}\")] on the class shows it to scripts",
						member.Name, t.FullName);
				}
			}

			return null;
		}
	}
}
