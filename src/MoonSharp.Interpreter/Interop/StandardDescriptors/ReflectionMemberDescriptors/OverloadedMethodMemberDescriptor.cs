using System;
using System.Collections.Generic;
using System.Threading;
using MoonSharp.Interpreter.Compatibility;
using MoonSharp.Interpreter.Execution.VM;
using MoonSharp.Interpreter.Interop.BasicDescriptors;
using MoonSharp.Interpreter.Interop.Converters;

namespace MoonSharp.Interpreter.Interop
{
	/// <summary>
	/// Class providing easier marshalling of overloaded CLR functions
	/// </summary>
	public class OverloadedMethodMemberDescriptor : IOptimizableDescriptor, IMemberDescriptor, IWireableDescriptor
	{
		const int CACHE_SIZE = 5;

		// Not changed once it is in the cache, except for the last hit: scripts on other threads may read it.
		private sealed class OverloadCacheItem
		{
			public bool HasObject;
			public bool IsMethodCall;
			public IOverloadableMemberDescriptor Method;
			public DataType[] ArgsDataType;
			public Type[] ArgsUserDataType;
			public bool Lua55;
			public int[] ArgsNumber;
			public int HitIndexAtLastHit;
		}

		// The extension methods, and the recent choices made with them, under one state of everything else that changes a
		// choice. When something changed, a new object replaces this one. So a call on another thread never takes an old
		// choice for a current one, nor adds one to the new cache.
		private sealed class Choices
		{
			// Here, because a static field of the class around it would cost IL2CPP a check in every call.
			public static readonly Choices None = new Choices() { ExtOverloads = new List<IOverloadableMemberDescriptor>() };

			public int ExtensionMethodVersion;
			public List<IOverloadableMemberDescriptor> ExtOverloads;
			public object Converters; // null: made without a cache, for no state
			public int DelegateVersion;
			public OverloadCacheItem[] Cache;
			public int Hits;
		}

		// Scripts on every thread share this object. What they replace here is stored with Volatile.Write: IL2CPP stores
		// a reference like any number, and an ARM64 processor may show the store to another thread before the fields of
		// the new object. A reader needs nothing, because it finds the fields through the reference.
		private List<IOverloadableMemberDescriptor> m_Overloads = new List<IOverloadableMemberDescriptor>();
		private bool m_Unsorted = true;
		private readonly object m_SortLock = new object();
		private Choices m_Choices = Choices.None;

		/// <summary>
		/// Gets or sets a value indicating whether this instance ignores extension methods.
		/// </summary>
		public bool IgnoreExtensionMethods { get; set; }


		/// <summary>
		/// Initializes a new instance of the <see cref="OverloadedMethodMemberDescriptor"/> class.
		/// </summary>
		public OverloadedMethodMemberDescriptor(string name, Type declaringType)
		{
			Name = name;
			DeclaringType = declaringType;
			IsSubclass = GetType() != typeof(OverloadedMethodMemberDescriptor);
		}

		/// <summary>
		/// Whether this is a subclass, which may have a GetValue of its own.
		/// </summary>
		internal readonly bool IsSubclass;

		/// <summary>
		/// Initializes a new instance of the <see cref="OverloadedMethodMemberDescriptor" /> class.
		/// </summary>
		/// <param name="name">The name.</param>
		/// <param name="declaringType">The declaring type.</param>
		/// <param name="descriptor">The descriptor of the first overloaded method.</param>
		public OverloadedMethodMemberDescriptor(string name, Type declaringType, IOverloadableMemberDescriptor descriptor)
			: this(name, declaringType)
		{
			m_Overloads.Add(descriptor);
		}

		/// <summary>
		/// Initializes a new instance of the <see cref="OverloadedMethodMemberDescriptor" /> class.
		/// </summary>
		/// <param name="name">The name.</param>
		/// <param name="declaringType">The declaring type.</param>
		/// <param name="descriptors">The descriptors of the overloaded methods.</param>
		public OverloadedMethodMemberDescriptor(string name, Type declaringType, IEnumerable<IOverloadableMemberDescriptor> descriptors)
			: this(name, declaringType)
		{
			m_Overloads.AddRange(descriptors);
		}

		/// <summary>
		/// Sets the extension methods snapshot.
		/// </summary>
		/// <param name="version">The version.</param>
		/// <param name="extMethods">The ext methods.</param>
		internal void SetExtensionMethodsSnapshot(int version, List<IOverloadableMemberDescriptor> extMethods)
		{
			m_Choices = new Choices() { ExtensionMethodVersion = version, ExtOverloads = extMethods };
		}



		/// <summary>
		/// Gets the name of the first described overload
		/// </summary>
		public string Name
		{
			get;
			private set;
		}

		/// <summary>
		/// Gets the name of the first described overload
		/// </summary>
		public Type DeclaringType
		{
			get;
			private set;
		}

		/// <summary>
		/// Adds an overload.
		/// Finish a descriptor before scripts on other threads use it: this changes it in place.
		/// </summary>
		/// <param name="overload">The overload.</param>
		public void AddOverload(IOverloadableMemberDescriptor overload)
		{
			m_Overloads.Add(overload);
			m_Unsorted = true;
			m_Signatures = null;
			m_IntegerKinds = null;
		}

		/// <summary>
		/// Gets the number of overloaded methods contained in this collection
		/// </summary>
		/// <value>
		/// The overload count.
		/// </value>
		public int OverloadCount
		{
			get { return m_Overloads.Count; }
		}

		/// <summary>
		/// Gets a copy of the overloads a call resolves against, without extension methods. Tools that
		/// describe the API to script authors (the LuaCATS generator) read the signatures from here.
		/// </summary>
		public IOverloadableMemberDescriptor[] Overloads
		{
			get { return m_Overloads.ToArray(); }
		}

		/// <summary>
		/// Performs the overloaded call.
		/// </summary>
		/// <param name="script">The script.</param>
		/// <param name="obj">The object.</param>
		/// <param name="context">The context.</param>
		/// <param name="args">The arguments.</param>
		/// <returns></returns>
		/// <exception cref="ScriptRuntimeException">function call doesn't match any overload</exception>
		internal DynValue PerformOverloadedCall(Script script, object obj, ScriptExecutionContext context, CallbackArguments args)
		{
			Choices choices = m_Choices;
			bool extMethodCacheNotExpired = IgnoreExtensionMethods || (obj == null) || choices.ExtensionMethodVersion == UserData.GetExtensionMethodsChangeVersion();

			// common case, let's optimize for it
			if (m_Overloads.Count == 1 && (choices.ExtOverloads.Count == 0 || obj == null) && extMethodCacheNotExpired)
				return Execute(m_Overloads[0], script, obj, context, args);

			// Arguments whose weights depend only on their type (and, for numbers, on having a fraction)
			// choose the same overload every time: look the choice up by that signature. It holds only
			// while no extension method competes and no custom converter changes the weights.
			long signature;

			if ((IgnoreExtensionMethods || obj == null || (extMethodCacheNotExpired && choices.ExtOverloads.Count == 0))
				&& !Script.GlobalOptions.CustomConverters.HasScriptToClrConversions
				&& TryGetSignature(obj != null, args, out signature))
			{
				int delegateVersion = ClosureDelegates.Version;
				IOverloadableMemberDescriptor known = FindSignature(signature, delegateVersion);

				if (known == null)
				{
					known = Resolve(obj, context, args, choices, extMethodCacheNotExpired);
					AddSignature(signature, delegateVersion, known);
				}

				return Execute(known, script, obj, context, args);
			}

			return Execute(Resolve(obj, context, args, choices, extMethodCacheNotExpired), script, obj, context, args);
		}

		/// <summary>
		/// Runs <paramref name="overload"/>, with a context of its own when it may keep the context
		/// (<see cref="FunctionMemberDescriptorBase.ReusesContext"/>): the processor reuses the one it lent
		/// this call.
		/// </summary>
		private static DynValue Execute(IOverloadableMemberDescriptor overload, Script script, object obj, ScriptExecutionContext context, CallbackArguments args)
		{
			FunctionMemberDescriptorBase f = overload as FunctionMemberDescriptorBase;
			return overload.Execute(script, obj, f != null && f.ReusesContext ? context : context?.ToKeep(), args);
		}

		/// <summary>
		/// The overload MoonSharp's weights choose for these arguments: from the cache of recent argument
		/// types, or by scoring every overload.
		/// </summary>
		private IOverloadableMemberDescriptor Resolve(object obj, ScriptExecutionContext context, CallbackArguments args, Choices choices, bool extMethodCacheNotExpired)
		{
			// Custom converters, delegate factories and extension methods change the weights or what is weighed, so a choice
			// made under others is stale. Read before the weighing: what changes meanwhile makes this choice stale.
			object converters = Script.GlobalOptions.CustomConverters.ScriptToClrState;
			int delegateVersion = ClosureDelegates.Version;

			if (!extMethodCacheNotExpired || choices.Converters != converters || choices.DelegateVersion != delegateVersion)
			{
				choices = new Choices()
				{
					ExtensionMethodVersion = extMethodCacheNotExpired ? choices.ExtensionMethodVersion : UserData.GetExtensionMethodsChangeVersion(),
					ExtOverloads = extMethodCacheNotExpired ? choices.ExtOverloads : UserData.GetExtensionMethodsByNameAndType(this.Name, this.DeclaringType),
					Converters = converters,
					DelegateVersion = delegateVersion,
					Cache = new OverloadCacheItem[CACHE_SIZE],
				};

				Volatile.Write(ref m_Choices, choices);
			}

			OverloadCacheItem[] cache = choices.Cache;

			for (int i = 0; i < cache.Length; i++)
			{
				OverloadCacheItem item = cache[i];

				if (item != null && CheckMatch(obj != null, args, item))
				{
					item.HitIndexAtLastHit = ++choices.Hits;
					return item.Method;
				}
			}

			// resolve on overloads first
			int maxScore = 0;
			IOverloadableMemberDescriptor bestOverload = null;
			List<IOverloadableMemberDescriptor> overloads = GetSortedOverloads();

			for (int i = 0; i < overloads.Count; i++)
			{
				if (obj != null || overloads[i].IsStatic)
				{
					int score = CalcScoreForOverload(context, args, overloads[i], false);

					if (score > maxScore)
					{
						maxScore = score;
						bestOverload = overloads[i];
					}
				}
			}

			if (!IgnoreExtensionMethods && (obj != null))
			{
				overloads = choices.ExtOverloads;

				for (int i = 0; i < overloads.Count; i++)
				{
					int score = CalcScoreForOverload(context, args, overloads[i], true);

					if (score > maxScore)
					{
						maxScore = score;
						bestOverload = overloads[i];
					}
				}
			}


			if (bestOverload != null)
			{
				Cache(choices, obj != null, args, bestOverload);
				return bestOverload;
			}

			// Nothing to choose from, in the first call after an extension type was registered: the conversion of the
			// arguments says what is wrong, as in every other call.
			if (m_Overloads.Count == 1 && choices.ExtOverloads.Count == 0 && obj != null)
				return m_Overloads[0];

			throw new ScriptRuntimeException("function call doesn't match any overload of {0}", this.Name);
		}

		// The overloads in the order that breaks a tie: the first of equal scores wins. Every script that calls
		// the method shares this object, on any thread, so the list is replaced and not sorted in place.
		private List<IOverloadableMemberDescriptor> GetSortedOverloads()
		{
			lock (m_SortLock)
			{
				if (m_Unsorted)
				{
					var sorted = new List<IOverloadableMemberDescriptor>(m_Overloads.Count);

					// Not List.Sort, which can change the order of equal ones.
					foreach (IOverloadableMemberDescriptor overload in m_Overloads)
					{
						int at = sorted.Count;

						while (at > 0 && StringComparer.InvariantCulture.Compare(sorted[at - 1].SortDiscriminant, overload.SortDiscriminant) > 0)
							at--;

						sorted.Insert(at, overload);
					}

					Volatile.Write(ref m_Overloads, sorted);
					m_Unsorted = false;
				}

				return m_Overloads;
			}
		}

		// The argument signatures seen, with the overload each one chose. A signature packs, per scored
		// argument, 3 bits for its kind (nil, void, boolean, whole number, fractional number, string, Lua
		// function, C# function), then the argument count and whether there is an object and a method call.
		// Tables, userdata and other kinds weigh by their contents or runtime type and are not packed.
		// A Lua 5.5 script has integers, which weigh by the types that hold them: 5 bits for its kinds, and a bit that
		// says so, because its floats weigh otherwise too and scripts of both versions share this object (TryGetSignature55).
		const int MAX_SIGNATURE_ARGS = 16;
		const int MAX_SIGNATURE_ARGS_55 = 11;
		const long SIGNATURE_55 = 1L << 62;
		const int MAX_SIGNATURES = 8;

		sealed class Signature
		{
			public long Key;
			// ClosureDelegates.Version when the choice was made: registering a delegate factory can make a Lua
			// function match a delegate parameter it did not match before.
			public int DelegateVersion;
			public IOverloadableMemberDescriptor Method;
		}

		// Replaced, never changed in place, so a reader on another thread sees a whole table.
		Signature[] m_Signatures;

		// One integer of each range that some integral type holds and another does not.
		static readonly long[] s_IntegerRanges = { 0, 128, 256, 32768, 65536, 2147483648, 4294967296, -1, -129, -32769, -2147483649 };

		static int IntegerRange(long i)
		{
			if (i >= 0)
				return i <= sbyte.MaxValue ? 0 : i <= byte.MaxValue ? 1 : i <= short.MaxValue ? 2 : i <= ushort.MaxValue ? 3
					: i <= int.MaxValue ? 4 : i <= uint.MaxValue ? 5 : 6;

			return i >= sbyte.MinValue ? 7 : i >= short.MinValue ? 8 : i >= int.MinValue ? 9 : 10;
		}

		// For each range the first one that weighs the same for the parameters of these overloads: with F(int) and
		// F(string) every int is one signature. Null after a new overload.
		byte[] m_IntegerKinds;

		private byte[] GetIntegerKinds()
		{
			int types = 0; // a bit for each TypeCode

			foreach (IOverloadableMemberDescriptor overload in m_Overloads)
				foreach (ParameterDescriptor p in overload.Parameters)
				{
					Type type = p.IsVarArgs ? overload.VarArgsElementType ?? p.NonByRefType : p.NonByRefType;
					types |= 1 << (int)IntegerConversions.CodeOf(Nullable.GetUnderlyingType(type) ?? type);
				}

			var kinds = new byte[s_IntegerRanges.Length];

			for (int i = 0; i < kinds.Length; i++)
				while (!WeighTheSame(s_IntegerRanges[i], s_IntegerRanges[kinds[i]], types))
					kinds[i]++;

			Volatile.Write(ref m_IntegerKinds, kinds); // another thread must not see it before its numbers
			return kinds;
		}

		static bool WeighTheSame(long a, long b, int types)
		{
			for (int type = 0; types >> type != 0; type++)
				if ((types >> type & 1) != 0 && IntegerConversions.Fits(a, (TypeCode)type) != IntegerConversions.Fits(b, (TypeCode)type))
					return false;

			return true;
		}

		private bool TryGetSignature(bool hasObject, CallbackArguments args, out long signature)
		{
			int first = args.IsMethodCall ? 1 : 0;
			int count = args.Count - first;
			long key = 0;
			signature = 0;

			if (args.Lua55)
				return TryGetSignature55(hasObject, args, out signature);

			if (count > MAX_SIGNATURE_ARGS)
				return false;

			for (int i = 0; i < count; i++)
			{
				int kind;

				// Read in place: no DynValue per argument.
				switch (args.TypeAt(first + i))
				{
					case DataType.Nil: kind = 0; break;
					case DataType.Void: kind = 1; break;
					case DataType.Boolean: kind = 2; break;
					case DataType.Number: kind = ScriptToClrConversions.IsFractional(args.NumberAt(first + i)) ? 4 : 3; break;
					case DataType.String: kind = 5; break;
					case DataType.Function: kind = 6; break;
					case DataType.ClrFunction: kind = 7; break;
					default: return false;
				}

				key = (key << 3) | (long)kind;
			}

			signature = (((key << 5) | (long)count) << 2) | (hasObject ? 2L : 0L) | (args.IsMethodCall ? 1L : 0L);
			return true;
		}

		private bool TryGetSignature55(bool hasObject, CallbackArguments args, out long signature)
		{
			int first = args.IsMethodCall ? 1 : 0;
			int count = args.Count - first;
			long key = 0;
			signature = 0;

			if (count > MAX_SIGNATURE_ARGS_55)
				return false;

			for (int i = 0; i < count; i++)
			{
				LuaValue v = args.ValueAt(first + i);
				int kind;

				switch (v.Type)
				{
					case DataType.Nil: kind = 0; break;
					case DataType.Void: kind = 1; break;
					case DataType.Boolean: kind = 2; break;
					case DataType.Number: kind = ScriptToClrConversions.IsFractional(v.Number) ? 4 : 3; break;
					case DataType.String: kind = 5; break;
					case DataType.Function: kind = 6; break;
					case DataType.ClrFunction: kind = 7; break;
					case LuaValue.IntegerType: kind = 8 + (m_IntegerKinds ?? GetIntegerKinds())[IntegerRange(v.Integer)]; break;
					default: return false;
				}

				key = (key << 5) | (long)kind;
			}

			signature = (((key << 5) | (long)count) << 2) | (hasObject ? 2L : 0L) | (args.IsMethodCall ? 1L : 0L) | SIGNATURE_55;
			return true;
		}

		private IOverloadableMemberDescriptor FindSignature(long signature, int delegateVersion)
		{
			Signature[] table = m_Signatures;

			if (table == null)
				return null;

			for (int i = 0; i < table.Length; i++)
				if (table[i].Key == signature && table[i].DelegateVersion == delegateVersion)
					return table[i].Method;

			return null;
		}

		private void AddSignature(long signature, int delegateVersion, IOverloadableMemberDescriptor method)
		{
			Signature[] table = m_Signatures;
			// The signatures of a table have one version. One of another version starts a new table.
			int n = table == null || table[0].DelegateVersion != delegateVersion ? 0 : table.Length;

			if (n >= MAX_SIGNATURES)
				return;

			Signature[] grown = new Signature[n + 1];

			if (n > 0)
				Array.Copy(table, grown, n);

			grown[n] = new Signature() { Key = signature, DelegateVersion = delegateVersion, Method = method };
			Volatile.Write(ref m_Signatures, grown);
		}

		private static void Cache(Choices choices, bool hasObject, CallbackArguments args, IOverloadableMemberDescriptor bestOverload)
		{
			int count = args.Count;
			OverloadCacheItem item = new OverloadCacheItem()
			{
				HasObject = hasObject,
				IsMethodCall = args.IsMethodCall,
				Method = bestOverload,
				ArgsDataType = new DataType[count],
				ArgsUserDataType = new Type[count],
				Lua55 = args.Lua55,
				ArgsNumber = new int[count],
				HitIndexAtLastHit = ++choices.Hits,
			};

			for (int i = 0; i < count; i++)
			{
				LuaValue arg = args.GetLuaValue(i); // args[i], without a DynValue
				item.ArgsDataType[i] = arg.Type;
				item.ArgsNumber[i] = NumberKind(ref arg);
				item.ArgsUserDataType[i] = arg.Type == DataType.UserData ? TypeOfObject(arg.UserData) : null;
			}

			// An empty slot, or the one whose last hit is oldest.
			OverloadCacheItem[] cache = choices.Cache;
			int slot = 0;
			int oldest = int.MaxValue;

			for (int i = 0; i < cache.Length && oldest != -1; i++)
			{
				OverloadCacheItem other = cache[i];
				int hit = other == null ? -1 : other.HitIndexAtLastHit;

				if (hit < oldest)
				{
					oldest = hit;
					slot = i;
				}
			}

			Volatile.Write(ref cache[slot], item);
		}

		// What the weight of a number depends on: a fraction, or the types that hold an integer. 0 for anything else.
		private static int NumberKind(ref LuaValue v)
		{
			return v.Type == LuaValue.IntegerType ? 2 + IntegerRange(v.Integer) : v.Type == DataType.Number && ScriptToClrConversions.IsFractional(v.Number) ? 1 : 0;
		}

		// What a userdata converts to follows the type of its object, not the descriptor's: the descriptor of a
		// registered base class serves every type derived from it. Null for a type (static) userdata.
		private static Type TypeOfObject(UserData ud)
		{
			return ud.Object == null ? null : ud.Object.GetType();
		}

		private static bool CheckMatch(bool hasObject, CallbackArguments args, OverloadCacheItem overloadCacheItem)
		{
			if (overloadCacheItem.HasObject != hasObject || overloadCacheItem.Lua55 != args.Lua55 || overloadCacheItem.IsMethodCall != args.IsMethodCall)
				return false;

			if (args.Count != overloadCacheItem.ArgsDataType.Length)
				return false;

			for (int i = 0; i < args.Count; i++)
			{
				LuaValue arg = args.GetLuaValue(i); // the type of args[i], without a DynValue

				if (arg.Type != overloadCacheItem.ArgsDataType[i])
					return false;

				if (arg.Type == DataType.Number)
				{
					if (ScriptToClrConversions.IsFractional(arg.Number) != (overloadCacheItem.ArgsNumber[i] == 1))
						return false;
				}
				else if (arg.Type == DataType.UserData)
				{
					if (TypeOfObject(arg.UserData) != overloadCacheItem.ArgsUserDataType[i])
						return false;
				}
				else if (arg.Type == LuaValue.IntegerType)
				{
					if (NumberKind(ref arg) != overloadCacheItem.ArgsNumber[i])
						return false;
				}
			}

			return true;
		}


		/// <summary>
		/// Calculates the score for the overload.
		/// </summary>
		/// <param name="context">The context.</param>
		/// <param name="args">The arguments.</param>
		/// <param name="method">The method.</param>
		/// <param name="isExtMethod">if set to <c>true</c>, is an extension method.</param>
		/// <returns></returns>
		private int CalcScoreForOverload(ScriptExecutionContext context, CallbackArguments args, IOverloadableMemberDescriptor method, bool isExtMethod)
		{
			int totalScore = ScriptToClrConversions.WEIGHT_EXACT_MATCH;
			int argsBase = args.IsMethodCall ? 1 : 0;
			int argsCnt = argsBase;
			bool varArgsUsed = false;
			bool takesAll = false;
			// The parameters a script passes: not the object of an extension method, an out
			// parameter, nor what MoonSharp fills in.
			int scriptParams = method.Parameters.Length;

			for (int i = 0; i < method.Parameters.Length; i++)
			{
				if (isExtMethod && i == 0)
				{
					scriptParams--;
					continue;
				}

				if (method.Parameters[i].IsOut)
				{
					scriptParams--;
					continue;
				}

				Type parameterType = method.Parameters[i].Type;

				if (parameterType == TypeOf<Script>.Value || parameterType == TypeOf<ScriptExecutionContext>.Value)
				{
					scriptParams--;
					continue;
				}

				if (parameterType == TypeOf<CallbackArguments>.Value)
				{
					takesAll = true;
					continue;
				}

				if (i == method.Parameters.Length - 1 && method.VarArgsArrayType != null)
				{
					int varargCnt = 0;
					DynValue firstArg = null;
					int scoreBeforeVargars = totalScore;

					// update score for varargs
					while (true)
					{
						var arg = args.RawGet(argsCnt, false);
						if (arg == null) break;

						if (firstArg == null) firstArg = arg;

						argsCnt += 1;

						varargCnt += 1;

						int score = CalcScoreForSingleArgument(method.Parameters[i], method.VarArgsElementType, arg, isOptional: false, args.Lua55);
						totalScore = Math.Min(totalScore, score);
					}

					// check if exact-match
					if (varargCnt == 1)
					{
						if (firstArg.Type == DataType.UserData && firstArg.UserData.Object != null)
						{
							if (Framework.Do.IsAssignableFrom(method.VarArgsArrayType, firstArg.UserData.Object.GetType()))
							{
								totalScore = scoreBeforeVargars;
								continue;
							}
						}
					}

					// apply varargs penalty to score
					if (varargCnt == 0)
						totalScore = Math.Min(totalScore, ScriptToClrConversions.WEIGHT_VARARGS_EMPTY);

					varArgsUsed = true;
				}
				else
				{
					var arg = args.RawGet(argsCnt, false) ?? DynValue.Void;

					int score = CalcScoreForSingleArgument(method.Parameters[i], parameterType, arg, method.Parameters[i].HasDefaultValue, args.Lua55);

					totalScore = Math.Min(totalScore, score);

					argsCnt += 1;
				}
			}

			if (totalScore > 0)
			{
				if ((args.Count - argsBase) <= scriptParams)
				{
					takesAll = true;
					totalScore += ScriptToClrConversions.WEIGHT_NO_EXTRA_PARAMS_BONUS;
					totalScore *= 1000;
				}
				else if (varArgsUsed)
				{
					takesAll = true;
					totalScore -= ScriptToClrConversions.WEIGHT_VARARGS_MALUS;
					totalScore *= 1000;
				}
				else
				{
					totalScore *= 1000;
					totalScore -= ScriptToClrConversions.WEIGHT_EXTRA_PARAMS_MALUS * ((args.Count - argsBase) - scriptParams);
					totalScore = Math.Max(1, totalScore);
				}

				// F(string) beside F(params object[]) for ('a', 'b') loses the 'b', however well the 'a' fits.
				if (takesAll)
					totalScore += ScriptToClrConversions.SCORE_TAKES_ALL_ARGUMENTS;
			}

			return totalScore;
		}

		private static int CalcScoreForSingleArgument(ParameterDescriptor desc, Type parameterType, DynValue arg, bool isOptional, bool lua55)
		{
			int score = ScriptToClrConversions.DynValueToObjectOfTypeWeight(arg,
				parameterType, isOptional, lua55);

			if (parameterType.IsByRef || desc.IsOut || desc.IsRef)
				score = Math.Max(0, score + ScriptToClrConversions.WEIGHT_BYREF_BONUSMALUS);

			return score;
		}



		/// <summary>
		/// Gets a callback function as a delegate
		/// </summary>
		/// <param name="script">The script for which the callback must be generated.</param>
		/// <param name="obj">The object (null for static).</param>
		/// <returns></returns>
		public Func<ScriptExecutionContext, CallbackArguments, DynValue> GetCallback(Script script, object obj)
		{
			return (context, args) => PerformOverloadedCall(script, obj, context, args);
		}


		void IOptimizableDescriptor.Optimize()
		{
			// A copy: this can run on a background thread while the first call sorts the list.
			foreach (IOverloadableMemberDescriptor d in m_Overloads.ToArray())
				(d as IOptimizableDescriptor)?.Optimize();
		}

		/// <summary>
		/// Gets the callback function.
		/// </summary>
		/// <param name="script">The script for which the callback must be generated.</param>
		/// <param name="obj">The object (null for static).</param>
		/// <returns></returns>
		public CallbackFunction GetCallbackFunction(Script script, object obj = null)
		{
			// Argument conversion reads the arguments during the call only; a CallbackArguments parameter gets
			// a copy (CallbackArguments.SkipMethodCall).
			// The overload that runs gets a context of its own if it may keep it (see Execute).
			var bound = new Bound(this, script, obj);
			return new CallbackFunction(bound.Call, this.Name) { UsesArgumentsOnlyDuringCall = true, ReusesContext = true, Method = bound };
		}

		/// <summary>
		/// The overloads with the object and the script of a call.
		/// </summary>
		internal sealed class Bound
		{
			internal readonly OverloadedMethodMemberDescriptor Overloads;
			internal readonly Script Script;
			internal readonly object Object;

			internal Bound(OverloadedMethodMemberDescriptor overloads, Script script, object obj)
			{
				Overloads = overloads;
				Script = script;
				Object = obj;
			}

			internal DynValue Call(ScriptExecutionContext context, CallbackArguments args)
			{
				return Overloads.PerformOverloadedCall(Script, Object, context, args);
			}
		}

		private CallbackFunction m_MethodCallback;

		/// <summary>
		/// A callback for <c>obj:Method()</c> on any object: it takes the object from the first argument instead
		/// of being bound to it, so a call needs no callback of its own. Only for the VM, which calls it at
		/// once with the object it was looked up on; a script never sees it.
		/// </summary>
		internal CallbackFunction MethodCallback
		{
			get
			{
				return m_MethodCallback ?? NewMethodCallback();
			}
		}

		private CallbackFunction m_CallbackForScripts;

		/// <summary>
		/// What debug.getinfo gives a script for <see cref="MethodCallback"/>, which the VM calls with an object of the
		/// class: a script calls it with anything.
		/// </summary>
		internal CallbackFunction CallbackForScripts
		{
			get
			{
				return m_CallbackForScripts ?? (m_CallbackForScripts = new CallbackFunction((context, args) =>
				{
					UserData self = args.UserDataAt(0);
					var descriptor = self?.Descriptor as DispatchingUserDataDescriptor;

					if (descriptor == null || descriptor.FindMethodForCall(Name) != MethodCallback)
						throw new ScriptRuntimeException("calling '" + Name + "' on bad self");

					return PerformOverloadedCall(context.GetScript(), self.Object, context, new CallbackArguments(args.GetArray(1), false));
				}, Name) { UsesArgumentsOnlyDuringCall = true, ReusesContext = true });
			}
		}

		private CallbackFunction NewMethodCallback()
		{
			var callback = new CallbackFunction(
				(context, args) => PerformOverloadedCall(context.GetScript(), args.UserDataAt(0).Object, context, args), this.Name)
				{ UsesArgumentsOnlyDuringCall = true, ReusesContext = true, ServesEveryObject = true, Method = new Bound(this, null, null) };

			Volatile.Write(ref m_MethodCallback, callback);
			return callback;
		}

		/// <summary>
		/// Gets a value indicating whether there is at least one static method in the resolution list
		/// </summary>
		/// <exception cref="System.NotImplementedException"></exception>
		public bool IsStatic
		{
			get { return m_Overloads.Exists(o => o.IsStatic); }
		}

		/// <summary>
		/// Gets the types of access supported by this member
		/// </summary>
		public MemberDescriptorAccess MemberAccess
		{
			get { return MemberDescriptorAccess.CanExecute | MemberDescriptorAccess.CanRead; }
		}

		/// <summary>
		/// Gets the value of this member as a <see cref="DynValue" /> to be exposed to scripts.
		/// </summary>
		/// <param name="script">The script.</param>
		/// <param name="obj">The object owning this member, or null if static.</param>
		/// <returns>
		/// The value of this member as a <see cref="DynValue" />.
		/// </returns>
		public DynValue GetValue(Script script, object obj)
		{
			return DynValue.NewCallback(this.GetCallbackFunction(script, obj));
		}

		/// <summary>
		/// Sets the value of this member from a <see cref="DynValue" />.
		/// </summary>
		/// <param name="script">The script.</param>
		/// <param name="obj">The object owning this member, or null if static.</param>
		/// <param name="value">The value to be set.</param>
		/// <exception cref="System.NotImplementedException"></exception>
		public void SetValue(Script script, object obj, DynValue value)
		{
			this.CheckAccess(MemberDescriptorAccess.CanWrite, obj);
		}

		/// <summary>
		/// Prepares the descriptor for hard-wiring.
		/// The descriptor fills the passed table with all the needed data for hardwire generators to generate the appropriate code.
		/// </summary>
		/// <param name="t">The table to be filled</param>
		public void PrepareForWiring(Table t)
		{
			t.Set("class", DynValue.NewString(this.GetType().FullName));
			t.Set("name", DynValue.NewString(this.Name));
			t.Set("decltype", DynValue.NewString(this.DeclaringType.FullName));
			DynValue mst = DynValue.NewPrimeTable();
			t.Set("overloads", mst);

			int i = 0;

			foreach (var m in this.m_Overloads)
			{
				IWireableDescriptor sd = m as IWireableDescriptor;

				if (sd != null)
				{
					DynValue mt = DynValue.NewPrimeTable();
					mst.Table.Set(++i, mt);
					sd.PrepareForWiring(mt.Table);
				}
				else
				{
					mst.Table.Set(++i, DynValue.NewString(string.Format("unsupported - {0} is not serializable", m.GetType().FullName)));
				}
			}
		}
	}
}
