using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading;
using MoonSharp.Interpreter.Compatibility;
using MoonSharp.Interpreter.DataStructs;
using MoonSharp.Interpreter.Interop.BasicDescriptors;
using MoonSharp.Interpreter.Interop.RegistrationPolicies;
using MoonSharp.Interpreter.Interop.StandardDescriptors;

namespace MoonSharp.Interpreter.Interop.UserDataRegistries
{
	/// <summary>
	/// Registry of all type descriptors. Use UserData statics to access these.
	/// </summary>
	internal static class TypeDescriptorRegistry
	{
		private static object s_Lock = new object();
		private static Dictionary<Type, IUserDataDescriptor> s_TypeRegistry = new Dictionary<Type, IUserDataDescriptor>();
		private static Dictionary<Type, IUserDataDescriptor> s_TypeRegistryHistory = new Dictionary<Type, IUserDataDescriptor>();
		private static InteropAccessMode s_DefaultAccessMode = InteropAccessMode.LazyOptimized;
		private static IRegistrationPolicy s_RegistrationPolicy = InteropRegistrationPolicy.Default;

		// Descriptors resolved through base types or interfaces for types that are not registered
		// themselves, including negative (null) results, keyed by searchInterfaces. Cleared whenever a
		// registration or the policy changes; read and written under s_Lock like the registry.
		private static Dictionary<Type, IUserDataDescriptor> s_ResolvedWithInterfaces = new Dictionary<Type, IUserDataDescriptor>();
		private static Dictionary<Type, IUserDataDescriptor> s_ResolvedWithoutInterfaces = new Dictionary<Type, IUserDataDescriptor>();

		// The types that objects had when they went to a script last, read without the lock: C# passes objects of the same
		// few types at every call. Each registration change starts a new array, and a type has one entry, so a program
		// that uses more types than there are places allocates nothing.
		internal sealed class ObjectType
		{
			public Type Type;
			public IUserDataDescriptor Descriptor;

			/// <summary>
			/// Whether every object of the type becomes a new userdata: no other conversion takes it.
			/// </summary>
			public bool BecomesUserData;
		}

		private static ObjectType[] s_Recent = new ObjectType[8];
		private static int s_NextRecent;
		// Null until the first object.
		private static Dictionary<Type, ObjectType> s_ObjectTypes;

		/// <summary>
		/// A type of the library that nothing has asked for yet. Its descriptor needs reflection, which a game with
		/// generated bindings needs nowhere else at its start. So TryGetRegistered makes it at the first look, with the
		/// access mode that was the default when the type was named here.
		/// </summary>
		private sealed class Pending
		{
			public Type Type;
			public InteropAccessMode AccessMode;
			public string FriendlyName;
		}

		// Seven at most, so not a dictionary, whose type takes longer to set up than this start takes.
		private static readonly GrowingArray<Pending> s_Pending = OwnTypes();

		private static GrowingArray<Pending> OwnTypes()
		{
			var types = new GrowingArray<Pending>();
			AddPending<EventFacade>(types, InteropAccessMode.NoReflectionAllowed);
			AddPending<AnonWrapper>(types, InteropAccessMode.HideMembers);
			AddPending<EnumerableWrapper>(types, InteropAccessMode.NoReflectionAllowed);
			AddPending<Serialization.Json.JsonNull>(types, InteropAccessMode.Reflection);
			AddPending<Serialization.Json.JsonEmptyArray>(types, InteropAccessMode.Reflection);
			return types;
		}

		private static void AddPending<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)] T>(GrowingArray<Pending> types, InteropAccessMode accessMode, string friendlyName = null)
		{
			types.Add(new Pending() { Type = typeof(T), AccessMode = accessMode, FriendlyName = friendlyName });
		}

		/// <summary>
		/// Registers a type of the library, which has no MoonSharpUserData attribute, when something asks for it first. A
		/// host sees no difference: a policy of its own is asked at once.
		/// </summary>
		internal static void RegisterLater<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)] T>(InteropAccessMode accessMode, string friendlyName = null)
		{
			lock (s_Lock)
			{
				if (!KeepsFirstDescriptor(s_RegistrationPolicy))
					RegisterType_Impl(typeof(T), accessMode, friendlyName, null);
				else if (!s_TypeRegistry.ContainsKey(typeof(T)) && PendingIndex(typeof(T)) < 0)
				{
					AddPending<T>(s_Pending, accessMode == InteropAccessMode.Default ? s_DefaultAccessMode : accessMode, friendlyName);
					// As a registration does: a "no descriptor" that was remembered for the type or a class of it ends here.
					ClearResolvedCache();
				}
			}
		}

		// Under s_Lock, as every look into the registry.
		private static bool TryGetRegistered(Type type, out IUserDataDescriptor descriptor)
		{
			if (s_TypeRegistry.TryGetValue(type, out descriptor))
				return true;

			int index = PendingIndex(type);

			if (index < 0)
				return false;

			// The last one takes its place.
			Pending pending = s_Pending[index], last = s_Pending.RemoveLast();

			if (pending != last)
				s_Pending[index] = last;

			descriptor = RegisterType_Impl(type, pending.AccessMode, pending.FriendlyName, null);
			return descriptor != null;
		}

		private static void RegisterPending()
		{
			IUserDataDescriptor descriptor;

			foreach (Pending pending in s_Pending.ToArray())
				TryGetRegistered(pending.Type, out descriptor);
		}

		private static int PendingIndex(Type type)
		{
			for (int k = s_Pending.Count - 1; k >= 0; k--)
				if (s_Pending[k].Type == type)
					return k;

			return -1;
		}

		/// <summary>
		/// Registers all types marked with a MoonSharpUserDataAttribute that ar contained in an assembly.
		/// </summary>
		/// <param name="asm">The assembly.</param>
		/// <param name="includeExtensionTypes">if set to <c>true</c> extension types are registered to the appropriate registry.</param>
		internal static void RegisterAssembly(Assembly asm = null, bool includeExtensionTypes = false)
		{
			if (asm == null)
			{
				asm = Assembly.GetCallingAssembly();
			}

			if (includeExtensionTypes)
			{
				foreach (Type type in asm.SafeGetTypes())
				{
					Attribute[] attributes = Framework.Do.GetCustomAttributes(type, typeof(ExtensionAttribute), true);

					if (attributes != null && attributes.Length > 0)
						UserData.RegisterExtensionType(type);
				}
			}

			foreach (Type type in asm.SafeGetTypes())
			{
				Attribute[] attributes = Framework.Do.GetCustomAttributes(type, typeof(MoonSharpUserDataAttribute), true);

				if (attributes != null && attributes.Length > 0)
					UserData.RegisterType(type, ((MoonSharpUserDataAttribute)attributes[0]).AccessMode);
			}
		}


		/// <summary>
		/// Determines whether the specified type is registered. Note that this should be used only to check if a descriptor
		/// has been registered EXACTLY. For many types a descriptor can still be created, for example through the descriptor
		/// of a base type or implemented interfaces.
		/// </summary>
		/// <param name="type">The type</param>
		/// <returns></returns>
		internal static bool IsTypeRegistered(Type type)
		{
			lock (s_Lock)
				return s_TypeRegistry.ContainsKey(type) || PendingIndex(type) >= 0;
		}


		/// <summary>
		/// Unregisters a type.
		/// WARNING: unregistering types at runtime is a dangerous practice and may cause unwanted errors.
		/// Use this only for testing purposes or to re-register the same type in a slightly different way.
		/// Additionally, it's a good practice to discard all previous loaded scripts after calling this method.
		/// </summary>
		/// <param name="t">The The type to be unregistered</param>
		internal static void UnregisterType(Type t)
		{
			lock (s_Lock)
			{
				IUserDataDescriptor registered;

				if (TryGetRegistered(t, out registered))
				{
					PerformRegistration(t, null, registered);
				}
			}
		}

		/// <summary>
		/// Gets or sets the default access mode to be used in the whole application
		/// </summary>
		/// <value>
		/// The default access mode.
		/// </value>
		/// <exception cref="System.ArgumentException">InteropAccessMode is InteropAccessMode.Default</exception>
		internal static InteropAccessMode DefaultAccessMode
		{
			get { return s_DefaultAccessMode; }
			set
			{
				if (value == InteropAccessMode.Default)
					throw new ArgumentException("InteropAccessMode is InteropAccessMode.Default");

				s_DefaultAccessMode = value;
			}
		}

		/// <summary>
		/// Registers a proxy type.
		/// </summary>
		/// <param name="proxyFactory">The proxy factory.</param>
		/// <param name="accessMode">The access mode.</param>
		/// <param name="friendlyName">Name of the friendly.</param>
		/// <returns></returns>
		internal static IUserDataDescriptor RegisterProxyType_Impl(IProxyFactory proxyFactory, InteropAccessMode accessMode, string friendlyName)
		{
			IUserDataDescriptor proxyDescriptor = RegisterType_Impl(proxyFactory.ProxyType, accessMode, friendlyName, null);
			return RegisterType_Impl(proxyFactory.TargetType, accessMode, friendlyName, new ProxyUserDataDescriptor(proxyFactory, proxyDescriptor, friendlyName));
		}


		/// <summary>
		/// Registers a type
		/// </summary>
		/// <param name="type">The type.</param>
		/// <param name="accessMode">The access mode (used only if a default type descriptor is created).</param>
		/// <param name="friendlyName">Friendly name of the descriptor.</param>
		/// <param name="descriptor">The descriptor, or null to use a default one.</param>
		/// <returns></returns>
		internal static IUserDataDescriptor RegisterType_Impl(Type type, InteropAccessMode accessMode, string friendlyName, IUserDataDescriptor descriptor)
		{
			accessMode = ResolveDefaultAccessModeForType(accessMode, type);

			lock (s_Lock)
			{
				IUserDataDescriptor oldDescriptor = null;
				TryGetRegistered(type, out oldDescriptor);

				if (descriptor == null)
				{
					// The built-in policies keep the first descriptor, so a repeated registration builds none by reflection.
					if (oldDescriptor != null && KeepsFirstDescriptor(RegistrationPolicy))
						return oldDescriptor;

					if (IsTypeBlacklisted(type))
						return null;

					if (Array.Exists(Framework.Do.GetInterfaces(type), ii => ii == typeof(IUserDataType)))
					{
						AutoDescribingUserDataDescriptor audd = new AutoDescribingUserDataDescriptor(type, friendlyName);
						return PerformRegistration(type, audd, oldDescriptor);
					}
					else if (Framework.Do.IsGenericTypeDefinition(type))
					{
						StandardGenericsUserDataDescriptor typeGen = new StandardGenericsUserDataDescriptor(type, accessMode);
						return PerformRegistration(type, typeGen, oldDescriptor);
					}
					else if (Framework.Do.IsEnum(type))
					{
						var enumDescr = new StandardEnumUserDataDescriptor(type, friendlyName);
						return PerformRegistration(type, enumDescr, oldDescriptor);
					}
					else
					{
#if (UNITY_EDITOR || DEVELOPMENT_BUILD) && !MOONSHARP_NO_REFLECTION_WARNING
						ReflectionWarning.Registered(type, accessMode);
#endif
						StandardUserDataDescriptor udd = new StandardUserDataDescriptor(type, accessMode, friendlyName);

						if (accessMode == InteropAccessMode.BackgroundOptimized)
						{
							ThreadPool.QueueUserWorkItem(o =>
							{
								// Best effort: an exception on a pool thread would end the process, and members
								// that are not optimized keep working through reflection.
								try { ((IOptimizableDescriptor)udd).Optimize(); }
								catch (Exception) { }
							});
						}

						return PerformRegistration(type, udd, oldDescriptor);
					}
				}
				else
				{
					OldBindings.Check(descriptor as DispatchingUserDataDescriptor);
					PerformRegistration(type, descriptor, oldDescriptor);
					return descriptor;
				}
			}
		}

		private static bool KeepsFirstDescriptor(IRegistrationPolicy policy)
		{
			Type t = policy.GetType();
			return t == typeof(DefaultRegistrationPolicy) || t == typeof(AutomaticRegistrationPolicy) || t == typeof(PermanentRegistrationPolicy);
		}

		private static IUserDataDescriptor PerformRegistration(Type type, IUserDataDescriptor newDescriptor, IUserDataDescriptor oldDescriptor)
		{
			IUserDataDescriptor result = RegistrationPolicy.HandleRegistration(newDescriptor, oldDescriptor);

			if (result != oldDescriptor)
			{
				ClearResolvedCache();

				if (result == null)
				{
					s_TypeRegistry.Remove(type);
				}
				else
				{
					UnloadableTypes.Watch(type);
					s_TypeRegistry[type] = result;
					s_TypeRegistryHistory[type] = result;
				}
			}

			return result;
		}

		/// <summary>
		/// Resolves the default type of the access mode for the given type
		/// </summary>
		/// <param name="accessMode">The access mode.</param>
		/// <param name="type">The type.</param>
		/// <returns></returns>
		internal static InteropAccessMode ResolveDefaultAccessModeForType(InteropAccessMode accessMode, Type type)
		{
			if (accessMode == InteropAccessMode.Default)
			{
				MoonSharpUserDataAttribute attr = Framework.Do.GetCustomAttributes(type, true).Only<MoonSharpUserDataAttribute>();

				if (attr != null)
					accessMode = attr.AccessMode;
			}


			if (accessMode == InteropAccessMode.Default)
				accessMode = s_DefaultAccessMode;

			return accessMode;
		}


		/// <summary>
		/// What is known about the objects of a type, or null when it is not one of the last.
		/// </summary>
		internal static ObjectType RecentObjectType(Type type)
		{
			foreach (ObjectType recent in s_Recent)
			{
				if (recent != null && (object)recent.Type == type)
					return recent;
			}

			return null;
		}

		/// <summary>
		/// The descriptor for an object of the given type: <see cref="GetDescriptorForType"/> with its interfaces.
		/// </summary>
		internal static IUserDataDescriptor GetDescriptorForObjectType(Type type)
		{
			ObjectType recent = RecentObjectType(type);

			if (recent != null)
				return recent.Descriptor;

			lock (s_Lock)
			{
				ObjectType known;

				if (s_ObjectTypes == null)
					s_ObjectTypes = new Dictionary<Type, ObjectType>();

				if (!s_ObjectTypes.TryGetValue(type, out known))
				{
					IUserDataDescriptor descriptor = GetDescriptorForType(type, true);

					// Another policy may answer differently next time, and so may a generator.
					if (!KeepsFirstDescriptor(RegistrationPolicy) || !(s_TypeRegistry.ContainsKey(type) || s_ResolvedWithInterfaces.ContainsKey(type)))
						return descriptor;

					known = new ObjectType() { Type = type, Descriptor = descriptor };
					s_ObjectTypes.Add(type, known);
				}

				Volatile.Write(ref s_Recent[s_NextRecent++ & 7], known);
				return known.Descriptor;
			}
		}

		/// <summary>
		/// Gets the best possible type descriptor for a specified CLR type.
		/// </summary>
		/// <param name="type">The CLR type for which the descriptor is desired.</param>
		/// <param name="searchInterfaces">if set to <c>true</c> interfaces are used in the search.</param>
		/// <param name="allowAutoRegistration">if set to <c>false</c>, the registration policy is not asked to register the type.</param>
		/// <returns></returns>
		internal static IUserDataDescriptor GetDescriptorForType(Type type, bool searchInterfaces, bool allowAutoRegistration = true)
		{
			lock (s_Lock)
			{
				IUserDataDescriptor typeDescriptor = null;

				// if the type has been explicitly registered, return its descriptor as it's complete
				if (TryGetRegistered(type, out typeDescriptor))
					return typeDescriptor;

				if (allowAutoRegistration && RegistrationPolicy.AllowTypeAutoRegistration(type))
				{
					// No autoreg of delegates, nor of types, members and assemblies: GetType(), which every object has,
					// would give a script all of C#.
					if (!Framework.Do.IsAssignableFrom((typeof(Delegate)), type) && !Framework.Do.IsAssignableFrom(typeof(ICustomAttributeProvider), type))
					{
						return RegisterType_Impl(type, DefaultAccessMode, type.FullName, null);
					}
				}

				Dictionary<Type, IUserDataDescriptor> resolved = searchInterfaces ? s_ResolvedWithInterfaces : s_ResolvedWithoutInterfaces;

				if (resolved.TryGetValue(type, out typeDescriptor))
					return typeDescriptor;

				bool usedGenerator;
				typeDescriptor = ResolveDescriptorForUnregisteredType(type, searchInterfaces, out usedGenerator);

				// A generator may register types or answer differently over time, so its results are not kept.
				if (!usedGenerator)
				{
					UnloadableTypes.Watch(type);
					resolved[type] = typeDescriptor;
				}

				return typeDescriptor;
			}
		}

		/// <summary>
		/// Drops the types that are unloading, from the history too: nothing can use them again.
		/// </summary>
		internal static void Forget(Func<Type, bool> unloading)
		{
			lock (s_Lock)
			{
				UnloadableTypes.Forget(s_TypeRegistry, unloading);
				UnloadableTypes.Forget(s_TypeRegistryHistory, unloading);
				ClearResolvedCache();
			}
		}

		private static void ClearResolvedCache()
		{
			s_ResolvedWithInterfaces.Clear();
			s_ResolvedWithoutInterfaces.Clear();

			if (s_ObjectTypes != null && s_ObjectTypes.Count > 0)
			{
				s_ObjectTypes.Clear();
				Volatile.Write(ref s_Recent, new ObjectType[8]);
			}
		}

		private static IUserDataDescriptor ResolveDescriptorForUnregisteredType(Type type, bool searchInterfaces, out bool usedGenerator)
		{
			IUserDataDescriptor typeDescriptor = null;
			usedGenerator = false;

			// search for the base object descriptors
			for (Type t = type; t != null; t = Framework.Do.GetBaseType(t))
			{
				IUserDataDescriptor u;

				if (TryGetRegistered(t, out u))
				{
					typeDescriptor = u;
					break;
				}
				else if (Framework.Do.IsGenericType(t))
				{
					if (TryGetRegistered(t.GetGenericTypeDefinition(), out u))
					{
						typeDescriptor = u;
						break;
					}
				}
			}

			if (typeDescriptor is IGeneratorUserDataDescriptor)
			{
				usedGenerator = true;
				typeDescriptor = ((IGeneratorUserDataDescriptor)typeDescriptor).Generate(type);
			}


			// we should not search interfaces (for example, it's just for statics..), no need to look further
			if (!searchInterfaces)
				return typeDescriptor;

			List<IUserDataDescriptor> descriptors = new List<IUserDataDescriptor>();

			if (typeDescriptor != null)
				descriptors.Add(typeDescriptor);


			if (searchInterfaces)
			{
				foreach (Type interfaceType in Framework.Do.GetInterfaces(type))
				{
					IUserDataDescriptor interfaceDescriptor;

					if (TryGetRegistered(interfaceType, out interfaceDescriptor))
					{
						if (interfaceDescriptor is IGeneratorUserDataDescriptor)
						{
							usedGenerator = true;
							interfaceDescriptor = ((IGeneratorUserDataDescriptor)interfaceDescriptor).Generate(type);
						}

						if (interfaceDescriptor != null)
							descriptors.Add(interfaceDescriptor);
					}
					else if (Framework.Do.IsGenericType(interfaceType))
					{
						if (TryGetRegistered(interfaceType.GetGenericTypeDefinition(), out interfaceDescriptor))
						{
							if (interfaceDescriptor is IGeneratorUserDataDescriptor)
							{
								usedGenerator = true;
								interfaceDescriptor = ((IGeneratorUserDataDescriptor)interfaceDescriptor).Generate(type);
							}

							if (interfaceDescriptor != null)
								descriptors.Add(interfaceDescriptor);
						}
					}
				}
			}

			if (descriptors.Count == 1)
				return descriptors[0];
			else if (descriptors.Count == 0)
				return null;
			else
				return new CompositeUserDataDescriptor(descriptors, type);
		}


		/// <summary>
		/// Determines whether the specified type is blacklisted.
		/// Blacklisted types CANNOT be registered using default descriptors but they can still be registered
		/// with custom descriptors. Forcing registration of blacklisted types in this way can introduce
		/// side effects.
		/// </summary>
		/// <param name="t">The t.</param>
		/// <returns></returns>
		public static bool IsTypeBlacklisted(Type t)
		{
			if (Framework.Do.IsValueType(t) && Array.IndexOf(Framework.Do.GetInterfaces(t), typeof(System.Collections.IEnumerator)) >= 0)
				return true;

			return false;
		}

		private static KeyValuePair<Type, IUserDataDescriptor>[] CopyOf(ICollection<KeyValuePair<Type, IUserDataDescriptor>> registry)
		{
			var copy = new KeyValuePair<Type, IUserDataDescriptor>[registry.Count];
			registry.CopyTo(copy, 0);
			return copy;
		}

		/// <summary>
		/// Gets the list of registered types.
		/// </summary>
		/// <value>
		/// The registered types.
		/// </value>
		public static IEnumerable<KeyValuePair<Type, IUserDataDescriptor>> RegisteredTypes
		{
			get
			{
				lock (s_Lock)
				{
					RegisterPending();
					return CopyOf(s_TypeRegistry);
				}
			}
		}

		/// <summary>
		/// Gets the list of registered types, including unregistered types.
		/// </summary>
		/// <value>
		/// The registered types.
		/// </value>
		public static IEnumerable<KeyValuePair<Type, IUserDataDescriptor>> RegisteredTypesHistory
		{
			get
			{
				lock (s_Lock)
				{
					RegisterPending();
					return CopyOf(s_TypeRegistryHistory);
				}
			}
		}


		/// <summary>
		/// Gets or sets the registration policy.
		/// </summary>
		internal static IRegistrationPolicy RegistrationPolicy
		{
			get { return s_RegistrationPolicy; }
			set
			{
				lock (s_Lock)
				{
					// Another policy is asked about later registrations only.
					if (value == null || !KeepsFirstDescriptor(value))
						RegisterPending();

					s_RegistrationPolicy = value;
					ClearResolvedCache();
				}
			}
		}


	}
}
