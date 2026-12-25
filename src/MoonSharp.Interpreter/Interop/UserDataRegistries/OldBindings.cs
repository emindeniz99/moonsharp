using System;
using System.Collections.Generic;
using System.Reflection;
using MoonSharp.Interpreter.Interop.BasicDescriptors;

namespace MoonSharp.Interpreter.Interop.UserDataRegistries
{
	/// <summary>
	/// Bindings of the source generator and of Hardwire are code: what MoonSharp hides from scripts since they were
	/// written, they still show. Those that do are refused, so that nobody ships them without a word.
	/// </summary>
	internal static class OldBindings
	{
		/// <exception cref="InvalidOperationException">The descriptor shows scripts a method that is hidden.</exception>
		internal static void Check(DispatchingUserDataDescriptor descriptor)
		{
			// Reflection, which a new binding does not need.
			if (descriptor == null || !descriptor.IsOldBinding)
				return;

			List<string> open = OpenMethods(descriptor);

			if (open.Count > 0)
				throw new InvalidOperationException(string.Format("the binding of {0} was made by an older MoonSharp and shows scripts what is hidden: {1}. "
					+ "Make it again: compile the assembly with the source generator of this version, or run Hardwire again", descriptor.Type.FullName, string.Join(", ", open)));
		}

		private static List<string> OpenMethods(DispatchingUserDataDescriptor descriptor)
		{
			const BindingFlags all = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.FlattenHierarchy;
			Type type = descriptor.Type;
			MethodInfo[] methods = type.GetMethods(all);
			MethodInfo[] shown = EngineMembers.IsOfEngine(type) ? EngineMembers.WithoutHidden(type, methods, EngineMembers.ShownBy(type)) : methods;
			var ignored = new List<string>();

			foreach (MoonSharpHideMemberAttribute attribute in type.GetCustomAttributes(typeof(MoonSharpHideMemberAttribute), true))
				ignored.Add(attribute.MemberName);

			var data = new List<MemberInfo>(type.GetProperties(all));
			data.AddRange(type.GetEvents(all));
			var accessors = StandardUserDataDescriptor.GetHiddenAccessors(data, ignored) ?? new List<MethodInfo>();
			MethodInfo[] hidden = Array.FindAll(methods, m => Array.IndexOf(shown, m) < 0 || accessors.Contains(m) && m.GetVisibilityFromAttributes() != true);
			var seen = new List<string>();
			var open = new List<string>();

			foreach (MethodInfo method in hidden)
			{
				string name = method.Name;

				if (seen.Contains(name))
					continue;

				seen.Add(name);
				var bound = descriptor.FindMember(name) as OverloadedMethodMemberDescriptor;

				// Another overload, or a method of a derived class with the name, can be visible.
				if (bound != null && bound.Overloads.Length > Array.FindAll(methods, m => m.Name == name && Array.IndexOf(hidden, m) < 0 && (m.GetVisibilityFromAttributes() ?? m.IsPublic)).Length)
					open.Add(name);
			}

			return open;
		}
	}
}
