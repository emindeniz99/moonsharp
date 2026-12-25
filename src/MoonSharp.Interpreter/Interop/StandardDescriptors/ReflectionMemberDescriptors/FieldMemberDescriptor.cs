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
	/// Class providing easier marshalling of CLR fields
	/// </summary>
	public class FieldMemberDescriptor : IValueMemberDescriptor, IOptimizableDescriptor, IWireableDescriptor
	{
		/// <summary>
		/// Gets the FieldInfo got by reflection
		/// </summary>
		public FieldInfo FieldInfo { get; private set; }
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
		/// Gets a value indicating whether this instance is a constant
		/// </summary>
		public bool IsConst { get; private set; }
		/// <summary>
		/// Gets a value indicating whether this instance is readonly
		/// </summary>
		public bool IsReadonly { get; private set; }


		object m_ConstValue = null;
		private readonly bool m_IsSubclass; // which may have a GetValue or SetValue of its own

		Func<object, object> m_OptimizedGetter = null;
		int m_Reads, m_Writes; // before they are compiled (CompiledAccess.IsDue)
		Func<Script, object, LuaValue> m_UnboxedGetter = null; // instead, for the types of CompiledAccess
		Func<object, LuaValue, bool> m_UnboxedSetter = null;
		Action<object, object> m_OptimizedSetter = null; // for the other types


		/// <summary>
		/// Tries to create a new StandardUserDataFieldDescriptor, returning <c>null</c> in case the field is not
		/// visible to script code.
		/// </summary>
		/// <param name="fi">The FieldInfo.</param>
		/// <param name="accessMode">The <see cref="InteropAccessMode" /></param>
		/// <returns>A new StandardUserDataFieldDescriptor or null.</returns>
		public static FieldMemberDescriptor TryCreateIfVisible(FieldInfo fi, InteropAccessMode accessMode)
		{
			if (fi.GetVisibilityFromAttributes() ?? fi.IsPublic)
				return new FieldMemberDescriptor(fi, accessMode);

			return null;
		}


		/// <summary>
		/// Initializes a new instance of the <see cref="PropertyMemberDescriptor"/> class.
		/// </summary>
		/// <param name="fi">The FieldInfo.</param>
		/// <param name="accessMode">The <see cref="InteropAccessMode" /> </param>
		public FieldMemberDescriptor(FieldInfo fi, InteropAccessMode accessMode)
		{
			if (CompiledAccess.IsOff || fi.FieldType.IsPointer)
				accessMode = InteropAccessMode.Reflection;

			m_IsSubclass = GetType() != typeof(FieldMemberDescriptor);
			this.FieldInfo = fi;
			this.AccessMode = accessMode;
			this.Name = fi.Name;
			this.IsStatic = this.FieldInfo.IsStatic;

			if (this.FieldInfo.IsLiteral)
			{
				IsConst = true;
				m_ConstValue = FieldInfo.GetValue(null);
			}
			else
			{
				IsReadonly = this.FieldInfo.IsInitOnly;
			}

			if (AccessMode == InteropAccessMode.Preoptimized)
			{
				this.OptimizeGetter();
				this.OptimizeSetter();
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

			// optimization+workaround of Unity bug..
			if (IsConst)
				return m_ConstValue;

			if (AccessMode == InteropAccessMode.LazyOptimized && m_OptimizedGetter == null && CompiledAccess.IsDue(ref m_Reads))
				OptimizeGetter();

			if (m_OptimizedGetter != null)
				return m_OptimizedGetter(obj);

			try
			{
				return FieldInfo.GetValue(obj);
			}
			catch (TargetInvocationException ex)
			{
				// What the static constructor of the type threw, as the compiled getter throws it.
				ExceptionDispatchInfo.Capture(ex.InnerException ?? ex).Throw();
				throw;
			}
		}

		internal void OptimizeGetter()
		{
#if !ENABLE_IL2CPP // CompiledAccess.IsOff
			if (this.IsConst)
				return;

			using (PerformanceStatistics.StartGlobalStopwatch(PerformanceCounter.AdaptersCompilation))
			{
				if (CompiledAccess.IsUnboxed(FieldInfo.FieldType))
				{
					Interlocked.Exchange(ref m_UnboxedGetter, CompiledAccess.CompileGetter(obj => Access(Expression.Convert(obj, FieldInfo.DeclaringType))));
				}
				else if (IsStatic)
				{
					var paramExp = Expression.Parameter(typeof(object), "dummy");
					var propAccess = Expression.Field(null, FieldInfo);
					var castPropAccess = Expression.Convert(propAccess, typeof(object));
					var lambda = Expression.Lambda<Func<object, object>>(castPropAccess, paramExp);
					Interlocked.Exchange(ref m_OptimizedGetter, lambda.Compile());
				}
				else
				{
					var paramExp = Expression.Parameter(typeof(object), "obj");
					var castParamExp = Expression.Convert(paramExp, this.FieldInfo.DeclaringType);
					var propAccess = Expression.Field(castParamExp, FieldInfo);
					var castPropAccess = Expression.Convert(propAccess, typeof(object));
					var lambda = Expression.Lambda<Func<object, object>>(castPropAccess, paramExp);
					Interlocked.Exchange(ref m_OptimizedGetter, lambda.Compile());
				}
			}
#endif
		}

#if !ENABLE_IL2CPP
		private Expression Access(Expression instance)
		{
			return Expression.Field(IsStatic ? null : instance, FieldInfo);
		}
#endif

		internal void OptimizeSetter()
		{
#if !ENABLE_IL2CPP // CompiledAccess.IsOff
			if (IsConst || IsReadonly)
				return;

			if (CompiledAccess.IsUnboxed(FieldInfo.FieldType))
			{
				OptimizeUnboxedSetter();
				return;
			}

			using (PerformanceStatistics.StartGlobalStopwatch(PerformanceCounter.AdaptersCompilation))
			{
				var obj = Expression.Parameter(typeof(object), "obj");
				var val = Expression.Parameter(typeof(object), "val");
				var store = Expression.Assign(Access(CompiledAccess.Instance(obj, FieldInfo.DeclaringType)), Expression.Convert(val, FieldInfo.FieldType));
				Interlocked.Exchange(ref m_OptimizedSetter, Expression.Lambda<Action<object, object>>(store, obj, val).Compile());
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
				Write(obj, ScriptToClrConversions.LuaValueToObjectOfType(script, v.ToLuaValue(), this.FieldInfo.FieldType, Name), v.Type);
		}

		bool IValueMemberDescriptor.TrySetLuaValue(Script script, object obj, LuaValue v)
		{
			if (m_IsSubclass)
				return false;

			CheckWrite(obj);

			if (!WriteUnboxed(obj, v))
				Write(obj, ScriptToClrConversions.LuaValueToObjectOfType(script, v, this.FieldInfo.FieldType, Name), (DataType)((int)v.Type & LuaValue.TypeMask));

			return true;
		}

		private bool WriteUnboxed(object obj, LuaValue v)
		{
			if (m_UnboxedSetter == null)
			{
				if (AccessMode != InteropAccessMode.LazyOptimized || !CompiledAccess.IsUnboxed(FieldInfo.FieldType) || !CompiledAccess.IsDue(ref m_Writes))
					return false;

				OptimizeUnboxedSetter();
			}

			return m_UnboxedSetter(obj, v);
		}

		private void OptimizeUnboxedSetter()
		{
#if !ENABLE_IL2CPP // CompiledAccess.IsOff
			using (PerformanceStatistics.StartGlobalStopwatch(PerformanceCounter.AdaptersCompilation))
				Interlocked.Exchange(ref m_UnboxedSetter, CompiledAccess.CompileSetter(FieldInfo.FieldType,
					(obj, x) => Expression.Assign(Access(CompiledAccess.Instance(obj, FieldInfo.DeclaringType)), x)));
#endif
		}

		private void CheckWrite(object obj)
		{
			this.CheckAccess(MemberDescriptorAccess.CanWrite, obj);

			if (IsReadonly || IsConst)
				throw new ScriptRuntimeException("userdata field '{0}.{1}' cannot be written to.", this.FieldInfo.DeclaringType.Name, this.Name);
		}

		private void Write(object obj, object value, DataType scriptType)
		{
			try
			{
				if (value is double)
					value = NumericConversions.DoubleToType(FieldInfo.FieldType, (double)value);

				if (AccessMode == InteropAccessMode.LazyOptimized && m_OptimizedSetter == null && !CompiledAccess.IsUnboxed(FieldInfo.FieldType)
					&& CompiledAccess.IsDue(ref m_Writes))
					OptimizeSetter();

				// Reflection also takes a value that it can widen to the type, which a custom converter can give.
				if (m_OptimizedSetter != null && Framework.Do.IsInstanceOfType(FieldInfo.FieldType, value))
					m_OptimizedSetter(obj, value);
				else
					FieldInfo.SetValue(IsStatic ? null : obj, value);
			}
			catch (ArgumentException)
			{
				// non-optimized setters fall here
				throw ScriptRuntimeException.UserDataArgumentTypeMismatch(scriptType, FieldInfo.FieldType);
			}
			catch (InvalidCastException)
			{
				// optimized setters fall here
				throw ScriptRuntimeException.UserDataArgumentTypeMismatch(scriptType, FieldInfo.FieldType);
			}
			catch (FieldAccessException ex)
			{
				throw new ScriptRuntimeException(ex);
			}
			catch (TargetInvocationException ex)
			{
				ExceptionDispatchInfo.Capture(ex.InnerException ?? ex).Throw();
			}
		}


		/// <summary>
		/// Gets the types of access supported by this member
		/// </summary>
		public MemberDescriptorAccess MemberAccess
		{
			get
			{
				if (IsReadonly || IsConst)
					return MemberDescriptorAccess.CanRead;
				else
					return MemberDescriptorAccess.CanRead | MemberDescriptorAccess.CanWrite;
			}
		}

		void IOptimizableDescriptor.Optimize()
		{
			if (AccessMode == InteropAccessMode.Reflection)
				return;

			this.OptimizeGetter();
			this.OptimizeSetter();
		}

		/// <summary>
		/// Prepares the descriptor for hard-wiring.
		/// The descriptor fills the passed table with all the needed data for hardwire generators to generate the appropriate code.
		/// </summary>
		/// <param name="t">The table to be filled</param>
		public void PrepareForWiring(Table t)
		{
			t.Set("class", DynValue.NewString(this.GetType().FullName));
			t.Set("visibility", DynValue.NewString(this.FieldInfo.GetClrVisibility()));

			t.Set("name", DynValue.NewString(this.Name));
			t.Set("static", DynValue.NewBoolean(this.IsStatic));
			t.Set("const", DynValue.NewBoolean(this.IsConst));
			t.Set("readonly", DynValue.NewBoolean(this.IsReadonly));
			t.Set("decltype", DynValue.NewString(this.FieldInfo.DeclaringType.FullName));
			t.Set("declvtype", DynValue.NewBoolean(Framework.Do.IsValueType(this.FieldInfo.DeclaringType)));
			t.Set("type", DynValue.NewString(this.FieldInfo.FieldType.FullName));
			t.Set("read", DynValue.NewBoolean(true));
			t.Set("write", DynValue.NewBoolean(!(this.IsConst || this.IsReadonly)));
		}
	}
}
