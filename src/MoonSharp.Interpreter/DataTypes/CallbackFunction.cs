using System;
using System.Collections.Generic;
using MoonSharp.Interpreter.Interop;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading;

namespace MoonSharp.Interpreter
{
	/// <summary>
	/// This class wraps a CLR function
	/// </summary>
	public sealed class CallbackFunction : RefIdObject
	{
		internal override int CountedBy { get; set; }

		private static InteropAccessMode m_DefaultAccessMode = InteropAccessMode.LazyOptimized;

		// One descriptor per method and access mode, so converting the same delegate again reuses its
		// parameter analysis and compiled adapter. Weak keys: a cached method does not keep its
		// assembly loaded.
		private static readonly ConditionalWeakTable<MethodInfo, MethodMemberDescriptor[]> s_DescriptorsByMethod =
			new ConditionalWeakTable<MethodInfo, MethodMemberDescriptor[]>();
		private static readonly ConditionalWeakTable<MethodInfo, MethodMemberDescriptor[]>.CreateValueCallback s_NewDescriptorSlots =
			mi => new MethodMemberDescriptor[(int)InteropAccessMode.Default + 1];

		// NativeAOT returns a new MethodInfo on every read of Delegate.Method, so a key kept by reference is
		// never found again. There the descriptors are kept by equality instead (null elsewhere). Strong keys
		// leak nothing there: such a runtime cannot load or emit code, so its methods are never unloaded.
		private static readonly Dictionary<MethodInfo, MethodMemberDescriptor[]> s_DescriptorsByEqualMethod =
			ReferenceEquals(TryGetMethod(s_NewDescriptorSlots), TryGetMethod(s_NewDescriptorSlots)) ? null : new Dictionary<MethodInfo, MethodMemberDescriptor[]>();

		/// <summary>
		/// Gets the name of the function
		/// </summary>
		public string Name { get; private set; }

		/// <summary>
		/// Gets the call back.
		/// </summary>
		/// <value>
		/// The call back.
		/// </value>
		public Func<ScriptExecutionContext, CallbackArguments, DynValue> ClrCallback
		{
			get { return m_ClrCallback ?? (m_ClrCallback = CoreLib.StringLib.LuaPatterns.CallbackOf(m_AdditionalData)); }
		}

		// Null for an iterator of gmatch until somebody asks: a loop in register code goes to its state directly.
		private Func<ScriptExecutionContext, CallbackArguments, DynValue> m_ClrCallback;
		private object m_AdditionalData;

		/// <summary>
		/// An iterator of gmatch, whose state is its <see cref="AdditionalData"/>.
		/// </summary>
		internal CallbackFunction(object iteratorState, string name)
		{
			m_AdditionalData = iteratorState;
			Name = name;
			ReusesContext = true;
		}

		/// <summary>
		/// Initializes a new instance of the <see cref="CallbackFunction" /> class.
		/// </summary>
		/// <param name="callBack">The callback function to be called.</param>
		/// <param name="name">The callback name, used in stacktraces, debugger, etc..</param>
		public CallbackFunction(Func<ScriptExecutionContext, CallbackArguments, DynValue> callBack, string name = null)
		{
			m_ClrCallback = callBack;
			Name = name;
		}

		/// <summary>
		/// Invokes the callback function
		/// </summary>
		/// <param name="executionContext">The execution context.</param>
		/// <param name="args">The arguments.</param>
		/// <param name="isMethodCall">if set to <c>true</c> this is a method call.</param>
		/// <returns></returns>
		public DynValue Invoke(ScriptExecutionContext executionContext, IList<DynValue> args, bool isMethodCall = false)
		{
			try
			{
				DynValue ret = InvokeFromProcessor(executionContext, args, isMethodCall);
				return executionContext != null ? executionContext.Resolve(ret) : ret;
			}
			catch (ScriptRuntimeException ex) when (ex.NameTheFunction(Name))
			{
				throw; // not reached: the filter only looks
			}
		}

		/// <summary>
		/// <see cref="Invoke"/> for the processor, which takes a result left in the context
		/// (<see cref="ScriptExecutionContext.Return(double)"/>) itself.
		/// </summary>
		internal DynValue InvokeFromProcessor(ScriptExecutionContext executionContext, IList<DynValue> args, bool isMethodCall)
		{
			bool colonCall = isMethodCall;

			if (isMethodCall)
			{
				var colon = executionContext.GetScript().Options.ColonOperatorClrCallbackBehaviour;

				if (colon == ColonOperatorBehaviour.TreatAsColon)
					isMethodCall = false;
				else if (colon == ColonOperatorBehaviour.TreatAsDotOnUserData)
					isMethodCall = (args.Count > 0 && args[0].Type == DataType.UserData);
			}

			// A callback that returns null means "no value"; the VM would dereference it.
			var arguments = new CallbackArguments(args, isMethodCall) { ColonCall = colonCall };

			if (executionContext != null && executionContext.Lua55)
				arguments.Lua55 = true;

			return ClrCallback(executionContext, arguments) ?? DynValue.Nil;
		}

		/// <summary>
		/// Whether the callback uses its <see cref="CallbackArguments"/> only until it returns. The standard
		/// library, userdata methods and delegates converted by MoonSharp do; set it for a host callback that
		/// does too. A Lua call to such a function then reads the arguments in place on the value stack
		/// through an argument object the processor reuses, instead of copying them into a new array and a new
		/// argument object: the call allocates nothing for its arguments. The callback must not keep the
		/// argument object or read it after it returns (copy what it needs, for example with
		/// <see cref="CallbackArguments.GetArray"/>). Default false: the callback gets arguments of its own,
		/// which it may keep.
		/// </summary>
		public bool UsesArgumentsOnlyDuringCall
		{
			get { return ReadsArgumentsInPlace; }
			set { ReadsArgumentsInPlace = value; }
		}

		internal bool ReadsArgumentsInPlace;

		/// <summary>
		/// Whether a Lua call of this function may get the <see cref="ScriptExecutionContext"/> the processor
		/// lends to every C# call at the same call depth, instead of a new one. Only for MoonSharp's own
		/// functions, which never let host code keep their context: the standard library, internal callbacks,
		/// and userdata and delegate descriptors whose CLR member takes no ScriptExecutionContext or
		/// CallbackArguments. A host callback gets a context of its own on every call, which it may keep
		/// (a coroutine or a timer reading it later sees that call's CallingLocation and AdditionalData).
		/// </summary>
		internal bool ReusesContext;

		/// <summary>
		/// Whether this is the callback of <c>obj:Method()</c> for every object
		/// (<see cref="OverloadedMethodMemberDescriptor.MethodCallback"/>). A context that host code may keep then
		/// gets a callback of its own, so its AdditionalData does not reach calls on other objects.
		/// </summary>
		internal bool ServesEveryObject;

		/// <summary>
		/// What a function calls that is a method of a C# object, so that the VM can call it without this function. For the
		/// object in the first argument when the function <see cref="ServesEveryObject"/>.
		/// </summary>
		internal Interop.OverloadedMethodMemberDescriptor.Bound Method;

		private CallbackFunction m_ForScripts;

		/// <summary>
		/// This function, or for a <see cref="Method"/> that <see cref="ServesEveryObject"/> one that a script may have
		/// (debug.getinfo): the VM calls the first with an object of its class, a script calls it with anything.
		/// </summary>
		internal CallbackFunction ForScripts
		{
			get
			{
				if (!ServesEveryObject || Method == null)
					return this;

				return m_ForScripts ?? (m_ForScripts = new CallbackFunction((context, args) =>
				{
					UserData self = args.UserDataAt(0);
					var descriptor = self?.Descriptor as Interop.BasicDescriptors.DispatchingUserDataDescriptor;

					if (descriptor == null || descriptor.FindMethodForCall(Name) != this)
						throw new ScriptRuntimeException("calling '" + Name + "' on bad self");

					return Method.Overloads.PerformOverloadedCall(context.GetScript(), self.Object, context, new CallbackArguments(args.GetArray(1), false));
				}, Name) { UsesArgumentsOnlyDuringCall = true, ReusesContext = true });
			}
		}

		/// <summary>
		/// A MoonSharp-internal callback as a DynValue, with <see cref="ReusesContext"/> set: the callback must
		/// not keep its context or hand it to host code (except through <see cref="ScriptExecutionContext.Call"/>,
		/// which gives the callee a context of its own).
		/// </summary>
		internal static DynValue NewInternal(Func<ScriptExecutionContext, CallbackArguments, DynValue> callBack, string name = null)
		{
			DynValue v = DynValue.NewCallback(callBack, name);
			v.Callback.ReusesContext = true;
			return v;
		}

		/// <summary>
		/// The builtin fast-call id of a library function (Processor_Builtins.cs), or 0.
		/// </summary>
		internal short BuiltinId;

		/// <summary>
		/// For <see cref="Diagnostics.ScriptProfiler"/>: how many calls it does not time after the last one it timed, and
		/// how many of them are still to come. Small, because a script can make one such object per call of a method.
		/// </summary>
		internal sbyte ProfilerCalls, ProfilerSkip;

		/// <summary>
		/// Whether this library function only gives strings that it got or found in a table, so that the memory limit
		/// need not count them.
		/// </summary>
		internal bool MovesValues;

		/// <summary>
		/// <see cref="Invoke"/> with the arguments read in place from the value stack, through
		/// <paramref name="args"/>: the top <paramref name="count"/> values from <paramref name="first"/>.
		/// </summary>
		internal DynValue InvokeOnStack(ScriptExecutionContext executionContext, CallbackArguments.StackArguments args,
			Execution.VM.ValueStack stack, int first, int count, bool isMethodCall)
		{
			SetArguments(executionContext, args, stack, first, count, isMethodCall);
			return (m_ClrCallback ?? ClrCallback)(executionContext, args) ?? DynValue.Nil;
		}

		/// <summary>
		/// Gives <paramref name="args"/> the values of a call, for <see cref="InvokeOnStack"/>.
		/// </summary>
		internal void SetArguments(ScriptExecutionContext executionContext, CallbackArguments.StackArguments args,
			Execution.VM.ValueStack stack, int first, int count, bool isMethodCall)
		{
			args.ColonCall = isMethodCall;

			if (isMethodCall)
			{
				var colon = executionContext.GetScript().Options.ColonOperatorClrCallbackBehaviour;

				if (colon == ColonOperatorBehaviour.TreatAsColon)
					isMethodCall = false;
				else if (colon == ColonOperatorBehaviour.TreatAsDotOnUserData)
					isMethodCall = (count > 0 && stack.Items[first].Type == DataType.UserData);
			}

			args.Reuse(stack, first, count, isMethodCall);
		}

		/// <summary>
		/// Gets or sets the default access mode used when marshalling delegates
		/// </summary>
		/// <value>
		/// The default access mode. Default, HideMembers and BackgroundOptimized are NOT supported.
		/// </value>
		/// <exception cref="System.ArgumentException">Default, HideMembers and BackgroundOptimized are NOT supported.</exception>
		public static InteropAccessMode DefaultAccessMode
		{
			get { return m_DefaultAccessMode; }
			set
			{
				if (value == InteropAccessMode.Default || value == InteropAccessMode.HideMembers || value == InteropAccessMode.BackgroundOptimized)
					throw new ArgumentException("DefaultAccessMode");

				m_DefaultAccessMode = value;
			}
		}

		/// <summary>
		/// Creates a CallbackFunction from a delegate.
		/// </summary>
		/// <param name="script">The script.</param>
		/// <param name="del">The delegate.</param>
		/// <param name="accessMode">The access mode.</param>
		/// <returns></returns>
		public static CallbackFunction FromDelegate(Script script, Delegate del, InteropAccessMode accessMode = InteropAccessMode.Default)
		{
			if (accessMode == InteropAccessMode.Default)
				accessMode = m_DefaultAccessMode;

			// A delegate compiled at run time (an expression tree, a DynamicMethod) points to a method
			// reflection cannot call as the delegate does: on .NET it has no declaring type, on Mono
			// it is a static method whose first parameter is bound to the delegate's target (the
			// closure); on NativeAOT and IL2CPP the expression is interpreted and reading Method throws,
			// except on NativeAOT of .NET 10, where it is the delegate's own Invoke and Target another delegate.
			// A delegate with several targets (a += b) has only the last one's method. Call such delegates
			// through their own Invoke method instead.
			MethodInfo method = del.GetInvocationList().Length > 1 ? null : TryGetMethod(del);

			if (method == null || method.DeclaringType == null || method.DeclaringType == del.GetType() || (method.IsStatic && del.Target != null))
				return GetMethodDescriptor(del.GetType().GetMethod("Invoke"), accessMode).GetCallbackFunction(script, del);

			MethodMemberDescriptor descr = GetMethodDescriptor(method, accessMode);
			return descr.GetCallbackFunction(script, del.Target);
		}

		private static MethodInfo TryGetMethod(Delegate del)
		{
			try
			{
				return del.Method;
			}
			catch (NotSupportedException)
			{
				return null;
			}
		}

		private static MethodMemberDescriptor GetMethodDescriptor(MethodInfo mi, InteropAccessMode accessMode)
		{
			MethodMemberDescriptor[] slots;

			if (s_DescriptorsByEqualMethod == null)
			{
				slots = s_DescriptorsByMethod.GetValue(mi, s_NewDescriptorSlots);
			}
			else
			{
				lock (s_DescriptorsByEqualMethod)
				{
					if (!s_DescriptorsByEqualMethod.TryGetValue(mi, out slots))
						s_DescriptorsByEqualMethod[mi] = slots = s_NewDescriptorSlots(mi);
				}
			}

			int slot = (int)accessMode;

			if (slot < 0 || slot >= slots.Length)
				return new MethodMemberDescriptor(mi, accessMode);

			// A race only builds a duplicate descriptor; both are equivalent.
			MethodMemberDescriptor descr = slots[slot];

			if (descr == null)
			{
				descr = new MethodMemberDescriptor(mi, accessMode);
				Volatile.Write(ref slots[slot], descr);
			}

			return descr;
		}


		/// <summary>
		/// Creates a CallbackFunction from a MethodInfo relative to a function.
		/// </summary>
		/// <param name="script">The script.</param>
		/// <param name="mi">The MethodInfo object.</param>
		/// <param name="obj">The object to which the function applies, or null for static methods.</param>
		/// <param name="accessMode">The access mode.</param>
		/// <returns></returns>
		/// <exception cref="System.ArgumentException">The method is not static.</exception>
		public static CallbackFunction FromMethodInfo(Script script, System.Reflection.MethodInfo mi, object obj = null, InteropAccessMode accessMode = InteropAccessMode.Default)
		{
			if (accessMode == InteropAccessMode.Default)
				accessMode = m_DefaultAccessMode;

			MethodMemberDescriptor descr = GetMethodDescriptor(mi, accessMode);
			return descr.GetCallbackFunction(script, obj);
		}



		/// <summary>
		/// Gets or sets an object used as additional data to the callback function (available in the execution context).
		/// </summary>
		public object AdditionalData
		{
			get { return m_AdditionalData; }
			set
			{
				if (m_ClrCallback == null)
					m_ClrCallback = ClrCallback; // it is made from the old one

				m_AdditionalData = value;
			}
		}


		/// <summary>
		/// Checks the callback signature of a method is compatible for callbacks
		/// </summary>
		public static bool CheckCallbackSignature(System.Reflection.MethodInfo mi, bool requirePublicVisibility)
		{
			System.Reflection.ParameterInfo[] pi = mi.GetParameters();

			return (pi.Length == 2 && pi[0].ParameterType == typeof(ScriptExecutionContext)
				&& pi[1].ParameterType == typeof(CallbackArguments) && mi.ReturnType == typeof(DynValue) && (requirePublicVisibility || mi.IsPublic));
		}



	}
}
