using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Threading;
using MoonSharp.Interpreter.Compatibility;
using MoonSharp.Interpreter.Execution.VM;
using MoonSharp.Interpreter.Interop.Converters;

namespace MoonSharp.Interpreter.Interop.BasicDescriptors
{
	/// <summary>
	/// An abstract user data descriptor which accepts members described by <see cref="IMemberDescriptor"/> objects and
	/// correctly dispatches to them.
	/// Metamethods are also by default dispatched to operator overloads and other similar methods - see
	/// <see cref="MetaIndex"/> .
	/// </summary>
	// Keeps the methods of every subclass for IsPlain, which looks for overrides by reflection.
	[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicMethods | DynamicallyAccessedMemberTypes.NonPublicMethods)]
	public abstract class DispatchingUserDataDescriptor : IUserDataDescriptor, IOptimizableDescriptor
	{
		private Dictionary<string, IMemberDescriptor> m_MetaMembers = new Dictionary<string, IMemberDescriptor>();
		private Dictionary<string, IMemberDescriptor> m_Members = new Dictionary<string, IMemberDescriptor>();

		// Bumped on every change to the member lists; memoized lookups are valid for one version.
		private int m_MembersVersion = 0;

		internal int MembersVersion { get { return m_MembersVersion; } }

		// Whether a subclass overrides neither the get (PLAIN_INDEX) nor the set (PLAIN_SET_INDEX) side of
		// the name lookup, so the lookups below may be memoized without bypassing an override, nor any
		// part of the way to an indexer (PLAIN_INDEXER). Found on first use: descriptors are also built only to be
		// discarded by a repeated registration. PLAIN_META: MetaIndex.
		private const int PLAIN_KNOWN = 1, PLAIN_INDEX = 2, PLAIN_SET_INDEX = 4, PLAIN_INDEXER = 8, PLAIN_META = 16;
		private const int PLAIN_ALL = PLAIN_KNOWN | PLAIN_INDEX | PLAIN_SET_INDEX | PLAIN_INDEXER | PLAIN_META;
		private int m_Plain;

		// Fuzzy lookups: requested name -> member name it resolves to, or null for no match.
		private const int MAX_FUZZY_NAMES = 1024;
		private readonly object m_FuzzyNamesLock = new object();
		private Dictionary<string, string> m_FuzzyNames;
		private int m_FuzzyNamesVersion;
		private FuzzySymbolMatchingBehavior m_FuzzyNamesFlags;

		/// <summary>
		/// The special name used by CLR for indexer getters
		/// </summary>
		protected const string SPECIALNAME_INDEXER_GET = "get_Item";
		/// <summary>
		/// The special name used by CLR for indexer setters
		/// </summary>
		protected const string SPECIALNAME_INDEXER_SET = "set_Item";

		/// <summary>
		/// The special name used by CLR for explicit cast conversions
		/// </summary>
		protected const string SPECIALNAME_CAST_EXPLICIT = "op_Explicit";
		/// <summary>
		/// The special name used by CLR for implicit cast conversions
		/// </summary>
		protected const string SPECIALNAME_CAST_IMPLICIT = "op_Implicit";


		/// <summary>
		/// Gets the name of the descriptor (usually, the name of the type described).
		/// </summary>
		public string Name { get; private set; }
		/// <summary>
		/// Gets the type this descriptor refers to
		/// </summary>
		public Type Type { get; private set; }
		/// <summary>
		/// Gets a human readable friendly name of the descriptor
		/// </summary>
		public string FriendlyName { get; private set; }

		/// <summary>
		/// Initializes a new instance of the <see cref="StandardUserDataDescriptor" /> class.
		/// </summary>
		/// <param name="type">The type this descriptor refers to.</param>
		/// <param name="friendlyName">A friendly name for the type, or null.</param>
		protected DispatchingUserDataDescriptor(Type type, string friendlyName = null)
		{
			Type = type;
			Name = type.FullName;
			FriendlyName = friendlyName ?? type.Name;
		}

		/// <summary>
		/// Whether this is code of a generator that did not say which members it hides (<see cref="UserDataRegistries.OldBindings"/>).
		/// </summary>
		internal bool IsOldBinding;

		private bool IsPlain(int flag)
		{
			// Reflection takes longer than the rest of the first use of a type, so it is left out where the answer is
			// known: these two override nothing.
			if (m_Plain == 0)
				m_Plain = this is GeneratedUserDataDescriptor || GetType() == typeof(StandardUserDataDescriptor) ? PLAIN_ALL : FindPlain();

			return (m_Plain & flag) != 0;
		}

		private int FindPlain()
		{
			int plain = PLAIN_KNOWN;

			if (IsDeclaredHere("Index", BindingFlags.Public, typeof(Script), typeof(object), typeof(DynValue), typeof(bool))
				&& IsDeclaredHere("TryIndex", BindingFlags.NonPublic, typeof(Script), typeof(object), typeof(string)))
				plain |= PLAIN_INDEX;

			if (IsDeclaredHere("SetIndex", BindingFlags.Public, typeof(Script), typeof(object), typeof(DynValue), typeof(DynValue), typeof(bool))
				&& IsDeclaredHere("TrySetIndex", BindingFlags.NonPublic, typeof(Script), typeof(object), typeof(string), typeof(DynValue)))
				plain |= PLAIN_SET_INDEX;

			if (IsDeclaredHere("Index", BindingFlags.Public, typeof(Script), typeof(object), typeof(DynValue), typeof(bool))
				&& IsDeclaredHere("SetIndex", BindingFlags.Public, typeof(Script), typeof(object), typeof(DynValue), typeof(DynValue), typeof(bool))
				&& IsDeclaredHere("ExecuteIndexer", BindingFlags.NonPublic, typeof(IMemberDescriptor), typeof(Script), typeof(object), typeof(DynValue), typeof(DynValue)))
				plain |= PLAIN_INDEXER;

			if (IsDeclaredHere("MetaIndex", BindingFlags.Public, typeof(Script), typeof(object), typeof(string)))
				plain |= PLAIN_META;

			return plain;
		}

		private bool IsDeclaredHere(string name, BindingFlags visibility, params Type[] parameters)
		{
			MethodInfo mi = GetType().GetMethod(name, BindingFlags.Instance | visibility, null, parameters, null);
			return mi != null && mi.DeclaringType == typeof(DispatchingUserDataDescriptor);
		}

		/// <summary>
		/// Adds a member to the meta-members list.
		/// Finish a descriptor before scripts on other threads use it: this changes it in place.
		/// </summary>
		/// <param name="name">The name of the metamethod.</param>
		/// <param name="desc">The desc.</param>
		/// <exception cref="System.ArgumentException">
		/// Thrown if a name conflict is detected and one of the conflicting members does not support overloads.
		/// </exception>
		public void AddMetaMember(string name, IMemberDescriptor desc)
		{
			if (desc != null)
				AddMemberTo(m_MetaMembers, name, desc);
		}


		/// <summary>
		/// Adds a DynValue as a member
		/// Finish a descriptor before scripts on other threads use it: this changes it in place.
		/// </summary>
		/// <param name="name">The name.</param>
		/// <param name="value">The value.</param>
		public void AddDynValue(string name, DynValue value)
		{
			var desc = new DynValueMemberDescriptor(name, value); 
			AddMemberTo(m_Members, name, desc);
		}

		/// <summary>
		/// Adds a property to the member list
		/// Finish a descriptor before scripts on other threads use it: this changes it in place.
		/// </summary>
		/// <param name="name">The name.</param>
		/// <param name="desc">The descriptor.</param>
		/// <exception cref="System.ArgumentException">
		/// Thrown if a name conflict is detected and one of the conflicting members does not support overloads.
		/// </exception>
		public void AddMember(string name, IMemberDescriptor desc)
		{
			if (desc != null)
				AddMemberTo(m_Members, name, desc);
		}

		/// <summary>
		/// Gets the member names.
		/// </summary>
		public IEnumerable<string> MemberNames
		{
			get { return m_Members.Keys; }
		}

		/// <summary>
		/// Gets the members.
		/// </summary>
		public IEnumerable<KeyValuePair<string, IMemberDescriptor>> Members
		{
			get { return m_Members; }
		}

		/// <summary>
		/// Finds the member with a given name. If not found, null is returned.
		/// </summary>
		/// <param name="memberName">Name of the member.</param>
		/// <returns></returns>
		public IMemberDescriptor FindMember(string memberName)
		{
			return m_Members.GetOrDefault(memberName);
		}

		/// <summary>
		/// Removes the member with a given name. In case of overloaded functions, all overloads are removed.
		/// Finish a descriptor before scripts on other threads use it: this changes it in place.
		/// </summary>
		/// <param name="memberName">Name of the member.</param>
		public void RemoveMember(string memberName)
		{
			m_Members.Remove(memberName);
			m_MembersVersion++;
		}

		/// <summary>
		/// Gets the meta member names.
		/// </summary>
		public IEnumerable<string> MetaMemberNames
		{
			get { return m_MetaMembers.Keys; }
		}

		/// <summary>
		/// Gets the meta members.
		/// </summary>
		public IEnumerable<KeyValuePair<string, IMemberDescriptor>> MetaMembers
		{
			get { return m_MetaMembers; }
		}

		/// <summary>
		/// Finds the meta member with a given name. If not found, null is returned.
		/// </summary>
		/// <param name="memberName">Name of the member.</param>
		public IMemberDescriptor FindMetaMember(string memberName)
		{
			return m_MetaMembers.GetOrDefault(memberName);
		}

		/// <summary>
		/// Removes the meta member with a given name. In case of overloaded functions, all overloads are removed.
		/// Finish a descriptor before scripts on other threads use it: this changes it in place.
		/// </summary>
		/// <param name="memberName">Name of the member.</param>
		public void RemoveMetaMember(string memberName)
		{
			m_MetaMembers.Remove(memberName);
			m_MembersVersion++;
		}




		private void AddMemberTo(Dictionary<string, IMemberDescriptor> members, string name, IMemberDescriptor desc)
		{
			m_MembersVersion++;

			IOverloadableMemberDescriptor odesc = desc as IOverloadableMemberDescriptor;

			if (odesc != null)
			{
				if (members.ContainsKey(name))
				{
					OverloadedMethodMemberDescriptor overloads = members[name] as OverloadedMethodMemberDescriptor;

					if (overloads != null)
						overloads.AddOverload(odesc);
					else
						throw new ArgumentException(string.Format("Multiple members named {0} are being added to type {1} and one or more of these members do not support overloads.", name, this.Type.FullName));
				}
				else
				{
					members.Add(name, new OverloadedMethodMemberDescriptor(name, this.Type, odesc));
				}
			}
			else
			{
				if (members.ContainsKey(name))
				{
					throw new ArgumentException(string.Format("Multiple members named {0} are being added to type {1} and one or more of these members do not support overloads.", name, this.Type.FullName));
				}
				else
				{
					members.Add(name, desc);
				}
			}
		}

		/// <summary>
		/// Performs an "index" "get" operation. This tries to resolve minor variations of member names.
		/// </summary>
		/// <param name="script">The script originating the request</param>
		/// <param name="obj">The object (null if a static request is done)</param>
		/// <param name="index">The index.</param>
		/// <param name="isDirectIndexing">If set to true, it's indexed with a name, if false it's indexed through brackets.</param>
		/// <returns></returns>
		public virtual DynValue Index(Script script, object obj, DynValue index, bool isDirectIndexing)
		{
			if (!isDirectIndexing)
			{
				IMemberDescriptor mdesc = m_Members
					.GetOrDefault(SPECIALNAME_INDEXER_GET)
					.WithAccessOrNull(MemberDescriptorAccess.CanExecute);

				if (mdesc != null)
					return ExecuteIndexer(mdesc, script, obj, index, null);
			}

			index = index.ToScalar();

			if (index.Type != DataType.String)
				return null;

			DynValue v = TryIndex(script, obj, index.String);
			if (v == null) v = TryIndexFuzzy(script, obj, index.String);

			// Every miss looks for extension methods: a miss is an error or a member seen for the first
			// time, and a found extension method becomes a member, so later reads do not get here.
			if (v == null)
			{
				v = TryIndexOnExtMethod(script, obj, index.String);
				if (v == null && (Script.GlobalOptions.FuzzySymbolMatching & FuzzySymbolMatchingBehavior.UpperFirstLetter) == FuzzySymbolMatchingBehavior.UpperFirstLetter) v = TryIndexOnExtMethod(script, obj, UpperFirstLetter(index.String));
				if (v == null && (Script.GlobalOptions.FuzzySymbolMatching & FuzzySymbolMatchingBehavior.Camelify) == FuzzySymbolMatchingBehavior.Camelify) v = TryIndexOnExtMethod(script, obj, Camelify(index.String));
				if (v == null && (Script.GlobalOptions.FuzzySymbolMatching & FuzzySymbolMatchingBehavior.PascalCase) == FuzzySymbolMatchingBehavior.PascalCase)	v = TryIndexOnExtMethod(script, obj, UpperFirstLetter(Camelify(index.String)));
			}

			return v;
		}


		private DynValue TryIndexFuzzy(Script script, object obj, string indexName)
		{
			FuzzySymbolMatchingBehavior flags = Script.GlobalOptions.FuzzySymbolMatching;

			if (flags == FuzzySymbolMatchingBehavior.None)
				return null;

			if (IsPlain(PLAIN_INDEX))
			{
				// TryIndex finds exactly the members, so the first variant that is a member is the answer.
				string resolved = ResolveFuzzyName(indexName, flags);
				return (resolved != null) ? TryIndex(script, obj, resolved) : null;
			}

			DynValue v = null;
			if (v == null && (flags & FuzzySymbolMatchingBehavior.UpperFirstLetter) == FuzzySymbolMatchingBehavior.UpperFirstLetter) v = TryIndex(script, obj, UpperFirstLetter(indexName));
			if (v == null && (flags & FuzzySymbolMatchingBehavior.Camelify) == FuzzySymbolMatchingBehavior.Camelify) v = TryIndex(script, obj, Camelify(indexName));
			if (v == null && (flags & FuzzySymbolMatchingBehavior.PascalCase) == FuzzySymbolMatchingBehavior.PascalCase) v = TryIndex(script, obj, UpperFirstLetter(Camelify(indexName)));
			return v;
		}

		/// <summary>
		/// The member a fuzzy lookup of a name resolves to: the first of the name with its first letter
		/// upper-cased, camelified and pascal-cased (as enabled by the flags) that is a member, or null.
		/// Memoized per name until the members or the flags change, so repeated lookups of a missing or
		/// differently-cased name do not build the variant strings again.
		/// </summary>
		private string ResolveFuzzyName(string name, FuzzySymbolMatchingBehavior flags)
		{
			int version = m_MembersVersion;
			string resolved;

			lock (m_FuzzyNamesLock)
			{
				if (m_FuzzyNames == null || m_FuzzyNamesVersion != version || m_FuzzyNamesFlags != flags)
				{
					m_FuzzyNames = new Dictionary<string, string>();
					m_FuzzyNamesVersion = version;
					m_FuzzyNamesFlags = flags;
				}
				else if (m_FuzzyNames.TryGetValue(name, out resolved))
				{
					return resolved;
				}
			}

			resolved = null;
			string candidate;

			if ((flags & FuzzySymbolMatchingBehavior.UpperFirstLetter) == FuzzySymbolMatchingBehavior.UpperFirstLetter
				&& m_Members.ContainsKey(candidate = UpperFirstLetter(name)))
				resolved = candidate;
			else if ((flags & FuzzySymbolMatchingBehavior.Camelify) == FuzzySymbolMatchingBehavior.Camelify
				&& m_Members.ContainsKey(candidate = Camelify(name)))
				resolved = candidate;
			else if ((flags & FuzzySymbolMatchingBehavior.PascalCase) == FuzzySymbolMatchingBehavior.PascalCase
				&& m_Members.ContainsKey(candidate = UpperFirstLetter(Camelify(name))))
				resolved = candidate;

			lock (m_FuzzyNamesLock)
			{
				// Names built at run time could grow the memo without bound; past the cap, stop adding.
				if (m_FuzzyNamesVersion == version && m_FuzzyNamesFlags == flags && m_FuzzyNames.Count < MAX_FUZZY_NAMES)
					m_FuzzyNames[name] = resolved;
			}

			return resolved;
		}

		/// <summary>
		/// Indexes a userdata by name; false when it has no such member. A method member read again from the same
		/// userdata returns the bound callback kept on the userdata instead of a new one, and a field or
		/// property gives its value without a <see cref="DynValue"/> where it can.
		/// </summary>
		internal bool IndexUserData(Script script, UserData ud, DynValue index, out LuaValue result)
		{
			DynValue v = null;

			if (index.Type == DataType.String && IsPlain(PLAIN_INDEX))
			{
				string name = index.String;
				int version = m_MembersVersion;
				v = ud.FindBoundMember(script, name, version);

				if (v == null)
				{
					IMemberDescriptor desc = FindMemberFuzzy(name);
					IValueMemberDescriptor field = desc as IValueMemberDescriptor;

					if (field != null && field.TryGetLuaValue(script, ud.Object, out result))
						return true;

					OverloadedMethodMemberDescriptor method = AsMethod(desc);

					// Binding an overload set to an object has no side effect and gives an equivalent callable
					// every time; overloads and extension methods are resolved when it is called.
					if (method != null)
					{
						v = LuaValue.FromObject(DataType.ClrFunction, method.GetCallbackFunction(script, ud.Object)).ToDynValue(); // read-only
						ud.StoreBoundMember(script, name, version, v);
					}
					else if (desc != null)
						v = desc.GetValue(script, ud.Object);
				}
			}

			// Not a member under any spelling: the slow path also looks for extension methods.
			if (v == null)
				v = Index(script, ud.Object, index, true);

			if (v == null)
				result = LuaValue.Nil;
			else if (v.NeedsEntering)
				result = v.ToLuaValue(script);
			else
				result = v.ToLuaValue();

			return v != null;
		}

		/// <summary>
		/// Indexes a userdata with brackets, as <see cref="IndexUserData(Script, UserData, DynValue, out LuaValue)"/> does by name.
		/// <paramref name="constant"/> is the index when it is a constant of the script, else null.
		/// </summary>
		internal bool IndexUserData(Script script, UserData ud, DynValue constant, LuaValue index, out LuaValue result)
		{
			DynValue v;

			if (IsPlain(PLAIN_INDEXER))
			{
				OverloadedMethodMemberDescriptor indexer = AsMethod(m_Members.GetOrDefault(SPECIALNAME_INDEXER_GET));

				if (indexer != null && TryCallIndexer(indexer, script, ud.Object, index, LuaValue.Void, out v))
				{
					if (ReferenceEquals(v, ScriptExecutionContext.ResultInContext))
					{
						result = script.MemberContext.TakeResult();
						return true;
					}

					if (v == null)
						result = LuaValue.Nil;
					else if (v.NeedsEntering)
						result = v.ToLuaValue(script);
					else
						result = v.ToLuaValue();

					return v != null;
				}
			}

			v = Index(script, ud.Object, constant ?? index.ToDynValue(), false);
			if (v == null)
				result = LuaValue.Nil;
			else if (v.NeedsEntering)
				result = v.ToLuaValue(script);
			else
				result = v.ToLuaValue();

			return v != null;
		}

		/// <summary>
		/// <see cref="SetIndex"/> for the VM, without a <see cref="DynValue"/> for the index and the value where the
		/// member does not need one. <paramref name="constant"/> is the index when it is a constant of the script, else null.
		/// </summary>
		internal bool SetUserData(Script script, UserData ud, DynValue constant, LuaValue index, LuaValue value, bool isDirectIndexing)
		{
			if (isDirectIndexing && index.Type == DataType.String && IsPlain(PLAIN_SET_INDEX))
			{
				IMemberDescriptor desc = FindMemberFuzzy((string)index.Object);
				IValueMemberDescriptor field = desc as IValueMemberDescriptor;

				if (field != null && field.TrySetLuaValue(script, ud.Object, value))
					return true;

				if (desc != null)
				{
					desc.SetValue(script, ud.Object, value.ToDynValue());
					return true;
				}
			}
			else if (!isDirectIndexing && value.Type != DataType.Void && IsPlain(PLAIN_INDEXER))
			{
				OverloadedMethodMemberDescriptor indexer = AsMethod(m_Members.GetOrDefault(SPECIALNAME_INDEXER_SET));
				DynValue result;

				if (indexer != null && TryCallIndexer(indexer, script, ud.Object, index, value, out result))
				{
					script.MemberContext.Resolve(result);
					return true;
				}
			}

			return SetIndex(script, ud.Object, constant ?? index.ToDynValue(), value.ToDynValue(), isDirectIndexing);
		}

		/// <summary>
		/// Calls an indexer without a callback bound to the object, a context and an argument list for the call.
		/// The result may be in <see cref="Script.MemberContext"/>. False, with nothing called, when the
		/// arguments need the general way.
		/// </summary>
		private static bool TryCallIndexer(OverloadedMethodMemberDescriptor indexer, Script script, object obj, LuaValue index, LuaValue value, out DynValue result)
		{
			// An indexer that runs a script may get here again: that call finds null and makes its own.
			CallbackArguments.StackArguments args = script.FreeIndexerArguments ?? new CallbackArguments.StackArguments() { Lua55 = script.Lua55 };
			script.FreeIndexerArguments = null;

			bool called = args.SetIndexer(index, value);
			result = called ? indexer.PerformOverloadedCall(script, obj, script.MemberContext, args) : null;

			args.Clear();
			script.FreeIndexerArguments = args;
			return called;
		}

		private static OverloadedMethodMemberDescriptor AsMethod(IMemberDescriptor desc)
		{
			OverloadedMethodMemberDescriptor method = desc as OverloadedMethodMemberDescriptor;
			return method != null && !method.IsSubclass ? method : null;
		}

		private IMemberDescriptor FindMemberFuzzy(string name)
		{
			IMemberDescriptor desc;

			if (m_Members.TryGetValue(name, out desc))
				return desc;

			FuzzySymbolMatchingBehavior flags = Script.GlobalOptions.FuzzySymbolMatching;
			string resolved = (flags != FuzzySymbolMatchingBehavior.None) ? ResolveFuzzyName(name, flags) : null;
			return (resolved != null) ? m_Members.GetOrDefault(resolved) : null;
		}

		/// <summary>
		/// For <c>obj:Method()</c>, which passes the object as the first argument: the callback that serves the
		/// method for every object, or null when the name is not a method (or an extension method not seen yet).
		/// </summary>
		internal CallbackFunction FindMethodForCall(string name)
		{
			OverloadedMethodMemberDescriptor method = IsPlain(PLAIN_INDEX) ? AsMethod(FindMemberFuzzy(name)) : null;
			return method != null ? method.MethodCallback : null;
		}

		/// <summary>
		/// The function that an earlier <see cref="IndexUserData(Script, UserData, DynValue, out LuaValue)"/> bound to the object, or null.
		/// </summary>
		internal DynValue FindBoundMember(Script script, UserData ud, string name)
		{
			return IsPlain(PLAIN_INDEX) ? ud.FindBoundMember(script, name, m_MembersVersion) : null;
		}

		/// <summary>
		/// The field or property that <see cref="IndexUserData(Script, UserData, DynValue, out LuaValue)"/> reads under a
		/// name, or <see cref="SetUserData"/> writes; null when it is anything else.
		/// </summary>
		internal IValueMemberDescriptor FindValueMember(string name, bool store)
		{
			return IsPlain(store ? PLAIN_SET_INDEX : PLAIN_INDEX) ? FindMemberFuzzy(name) as IValueMemberDescriptor : null;
		}

		/// <summary>
		/// Tries to perform an indexing operation by checking newly added extension methods for the given indexName.
		/// </summary>
		/// <param name="script">The script.</param>
		/// <param name="obj">The object.</param>
		/// <param name="indexName">Member name to be indexed.</param>
		/// <returns></returns>
		/// <exception cref="System.NotImplementedException"></exception>
		private DynValue TryIndexOnExtMethod(Script script, object obj, string indexName)
		{
			List<IOverloadableMemberDescriptor> methods = UserData.GetExtensionMethodsByNameAndType(indexName, this.Type);

			if (methods != null && methods.Count > 0)
			{
				var ext = new OverloadedMethodMemberDescriptor(indexName, this.Type);
				ext.SetExtensionMethodsSnapshot(UserData.GetExtensionMethodsChangeVersion(), methods);

				// A new dictionary, as scripts on other threads may be reading this one, without the lock. Volatile.Write:
				// see OverloadedMethodMemberDescriptor. A thread that sees the new version next to the old members only
				// looks for the method here again.
				lock (m_FuzzyNamesLock)
				{
					Volatile.Write(ref m_Members, new Dictionary<string, IMemberDescriptor>(m_Members) { [indexName] = ext });
					Volatile.Write(ref m_MembersVersion, m_MembersVersion + 1);
				}

				return CallbackFunction.NewInternal(ext.GetCallback(script, obj));
			}

			return null;
		}

		/// <summary>
		/// Determines whether the descriptor contains the specified member (by exact name)
		/// </summary>
		/// <param name="exactName">Name of the member.</param>
		/// <returns></returns>
		public bool HasMember(string exactName)
		{
			return m_Members.ContainsKey(exactName);
		}

		/// <summary>
		/// Determines whether the descriptor contains the specified member in the meta list (by exact name)
		/// </summary>
		/// <param name="exactName">Name of the meta-member.</param>
		/// <returns></returns>
		public bool HasMetaMember(string exactName)
		{
			return m_MetaMembers.ContainsKey(exactName);
		}


		/// <summary>
		/// Tries to perform an indexing operation by checking methods and properties for the given indexName
		/// </summary>
		/// <param name="script">The script.</param>
		/// <param name="obj">The object.</param>
		/// <param name="indexName">Member name to be indexed.</param>
		/// <returns></returns>
		protected virtual DynValue TryIndex(Script script, object obj, string indexName)
		{
			IMemberDescriptor desc;

			if (m_Members.TryGetValue(indexName, out desc))
			{
				return desc.GetValue(script, obj);
			}

			return null;
		}

		/// <summary>
		/// Performs an "index" "set" operation. This tries to resolve minor variations of member names.
		/// </summary>
		/// <param name="script">The script originating the request</param>
		/// <param name="obj">The object (null if a static request is done)</param>
		/// <param name="index">The index.</param>
		/// <param name="value">The value to be set</param>
		/// <param name="isDirectIndexing">If set to true, it's indexed with a name, if false it's indexed through brackets.</param>
		/// <returns></returns>
		public virtual bool SetIndex(Script script, object obj, DynValue index, DynValue value, bool isDirectIndexing)
		{
			if (!isDirectIndexing)
			{
				IMemberDescriptor mdesc = m_Members
					.GetOrDefault(SPECIALNAME_INDEXER_SET)
					.WithAccessOrNull(MemberDescriptorAccess.CanExecute);

				if (mdesc != null)
				{
					ExecuteIndexer(mdesc, script, obj, index, value);
					return true;
				}
			}

			index = index.ToScalar();

			if (index.Type != DataType.String)
				return false;

			bool v = TrySetIndex(script, obj, index.String, value);
			if (!v) v = TrySetIndexFuzzy(script, obj, index.String, value);

			return v;
		}

		private bool TrySetIndexFuzzy(Script script, object obj, string indexName, DynValue value)
		{
			FuzzySymbolMatchingBehavior flags = Script.GlobalOptions.FuzzySymbolMatching;

			if (flags == FuzzySymbolMatchingBehavior.None)
				return false;

			if (IsPlain(PLAIN_SET_INDEX))
			{
				// TrySetIndex succeeds exactly when the name is a member, which is what the memo records.
				string resolved = ResolveFuzzyName(indexName, flags);
				return resolved != null && TrySetIndex(script, obj, resolved, value);
			}

			bool v = false;
			if (!v && (flags & FuzzySymbolMatchingBehavior.UpperFirstLetter) == FuzzySymbolMatchingBehavior.UpperFirstLetter) v = TrySetIndex(script, obj, UpperFirstLetter(indexName), value);
			if (!v && (flags & FuzzySymbolMatchingBehavior.Camelify) == FuzzySymbolMatchingBehavior.Camelify) v = TrySetIndex(script, obj, Camelify(indexName), value);
			if (!v && (flags & FuzzySymbolMatchingBehavior.PascalCase) == FuzzySymbolMatchingBehavior.PascalCase) v = TrySetIndex(script, obj, UpperFirstLetter(Camelify(indexName)), value);
			return v;
		}

		/// <summary>
		/// Tries to perform an indexing "set" operation by checking methods and properties for the given indexName
		/// </summary>
		/// <param name="script">The script.</param>
		/// <param name="obj">The object.</param>
		/// <param name="indexName">Member name to be indexed.</param>
		/// <param name="value">The value.</param>
		/// <returns></returns>
		protected virtual bool TrySetIndex(Script script, object obj, string indexName, DynValue value)
		{
			IMemberDescriptor descr = m_Members.GetOrDefault(indexName);

			if (descr != null)
			{
				descr.SetValue(script, obj, value);
				return true;
			}
			else
			{
				return false;
			}
		}

		void IOptimizableDescriptor.Optimize()
		{
			// Copies: this can run on a background thread while scripts add members (extension methods).
			foreach (IMemberDescriptor m in new List<IMemberDescriptor>(m_MetaMembers.Values))
				(m as IOptimizableDescriptor)?.Optimize();

			foreach (IMemberDescriptor m in new List<IMemberDescriptor>(m_Members.Values))
				(m as IOptimizableDescriptor)?.Optimize();
		}

		/// <summary>
		/// Converts the specified name from underscore_case to camelCase.
		/// Just a wrapper over the <see cref="DescriptorHelpers"/> method with the same name,
 		/// </summary>
		/// <param name="name">The name.</param>
		/// <returns></returns>
		protected static string Camelify(string name)
		{
			return DescriptorHelpers.Camelify(name);
		}

		/// <summary>
		/// Converts the specified name to one with an uppercase first letter (something to Something).
		/// Just a wrapper over the <see cref="DescriptorHelpers"/> method with the same name,
		/// </summary>
		/// <param name="name">The name.</param>
		/// <returns></returns>
		protected static string UpperFirstLetter(string name)
		{
			return DescriptorHelpers.UpperFirstLetter(name);
		}

		/// <summary>
		/// Converts this userdata to string
		/// </summary>
		/// <param name="obj">The object.</param>
		/// <returns></returns>
		public virtual string AsString(object obj)
		{
			try
			{
				return (obj != null) ? obj.ToString() : null;
			}
			catch (Exception e)
			{
				return obj.GetType().ToString();
			}
		}



		/// <summary>
		/// Executes the specified indexer method.
		/// </summary>
		/// <param name="mdesc">The method descriptor</param>
		/// <param name="script">The script.</param>
		/// <param name="obj">The object.</param>
		/// <param name="index">The indexer parameter</param>
		/// <param name="value">The dynvalue to set on a setter, or null.</param>
		/// <returns></returns>
		/// <exception cref="System.NotImplementedException"></exception>
		protected virtual DynValue ExecuteIndexer(IMemberDescriptor mdesc, Script script, object obj, DynValue index, DynValue value)
		{
			IList<DynValue> values;

			if (index.Type == DataType.Tuple)
			{
				if (value == null)
				{
					values = index.Tuple;
				}
				else
				{
					values = new List<DynValue>(index.Tuple);
					values.Add(value);
				}
			}
			else
			{
				if (value == null)
				{
					values = new DynValue[] { index };
				}
				else
				{
					values = new DynValue[] { index, value };
				}
			}

			CallbackArguments args = new CallbackArguments(values, false) { Lua55 = script.Lua55 };
			ScriptExecutionContext execCtx = script.CreateDynamicExecutionContext();

			DynValue v = mdesc.GetValue(script, obj);

			if (v.Type != DataType.ClrFunction)
				throw new ScriptRuntimeException("a clr callback was expected in member {0}, while a {1} was found", mdesc.Name, v.Type);

			return v.Callback.ClrCallback(execCtx, args);
		}


		/// <summary>
		/// Gets a "meta" operation on this userdata. If a descriptor does not support this functionality,
		/// it should return "null" (not a nil). 
		/// See <see cref="IUserDataDescriptor.MetaIndex" /> for further details.
		/// 
		/// If a method exists marked with <see cref="MoonSharpUserDataMetamethodAttribute" /> for the specific
		/// metamethod requested, that method is returned.
		/// 
		/// If the above fails, the following dispatching occur:
		/// 
		/// __add, __sub, __mul, __div, __mod and __unm are dispatched to C# operator overloads (if they exist)
		/// __eq is dispatched to System.Object.Equals.
		/// __lt and __le are dispatched IComparable.Compare, if the type implements IComparable or IComparable{object}
		/// __len is dispatched to Length and Count properties, if those exist.
		/// __iterator is handled if the object implements IEnumerable or IEnumerator.
		/// __tonumber is dispatched to implicit or explicit conversion operators to standard numeric types.
		/// __tobool is dispatched to an implicit or explicit conversion operator to bool. If that fails, operator true is used.
		/// 
		/// <param name="script">The script originating the request</param>
		/// <param name="obj">The object (null if a static request is done)</param>
		/// <param name="metaname">The name of the metamember.</param>
		/// </summary>
		/// <returns></returns>
		public virtual DynValue MetaIndex(Script script, object obj, string metaname)
		{
			IMemberDescriptor desc = m_MetaMembers.GetOrDefault(metaname);

			if (desc != null)
			{
				return desc.GetValue(script, obj);
			}

			switch (metaname)
			{
				case "__add":
				case "__sub":
				case "__mul":
				case "__div":
				case "__mod":
				case "__unm":
					return DispatchMetaOnMethod(script, obj, OperatorMethod(metaname));
				case "__eq":
					return MultiDispatchEqual(script, obj);
				case "__lt":
					return MultiDispatchLessThan(script, obj);
				case "__le":
					return MultiDispatchLessThanOrEqual(script, obj);
				case "__len":
					return TryDispatchLength(script, obj);
				case "__tonumber":
					return TryDispatchToNumber(script, obj);
				case "__tobool":
					return TryDispatchToBool(script, obj);
				case "__iterator":
					return ClrToScriptConversions.EnumerationToDynValue(script, obj);
				default:
					return null;
			}
		}

		private static string OperatorMethod(string metaname)
		{
			switch (metaname)
			{
				case "__add": return "op_Addition";
				case "__sub": return "op_Subtraction";
				case "__mul": return "op_Multiply";
				case "__div": return "op_Division";
				case "__mod": return "op_Modulus";
				case "__unm": return "op_UnaryNegation";
				default: return null;
			}
		}

		// Per metamethod, the callback of OperandMetamethod, for one version of the member lists. Replaced, never
		// changed in place, so a reader on another thread sees a whole table.
		private sealed class OperandCallbacks
		{
			public int Version;
			public Dictionary<string, DynValue> ByName;
		}

		private OperandCallbacks m_OperandCallbacks;

		/// <summary>
		/// <see cref="MetaIndex"/> for the VM, which calls the result at once on the operands: one callback serves
		/// every object of this type, because it finds the object among the operands.
		/// </summary>
		internal DynValue OperandMetamethod(Script script, object obj, string metaname)
		{
			if (obj == null || !IsPlain(PLAIN_META))
				return MetaIndex(script, obj, metaname);

			OperandCallbacks known = m_OperandCallbacks;
			DynValue callback;

			if (known == null || known.Version != m_MembersVersion || !known.ByName.TryGetValue(metaname, out callback))
				callback = AddOperandCallback(metaname);

			if ((metaname == "__lt" || metaname == "__le") && !(obj is IComparable) && !m_MetaMembers.ContainsKey(metaname))
				return null;

			return callback ?? MetaIndex(script, obj, metaname);
		}

		private DynValue AddOperandCallback(string metaname)
		{
			int version = m_MembersVersion;
			OperandCallbacks known = m_OperandCallbacks;
			DynValue callback = NewOperandCallback(metaname);
			var byName = known != null && known.Version == version ? new Dictionary<string, DynValue>(known.ByName) : new Dictionary<string, DynValue>();
			byName[metaname] = callback;
			Volatile.Write(ref m_OperandCallbacks, new OperandCallbacks { Version = version, ByName = byName });
			return callback;
		}

		// Null for what only MetaIndex answers.
		private DynValue NewOperandCallback(string metaname)
		{
			IMemberDescriptor desc = m_MetaMembers.GetOrDefault(metaname);

			if (desc == null)
			{
				switch (metaname)
				{
					case "__eq":
						return ForEveryObject((context, args) => context.Return(LuaValue.FromBoolean(CheckEquality(OperandObject(args), Operand(args, 0), Operand(args, 1)))));
					case "__lt":
						return ForEveryObject((context, args) => context.Return(LuaValue.FromBoolean(PerformComparison(OperandObject(args, true), args) < 0)));
					case "__le":
						return ForEveryObject((context, args) => context.Return(LuaValue.FromBoolean(PerformComparison(OperandObject(args, true), args) <= 0)));
					case "__len":
						return FindLength() == null ? null : ForEveryObject((context, args) => ReadLength(context, args.UserDataAt(0).Object));
				}

				string name = OperatorMethod(metaname);
				desc = name != null ? m_Members.GetOrDefault(name) : null;
			}

			OverloadedMethodMemberDescriptor method = AsMethod(desc);

			return method == null ? null : ForEveryObject(
				(context, args) => method.PerformOverloadedCall(context.GetScript(), OperandObject(args), context, args), method.Name);
		}

		/// <summary>
		/// What the "__eq" of <see cref="OperandMetamethod"/> gives for two objects, of which this descriptor describes the
		/// first, without a call of a C# function. False when a script or a converter of the host has a say in it.
		/// </summary>
		internal bool TryEquals(UserData first, UserData second, out bool equal)
		{
			if (first.Object == null || second.Object == null || !IsPlain(PLAIN_META) || m_MetaMembers.ContainsKey("__eq")
				|| Script.GlobalOptions.CustomConverters.GetScriptToClrCustomConversion(DataType.UserData, TypeOf<object>.Value) != null)
			{
				equal = false;
				return false;
			}

			equal = first.Object.Equals(second.Object);
			return true;
		}

		private static DynValue ForEveryObject(Func<ScriptExecutionContext, CallbackArguments, DynValue> callback, string name = null)
		{
			return DynValue.NewCallback(new CallbackFunction(callback, name)
				{ UsesArgumentsOnlyDuringCall = true, ReusesContext = true, ServesEveryObject = true }).AsReadOnly();
		}

		// The object whose metamethod the VM calls: the first operand that this descriptor describes.
		private object OperandObject(CallbackArguments args, bool comparable = false)
		{
			UserData first = args.UserDataAt(0);

			if (first != null && first.Descriptor == this && (comparable ? first.Object is IComparable : first.Object != null))
				return first.Object;

			return args.UserDataAt(1).Object;
		}

		// DynValue.ToObject of an operand, without a DynValue for the usual one.
		private static object Operand(CallbackArguments args, int index)
		{
			UserData ud = args.UserDataAt(index);

			return ud != null && ud.Object != null && Script.GlobalOptions.CustomConverters.GetScriptToClrCustomConversion(DataType.UserData, TypeOf<object>.Value) == null
				? ud.Object
				: args[index].ToObject();
		}

		private DynValue ReadLength(ScriptExecutionContext context, object obj)
		{
			IMemberDescriptor desc = FindLength();
			IValueMemberDescriptor value = desc as IValueMemberDescriptor;
			LuaValue length;

			return value != null && value.TryGetLuaValue(context.GetScript(), obj, out length) ? context.Return(length) : desc.GetValue(context.GetScript(), obj);
		}

		#region MetaMethodsDispatching


		private int PerformComparison(object obj, CallbackArguments args)
		{
			IComparable comp = (IComparable)obj;
			object p1 = Operand(args, 0);
			object p2 = Operand(args, 1);

			if (comp != null)
			{
				try
				{
					if (object.ReferenceEquals(obj, p1))
						return comp.CompareTo(p2);
					else if (object.ReferenceEquals(obj, p2))
						return -Math.Sign(comp.CompareTo(p1)); // int.MinValue has no opposite
				}
				catch (ArgumentException)
				{
					// CompareTo's answer to an object of another type.
					throw ScriptRuntimeException.CompareInvalidType(args[0], args[1]);
				}
			}

			throw new InternalErrorException("unexpected case");
		}


		private DynValue MultiDispatchLessThanOrEqual(Script script, object obj)
		{
			IComparable comp = obj as IComparable;
			if (comp != null)
			{
				return CallbackFunction.NewInternal(
					(context, args) =>
						DynValue.NewBoolean(PerformComparison(obj, args) <= 0));
			}

			return null;
		}

		private DynValue MultiDispatchLessThan(Script script, object obj)
		{
			IComparable comp = obj as IComparable;
			if (comp != null)
			{
				return CallbackFunction.NewInternal(
					(context, args) =>
						DynValue.NewBoolean(PerformComparison(obj, args) < 0));
			}

			return null;
		}

		private DynValue TryDispatchLength(Script script, object obj)
		{
			if (obj == null) return null;

			IMemberDescriptor length = FindLength();
			return length != null ? length.GetGetterCallbackAsDynValue(script, obj) : null;
		}

		private IMemberDescriptor FindLength()
		{
			var lenprop = m_Members.GetOrDefault("Length");
			if (lenprop != null && lenprop.CanRead() && !lenprop.CanExecute()) return lenprop;

			var countprop = m_Members.GetOrDefault("Count");
			if (countprop != null && countprop.CanRead() && !countprop.CanExecute()) return countprop;

			return null;
		}


		private DynValue MultiDispatchEqual(Script script, object obj)
		{
			return CallbackFunction.NewInternal(
				(context, args) => DynValue.NewBoolean(CheckEquality(obj, args[0].ToObject(), args[1].ToObject())));
		}


		private bool CheckEquality(object obj, object p1, object p2)
		{
			if (obj != null)
			{
				if (object.ReferenceEquals(obj, p1))
					return obj.Equals(p2);
				else if (object.ReferenceEquals(obj, p2))
					return obj.Equals(p1);
			}

			if (p1 != null) return p1.Equals(p2);
			else if (p2 != null) return p2.Equals(p1);
			else return true;
		}

		private DynValue DispatchMetaOnMethod(Script script, object obj, string methodName)
		{
			IMemberDescriptor desc = m_Members.GetOrDefault(methodName);

			if (desc != null)
			{
				return desc.GetValue(script, obj);
			}
			else
				return null;
		}


		private DynValue TryDispatchToNumber(Script script, object obj)
		{
			foreach (Type t in NumericConversions.NumericTypesOrdered)
			{
				var name = t.GetConversionMethodName();
				var v = DispatchMetaOnMethod(script, obj, name);
				if (v != null) return v;
			}
			return null;
		}


		private DynValue TryDispatchToBool(Script script, object obj)
		{
			var name = typeof(bool).GetConversionMethodName();
			var v = DispatchMetaOnMethod(script, obj, name);
			if (v != null) return v;
			return DispatchMetaOnMethod(script, obj, "op_True");
		}

		#endregion


		/// <summary>
		/// Determines whether the specified object is compatible with the specified type.
		/// Unless a very specific behaviour is needed, the correct implementation is a 
		/// simple " return type.IsInstanceOfType(obj); "
		/// </summary>
		/// <param name="type">The type.</param>
		/// <param name="obj">The object.</param>
		/// <returns></returns>
		public virtual bool IsTypeCompatible(Type type, object obj)
		{
			return Framework.Do.IsInstanceOfType(type, obj);
		}
	}
}
