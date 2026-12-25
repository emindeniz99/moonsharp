using System;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Threading;
using MoonSharp.Interpreter.Compatibility;
using MoonSharp.Interpreter.Diagnostics;
using MoonSharp.Interpreter.Execution.VM;
using MoonSharp.Interpreter.Interop.BasicDescriptors;
using MoonSharp.Interpreter.Interop.Converters;

namespace MoonSharp.Interpreter.Interop
{
	/// <summary>
	/// Class providing easier marshalling of CLR properties
	/// </summary>
	public class PropertyMemberDescriptor : IValueMemberDescriptor, IOptimizableDescriptor,
		IWireableDescriptor
	{
		/// <summary>
		/// Gets the PropertyInfo got by reflection
		/// </summary>
		public PropertyInfo PropertyInfo { get; private set; }
		/// <summary>
		/// Gets the <see cref="InteropAccessMode" />
		/// </summary>
		public InteropAccessMode AccessMode { get; private set; }
		/// <summary>
		/// Gets a value indicating whether the described property is static.
		/// </summary>
		public bool IsStatic { get; private set; }
		/// <summary>
		/// Gets the name of the property
		/// </summary>
		public string Name { get; private set; }
		/// <summary>
		/// Gets a value indicating whether this instance can be read from
		/// </summary>
		/// <value>
		///   <c>true</c> if this instance can be read from; otherwise, <c>false</c>.
		/// </value>
		public bool CanRead { get { return m_Getter != null; } }
		/// <summary>
		/// Gets a value indicating whether this instance can be written to.
		/// </summary>
		/// <value>
		///   <c>true</c> if this instance can be written to; otherwise, <c>false</c>.
		/// </value>
		public bool CanWrite { get { return m_Setter != null; } }


		private MethodInfo m_Getter, m_Setter;
		private readonly bool m_IsSubclass; // which may have a GetValue or SetValue of its own
		private readonly Type m_Type; // of the property: Mono finds PropertyInfo.PropertyType again at every read
		Func<object, object> m_OptimizedGetter = null;
		int m_Reads, m_Writes; // before they are compiled (CompiledAccess.IsDue)
		Func<Script, object, LuaValue> m_UnboxedGetter = null; // instead, for the types of CompiledAccess
		Func<object, LuaValue, bool> m_UnboxedSetter = null; // for these types, before m_OptimizedSetter
		Action<object, object> m_OptimizedSetter = null;
		object[] m_SetterArguments;


		/// <summary>
		/// Tries to create a new StandardUserDataPropertyDescriptor, returning <c>null</c> in case the property is not 
		/// visible to script code.
		/// </summary>
		/// <param name="pi">The PropertyInfo.</param>
		/// <param name="accessMode">The <see cref="InteropAccessMode" /></param>
		/// <returns>A new StandardUserDataPropertyDescriptor or null.</returns>
		public static PropertyMemberDescriptor TryCreateIfVisible(PropertyInfo pi, InteropAccessMode accessMode)
		{
			MethodInfo getter = GetAccessor(pi, false);
			MethodInfo setter = GetAccessor(pi, true);

			bool? pvisible = pi.GetVisibilityFromAttributes();
			bool? gvisible = getter.GetVisibilityFromAttributes();
			bool? svisible = setter.GetVisibilityFromAttributes();

			if (pvisible.HasValue)
			{
				return PropertyMemberDescriptor.TryCreate(pi, accessMode,
					(gvisible ?? pvisible.Value) ? getter : null,
					(svisible ?? pvisible.Value) ? setter : null);
			}
			else 
			{
				return PropertyMemberDescriptor.TryCreate(pi, accessMode,
					(gvisible ?? getter.IsPublic) ? getter : null,
					(svisible ?? setter.IsPublic) ? setter : null);
			}
		}

		private static PropertyMemberDescriptor TryCreate(PropertyInfo pi, InteropAccessMode accessMode, MethodInfo getter, MethodInfo setter)
		{
			if (getter == null && setter == null)
				return null;
			else
				return new PropertyMemberDescriptor(pi, accessMode, getter, setter);
		}


		/// <summary>
		/// Initializes a new instance of the <see cref="PropertyMemberDescriptor"/> class.
		/// NOTE: This constructor gives get/set visibility based exclusively on the CLR visibility of the 
		/// getter and setter methods.
		/// </summary>
		/// <param name="pi">The pi.</param>
		/// <param name="accessMode">The access mode.</param>
		public PropertyMemberDescriptor(PropertyInfo pi, InteropAccessMode accessMode)
			: this(pi, accessMode, GetAccessor(pi, false), GetAccessor(pi, true))
		{
		}

		/// <summary>
		/// The getter or setter of a property, or null. An override may declare only one of them; the other is
		/// the one of the property it overrides, where C# finds it.
		/// </summary>
		private static MethodInfo GetAccessor(PropertyInfo pi, bool setter)
		{
			MethodInfo accessor = setter ? Framework.Do.GetSetMethod(pi) : Framework.Do.GetGetMethod(pi);
			PropertyInfo overridden = accessor != null ? null : pi.GetOverriddenProperty();

			return overridden != null ? GetAccessor(overridden, setter) : accessor;
		}

		/// <summary>
		/// Initializes a new instance of the <see cref="PropertyMemberDescriptor" /> class.
		/// </summary>
		/// <param name="pi">The PropertyInfo.</param>
		/// <param name="accessMode">The <see cref="InteropAccessMode" /></param>
		/// <param name="getter">The getter method. Use null to make the property writeonly.</param>
		/// <param name="setter">The setter method. Use null to make the property readonly.</param>
		public PropertyMemberDescriptor(PropertyInfo pi, InteropAccessMode accessMode, MethodInfo getter, MethodInfo setter)
		{
			if (getter == null && setter == null)
				throw new ArgumentNullException("getter and setter cannot both be null");

			m_IsSubclass = GetType() != typeof(PropertyMemberDescriptor);
			m_Type = pi.PropertyType;

			// An expression tree cannot read a property that returns a reference, a pointer or a ref struct.
			if (CompiledAccess.IsOff || (accessMode != InteropAccessMode.Reflection && !MethodMemberDescriptor.CanBeObject(m_Type)))
				accessMode = InteropAccessMode.Reflection;

			this.PropertyInfo = pi;
			this.AccessMode = accessMode;
			this.Name = pi.Name;

			m_Getter = getter;
			m_Setter = setter;

			this.IsStatic = (m_Getter ?? m_Setter).IsStatic;

			if (AccessMode == InteropAccessMode.Preoptimized)
			{
				this.OptimizeGetter();
				this.OptimizeSetter();

				if (m_Setter != null && CompiledAccess.IsUnboxed(m_Type))
					this.OptimizeUnboxedSetter();
			}
		}


		/// <summary>
		/// Gets the value of the property
		/// </summary>
		/// <param name="script">The script.</param>
		/// <param name="obj">The object.</param>
		/// <returns></returns>
		public DynValue GetValue(Script script, object obj)
		{
			return HasUnboxedGetter() ? CompiledAccess.NewDynValue(ReadUnboxed(script, obj)) : ClrToScriptConversions.ObjectToDynValue(script, Read(obj));
		}

		bool IValueMemberDescriptor.TryGetLuaValue(Script script, object obj, out LuaValue value)
		{
			if (m_IsSubclass)
			{
				value = LuaValue.Nil;
				return false;
			}

			value = HasUnboxedGetter() ? ReadUnboxed(script, obj) : ClrToScriptConversions.ObjectToLuaValue(script, Read(obj));
			return true;
		}

		private bool HasUnboxedGetter()
		{
			if (m_UnboxedGetter == null && m_OptimizedGetter == null && AccessMode == InteropAccessMode.LazyOptimized && CompiledAccess.IsDue(ref m_Reads))
				OptimizeGetter();

			return m_UnboxedGetter != null;
		}

		private LuaValue ReadUnboxed(Script script, object obj)
		{
			this.CheckAccess(MemberDescriptorAccess.CanRead, obj);
			return m_UnboxedGetter(script, obj);
		}

		private object Read(object obj)
		{
			this.CheckAccess(MemberDescriptorAccess.CanRead, obj);

			if (m_Getter == null)
				throw new ScriptRuntimeException("userdata property '{0}.{1}' cannot be read from.", this.PropertyInfo.DeclaringType.Name, this.Name);

			if (AccessMode == InteropAccessMode.LazyOptimized && m_OptimizedGetter == null && CompiledAccess.IsDue(ref m_Reads))
				OptimizeGetter();

			if (m_OptimizedGetter != null)
				return m_OptimizedGetter(obj);
			else
				return m_Getter.InvokeUnwrapped(IsStatic ? null : obj, null); // convoluted workaround for --full-aot Mono execution
		}

		internal void OptimizeGetter()
		{
#if !ENABLE_IL2CPP // CompiledAccess.IsOff
			using (PerformanceStatistics.StartGlobalStopwatch(PerformanceCounter.AdaptersCompilation))
			{
				if (m_Getter != null)
				{
					if (CompiledAccess.IsUnboxed(m_Getter.ReturnType))
					{
						Interlocked.Exchange(ref m_UnboxedGetter, CompiledAccess.CompileGetter(
							obj => Expression.Call(IsStatic ? null : Expression.Convert(obj, m_Getter.DeclaringType), m_Getter)));
					}
					else if (IsStatic)
					{
						var paramExp = Expression.Parameter(typeof(object), "dummy");
						var propAccess = Expression.Call(m_Getter);
						var castPropAccess = Expression.Convert(propAccess, typeof(object));
						var lambda = Expression.Lambda<Func<object, object>>(castPropAccess, paramExp);
						Interlocked.Exchange(ref m_OptimizedGetter, lambda.Compile());
					}
					else
					{
						var paramExp = Expression.Parameter(typeof(object), "obj");
						var castParamExp = Expression.Convert(paramExp, m_Getter.DeclaringType); // an override's can be more derived than the property
						var propAccess = Expression.Call(castParamExp, m_Getter);
						var castPropAccess = Expression.Convert(propAccess, typeof(object));
						var lambda = Expression.Lambda<Func<object, object>>(castPropAccess, paramExp);
						Interlocked.Exchange(ref m_OptimizedGetter, lambda.Compile());
					}
				}
			}
#endif
		}

		internal void OptimizeSetter()
		{
#if !ENABLE_IL2CPP // CompiledAccess.IsOff
			using (PerformanceStatistics.StartGlobalStopwatch(PerformanceCounter.AdaptersCompilation))
			{
				if (m_Setter != null && !(Framework.Do.IsValueType(PropertyInfo.DeclaringType)))
				{
					if (IsStatic)
					{
						var paramExp = Expression.Parameter(typeof(object), "dummy");
						var paramValExp = Expression.Parameter(typeof(object), "val");
						var castParamValExp = Expression.Convert(paramValExp, this.PropertyInfo.PropertyType);
						var callExpression = Expression.Call(m_Setter, castParamValExp);
						var lambda = Expression.Lambda<Action<object, object>>(callExpression, paramExp, paramValExp);
						Interlocked.Exchange(ref m_OptimizedSetter, lambda.Compile());
					}
					else
					{
						var paramExp = Expression.Parameter(typeof(object), "obj");
						var paramValExp = Expression.Parameter(typeof(object), "val");
						var castParamExp = Expression.Convert(paramExp, m_Setter.DeclaringType);
						var castParamValExp = Expression.Convert(paramValExp, this.PropertyInfo.PropertyType);
						var callExpression = Expression.Call(castParamExp, m_Setter, castParamValExp);
						var lambda = Expression.Lambda<Action<object, object>>(callExpression, paramExp, paramValExp);
						Interlocked.Exchange(ref m_OptimizedSetter, lambda.Compile());
					}
				}
			}
#endif
		}

		/// <summary>
		/// Sets the value of the property
		/// </summary>
		/// <param name="script">The script.</param>
		/// <param name="obj">The object.</param>
		/// <param name="v">The value to set.</param>
		public void SetValue(Script script, object obj, DynValue v)
		{
			CheckWrite(obj);

			if (!WriteUnboxed(obj, v.ToLuaValue()))
				Write(obj, ScriptToClrConversions.LuaValueToObjectOfType(script, v.ToLuaValue(), m_Type, Name), v.Type);
		}

		bool IValueMemberDescriptor.TrySetLuaValue(Script script, object obj, LuaValue v)
		{
			if (m_IsSubclass)
				return false;

			CheckWrite(obj);

			if (!WriteUnboxed(obj, v))
				Write(obj, ScriptToClrConversions.LuaValueToObjectOfType(script, v, m_Type, Name), (DataType)((int)v.Type & LuaValue.TypeMask));

			return true;
		}

		private bool WriteUnboxed(object obj, LuaValue v)
		{
			if (m_UnboxedSetter == null)
			{
				if (AccessMode != InteropAccessMode.LazyOptimized || !CompiledAccess.IsUnboxed(m_Type) || !CompiledAccess.IsDue(ref m_Writes))
					return false;

				OptimizeUnboxedSetter();
			}

			return m_UnboxedSetter(obj, v);
		}

		private void OptimizeUnboxedSetter()
		{
#if !ENABLE_IL2CPP // CompiledAccess.IsOff
			using (PerformanceStatistics.StartGlobalStopwatch(PerformanceCounter.AdaptersCompilation))
				Interlocked.Exchange(ref m_UnboxedSetter, CompiledAccess.CompileSetter(PropertyInfo.PropertyType,
					(obj, x) => Expression.Call(IsStatic ? null : CompiledAccess.Instance(obj, m_Setter.DeclaringType), m_Setter, x)));
#endif
		}

		private void CheckWrite(object obj)
		{
			this.CheckAccess(MemberDescriptorAccess.CanWrite, obj);

			if (m_Setter == null)
				throw new ScriptRuntimeException("userdata property '{0}.{1}' cannot be written to.", this.PropertyInfo.DeclaringType.Name, this.Name);
		}

		private void Write(object obj, object value, DataType scriptType)
		{
			if (value is double)
				value = NumericConversions.DoubleToType(m_Type, (double)value);

			if (AccessMode == InteropAccessMode.LazyOptimized && m_OptimizedSetter == null && CompiledAccess.IsDue(ref m_Writes))
				OptimizeSetter();

			// A value of the wrong type is a script error; what the setter itself throws goes to the host as it
			// is, also when it is the exception a wrong type gives.
			if (m_OptimizedSetter != null)
			{
				try
				{
					m_OptimizedSetter(obj, value);
				}
				catch (InvalidCastException) when (!IsPropertyValue(value))
				{
					throw ScriptRuntimeException.UserDataArgumentTypeMismatch(scriptType, PropertyInfo.PropertyType);
				}
			}
			else
			{
				// The array of the last finished call, unless a setter that sets this property again uses it.
				object[] args = Interlocked.Exchange(ref m_SetterArguments, null) ?? new object[1];
				args[0] = value;
				Exception thrown = null;

				try
				{
					m_Setter.Invoke(IsStatic ? null : obj, args); // convoluted workaround for --full-aot Mono execution
				}
				catch (TargetInvocationException ex)
				{
					thrown = ex.InnerException ?? ex;
				}
				catch (ArgumentException)
				{
					throw ScriptRuntimeException.UserDataArgumentTypeMismatch(scriptType, PropertyInfo.PropertyType);
				}

				// After the catch block: see Processor.HasNoLuaPosition.
				if (thrown != null)
					ExceptionDispatchInfo.Capture(thrown).Throw();

				args[0] = null;
				Volatile.Write(ref m_SetterArguments, args);
			}
		}

		// Whether the cast in the compiled setter accepts the value. A custom converter can give the integer
		// type under an enum, which unboxes as the enum.
		private bool IsPropertyValue(object value)
		{
			Type t = PropertyInfo.PropertyType;

			if (value == null)
				return !Framework.Do.IsValueType(t) || Nullable.GetUnderlyingType(t) != null;

			return Framework.Do.IsInstanceOfType(t, value)
				|| (Framework.Do.IsEnum(t) && Enum.GetUnderlyingType(t) == value.GetType());
		}


		/// <summary>
		/// Gets the types of access supported by this member
		/// </summary>
		public MemberDescriptorAccess MemberAccess
		{
			get 
			{ 
				MemberDescriptorAccess access = 0;

				if (m_Setter != null) access |= MemberDescriptorAccess.CanWrite;
				if (m_Getter != null) access |= MemberDescriptorAccess.CanRead;

				return access;
			}
		}

		/// <summary>
		/// Called by standard descriptors when background optimization or preoptimization needs to be performed.
		/// </summary>
		void IOptimizableDescriptor.Optimize()
		{
			if (AccessMode == InteropAccessMode.Reflection)
				return;

			this.OptimizeGetter();
			this.OptimizeSetter();

			if (m_Setter != null && CompiledAccess.IsUnboxed(PropertyInfo.PropertyType))
				this.OptimizeUnboxedSetter();
		}

		/// <summary>
		/// Prepares the descriptor for hard-wiring.
		/// The descriptor fills the passed table with all the needed data for hardwire generators to generate the appropriate code.
		/// </summary>
		/// <param name="t">The table to be filled</param>
		public void PrepareForWiring(Table t)
		{
			t.Set("class", DynValue.NewString(this.GetType().FullName));
			t.Set("visibility", DynValue.NewString(this.PropertyInfo.GetClrVisibility()));
			t.Set("name", DynValue.NewString(this.Name));
			t.Set("static", DynValue.NewBoolean(this.IsStatic));
			t.Set("read", DynValue.NewBoolean(this.CanRead));
			t.Set("write", DynValue.NewBoolean(this.CanWrite && !MethodMemberDescriptor.IsInitOnly(m_Setter)));
			t.Set("decltype", DynValue.NewString(this.PropertyInfo.DeclaringType.FullName));
			t.Set("declvtype", DynValue.NewBoolean(Framework.Do.IsValueType(this.PropertyInfo.DeclaringType)));
			Type type = this.PropertyInfo.PropertyType;
			t.Set("type", DynValue.NewString((type.IsByRef ? type.GetElementType() : type).FullName));
		}
	}
}
