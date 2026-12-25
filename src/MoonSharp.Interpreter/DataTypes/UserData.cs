using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading;
using MoonSharp.Interpreter.Compatibility;
using MoonSharp.Interpreter.Interop;
using MoonSharp.Interpreter.Interop.BasicDescriptors;
using MoonSharp.Interpreter.Interop.RegistrationPolicies;
using MoonSharp.Interpreter.Interop.StandardDescriptors;
using MoonSharp.Interpreter.Interop.UserDataRegistries;
using MoonSharp.Interpreter.Serialization.Json;

namespace MoonSharp.Interpreter
{
	/// <summary>
	/// Class exposing C# objects as Lua userdata.
	/// For efficiency, a global registry of types is maintained, instead of a per-script one.
	/// </summary>
	public sealed class UserData : RefIdObject
	{
		internal override int CountedBy { get; set; }

		private UserData()
		{
			// This type can only be instantiated using one of the Create methods
		}

		/// <summary>
		/// Gets or sets the "uservalue". See debug.getuservalue and debug.setuservalue.
		/// http://www.lua.org/manual/5.2/manual.html#pdf-debug.setuservalue
		/// </summary>
		public DynValue UserValue { get; set; }

		/// <summary>
		/// Gets the object associated to this userdata (null for statics)
		/// </summary>
		public object Object { get; private set; }

		/// <summary>
		/// Gets the type descriptor of this userdata
		/// </summary>
		public IUserDataDescriptor Descriptor { get; private set; }

		// The last bound method callbacks read from this userdata (see DispatchingUserDataDescriptor.IndexUserData).
		// Entries are immutable and stored with Volatile.Write, so a userdata shared between threads never shows a
		// torn one.
		private BoundMember m_BoundMembers;

		private sealed class BoundMember
		{
			public readonly Script Script;
			public readonly string Name;
			public readonly int Version;
			public readonly DynValue Value;
			public readonly BoundMember Previous;

			public BoundMember(Script script, string name, int version, DynValue value, BoundMember previous)
			{
				Script = script;
				Name = name;
				Version = version;
				Value = value;
				Previous = previous;
			}
		}

		internal DynValue FindBoundMember(Script script, string name, int version)
		{
			for (BoundMember e = m_BoundMembers; e != null; e = e.Previous)
			{
				if (e.Version == version && e.Script == script && string.Equals(e.Name, name))
					return e.Value;
			}

			return null;
		}

		// Keeps the two most recent entries: enough for code that alternates two methods on one object.
		internal void StoreBoundMember(Script script, string name, int version, DynValue value)
		{
			BoundMember last = m_BoundMembers;
			BoundMember keep = (last != null && last.Version == version) ? new BoundMember(last.Script, last.Name, last.Version, last.Value, null) : null;
			Volatile.Write(ref m_BoundMembers, new BoundMember(script, name, version, value, keep));
		}



		// What a hash code of an object comes from.
		private enum HashSource
		{
			Descriptor,
			Identity, // Equals(object) is Object.Equals
			Value, // a struct or an enum
		}

		// The lowest two bits are of HashSource, the others the bytes of a struct in a box. An int: BuildTimeScopeBlock.
		private static readonly Dictionary<Type, int> s_HashSources = new Dictionary<Type, int>();

		/// <summary>
		/// A hash code consistent with DynValue.Equals for userdata, which requires the same descriptor
		/// and objects that are Equals. An object compared by reference hashes by identity, a struct by its
		/// value; any other object hashes by its descriptor only, because its Equals may follow state that
		/// changes while the value is a table key. A table keeps a copy of a struct (<see cref="ToKey"/>).
		/// </summary>
		internal int GetHashCodeForEquals()
		{
			object o = Object;

			switch (o != null ? HashSourceOf(o.GetType()) : HashSource.Descriptor)
			{
				case HashSource.Identity: return RuntimeHelpers.GetHashCode(o);
				case HashSource.Value: return o.GetHashCode();
				default: return RuntimeHelpers.GetHashCode(Descriptor);
			}
		}

		internal bool IsComparedByReference
		{
			get { return Object != null && HashSourceOf(Object.GetType()) == HashSource.Identity; }
		}

		/// <summary>
		/// The userdata that a table keeps as a new key: for a struct a copy, because a script can change the fields of
		/// the one it has.
		/// </summary>
		internal UserData ToKey()
		{
			object o = Object;

			if (!(o is ValueType) || o is Enum || HashSourceOf(o.GetType()) != HashSource.Value)
				return this;

			return new UserData { Object = RuntimeHelpers.GetObjectValue(o), Descriptor = Descriptor, UserValue = UserValue };
		}

		/// <summary>
		/// For the memory limit: the bytes of the box when the object is a struct, which a table copies
		/// (<see cref="ToKey"/>), else 0.
		/// </summary>
		internal int StructBytes
		{
			get { return Object is ValueType ? InfoOf(Object.GetType()) >> 2 : 0; }
		}

		// About: without the gaps between the fields.
		private static int SizeOf(Type t)
		{
			if (!Framework.Do.IsValueType(t))
				return 8;

			switch (Type.GetTypeCode(t)) // of an enum, that of its numbers
			{
				case TypeCode.Boolean: case TypeCode.SByte: case TypeCode.Byte: return 1;
				case TypeCode.Char: case TypeCode.Int16: case TypeCode.UInt16: return 2;
				case TypeCode.Int32: case TypeCode.UInt32: case TypeCode.Single: return 4;
				case TypeCode.Int64: case TypeCode.UInt64: case TypeCode.Double: case TypeCode.DateTime: return 8;
				case TypeCode.Decimal: return 16;
			}

			int size = 0;

			foreach (FieldInfo field in Framework.Do.GetFields(t))
				if (!field.IsStatic)
					size += field.FieldType == t ? 8 : SizeOf(field.FieldType); // IntPtr has itself

			return size;
		}

		private static HashSource HashSourceOf(Type t)
		{
			return (HashSource)(InfoOf(t) & 3);
		}

		private static int InfoOf(Type t)
		{
			lock (s_HashSources)
			{
				int result;

				if (!s_HashSources.TryGetValue(t, out result))
				{
					MethodInfo equals = Framework.Do.GetMethod(t, "Equals", new Type[] { typeof(object) });

					if (equals != null && equals.DeclaringType == typeof(object))
						result = (int)HashSource.Identity;
					else if (equals != null && Framework.Do.IsValueType(t))
					{
						// A struct that has an Equals of its own and no GetHashCode breaks the rule that equal values have equal hashes.
						MethodInfo hash = Framework.Do.GetMethod(t, "GetHashCode", new Type[0]);

						if (hash != null && hash.DeclaringType == equals.DeclaringType)
							result = (int)HashSource.Value;
					}

					if (Framework.Do.IsValueType(t))
						result |= 16 + (SizeOf(t) + 7 & ~7) << 2;

					UnloadableTypes.Watch(t);
					s_HashSources[t] = result;
				}

				return result;
			}
		}

		internal static void ForgetReferenceEquality(Func<Type, bool> unloading)
		{
			lock (s_HashSources)
				UnloadableTypes.Forget(s_HashSources, unloading);
		}

		/// <summary>
		/// Registers a type for userdata interop
		/// </summary>
		/// <typeparam name="T">The type to be registered</typeparam>
		/// <param name="accessMode">The access mode (optional).</param>
		/// <param name="friendlyName">Friendly name for the type (optional)</param>
		public static IUserDataDescriptor RegisterType<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)] T>(InteropAccessMode accessMode = InteropAccessMode.Default, string friendlyName = null)
		{
			return TypeDescriptorRegistry.RegisterType_Impl(typeof(T), accessMode, friendlyName, null);
		}

		/// <summary>
		/// Registers a type for userdata interop
		/// </summary>
		/// <param name="type">The type to be registered</param>
		/// <param name="accessMode">The access mode (optional).</param>
		/// <param name="friendlyName">Friendly name for the type (optional)</param>
		public static IUserDataDescriptor RegisterType([DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)] Type type, InteropAccessMode accessMode = InteropAccessMode.Default, string friendlyName = null)
		{
			return TypeDescriptorRegistry.RegisterType_Impl(type, accessMode, friendlyName, null);
		}


		/// <summary>
		/// Shows scripts a member of a registered type that they do not see otherwise, because a class of Unity or Godot has
		/// it: a method that calls C# by a name in text, such as SendMessage, or an inherited static member, such as Destroy.
		/// Call it after the registration, before scripts on other threads use the type. <see cref="MoonSharpShowMemberAttribute"/>
		/// does the same without code.
		/// </summary>
		/// <param name="type">The registered type.</param>
		/// <param name="memberName">The name of the member, with all its overloads.</param>
		/// <exception cref="System.ArgumentException">The type is not registered, or has no public member of that name.</exception>
		public static void ShowMember([DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)] Type type, string memberName)
		{
			var descriptor = TypeDescriptorRegistry.IsTypeRegistered(type) ? GetDescriptorForType(type, false) as DispatchingUserDataDescriptor : null;

			if (descriptor == null)
				throw new ArgumentException(string.Format("{0} is not registered: call UserData.RegisterType first", type.FullName), "type");

			if (!EngineMembers.Show(descriptor, type, memberName))
				throw new ArgumentException(string.Format("{0} has no public member {1}", type.FullName, memberName), "memberName");
		}

		/// <summary>
		/// Registers a proxy type.
		/// </summary>
		/// <param name="proxyFactory">The proxy factory.</param>
		/// <param name="accessMode">The access mode.</param>
		/// <param name="friendlyName">A friendly name for the descriptor.</param>
		/// <returns></returns>
		public static IUserDataDescriptor RegisterProxyType(IProxyFactory proxyFactory, InteropAccessMode accessMode = InteropAccessMode.Default, string friendlyName = null)
		{
			return TypeDescriptorRegistry.RegisterProxyType_Impl(proxyFactory, accessMode, friendlyName);
		}

		/// <summary>
		/// Registers a proxy type using a delegate.
		/// </summary>
		/// <typeparam name="TProxy">The type of the proxy.</typeparam>
		/// <typeparam name="TTarget">The type of the target.</typeparam>
		/// <param name="wrapDelegate">A delegate creating a proxy object from a target object.</param>
		/// <param name="accessMode">The access mode.</param>
		/// <param name="friendlyName">A friendly name for the descriptor.</param>
		/// <returns></returns>
		public static IUserDataDescriptor RegisterProxyType<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)] TProxy, TTarget>(Func<TTarget, TProxy> wrapDelegate, InteropAccessMode accessMode = InteropAccessMode.Default, string friendlyName = null)
			where TProxy : class
			where TTarget : class
		{
			return RegisterProxyType(new DelegateProxyFactory<TProxy, TTarget>(wrapDelegate), accessMode, friendlyName);
		}



		/// <summary>
		/// Registers a type with a custom userdata descriptor
		/// </summary>
		/// <typeparam name="T">The type to be registered</typeparam>
		/// <param name="customDescriptor">The custom descriptor.</param>
		public static IUserDataDescriptor RegisterType<T>(IUserDataDescriptor customDescriptor)
		{
			return TypeDescriptorRegistry.RegisterType_Impl(typeof(T), InteropAccessMode.Default, null, customDescriptor);
		}

		/// <summary>
		/// Registers a type with a custom userdata descriptor
		/// </summary>
		/// <param name="type">The type to be registered</param>
		/// <param name="customDescriptor">The custom descriptor.</param>
		public static IUserDataDescriptor RegisterType(Type type, IUserDataDescriptor customDescriptor)
		{
			return TypeDescriptorRegistry.RegisterType_Impl(type, InteropAccessMode.Default, null, customDescriptor);
		}

		/// <summary>
		/// Registers a type with a custom userdata descriptor
		/// </summary>
		/// <param name="customDescriptor">The custom descriptor.</param>
		public static IUserDataDescriptor RegisterType(IUserDataDescriptor customDescriptor)
		{
			return TypeDescriptorRegistry.RegisterType_Impl(customDescriptor.Type, InteropAccessMode.Default, null, customDescriptor);
		}


		/// <summary>
		/// Registers all types marked with a MoonSharpUserDataAttribute that ar contained in an assembly.
		/// </summary>
		/// <param name="asm">The assembly.</param>
		/// <param name="includeExtensionTypes">if set to <c>true</c> extension types are registered to the appropriate registry.</param>
		public static void RegisterAssembly(Assembly asm = null, bool includeExtensionTypes = false)
		{
			if (asm == null)
			{
				asm = Assembly.GetCallingAssembly();
			}

			TypeDescriptorRegistry.RegisterAssembly(asm, includeExtensionTypes);
		}

		/// <summary>
		/// Determines whether the specified type is registered. Note that this should be used only to check if a descriptor
		/// has been registered EXACTLY. For many types a descriptor can still be created, for example through the descriptor
		/// of a base type or implemented interfaces.
		/// </summary>
		/// <param name="t">The type.</param>
		/// <returns></returns>
		public static bool IsTypeRegistered(Type t)
		{
			return TypeDescriptorRegistry.IsTypeRegistered(t);
		}

		/// <summary>
		/// Determines whether the specified type is registered. Note that this should be used only to check if a descriptor
		/// has been registered EXACTLY. For many types a descriptor can still be created, for example through the descriptor
		/// of a base type or implemented interfaces.
		/// </summary>
		/// <typeparam name="T">The type.</typeparam>
		/// <returns></returns>
		public static bool IsTypeRegistered<T>()
		{
			return TypeDescriptorRegistry.IsTypeRegistered(typeof(T));
		}

		/// <summary>
		/// Unregisters a type.
		/// WARNING: unregistering types at runtime is a dangerous practice and may cause unwanted errors.
		/// Use this only for testing purposes or to re-register the same type in a slightly different way.
		/// Additionally, it's a good practice to discard all previous loaded scripts after calling this method.
		/// </summary>
		/// <typeparam name="T">The type to be unregistered</typeparam>
		public static void UnregisterType<T>()
		{
			TypeDescriptorRegistry.UnregisterType(typeof(T));
		}

		/// <summary>
		/// Unregisters a type.
		/// WARNING: unregistering types at runtime is a dangerous practice and may cause unwanted errors.
		/// Use this only for testing purposes or to re-register the same type in a slightly different way.
		/// Additionally, it's a good practice to discard all previous loaded scripts after calling this method.
		/// </summary>
		/// <param name="t">The The type to be unregistered</param>
		public static void UnregisterType(Type t)
		{
			TypeDescriptorRegistry.UnregisterType(t);
		}

		/// <summary>
		/// Creates a userdata DynValue from the specified object, using a specific descriptor
		/// </summary>
		/// <param name="o">The object</param>
		/// <param name="descr">The descriptor.</param>
		/// <returns></returns>
		public static DynValue Create(object o, IUserDataDescriptor descr)
		{
			return DynValue.NewUserData(New(o, descr));
		}

		internal static UserData New(object o, IUserDataDescriptor descr)
		{
			return new UserData()
			{
				Descriptor = descr,
				Object = o
			};
		}

		/// <summary>
		/// Creates a userdata DynValue from the specified object
		/// </summary>
		/// <param name="o">The object</param>
		/// <returns></returns>
		public static DynValue Create(object o)
		{
			UserData created;
			DynValue v = Create(o, o.GetType(), out created);
			return created != null ? DynValue.NewUserData(created) : v;
		}

		/// <summary>
		/// <see cref="Create(object)"/> without the <see cref="DynValue"/> around a new userdata, for callers
		/// that store it as a VM value: a new userdata comes back in <paramref name="created"/> and the result
		/// is null; a named enum value or a type's static userdata comes back as the result.
		/// <paramref name="type"/> is the type of the object, which the callers know already.
		/// </summary>
		internal static DynValue Create(object o, Type type, out UserData created)
		{
			created = null;

			var descr = TypeDescriptorRegistry.GetDescriptorForObjectType(type);
			if (descr == null)
			{
				if (o is Type)
					return CreateStatic((Type)o);

				return null;
			}

			// A named enum value reuses the read-only value its descriptor already holds.
			var enumDescr = descr as StandardEnumUserDataDescriptor;
			if (enumDescr != null)
			{
				DynValue named = enumDescr.FindNamedValue(o);
				if (named != null)
					return named;
			}

			created = New(o, descr);
			return null;
		}

		/// <summary>
		/// Creates a static userdata DynValue from the specified IUserDataDescriptor
		/// </summary>
		/// <param name="descr">The IUserDataDescriptor</param>
		/// <returns></returns>
		public static DynValue CreateStatic(IUserDataDescriptor descr)
		{
			if (descr == null) return null;

			return DynValue.NewUserData(new UserData()
			{
				Descriptor = descr,
				Object = null
			});
		}

		/// <summary>
		/// Creates a static userdata DynValue from the specified Type
		/// </summary>
		/// <param name="t">The type</param>
		/// <returns></returns>
		public static DynValue CreateStatic(Type t)
		{
			return CreateStatic(GetDescriptorForType(t, false));
		}

		/// <summary>
		/// Creates a static userdata DynValue from the specified Type
		/// </summary>
		/// <typeparam name="T">The Type</typeparam>
		/// <returns></returns>
		public static DynValue CreateStatic<T>()
		{
			return CreateStatic(GetDescriptorForType(typeof(T), false));
		}

		/// <summary>
		/// Gets or sets the registration policy to be used in the whole application
		/// </summary>
		public static IRegistrationPolicy RegistrationPolicy
		{
			get { return TypeDescriptorRegistry.RegistrationPolicy; }
			set { TypeDescriptorRegistry.RegistrationPolicy = value; }
		}

		/// <summary>
		/// Gets or sets the default access mode to be used in the whole application
		/// </summary>
		/// <value>
		/// The default access mode.
		/// </value>
		/// <exception cref="System.ArgumentException">InteropAccessMode is InteropAccessMode.Default</exception>
		public static InteropAccessMode DefaultAccessMode
		{
			get { return TypeDescriptorRegistry.DefaultAccessMode; }
			set { TypeDescriptorRegistry.DefaultAccessMode = value; }
		}

		/// <summary>
		/// Registers how Lua functions become delegates of type <typeparamref name="TDelegate"/> (as
		/// <see cref="Closure.ToDelegate{TDelegate}"/> and arguments of that type convert them). Without a
		/// registration the delegate is built by reflection, which on AOT platforms works only when code for
		/// the delegate's types was compiled ahead of time. The source generator registers a factory for each
		/// delegate type it sees, from <c>GeneratedUserData.RegisterAll()</c>.
		/// </summary>
		/// <param name="factory">Creates the delegate for a function, typically with the typed calls of
		/// <see cref="Closure"/>: <c>f =&gt; x =&gt; f.Call&lt;int, DynValue&gt;(x)</c>.</param>
		public static void RegisterDelegateType<TDelegate>(Func<Closure, TDelegate> factory) where TDelegate : Delegate
		{
			ClosureDelegates.Register(typeof(TDelegate), factory);
		}

		/// <summary>
		/// Registers an extension Type (that is a type containing extension methods)
		/// </summary>
		/// <param name="type">The type.</param>
		/// <param name="mode">The InteropAccessMode.</param>
		public static void RegisterExtensionType([DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicMethods)] Type type, InteropAccessMode mode = InteropAccessMode.Default)
		{
			ExtensionMethodsRegistry.RegisterExtensionType(type, mode);
		}

		/// <summary>
		/// Gets all the extension methods which can match a given name and extending a given Type
		/// </summary>
		/// <param name="name">The name.</param>
		/// <param name="extendedType">The extended type.</param>
		/// <returns></returns>
		public static List<IOverloadableMemberDescriptor> GetExtensionMethodsByNameAndType(string name, Type extendedType)
		{
			return ExtensionMethodsRegistry.GetExtensionMethodsByNameAndType(name, extendedType);
		}

		/// <summary>
		/// Gets a number which gets incremented everytime the extension methods registry changes.
		/// Use this to invalidate caches based on extension methods
		/// </summary>
		/// <returns></returns>
		public static int GetExtensionMethodsChangeVersion()
		{
			return ExtensionMethodsRegistry.GetExtensionMethodsChangeVersion();
		}

		/// <summary>
		/// Gets the best possible type descriptor for a specified CLR type.
		/// </summary>
		/// <typeparam name="T">The CLR type for which the descriptor is desired.</typeparam>
		/// <param name="searchInterfaces">if set to <c>true</c> interfaces are used in the search.</param>
		/// <returns></returns>
		public static IUserDataDescriptor GetDescriptorForType<T>(bool searchInterfaces)
		{
			return TypeDescriptorRegistry.GetDescriptorForType(typeof(T), searchInterfaces);
		}

		/// <summary>
		/// Gets the best possible type descriptor for a specified CLR type.
		/// </summary>
		/// <param name="type">The CLR type for which the descriptor is desired.</param>
		/// <param name="searchInterfaces">if set to <c>true</c> interfaces are used in the search.</param>
		/// <returns></returns>
		public static IUserDataDescriptor GetDescriptorForType(Type type, bool searchInterfaces)
		{
			return TypeDescriptorRegistry.GetDescriptorForType(type, searchInterfaces);
		}


		/// <summary>
		/// Gets the best possible type descriptor for a specified CLR object.
		/// </summary>
		/// <param name="o">The object.</param>
		/// <returns></returns>
		public static IUserDataDescriptor GetDescriptorForObject(object o)
		{
			return TypeDescriptorRegistry.GetDescriptorForType(o.GetType(), true);
		}


		/// <summary>
		/// Gets a table with the description of registered types.
		/// </summary>
		/// <param name="useHistoricalData">if set to true, it will also include the last found descriptor of all unregistered types.</param>
		/// <returns></returns>
		public static Table GetDescriptionOfRegisteredTypes(bool useHistoricalData = false)
		{
			DynValue output = DynValue.NewPrimeTable();
			var registeredTypesPairs = useHistoricalData ? TypeDescriptorRegistry.RegisteredTypesHistory : TypeDescriptorRegistry.RegisteredTypes;

			foreach (var descpair in registeredTypesPairs)
			{
				IWireableDescriptor sd = descpair.Value as IWireableDescriptor;

				if (sd != null)
				{
					DynValue t = DynValue.NewPrimeTable();
					output.Table.Set(descpair.Key.FullName, t);
					sd.PrepareForWiring(t.Table);
				}
			}

			return output.Table;
		}

		/// <summary>
		/// Gets all the registered types.
		/// </summary>
		/// <param name="useHistoricalData">if set to true, it will also include the last found descriptor of all unregistered types.</param>
		/// <returns></returns>
		public static IEnumerable<Type> GetRegisteredTypes(bool useHistoricalData = false)
		{
			var registeredTypesPairs = useHistoricalData ? TypeDescriptorRegistry.RegisteredTypesHistory : TypeDescriptorRegistry.RegisteredTypes;
			var types = new List<Type>();

			foreach (var pair in registeredTypesPairs)
				types.Add(pair.Value.Type);

			return types;
		}



	}
}
