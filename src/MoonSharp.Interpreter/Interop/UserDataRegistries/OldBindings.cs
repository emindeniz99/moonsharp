using System;
using System.Collections.Generic;
using System.Linq;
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

			string[] open = OpenMethods(descriptor).ToArray();

			if (open.Length > 0)
				throw new InvalidOperationException(string.Format("the binding of {0} was made by an older MoonSharp and shows scripts what is hidden: {1}. "
					+ "Make it again: compile the assembly with the source generator of this version, or run Hardwire again", descriptor.Type.FullName, string.Join(", ", open)));
		}

		private static IEnumerable<string> OpenMethods(DispatchingUserDataDescriptor descriptor)
		{
			const BindingFlags all = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.FlattenHierarchy;
			Type type = descriptor.Type;
			MethodInfo[] methods = type.GetMethods(all);
			MethodInfo[] shown = EngineMembers.IsOfEngine(type) ? EngineMembers.WithoutHidden(type, methods, EngineMembers.ShownBy(type)) : methods;
			List<string> ignored = type.GetCustomAttributes(typeof(MoonSharpHideMemberAttribute), true).Select(a => ((MoonSharpHideMemberAttribute)a).MemberName).ToList();
			var accessors = StandardUserDataDescriptor.GetHiddenAccessors(type.GetProperties(all).Concat<MemberInfo>(type.GetEvents(all)), ignored) ?? new List<MethodInfo>();
			List<MethodInfo> hidden = methods.Where(m => Array.IndexOf(shown, m) < 0 || accessors.Contains(m) && m.GetVisibilityFromAttributes() != true).ToList();

			foreach (string name in hidden.Select(m => m.Name).Distinct())
			{
				var bound = descriptor.FindMember(name) as OverloadedMethodMemberDescriptor;

				// Another overload, or a method of a derived class with the name, can be visible.
				if (bound != null && bound.Overloads.Length > methods.Count(m => m.Name == name && !hidden.Contains(m) && (m.GetVisibilityFromAttributes() ?? m.IsPublic)))
					yield return name;
			}
		}
	}
}
