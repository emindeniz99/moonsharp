using System;
using System.Collections.Generic;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading;
using MoonSharp.Interpreter.Compatibility;
using MoonSharp.Interpreter.Diagnostics;
using MoonSharp.Interpreter.Interop.BasicDescriptors;
using MoonSharp.Interpreter.Interop.Converters;

namespace MoonSharp.Interpreter.Interop
{
	/// <summary>
	/// Class providing easier marshalling of CLR functions
	/// </summary>
	public class MethodMemberDescriptor : FunctionMemberDescriptorBase, IOptimizableDescriptor, IWireableDescriptor
	{
		/// <summary>
		/// Gets the method information (can be a MethodInfo or ConstructorInfo)
		/// </summary>
		public MethodBase MethodInfo { get; private set; }
		/// <summary>
		/// Gets the access mode used for interop
		/// </summary>
		public InteropAccessMode AccessMode { get; private set; }
		/// <summary>
		/// Gets a value indicating whether the described method is a constructor
		/// </summary>
		public bool IsConstructor { get; private set; }


		// The whole call, with the arguments from the VM; the two below take converted arguments.
		private Func<Script, object, ScriptExecutionContext, CallbackArguments, int, DynValue> m_OptimizedCall = null;
		private Func<object, object[], object> m_OptimizedFunc = null;
		private int m_Calls; // before it is compiled (CompiledAccess.IsDue)
		private Action<object, object[]> m_OptimizedAction = null;
		private bool m_IsAction = false;
		private readonly bool m_OwnsArguments;
		// Get, Set or Address, which every array type has.
		private readonly bool m_IsArrayElementAccess;

		/// <summary>
		/// Initializes a new instance of the <see cref="MethodMemberDescriptor"/> class.
		/// </summary>
		/// <param name="methodBase">The MethodBase (MethodInfo or ConstructorInfo) got through reflection.</param>
		/// <param name="accessMode">The interop access mode.</param>
		/// <exception cref="System.ArgumentException">Invalid accessMode</exception>
		public MethodMemberDescriptor(MethodBase methodBase, InteropAccessMode accessMode = InteropAccessMode.Default)
			: this(methodBase, accessMode, CompatibleParameters(methodBase, true))
		{
		}

		// The parameters are those of a method that CompatibleParameters has checked.
		private MethodMemberDescriptor(MethodBase methodBase, InteropAccessMode accessMode, ParameterInfo[] reflectionParams)
		{
			IsConstructor = (methodBase is ConstructorInfo);
			this.MethodInfo = methodBase;

			bool isStatic = methodBase.IsStatic || IsConstructor;

			// Each question to reflection for a type is a search on some runtimes.
			Type returnType = IsConstructor ? methodBase.DeclaringType : ((MethodInfo)methodBase).ReturnType;
			m_IsAction = !IsConstructor && returnType == typeof(void);

			m_IsArrayElementAccess = !IsConstructor && methodBase.DeclaringType != null && methodBase.DeclaringType.IsArray;

			ParameterDescriptor[] parameters;
			
			if (IsConstructor && this.MethodInfo.DeclaringType.IsArray)
			{
				int rank = this.MethodInfo.DeclaringType.GetArrayRank();

				parameters = new ParameterDescriptor[rank];

				for (int i = 0; i < rank; i++)
					parameters[i] = new ParameterDescriptor("idx" + i.ToString(), typeof(int));
			}
			else
			{
				parameters = Array.ConvertAll(reflectionParams, pi => new ParameterDescriptor(pi));
			}
		
			
			bool isExtensionMethod = (methodBase.IsStatic && parameters.Length > 0 && methodBase.IsDefined(typeof(ExtensionAttribute), false));

			base.Initialize(methodBase.Name, isStatic, parameters, isExtensionMethod);
			// A subclass may override Execute and keep the context.
			ExecuteKeepsNoContext = m_OwnsArguments = GetType() == typeof(MethodMemberDescriptor);

			// adjust access mode
			if (CompiledAccess.IsOff)
				accessMode = InteropAccessMode.Reflection;

			if (accessMode == InteropAccessMode.Default)
				accessMode = UserData.DefaultAccessMode;

			if (accessMode == InteropAccessMode.HideMembers)
				throw new ArgumentException("Invalid accessMode");

			// A compiled call takes no ref parameter and no __arglist (Mono fails for string's), and cannot return a ref
			// (an array's Address) or a new ref struct.
			if (accessMode != InteropAccessMode.Reflection && (Array.Exists(parameters, p => p.Type.IsByRef) || (methodBase.CallingConvention & CallingConventions.VarArgs) == CallingConventions.VarArgs || !CanBeObject(returnType)))
				accessMode = InteropAccessMode.Reflection;

			this.AccessMode = accessMode;

			// A method that returns a task or another type with the awaiter pattern: the script waits for it. Decided
			// here, once, from the declared type; Execute finds the call where it looks for a compiled one, so a
			// method that does not wait pays nothing.
			m_Await = IsConstructor ? null : AwaitPattern.For(returnType);

			if (m_Await != null)
			{
				this.AccessMode = InteropAccessMode.Reflection;
				m_OptimizedCall = WaitingCall;
			}			else if (!IsConstructor && AwaitPattern.LooksStripped(returnType))
			{
				this.AccessMode = InteropAccessMode.Reflection;
				m_OptimizedCall = StrippedCall;
			}

			if (AccessMode == InteropAccessMode.Preoptimized)
				((IOptimizableDescriptor)this).Optimize();
		}

		/// <summary>
		/// Tries to create a new MethodMemberDescriptor, returning 
		/// <c>null</c> in case the method is not
		/// visible to script code.
		/// </summary>
		/// <param name="methodBase">The MethodBase.</param>
		/// <param name="accessMode">The <see cref="InteropAccessMode" /></param>
		/// <param name="forceVisibility">if set to <c>true</c> forces visibility.</param>
		/// <returns>
		/// A new MethodMemberDescriptor or null.
		/// </returns>
		public static MethodMemberDescriptor TryCreateIfVisible(MethodBase methodBase, InteropAccessMode accessMode, bool forceVisibility = false)
		{
			ParameterInfo[] parameters = CompatibleParameters(methodBase, false);

			if (parameters == null)
				return null;

			if (forceVisibility || (methodBase.GetVisibilityFromAttributes() ?? methodBase.IsPublic))
				return new MethodMemberDescriptor(methodBase, accessMode, parameters);

			return null;
		}

		/// <summary>
		/// Checks if the method is compatible with a standard descriptor
		/// </summary>
		/// <param name="methodBase">The MethodBase.</param>
		/// <param name="throwException">if set to <c>true</c> an exception with the proper error message is thrown if not compatible.</param>
		/// <returns></returns>
		/// <exception cref="System.ArgumentException">
		/// Thrown if throwException is <c>true</c> and one of this applies:
		/// The method contains unresolved generic parameters, or has an unresolved generic return type
		/// or
		/// The method contains pointer parameters, or has a pointer return type
		/// </exception>
		public static bool CheckMethodIsCompatible(MethodBase methodBase, bool throwException)
		{
			return CompatibleParameters(methodBase, throwException) != null;
		}

		// The parameters of a method for CheckMethodIsCompatible, or null when it is not compatible.
		private static ParameterInfo[] CompatibleParameters(MethodBase methodBase, bool throwException)
		{
			if (methodBase.ContainsGenericParameters)
			{
				if (throwException) throw new ArgumentException("Method cannot contain unresolved generic parameters");
				return null;
			}

			ParameterInfo[] parameters = methodBase.GetParameters();

			if (Array.Exists(parameters, p => p.ParameterType.IsPointer))
			{
				if (throwException) throw new ArgumentException("Method cannot contain pointer parameters");
				return null;
			}

			MethodInfo mi = methodBase as MethodInfo;

			if (mi != null)
			{
				Type returnType = mi.ReturnType;

				if (returnType.IsPointer)
				{
					if (throwException) throw new ArgumentException("Method cannot have a pointer return type");
					return null;
				}

				if (Framework.Do.IsGenericTypeDefinition(returnType))
				{
					if (throwException) throw new ArgumentException("Method cannot have an unresolved generic return type");
					return null;
				}
			}

			return parameters;
		}

		/// <summary>
		/// The internal callback which actually executes the method
		/// </summary>
		/// <param name="script">The script.</param>
		/// <param name="obj">The object.</param>
		/// <param name="context">The context.</param>
		/// <param name="args">The arguments.</param>
		/// <returns></returns>
		public override DynValue Execute(Script script, object obj, ScriptExecutionContext context, CallbackArguments args)
		{
			this.CheckAccess(MemberDescriptorAccess.CanExecute, obj);

			if (AccessMode == InteropAccessMode.LazyOptimized &&
				m_OptimizedCall == null && m_OptimizedFunc == null && m_OptimizedAction == null && CompiledAccess.IsDue(ref m_Calls))
				((IOptimizableDescriptor)this).Optimize();

			if (m_OptimizedCall != null)
				return m_OptimizedCall(script, obj, context, args, args.IsMethodCall ? 1 : 0);

			List<int> outParams = null;
			object[] pars = base.BuildArgumentList(script, obj, context, args, out outParams);
			object retv = null;

			if (m_OptimizedFunc != null)
			{
				retv = m_OptimizedFunc(obj, pars);
			}
			else if (m_OptimizedAction != null)
			{
				m_OptimizedAction(obj, pars);
				retv = DynValue.Void;
			}
			else if (m_IsArrayElementAccess)
			{
				retv = AccessArrayElement((Array)obj, pars);
			}
			else if (m_IsAction)
			{
				MethodInfo.InvokeUnwrapped(obj, pars);
				retv = DynValue.Void;
			}
			else
			{
				retv = MethodInfo.InvokeUnwrapped(obj, pars);
			}

			// Reflection and the compiled adapter read the values out of the array. A subclass may have
			// built one of its own; an out parameter is still to be read from it.
			if (outParams == null && m_OwnsArguments)
				ReleaseArguments(pars);

			return outParams == null
				? CompiledAccess.Return(context, script, retv)
				: BuildReturnValue(script, outParams, pars, retv);
		}

		private readonly AwaitPattern m_Await;

		/// <summary>
		/// The call of a method whose result a script waits for. Values of out and ref parameters are not returned.
		/// </summary>
		private DynValue WaitingCall(Script script, object obj, ScriptExecutionContext context, CallbackArguments args, int first)
		{
			List<int> outParams;
			object[] pars = base.BuildArgumentList(script, obj, context, args, out outParams);
			object awaitable = MethodInfo.InvokeUnwrapped(obj, pars);

			if (outParams == null && m_OwnsArguments)
				ReleaseArguments(pars);

			return m_Await.Return(context, script, awaitable);
		}

		/// <summary>
		/// The call of a method whose result has the name of something to wait for and no GetAwaiter: a player
		/// whose code was stripped. Who meets this on a phone has only the text of the error.
		/// </summary>
		private DynValue StrippedCall(Script script, object obj, ScriptExecutionContext context, CallbackArguments args, int first)
		{
			List<int> outParams;
			object[] pars = base.BuildArgumentList(script, obj, context, args, out outParams);
			object result = MethodInfo.InvokeUnwrapped(obj, pars);

			if (outParams == null && m_OwnsArguments)
				ReleaseArguments(pars);

			// A registered type of such a name is a value like any other.
			if (result != null && UserData.GetDescriptorForObject(result) == null)
				throw ScriptRuntimeException.AwaiterStripped(MethodInfo.DeclaringType.Name + "." + Name, ((MethodInfo)MethodInfo).ReturnType);

			return CompiledAccess.Return(context, script, result);
		}

		/// <summary>
		/// What Get, Set and Address do. IL2CPP must not call them by reflection: it reads bounds that an array of
		/// one dimension does not have, which ends the process, and it does not check the indices.
		/// </summary>
		private object AccessArrayElement(Array array, object[] pars)
		{
			int[] indices = new int[array.Rank];

			for (int i = 0; i < indices.Length; i++)
				indices[i] = (int)pars[i];

			if (!m_IsAction)
				return array.GetValue(indices);

			array.SetValue(pars[indices.Length], indices);
			return DynValue.Void;
		}

		/// <summary>
		/// Called by standard descriptors when background optimization or preoptimization needs to be performed.
		/// </summary>
		/// <exception cref="InternalErrorException">Out/Ref params cannot be precompiled.</exception>
		void IOptimizableDescriptor.Optimize()
		{
#if !ENABLE_IL2CPP // CompiledAccess.IsOff
			ParameterDescriptor[] parameters = Parameters;

			if (AccessMode == InteropAccessMode.Reflection)
				return;

			MethodInfo methodInfo = this.MethodInfo as MethodInfo;

			if (CanCompileCall(methodInfo))
			{
				using (PerformanceStatistics.StartGlobalStopwatch(PerformanceCounter.AdaptersCompilation))
					Interlocked.Exchange(ref m_OptimizedCall, CompileCall());

				return;
			}

			if (methodInfo == null)
				return;

			using (PerformanceStatistics.StartGlobalStopwatch(PerformanceCounter.AdaptersCompilation))
			{
				var ep = Expression.Parameter(typeof(object[]), "pars");
				var objinst = Expression.Parameter(typeof(object), "instance");
				var inst = CompiledAccess.Instance(objinst, MethodInfo.DeclaringType);

				Expression[] args = new Expression[parameters.Length];

				for (int i = 0; i < parameters.Length; i++)
				{
					if (parameters[i].OriginalType.IsByRef)
					{
						throw new InternalErrorException("Out/Ref params cannot be precompiled.");
					}
					else
					{
						args[i] = Unwrap(Expression.ArrayIndex(ep, Expression.Constant(i)), parameters[i]);
					}
				}

				Expression fn;

				if (IsStatic)
				{
					fn = Expression.Call(methodInfo, args);
				}
				else
				{
					fn = Expression.Call(inst, methodInfo, args);
				}


				if (this.m_IsAction)
				{
					var lambda = Expression.Lambda<Action<object, object[]>>(fn, objinst, ep);
					Interlocked.Exchange(ref m_OptimizedAction, lambda.Compile());
				}
				else
				{
					var fnc = Expression.Convert(fn, typeof(object));
					var lambda = Expression.Lambda<Func<object, object[], object>>(fnc, objinst, ep);
					Interlocked.Exchange(ref m_OptimizedFunc, lambda.Compile());
				}
			}
#endif
		}

#if !ENABLE_IL2CPP
		// The argument as its type, from the object the conversions give.
		private static Expression Unwrap(Expression x, ParameterDescriptor parameter)
		{
			Type type = parameter.OriginalType;
			Expression value = Expression.Convert(x, type);

			// Reflection gives null as the default value of 'S s = default(S)' for a struct S.
			return parameter.HasDefaultValue && parameter.DefaultValue == null && Framework.Do.IsValueType(type) && Nullable.GetUnderlyingType(type) == null
				? Expression.Condition(Expression.Equal(x, Expression.Constant(null)), Expression.Default(type), value)
				: value;
		}

		private bool CanCompileCall(MethodInfo methodInfo)
		{
			Type declaring = MethodInfo.DeclaringType;

			return m_OwnsArguments && ExtensionMethodType == null && VarArgsArrayType == null
				&& declaring != null && !declaring.IsArray && (methodInfo != null || !declaring.IsAbstract)
				&& (methodInfo == null || !IsByRefLike(methodInfo.ReturnType))
				&& !Array.Exists(Parameters, p => p.Type == typeof(Script) || p.Type == typeof(ScriptExecutionContext) || p.Type == typeof(CallbackArguments) || IsByRefLike(p.Type));
		}

		/// <summary>
		/// Compiles BuildArgumentList, the call and the conversion of the result into one function: a number or bool
		/// needs no box on the way.
		/// </summary>
		private Func<Script, object, ScriptExecutionContext, CallbackArguments, int, DynValue> CompileCall()
		{
			ParameterDescriptor[] parameters = Parameters;
			var script = Expression.Parameter(typeof(Script), "script");
			var obj = Expression.Parameter(typeof(object), "obj");
			var context = Expression.Parameter(typeof(ScriptExecutionContext), "context");
			var args = Expression.Parameter(typeof(CallbackArguments), "args");
			var first = Expression.Parameter(typeof(int), "first");
			var locals = new ParameterExpression[parameters.Length];
			var body = new List<Expression>();
			MethodInfo valueAt = typeof(CallbackArguments).GetMethod("ValueAt", BindingFlags.Instance | BindingFlags.NonPublic);

			for (int i = 0; i < parameters.Length; i++)
			{
				ParameterDescriptor p = parameters[i];
				var index = Expression.Add(first, Expression.Constant(i));
				var local = locals[i] = Expression.Variable(p.OriginalType);
				var general = Expression.Call(typeof(CompiledAccess), "Argument", null, args, index, Expression.Constant(p));
				var boxed = Expression.Variable(typeof(object));
				Expression convert = Expression.Block(new[] { boxed }, Expression.Assign(boxed, general), Expression.Assign(local, Unwrap(boxed, p)));

				body.Add(CompiledAccess.IsUnboxed(p.OriginalType)
					? Expression.IfThen(Expression.Not(CompiledAccess.CallTryGet(Expression.Call(args, valueAt, index), local)), convert)
					: convert);
			}

			Expression call = IsConstructor ? (Expression)Expression.New((ConstructorInfo)MethodInfo, locals)
				: Expression.Call(IsStatic ? null : CompiledAccess.Instance(obj, MethodInfo.DeclaringType), (MethodInfo)MethodInfo, locals);

			if (m_IsAction)
			{
				body.Add(call);
				body.Add(Expression.Constant(DynValue.Void));
			}
			else if (CompiledAccess.IsUnboxed(call.Type))
				body.Add(Expression.Call(typeof(CompiledAccess), "Return", null, context, CompiledAccess.CallValue(script, call)));
			else
				body.Add(Expression.Call(typeof(CompiledAccess), "Return", null, context, script, Expression.Convert(call, typeof(object))));

			return Expression.Lambda<Func<Script, object, ScriptExecutionContext, CallbackArguments, int, DynValue>>(
				Expression.Block(locals, body), script, obj, context, args, first).Compile();
		}
#endif

		/// <summary>
		/// Prepares the descriptor for hard-wiring.
		/// The descriptor fills the passed table with all the needed data for hardwire generators to generate the appropriate code.
		/// </summary>
		/// <param name="t">The table to be filled</param>
		public void PrepareForWiring(Table t)
		{
			t.Set("class", DynValue.NewString(this.GetType().FullName));
			t.Set("name", DynValue.NewString(this.Name));
			t.Set("ctor", DynValue.NewBoolean(this.IsConstructor));
			t.Set("special", DynValue.NewBoolean(this.MethodInfo.IsSpecialName));
			t.Set("visibility", DynValue.NewString(this.MethodInfo.GetClrVisibility()));

			if (this.IsConstructor)
				t.Set("ret", DynValue.NewString(((ConstructorInfo)this.MethodInfo).DeclaringType.FullName));
			else
				t.Set("ret", DynValue.NewString(((MethodInfo)this.MethodInfo).ReturnType.FullName));

			// The generated call hands its result to ScriptAwaitable.Return.
			if (m_Await != null)
				t.Set("awaits", DynValue.True);

			if (this.MethodInfo.DeclaringType.IsArray)
			{
				t.Set("arraytype", DynValue.NewString(this.MethodInfo.DeclaringType.GetElementType().FullName));
			}

			// Generated code calls an override through the type that first declared the method: C# does not consider
			// an override when another method of its class fits the arguments (F(long) next to an override of F(int)).
			Type first = this.IsConstructor ? null : ((MethodInfo)this.MethodInfo).GetBaseDefinition().DeclaringType;
			t.Set("decltype", DynValue.NewString((first != null && first.IsVisible ? first : this.MethodInfo.DeclaringType).FullName));
			t.Set("static", DynValue.NewBoolean(this.IsStatic));
			t.Set("extension", DynValue.NewBoolean(this.ExtensionMethodType != null));

			// Generated code calls it on a copy: the generator warns once for each struct.
			if (!this.IsConstructor && !this.IsStatic && this.ExtensionMethodType == null && first == this.MethodInfo.DeclaringType && CanChangeStruct(this.MethodInfo))
				t.Set("changes", DynValue.NewBoolean(true));

			var pars = DynValue.NewPrimeTable();

			t.Set("params", pars);

			int i = 0; 

			foreach (var p in Parameters)
			{
				DynValue pt = DynValue.NewPrimeTable();
				pt.Table.Set("in", DynValue.NewBoolean(IsInParameter(this.MethodInfo.GetParameters()[i])));
				pars.Table.Set(++i, pt);
				p.PrepareForWiring(pt.Table);
			}

			// Arguments and results pass as objects, which a Span cannot be.
			if (Array.Exists(this.MethodInfo.GetParameters(), p => IsByRefLike(p.ParameterType)) || (!this.IsConstructor && IsByRefLike(((MethodInfo)this.MethodInfo).ReturnType)))
				t.Set("error", DynValue.NewString("a ref struct cannot pass between a script and C#"));
			else if (IsInitOnly(this.MethodInfo as MethodInfo))
				t.Set("error", DynValue.NewString("C# sets an init-only property in an initializer only"));
		}

		/// <summary>
		/// Whether a compiled call can return a value of the type as an object: not a reference, a pointer or a ref struct.
		/// </summary>
		internal static bool CanBeObject(Type type)
		{
			return !type.IsByRef && !type.IsPointer && !(Framework.Do.IsValueType(type) && !type.IsPrimitive && IsByRefLike(type));
		}

		internal static bool IsInitOnly(MethodInfo setter)
		{
			try
			{
				return setter != null && Array.Exists(setter.ReturnParameter.GetRequiredCustomModifiers(), m => m.FullName == "System.Runtime.CompilerServices.IsExternalInit");
			}
			catch (NotSupportedException)
			{
				// IL2CPP cannot read them, for any property. A dump made in a player lists init-only properties as writable.
				return false;
			}
		}

		private static bool IsInParameter(ParameterInfo p)
		{
			return IsReadOnly(p.GetCustomAttributesData());
		}

		private static bool CanChangeStruct(MethodBase method)
		{
			return Framework.Do.IsValueType(method.DeclaringType) && !method.Name.StartsWith("get_", StringComparison.Ordinal)
				&& !IsReadOnly(method.GetCustomAttributesData()) && !IsReadOnly(method.DeclaringType.GetCustomAttributesData());
		}

		private static bool IsReadOnly(IList<CustomAttributeData> attributes)
		{
			return HasAttribute(attributes, "System.Runtime.CompilerServices.IsReadOnlyAttribute");
		}

		private static bool IsByRefLike(Type type)
		{
			return Framework.Do.IsValueType(type) && HasAttribute(type.GetCustomAttributesData(), "System.Runtime.CompilerServices.IsByRefLikeAttribute");
		}

		private static bool HasAttribute(IList<CustomAttributeData> attributes, string name)
		{
			foreach (CustomAttributeData attribute in attributes)
				if (attribute.AttributeType.FullName == name)
					return true;

			return false;
		}
	}
}
