using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using MoonSharp.Interpreter.Compatibility;
using MoonSharp.Interpreter.DataStructs;
using MoonSharp.Interpreter.Interop.BasicDescriptors;

namespace MoonSharp.Interpreter.Interop.UserDataRegistries
{
	/// <summary>
	/// Registry of all extension methods. Use UserData statics to access these.
	/// </summary>
	internal class ExtensionMethodsRegistry
	{
		private static object s_Lock = new object();
		private static MultiDictionary<string, IOverloadableMemberDescriptor> s_Registry = new MultiDictionary<string, IOverloadableMemberDescriptor>();
		private static MultiDictionary<string, UnresolvedGenericMethod> s_UnresolvedGenericsRegistry = new MultiDictionary<string, UnresolvedGenericMethod>();
		private static int s_ExtensionMethodChangeVersion = 0;

		private class UnresolvedGenericMethod
		{
			public readonly MethodInfo Method;
			public readonly InteropAccessMode AccessMode;
			public readonly KeySet<Type> AlreadyAddedTypes = new KeySet<Type>();

			public UnresolvedGenericMethod(MethodInfo mi, InteropAccessMode mode)
			{
				AccessMode = mode;
				Method = mi;
			}
		}

		/// <summary>
		/// Registers an extension Type (that is a type containing extension methods)
		/// </summary>
		/// <param name="type">The type.</param>
		/// <param name="mode">The InteropAccessMode.</param>
		public static void RegisterExtensionType(Type type, InteropAccessMode mode = InteropAccessMode.Default)
		{
			UnloadableTypes.Watch(type);

			lock (s_Lock)
			{
				bool changesDone = false;

				foreach (MethodInfo mi in Framework.Do.GetMethods(type))
				{
					if (!mi.IsStatic || mi.GetCustomAttributes(typeof(ExtensionAttribute), false).Length == 0 || !(mi.GetVisibilityFromAttributes() ?? mi.IsPublic))
						continue;

					if (mi.ContainsGenericParameters)
					{
						s_UnresolvedGenericsRegistry.Add(mi.Name, new UnresolvedGenericMethod(mi, mode));
						changesDone = true;
						continue;
					}

					if (!MethodMemberDescriptor.CheckMethodIsCompatible(mi, false))
						continue;

					var desc = new MethodMemberDescriptor(mi, mode);

					s_Registry.Add(mi.Name, desc);
					changesDone = true;
				}

				if (changesDone)
					++s_ExtensionMethodChangeVersion;
			}
		}

		/// <summary>
		/// Drops the extension methods that are unloading, and those made for a type that is.
		/// </summary>
		internal static void Forget(Func<Type, bool> unloading)
		{
			lock (s_Lock)
			{
				foreach (string name in new List<string>(s_Registry.Keys))
				{
					foreach (IOverloadableMemberDescriptor d in new List<IOverloadableMemberDescriptor>(s_Registry.Find(name)))
					{
						MethodMemberDescriptor method = d as MethodMemberDescriptor;

						if (unloading(d.ExtensionMethodType) || (method != null && unloading(method.MethodInfo.DeclaringType)))
							s_Registry.RemoveValue(name, d);
					}
				}

				foreach (string name in new List<string>(s_UnresolvedGenericsRegistry.Keys))
				{
					foreach (UnresolvedGenericMethod ugm in new List<UnresolvedGenericMethod>(s_UnresolvedGenericsRegistry.Find(name)))
					{
						if (unloading(ugm.Method.DeclaringType))
							s_UnresolvedGenericsRegistry.RemoveValue(name, ugm);
						else
							foreach (Type type in ugm.AlreadyAddedTypes.ToList())
								if (unloading(type))
									ugm.AlreadyAddedTypes.Remove(type);
					}
				}

				// Descriptors look their extension methods up again.
				++s_ExtensionMethodChangeVersion;
			}
		}

		private static object FrameworkGetMethods()
		{
			throw new NotImplementedException();
		}

		/// <summary>
		/// Gets all the extension methods which can match a given name
		/// </summary>
		/// <param name="name">The name.</param>
		/// <returns></returns>
		public static IEnumerable<IOverloadableMemberDescriptor> GetExtensionMethodsByName(string name)
		{
			lock (s_Lock)
				return new List<IOverloadableMemberDescriptor>(s_Registry.Find(name));
		}

		/// <summary>
		/// Gets a number which gets incremented everytime the extension methods registry changes.
		/// Use this to invalidate caches based on extension methods
		/// </summary>
		/// <returns></returns>
		public static int GetExtensionMethodsChangeVersion()
		{
			return s_ExtensionMethodChangeVersion;
		}


		/// <summary>
		/// Gets all the extension methods which can match a given name and extending a given Type
		/// </summary>
		/// <param name="name">The name.</param>
		/// <param name="extendedType">The extended type.</param>
		/// <returns></returns>
		public static List<IOverloadableMemberDescriptor> GetExtensionMethodsByNameAndType(string name, Type extendedType)
		{
			lock (s_Lock)
				return FindByNameAndType(name, extendedType);
		}

		private static List<IOverloadableMemberDescriptor> FindByNameAndType(string name, Type extendedType)
		{
			foreach (UnresolvedGenericMethod ugm in s_UnresolvedGenericsRegistry.Find(name))
			{
				ParameterInfo[] args = ugm.Method.GetParameters();
				if (args.Length == 0) continue;
				Type extensionType = args[0].ParameterType;

				Type genericType = GetGenericMatch(extensionType, extendedType);

				if (genericType != null && ugm.AlreadyAddedTypes.Add(genericType))
				{
					MethodInfo mi = InstantiateMethodInfo(ugm.Method, extensionType, genericType, extendedType);
					if (mi != null)
					{
						if (!MethodMemberDescriptor.CheckMethodIsCompatible(mi, false))
							continue;

						var desc = new MethodMemberDescriptor(mi, ugm.AccessMode);

						s_Registry.Add(ugm.Method.Name, desc);
						++s_ExtensionMethodChangeVersion;
					}
				}
			}

			return new List<IOverloadableMemberDescriptor>(s_Registry.Find(name))
				.FindAll(d => d.ExtensionMethodType != null && Framework.Do.IsAssignableFrom(d.ExtensionMethodType, extendedType));
		}

		private static MethodInfo InstantiateMethodInfo(MethodInfo mi, Type extensionType, Type genericType, Type extendedType)
		{
			Type[] defs = mi.GetGenericArguments();
			Type[] tdefs = Framework.Do.GetGenericArguments(genericType);

			if (tdefs.Length == defs.Length)
			{
#if ENABLE_IL2CPP
				// MakeGenericMethod checks no constraints there, and the call then fails with an exception that pcall does not catch.
				for (int i = 0; i < defs.Length; i++)
				{
					if (!MeetsConstraints(tdefs[i], defs[i]))
						return null;
				}
#endif

				try
				{
					return mi.MakeGenericMethod(tdefs);
				}
				catch (ArgumentException)
				{
					// The type does not meet the method's constraints (where T : struct).
					return null;
				}
				catch (NotSupportedException)
				{
					// NativeAOT has no code for an instantiation it did not see at build time. Skip this
					// overload; the others (Sum(IEnumerable<int>) next to Sum<T>(..., Func<T, int>)) still work.
					return null;
				}
			}

			return null;
		}

#if ENABLE_IL2CPP
		private static bool MeetsConstraints(Type type, Type parameter)
		{
			GenericParameterAttributes attributes = parameter.GenericParameterAttributes;

			if ((attributes & GenericParameterAttributes.NotNullableValueTypeConstraint) != 0
				&& (!type.IsValueType || Nullable.GetUnderlyingType(type) != null))
				return false;

			if ((attributes & GenericParameterAttributes.ReferenceTypeConstraint) != 0 && type.IsValueType)
				return false;

			if ((attributes & GenericParameterAttributes.DefaultConstructorConstraint) != 0
				&& !type.IsValueType && (type.IsAbstract || type.GetConstructor(Type.EmptyTypes) == null))
				return false;

			foreach (Type constraint in parameter.GetGenericParameterConstraints())
			{
				// where T : IComparable<T> is left to the call.
				if (!constraint.ContainsGenericParameters && !constraint.IsAssignableFrom(type))
					return false;
			}

			return true;
		}
#endif

		private static Type GetGenericMatch(Type extensionType, Type extendedType)
		{
			// Not generic: 'this T', 'this T[]', or a type parameter that only other parameters use.
			if (Framework.Do.IsGenericType(extensionType))
			{
				extensionType = extensionType.GetGenericTypeDefinition();

				foreach (Type t in extendedType.GetAllImplementedTypes())
				{
					if (Framework.Do.IsGenericType(t) && t.GetGenericTypeDefinition() == extensionType)
					{
						return t;
					}
				}
			}

			return null;
		}

	}
}
