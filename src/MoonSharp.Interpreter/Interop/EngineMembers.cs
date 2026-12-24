using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading;
using MoonSharp.Interpreter.Interop.BasicDescriptors;

namespace MoonSharp.Interpreter.Interop
{
	/// <summary>
	/// Leaves out of a registered type what it has from the classes of a game engine and what scripts must not get with
	/// it: methods that reach C# by a name in text, also of an engine's class that the host registers itself, and static
	/// members that it inherits. [MoonSharpShowMember] and UserData.ShowMember show one.
	/// </summary>
	internal static class EngineMembers
	{
		// [assembly: MoonSharpShowMember(type, name)] of every assembly. Null until a type needs it, and again when an
		// assembly was loaded.
		private static Dictionary<Type, List<string>> s_Shown;
		private static bool s_Listening;

		/// <summary>
		/// The names of the members that attributes show on a type, on the class or on an assembly, for it or a base class.
		/// </summary>
		internal static List<string> ShownBy(Type type)
		{
			var names = new List<string>();

			foreach (object attribute in type.GetCustomAttributes(typeof(MoonSharpShowMemberAttribute), true))
				names.Add(((MoonSharpShowMemberAttribute)attribute).MemberName);

			Dictionary<Type, List<string>> shown = Volatile.Read(ref s_Shown);

			if (shown == null)
				Volatile.Write(ref s_Shown, shown = OfAssemblies());

			for (Type t = type; t != null && shown.Count > 0; t = t.BaseType)
			{
				List<string> of;

				if (shown.TryGetValue(t, out of))
					names.AddRange(of);
			}

			return names;
		}

		private static Dictionary<Type, List<string>> OfAssemblies()
		{
			if (!s_Listening)
			{
				s_Listening = true;
				AppDomain.CurrentDomain.AssemblyLoad += (sender, args) => Volatile.Write(ref s_Shown, null);
			}

			var shown = new Dictionary<Type, List<string>>();

			foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
			{
				// Not the runtime's and the engine's own, which have the most attributes.
				if (assembly.IsDynamic || Starts(assembly.FullName, "System") || Starts(assembly.FullName, "UnityEngine") || Starts(assembly.FullName, "mscorlib"))
					continue;

				object[] attributes;

				try
				{
					attributes = assembly.GetCustomAttributes(typeof(MoonSharpShowMemberAttribute), false);
				}
				catch (Exception)
				{
					continue; // Its attributes need an assembly that is not there.
				}

				foreach (object attribute in attributes)
				{
					var show = (MoonSharpShowMemberAttribute)attribute;

					if (show.Type == null)
						continue;

					if (!shown.ContainsKey(show.Type))
						shown.Add(show.Type, new List<string>());

					shown[show.Type].Add(show.MemberName);
					UserDataRegistries.UnloadableTypes.Watch(show.Type);
				}
			}

			return shown;
		}

		private static bool Starts(string text, string start)
		{
			return text.StartsWith(start, StringComparison.Ordinal);
		}

		/// <summary>
		/// Lets go of the types: an assembly of them is unloading.
		/// </summary>
		internal static void Forget()
		{
			Volatile.Write(ref s_Shown, null);
		}

		/// <summary>
		/// Adds the hidden members of a name to a descriptor. False when the type has no public member of that name.
		/// </summary>
		internal static bool Show(DispatchingUserDataDescriptor descriptor, Type type, string name)
		{
			var standard = descriptor as StandardUserDataDescriptor;
			InteropAccessMode mode = standard != null ? standard.AccessMode : UserData.DefaultAccessMode;
			MemberInfo[] members = type.GetMember(name, BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.FlattenHierarchy);

			foreach (MemberInfo member in members)
			{
				if (!IsHidden(type, member))
					continue;

				MethodInfo method = member as MethodInfo;

				if (method != null)
				{
					var there = descriptor.FindMember(name) as OverloadedMethodMemberDescriptor;
					ParameterInfo[] parameters = method.GetParameters();

					// Shown already, by an attribute or an earlier call.
					if (there == null || !Array.Exists(there.Overloads, o => o.Parameters.Length == parameters.Length
						&& Array.TrueForAll(parameters, p => o.Parameters[p.Position].OriginalType == p.ParameterType)))
						descriptor.AddMember(name, MethodMemberDescriptor.TryCreateIfVisible(method, mode));
				}
				else if (descriptor.FindMember(name) != null)
					continue;
				else if (member is PropertyInfo)
					descriptor.AddMember(name, PropertyMemberDescriptor.TryCreateIfVisible((PropertyInfo)member, mode));
				else if (member is FieldInfo)
					descriptor.AddMember(name, FieldMemberDescriptor.TryCreateIfVisible((FieldInfo)member, mode));
				else if (member is EventInfo)
					descriptor.AddMember(name, EventMemberDescriptor.TryCreateIfVisible((EventInfo)member, mode));
			}

			return members.Length > 0;
		}

		/// <summary>
		/// Whether a type or a base class of it is an engine's.
		/// </summary>
		internal static bool IsOfEngine(Type type)
		{
			for (Type t = type; t != null; t = t.BaseType)
			{
				if (EngineMemberNames.IsEngine(t.Namespace))
					return true;
			}

			return false;
		}

		/// <summary>
		/// The members without those that scripts do not see. For a type that IsOfEngine.
		/// </summary>
		internal static T[] WithoutHidden<T>(Type type, T[] members, List<string> shown) where T : MemberInfo
		{
			return Array.FindAll(members, m => !IsHidden(type, m) || shown.Contains(m.Name));
		}

		private static bool IsHidden(Type type, MemberInfo member)
		{
			Type declaring = member.DeclaringType;

			if (!EngineMemberNames.IsEngine(declaring.Namespace))
				return false;

			if (IsStatic(member))
				return declaring != type && !EngineMemberNames.IsOperator(member.Name);

			MethodInfo method = member as MethodInfo;

			return method != null && EngineMemberNames.ReachesByName(declaring.FullName, method.Name)
				&& Array.Exists(method.GetParameters(), p => EngineMemberNames.IsName((p.ParameterType.IsByRef ? p.ParameterType.GetElementType() : p.ParameterType).FullName));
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
			if (type == null || string.IsNullOrEmpty(name) || !IsOfEngine(type))
				return null;

			for (Type t = type; t != null; t = t.BaseType)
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
						: "{0} is a method of {1} that reaches C# by a name in text. [assembly: MoonSharpShowMember(typeof({2}), \"{0}\")] in C# shows it to scripts",
						member.Name, t.FullName, type.Name);
				}
			}

			return null;
		}
	}
}
