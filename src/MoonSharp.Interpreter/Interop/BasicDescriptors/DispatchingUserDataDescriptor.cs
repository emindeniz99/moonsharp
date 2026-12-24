using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Reflection;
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
		// the name lookup, so the lookups below may be memoized without bypassing an override, nor the way
		// an indexer is called (PLAIN_INDEXER). Found on first use: descriptors are also built only to be
		// discarded by a repeated registration.
		private const int PLAIN_KNOWN = 1, PLAIN_INDEX = 2, PLAIN_SET_INDEX = 4, PLAIN_INDEXER = 8;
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

		private bool IsPlain(int flag)
		{
			int plain = m_Plain;

			if (plain == 0)
			{
				plain = PLAIN_KNOWN;

				if (IsDeclaredHere("Index", BindingFlags.Public, typeof(Script), typeof(object), typeof(DynValue), typeof(bool))
					&& IsDeclaredHere("TryIndex", BindingFlags.NonPublic, typeof(Script), typeof(object), typeof(string)))
					plain |= PLAIN_INDEX;

				if (IsDeclaredHere("SetIndex", BindingFlags.Public, typeof(Script), typeof(object), typeof(DynValue), typeof(DynValue), typeof(bool))
					&& IsDeclaredHere("TrySetIndex", BindingFlags.NonPublic, typeof(Script), typeof(object), typeof(string), typeof(DynValue)))
					plain |= PLAIN_SET_INDEX;

				if (IsDeclaredHere("Index", BindingFlags.Public, typeof(Script), typeof(object), typeof(DynValue), typeof(bool))
					&& IsDeclaredHere("ExecuteIndexer", BindingFlags.NonPublic, typeof(IMemberDescriptor), typeof(Script), typeof(object), typeof(DynValue), typeof(DynValue)))
					plain |= PLAIN_INDEXER;

				m_Plain = plain;
			}

			return (plain & flag) != 0;
		}

		private bool IsDeclaredHere(string name, BindingFlags visibility, params Type[] parameters)
		{
			MethodInfo mi = GetType().GetMethod(name, BindingFlags.Instance | visibility, null, parameters, null);
			return mi != null && mi.DeclaringType == typeof(DispatchingUserDataDescriptor);
		}

		/// <summary>
		/// Adds a member to the meta-members list.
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
		internal bool IndexUserData(Script script, UserData ud, DynValue index, bool isDirectIndexing, out LuaValue result)
		{
			DynValue v = null;

			if (isDirectIndexing && index.Type == DataType.String && IsPlain(PLAIN_INDEX))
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

					if (desc != null)
						v = desc.GetValue(script, ud.Object);

					// Binding an overload set to an object has no side effect and gives an equivalent callable
					// every time; overloads and extension methods are resolved when it is called.
					if (v != null && desc.GetType() == typeof(OverloadedMethodMemberDescriptor))
					{
						v = v.AsReadOnly();
						ud.StoreBoundMember(script, name, version, v);
					}
				}
			}

			if (!isDirectIndexing && IsPlain(PLAIN_INDEXER))
			{
				OverloadedMethodMemberDescriptor indexer = AsMethod(m_Members.GetOrDefault(SPECIALNAME_INDEXER_GET));

				if (indexer != null && TryCallIndexer(indexer, script, ud.Object, index, null, out v))
				{
					if (ReferenceEquals(v, ScriptExecutionContext.ResultInContext))
					{
						result = script.MemberContext.TakeResult();
						return true;
					}

					result = (v != null) ? v.ToLuaValue() : LuaValue.Nil;
					return v != null;
				}
			}

			// Not a member under any spelling: the slow path also looks for extension methods.
			if (v == null)
				v = Index(script, ud.Object, index, isDirectIndexing);

			result = (v != null) ? v.ToLuaValue() : LuaValue.Nil;
			return v != null;
		}

		/// <summary>
		/// Calls an indexer without a callback bound to the object, a context and an argument list for the call.
		/// The result may be in <see cref="Script.MemberContext"/>. False, with nothing called, when the
		/// arguments need the general way.
		/// </summary>
		private static bool TryCallIndexer(OverloadedMethodMemberDescriptor indexer, Script script, object obj, DynValue index, DynValue value, out DynValue result)
		{
			// An indexer that runs a script may get here again: that call finds null and makes its own.
			CallbackArguments.StackArguments args = script.FreeIndexerArguments ?? new CallbackArguments.StackArguments();
			script.FreeIndexerArguments = null;

			bool called = args.SetIndexer(index, value);
			result = called ? indexer.PerformOverloadedCall(script, obj, script.MemberContext, args) : null;

			args.Clear();
			script.FreeIndexerArguments = args;
			return called;
		}

		// Not a subclass, which may have a GetValue of its own.
		private static OverloadedMethodMemberDescriptor AsMethod(IMemberDescriptor desc)
		{
			return desc != null && desc.GetType() == typeof(OverloadedMethodMemberDescriptor) ? (OverloadedMethodMemberDescriptor)desc : null;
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

				// A new dictionary, as scripts on other threads may be reading this one.
				lock (m_FuzzyNamesLock)
				{
					m_Members = new Dictionary<string, IMemberDescriptor>(m_Members) { [indexName] = ext };
					m_MembersVersion++;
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
			foreach (var m in this.m_MetaMembers.Values.ToArray().OfType<IOptimizableDescriptor>())
				m.Optimize();

			foreach (var m in this.m_Members.Values.ToArray().OfType<IOptimizableDescriptor>())
				m.Optimize();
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
			OverloadedMethodMemberDescriptor indexer = AsMethod(mdesc);
			DynValue result;

			if (indexer != null && TryCallIndexer(indexer, script, obj, index, value, out result))
				return script.MemberContext.Resolve(result);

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

			CallbackArguments args = new CallbackArguments(values, false);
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
					return DispatchMetaOnMethod(script, obj, "op_Addition");
				case "__sub":
					return DispatchMetaOnMethod(script, obj, "op_Subtraction");
				case "__mul":
					return DispatchMetaOnMethod(script, obj, "op_Multiply");
				case "__div":
					return DispatchMetaOnMethod(script, obj, "op_Division");
				case "__mod":
					return DispatchMetaOnMethod(script, obj, "op_Modulus");
				case "__unm":
					return DispatchMetaOnMethod(script, obj, "op_UnaryNegation");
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

		#region MetaMethodsDispatching


		private int PerformComparison(object obj, CallbackArguments args)
		{
			IComparable comp = (IComparable)obj;
			object p1 = args[0].ToObject();
			object p2 = args[1].ToObject();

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

			var lenprop = m_Members.GetOrDefault("Length");
			if (lenprop != null && lenprop.CanRead() && !lenprop.CanExecute()) return lenprop.GetGetterCallbackAsDynValue(script, obj);

			var countprop = m_Members.GetOrDefault("Count");
			if (countprop != null && countprop.CanRead() && !countprop.CanExecute()) return countprop.GetGetterCallbackAsDynValue(script, obj);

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
