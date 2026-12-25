using System;
using System.Collections.Generic;
using System.Reflection;
using MoonSharp.Interpreter.Compatibility;
using MoonSharp.Interpreter.Interop.BasicDescriptors;
using MoonSharp.Interpreter.Interop.UserDataRegistries;

namespace MoonSharp.Interpreter.Interop
{
	/// <summary>
	/// Standard descriptor for userdata types.
	/// </summary>
	public class StandardUserDataDescriptor : DispatchingUserDataDescriptor, IWireableDescriptor
	{
		/// <summary>
		/// Gets the interop access mode this descriptor uses for members access
		/// </summary>
		public InteropAccessMode AccessMode { get; private set; }

		/// <summary>
		/// Initializes a new instance of the <see cref="StandardUserDataDescriptor"/> class.
		/// </summary>
		/// <param name="type">The type this descriptor refers to.</param>
		/// <param name="accessMode">The interop access mode this descriptor uses for members access</param>
		/// <param name="friendlyName">A human readable friendly name of the descriptor.</param>
		public StandardUserDataDescriptor(Type type, InteropAccessMode accessMode, string friendlyName = null)
			: base(type, friendlyName)
		{
			if (accessMode == InteropAccessMode.NoReflectionAllowed)
				throw new ArgumentException("Can't create a StandardUserDataDescriptor under a NoReflectionAllowed access mode");

			if (Converters.CompiledAccess.IsOff)
				accessMode = InteropAccessMode.Reflection;

			if (accessMode == InteropAccessMode.Default)
				accessMode = UserData.DefaultAccessMode;

			AccessMode = accessMode;

			FillMemberList();
		}

		/// <summary>
		/// Whether a more derived type declares a visible member with the same name, as C# "new"
		/// does; methods hide methods by their parameters, not here. Reflection returns both members; a
		/// script, like C# code using this type, sees the derived one. Only names in
		/// <paramref name="shared"/> need the check.
		/// </summary>
		private bool IsHiddenByDerivedMember(MemberInfo member, Dictionary<string, MemberInfo> shared, MemberInfo[] methods, MemberInfo[] data)
		{
			return shared.ContainsKey(member.Name) && (IsHiddenBy(member, data) || (!(member is MethodInfo) && IsHiddenBy(member, methods)));
		}

		/// <summary>
		/// The names of properties, fields and events that another member has too, each with one of them. Dictionaries of
		/// references, because every runtime has their code: that of a HashSet was compiled for this only.
		/// </summary>
		private static Dictionary<string, MemberInfo> GetSharedNames(MemberInfo[] methods, MemberInfo[] data)
		{
			Dictionary<string, MemberInfo> names = new Dictionary<string, MemberInfo>(), shared = new Dictionary<string, MemberInfo>();

			foreach (MemberInfo member in data)
				if (names.ContainsKey(member.Name))
					shared[member.Name] = member;
				else
					names.Add(member.Name, member);

			foreach (MemberInfo method in methods)
				if (names.ContainsKey(method.Name))
					shared[method.Name] = method;

			return shared;
		}

		private bool IsHiddenBy(MemberInfo member, MemberInfo[] others)
		{
			foreach (MemberInfo other in others)
			{
				if (other.Name != member.Name || other.DeclaringType == member.DeclaringType)
					continue;

				// Two interfaces, neither of which extends the other, can have the name: C# cannot tell which
				// member is meant, and both are left out.
				bool ambiguous = Type.IsInterface && !Framework.Do.IsAssignableFrom(other.DeclaringType, member.DeclaringType);

				if ((ambiguous || Framework.Do.IsAssignableFrom(member.DeclaringType, other.DeclaringType)) && CreateIfVisible(other) != null)
					return true;
			}

			return false;
		}

		private void AddDataMember(MemberInfo member, Dictionary<string, MemberInfo> shared, MemberInfo[] methods, MemberInfo[] data)
		{
			IMemberDescriptor desc = CreateIfVisible(member);

			if (desc != null && !IsHiddenByDerivedMember(member, shared, methods, data))
				AddMember(member.Name, desc);
		}

		private IMemberDescriptor CreateIfVisible(MemberInfo member)
		{
			if (member is MethodInfo)
				return MethodMemberDescriptor.TryCreateIfVisible((MethodInfo)member, this.AccessMode);
			if (member is PropertyInfo)
				return PropertyMemberDescriptor.TryCreateIfVisible((PropertyInfo)member, this.AccessMode);
			if (member is FieldInfo)
				return FieldMemberDescriptor.TryCreateIfVisible((FieldInfo)member, this.AccessMode);
			return EventMemberDescriptor.TryCreateIfVisible((EventInfo)member, this.AccessMode);
		}

		// get_X, set_X, add_X and remove_X are public methods too, and get_Item is what x[1] calls: those of a hidden
		// member are hidden with it. Null when there are none.
		internal static List<MethodInfo> GetHiddenAccessors(IEnumerable<MemberInfo> data, List<string> membersToIgnore)
		{
			List<MethodInfo> accessors = null;

			foreach (MemberInfo member in data)
			{
				if (member is FieldInfo || !(membersToIgnore.Contains(member.Name) || member.GetVisibilityFromAttributes() == false))
					continue;

				PropertyInfo property = member as PropertyInfo;
				EventInfo ev = member as EventInfo;
				accessors = accessors ?? new List<MethodInfo>();
				accessors.Add(property != null ? property.GetGetMethod(true) : ev.GetAddMethod(true));
				accessors.Add(property != null ? property.GetSetMethod(true) : ev.GetRemoveMethod(true));
			}

			return accessors;
		}

		private const BindingFlags INHERITED_STATICS = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.FlattenHierarchy;

		/// <summary>
		/// Adds the static members of base classes, which C# finds through a derived type
		/// (Derived.StaticOfBase()) but reflection returns only with FlattenHierarchy. Those declared
		/// in the core library (object.ReferenceEquals, object.Equals(a, b), Enum.Parse, ...) stay
		/// out of every member list (upstream #175). Members of derived classes stay in front of those of base
		/// classes: of two methods with the same parameters, the first one is called.
		/// </summary>
		private T[] WithInheritedStatics<T>(T[] members, T[] flattenedStatics) where T : MemberInfo
		{
			Assembly coreLibrary = typeof(object).Assembly;
			T[] inherited = Array.FindAll(flattenedStatics, m => m.DeclaringType != Type && m.DeclaringType.Assembly != coreLibrary);

			if (inherited.Length == 0)
				return members;

			var all = new List<T>(members);
			all.AddRange(inherited);
			return HighestFirst(all, m => Depth(m.DeclaringType));
		}

		/// <summary>
		/// Adds the members of the interfaces that an interface extends, which reflection leaves out: C# finds
		/// them through the derived interface. Derived interfaces first, as above.
		/// </summary>
		private T[] WithBaseInterfaces<T>(T[] members, Func<Type, T[]> get)
		{
			if (!Type.IsInterface)
				return members;

			var all = new List<T>(members);

			foreach (Type type in HighestFirst(Type.GetInterfaces(), i => i.GetInterfaces().Length))
				all.AddRange(get(type));

			return all.ToArray();
		}

		// Not Array.Sort, which can change the order of equal ones.
		private static T[] HighestFirst<T>(IList<T> items, Func<T, int> rank)
		{
			var sorted = new T[items.Count];
			var ranks = new int[items.Count];

			for (int i = 0; i < sorted.Length; i++)
			{
				int at = i, own = rank(items[i]);

				for (; at > 0 && ranks[at - 1] < own; at--)
				{
					sorted[at] = sorted[at - 1];
					ranks[at] = ranks[at - 1];
				}

				sorted[at] = items[i];
				ranks[at] = own;
			}

			return sorted;
		}

		private static int Depth(Type type)
		{
			int depth = 0;

			for (Type t = type; t != null; t = t.BaseType)
				depth++;

			return depth;
		}

		/// <summary>
		/// Whether a more derived type declares a static method with the same name and parameters,
		/// as C# "new" does; reflection returns both.
		/// </summary>
		private static bool IsHiddenBySignature(MethodInfo inherited, Type type)
		{
			ParameterInfo[] parameters = inherited.GetParameters();

			for (Type t = type; t != inherited.DeclaringType; t = t.BaseType)
			{
				// Not GetMethod with the types, which also finds parameters that the types convert to.
				foreach (MethodInfo mi in t.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.DeclaredOnly))
					if (mi.Name == inherited.Name && HaveSameTypes(mi.GetParameters(), parameters))
						return true;
			}

			return false;
		}

		private static bool HaveSameTypes(ParameterInfo[] a, ParameterInfo[] b)
		{
			if (a.Length != b.Length)
				return false;

			for (int i = 0; i < a.Length; i++)
				if (a[i].ParameterType != b[i].ParameterType)
					return false;

			return true;
		}

		/// <summary>
		/// Fills the member list.
		/// </summary>
		private void FillMemberList()
		{
			List<string> membersToIgnore = new List<string>();

			foreach (object attribute in Framework.Do.GetCustomAttributes(this.Type, typeof(MoonSharpHideMemberAttribute), true))
				membersToIgnore.Add(((MoonSharpHideMemberAttribute)attribute).MemberName);

			Type type = this.Type;

			if (AccessMode == InteropAccessMode.HideMembers)
				return;

			if (!type.IsDelegateType())
			{
				// add declared constructors
				foreach (ConstructorInfo ci in Framework.Do.GetConstructors(type))
				{
					if (membersToIgnore.Contains("__new"))
						continue;

					AddMember("__new", MethodMemberDescriptor.TryCreateIfVisible(ci, this.AccessMode));
				}

				// valuetypes don't reflect their empty ctor.. actually empty ctors are a perversion, we don't care and implement ours
				if (Framework.Do.IsValueType(type) && !membersToIgnore.Contains("__new"))
					AddMember("__new", new ValueTypeDefaultCtorMemberDescriptor(type));
			}


			// reflection also returns the inherited members a derived type hides with "new"
			MethodInfo[] methods = WithBaseInterfaces(WithInheritedStatics(Framework.Do.GetMethods(type), type.GetMethods(INHERITED_STATICS)), Framework.Do.GetMethods);
			PropertyInfo[] properties = WithBaseInterfaces(WithInheritedStatics(Framework.Do.GetProperties(type), type.GetProperties(INHERITED_STATICS)), Framework.Do.GetProperties);
			FieldInfo[] fields = WithInheritedStatics(Framework.Do.GetFields(type), type.GetFields(INHERITED_STATICS));
			EventInfo[] events = WithBaseInterfaces(WithInheritedStatics(Framework.Do.GetEvents(type), type.GetEvents(INHERITED_STATICS)), Framework.Do.GetEvents);

			if (EngineMembers.IsOfEngine(type))
			{
				List<string> shown = EngineMembers.ShownBy(type);
				methods = EngineMembers.WithoutHidden(type, methods, shown);
				properties = EngineMembers.WithoutHidden(type, properties, shown);
				fields = EngineMembers.WithoutHidden(type, fields, shown);
				events = EngineMembers.WithoutHidden(type, events, shown);
			}

			MemberInfo[] data = new MemberInfo[properties.Length + fields.Length + events.Length];
			properties.CopyTo(data, 0);
			fields.CopyTo(data, properties.Length);
			events.CopyTo(data, properties.Length + fields.Length);
			Dictionary<string, MemberInfo> shared = GetSharedNames(methods, data);

			List<MethodInfo> hiddenAccessors = GetHiddenAccessors(data, membersToIgnore);

			// add methods to method list and metamethods
			foreach (MethodInfo mi in methods)
			{
				if (mi.DeclaringType != type && mi.IsStatic && IsHiddenBySignature(mi, type))
					continue;

				if (membersToIgnore.Contains(mi.Name)) continue;

				if (hiddenAccessors != null && hiddenAccessors.Contains(mi) && mi.GetVisibilityFromAttributes() != true)
					continue;

				MethodMemberDescriptor md = MethodMemberDescriptor.TryCreateIfVisible(mi, this.AccessMode);

				if (md != null && !IsHiddenByDerivedMember(mi, shared, methods, data))
				{
					// transform explicit/implicit conversions to a friendlier name.
					string name = mi.Name;
					if (mi.IsSpecialName && (mi.Name == SPECIALNAME_CAST_EXPLICIT || mi.Name == SPECIALNAME_CAST_IMPLICIT))
					{
						name = mi.ReturnType.GetConversionMethodName();
					}

					AddMember(name, md);

					foreach (string metaname in mi.GetMetaNamesFromAttributes())
					{
						AddMetaMember(metaname, md);
					}
				}
			}

			foreach (PropertyInfo pi in properties)
			{
				if (pi.IsSpecialName || pi.GetIndexParameters().Length > 0 || membersToIgnore.Contains(pi.Name))
					continue;

				AddDataMember(pi, shared, methods, data);
			}

			foreach (FieldInfo fi in fields)
			{
				if (fi.IsSpecialName || membersToIgnore.Contains(fi.Name))
					continue;

				AddDataMember(fi, shared, methods, data);
			}

			foreach (EventInfo ei in events)
			{
				if (ei.IsSpecialName || membersToIgnore.Contains(ei.Name))
					continue;

				AddDataMember(ei, shared, methods, data);
			}

			// get nested types and create statics
			foreach (Type nestedType in Framework.Do.GetNestedTypes(type))
			{
				if (membersToIgnore.Contains(nestedType.Name))
					continue;

				if (!Framework.Do.IsGenericTypeDefinition(nestedType))
				{
					if (Framework.Do.IsNestedPublic(nestedType) || Framework.Do.GetCustomAttributes(nestedType, typeof(MoonSharpUserDataAttribute), true).Length > 0)
					{
						// Not UserData.RegisterType: its trimming annotation is for the host's calls, and
						// the annotation on this type's registration already kept the nested types.
						var descr = TypeDescriptorRegistry.RegisterType_Impl(nestedType, this.AccessMode, null, null);

						if (descr != null)
							AddDynValue(nestedType.Name, UserData.CreateStatic(nestedType));
					}
				}
			}

			if (!membersToIgnore.Contains("[this]"))
			{
				if (Type.IsArray)
				{
					int rank = Type.GetArrayRank();

					ParameterDescriptor[] get_pars = new ParameterDescriptor[rank];
					ParameterDescriptor[] set_pars = new ParameterDescriptor[rank + 1];

					for (int i = 0; i < rank; i++)
						get_pars[i] = set_pars[i] = new ParameterDescriptor("idx" + i.ToString(), typeof(int));

					set_pars[rank] = new ParameterDescriptor("value", Type.GetElementType());

					AddMember(SPECIALNAME_INDEXER_SET, new ArrayMemberDescriptor(SPECIALNAME_INDEXER_SET, true, set_pars));
					AddMember(SPECIALNAME_INDEXER_GET, new ArrayMemberDescriptor(SPECIALNAME_INDEXER_GET, false, get_pars));
				}
				else if (Type == typeof(Array))
				{
					AddMember(SPECIALNAME_INDEXER_SET, new ArrayMemberDescriptor(SPECIALNAME_INDEXER_SET, true));
					AddMember(SPECIALNAME_INDEXER_GET, new ArrayMemberDescriptor(SPECIALNAME_INDEXER_GET, false));
				}
			}
		}




		public void PrepareForWiring(Table t)
		{
			if (AccessMode == InteropAccessMode.HideMembers || Framework.Do.GetAssembly(Type) == Framework.Do.GetAssembly(this.GetType()))
			{
				t.Set("skip", DynValue.NewBoolean(true));
			}
			else
			{
				t.Set("visibility", DynValue.NewString(this.Type.GetClrVisibility()));

				t.Set("class", DynValue.NewString(this.GetType().FullName));
				t.Set("rules", DynValue.NewNumber(1)); // HardwiredUserDataDescriptor
				DynValue tm = DynValue.NewPrimeTable();
				t.Set("members", tm);
				DynValue tmm = DynValue.NewPrimeTable();
				t.Set("metamembers", tmm);

				Serialize(tm.Table, Members);
				Serialize(tmm.Table, MetaMembers);
			}
		}

		private void Serialize(Table t, IEnumerable<KeyValuePair<string, IMemberDescriptor>> members)
		{
			foreach (var pair in members)
			{
				IWireableDescriptor sd = pair.Value as IWireableDescriptor;

				if (sd != null)
				{
					DynValue mt = DynValue.NewPrimeTable();
					t.Set(pair.Key, mt);
					sd.PrepareForWiring(mt.Table);
				}
				else
				{
					t.Set(pair.Key, DynValue.NewString("unsupported member type : " + pair.Value.GetType().FullName));
				}
			}
		}
	}
}
