using System;
using System.Collections.Generic;
using MoonSharp.Interpreter.Compatibility;
using MoonSharp.Interpreter.Interop.BasicDescriptors;

namespace MoonSharp.Interpreter.Interop
{
	/// <summary>
	/// Standard descriptor for Enum values
	/// </summary>
	public class StandardEnumUserDataDescriptor : DispatchingUserDataDescriptor, IWireableDescriptor
	{
		/// <summary>
		/// Gets the underlying type of the enum.
		/// </summary>
		public Type UnderlyingType { get; private set; }
		/// <summary>
		/// Gets a value indicating whether underlying type of the enum is unsigned.
		/// </summary>
		public bool IsUnsigned { get; private set; }
		/// <summary>
		/// Gets a value indicating whether this instance describes a flags enumeration.
		/// </summary>
		public bool IsFlags { get; private set; }

		// Read-only values of the named members, by number, filled once by the constructor.
		readonly Dictionary<long, DynValue> m_NamedValues = new Dictionary<long, DynValue>();

		Func<object, ulong> m_EnumToULong = null;
		Func<object, long> m_EnumToLong = null;

		/// <summary>
		/// Initializes a new instance of the <see cref="StandardEnumUserDataDescriptor"/> class.
		/// </summary>
		/// <param name="enumType">Type of the enum.</param>
		/// <param name="friendlyName">Name of the friendly.</param>
		/// <exception cref="System.ArgumentException">enumType must be an enum!</exception>
		public StandardEnumUserDataDescriptor(Type enumType, string friendlyName = null,
			string[] names = null, object[] values = null, Type underlyingType = null)
			: base(enumType, friendlyName)
		{
			if (!Framework.Do.IsEnum(enumType))
				throw new ArgumentException("enumType must be an enum!");

			UnderlyingType = underlyingType ?? Enum.GetUnderlyingType(enumType);
			IsUnsigned = ((UnderlyingType == typeof(byte)) || (UnderlyingType == typeof(ushort)) || (UnderlyingType == typeof(uint)) || (UnderlyingType == typeof(ulong)));

			names = names ?? Enum.GetNames(this.Type);

			// Not Enum.GetValues: it builds an array of the enum type, which AOT platforms may not have. Nor Enum.Parse: it is
			// Convert.ChangeType inside, which brings .NET's date parser and the rest of IConvertible into a player.
			if (values == null)
			{
				values = new object[names.Length];

				for (int i = 0; i < names.Length; i++)
					values[i] = this.Type.GetField(names[i]).GetValue(null);
			}

			// Now, before other threads can use this object. An enum without members would not get them below.
			if (IsUnsigned)
				CreateUnsignedConversionFunctions();
			else
				CreateSignedConversionFunctions();

			FillMemberList(names, values);
		}

		/// <summary>
		/// Fills the member list.
		/// </summary>
		private void FillMemberList(string[] names, object[] values)
		{

			for (int i = 0; i < names.Length; i++)
			{
				string name = names[i];
				object value = values.GetValue(i);
				DynValue cvalue = UserData.Create(value, this);

				base.AddDynValue(name, cvalue);

				// Several names can share a value; the first one wins.
				if (value != null && !m_NamedValues.ContainsKey(ToLong(value)))
					m_NamedValues.Add(ToLong(value), cvalue.AsReadOnly());
			}

			var attrs = Framework.Do.GetCustomAttributes(this.Type, typeof(FlagsAttribute), true);

			if (attrs != null && attrs.Length > 0)
			{
				IsFlags = true;

				AddEnumMethod("flagsAnd", CallbackFunction.NewInternal(Callback_And));
				AddEnumMethod("flagsOr", CallbackFunction.NewInternal(Callback_Or));
				AddEnumMethod("flagsXor", CallbackFunction.NewInternal(Callback_Xor));
				AddEnumMethod("flagsNot", CallbackFunction.NewInternal(Callback_BwNot));
				AddEnumMethod("hasAll", CallbackFunction.NewInternal(Callback_HasAll));
				AddEnumMethod("hasAny", CallbackFunction.NewInternal(Callback_HasAny));
			}
		}



		/// <summary>
		/// The read-only value of a named member equal to obj, or null. It shares its UserData with
		/// the member, as reading the member from a script does.
		/// </summary>
		internal DynValue FindNamedValue(object obj)
		{
			return FindNamedValue(ToLong(obj));
		}

		/// <summary>
		/// <see cref="FindNamedValue(object)"/> of the enum value with this number, a ulong by its bits.
		/// </summary>
		internal DynValue FindNamedValue(long value)
		{
			DynValue v;
			return m_NamedValues.TryGetValue(value, out v) ? v : null;
		}

		private long ToLong(object value)
		{
			if (IsUnsigned)
			{
				CreateUnsignedConversionFunctions();
				return unchecked((long)m_EnumToULong(value));
			}

			CreateSignedConversionFunctions();
			return m_EnumToLong(value);
		}

		/// <summary>
		/// Adds an enum method to the object
		/// </summary>
		/// <param name="name">The name.</param>
		/// <param name="dynValue">The dyn value.</param>
		private void AddEnumMethod(string name, DynValue dynValue)
		{
			if (!HasMember(name))
				AddDynValue(name, dynValue);

			if (!HasMember("__" + name))
				AddDynValue("__" + name, dynValue);
		}


		/// <summary>
		/// Gets the value of the enum as a long
		/// </summary>
		private long GetValueSigned(DynValue dv)
		{
			CreateSignedConversionFunctions();

			if (dv.Type == DataType.Number)
				return dv.IsInteger ? dv.Integer : Converters.NumericConversions.TruncateToInt64(dv.Number);

			if ((dv.Type != DataType.UserData) || (dv.UserData.Descriptor != this) || (dv.UserData.Object == null))
				throw new ScriptRuntimeException("Enum userdata or number expected, or enum is not of the correct type.");

			return m_EnumToLong(dv.UserData.Object);
		}

		/// <summary>
		/// Gets the value of the enum as a ulong
		/// </summary>
		private ulong GetValueUnsigned(DynValue dv)
		{
			CreateUnsignedConversionFunctions();

			if (dv.Type == DataType.Number)
				return dv.IsInteger ? unchecked((ulong)dv.Integer) : Converters.NumericConversions.TruncateToUInt64(dv.Number);

			if ((dv.Type != DataType.UserData) || (dv.UserData.Descriptor != this) || (dv.UserData.Object == null))
				throw new ScriptRuntimeException("Enum userdata or number expected, or enum is not of the correct type.");

			return m_EnumToULong(dv.UserData.Object);
		}

		/// <summary>
		/// Creates an enum value from a long
		/// </summary>
		private DynValue CreateValueSigned(long value)
		{
			return CreateValue(Enum.ToObject(Type, value));
		}

		/// <summary>
		/// Creates an enum value from a ulong
		/// </summary>
		private DynValue CreateValueUnsigned(ulong value)
		{
			return CreateValue(Enum.ToObject(Type, value));
		}

		// Results are values of the enum type, so they print, compare and convert like the members.
		private DynValue CreateValue(object enumValue)
		{
			return FindNamedValue(enumValue) ?? UserData.Create(enumValue, this);
		}

		/// <summary>
		/// Creates conversion functions for signed enums
		/// </summary>
		private void CreateSignedConversionFunctions()
		{
			if (m_EnumToLong == null)
			{
				if (UnderlyingType == typeof(sbyte))
				{
					m_EnumToLong = o => (long)((sbyte)o);
				}
				else if (UnderlyingType == typeof(short))
				{
					m_EnumToLong = o => (long)((short)o);
				}
				else if (UnderlyingType == typeof(int))
				{
					m_EnumToLong = o => (long)((int)o);
				}
				else if (UnderlyingType == typeof(long))
				{
					m_EnumToLong = o => (long)(o);
				}
				else throw new ScriptRuntimeException("Unexpected enum underlying type : {0}", UnderlyingType.FullName);
			}
		}

		/// <summary>
		/// Creates conversion functions for unsigned enums
		/// </summary>
		private void CreateUnsignedConversionFunctions()
		{
			if (m_EnumToULong == null)
			{
				if (UnderlyingType == typeof(byte))
				{
					m_EnumToULong = o => (ulong)((byte)o);
				}
				else if (UnderlyingType == typeof(ushort))
				{
					m_EnumToULong = o => (ulong)((ushort)o);
				}
				else if (UnderlyingType == typeof(uint))
				{
					m_EnumToULong = o => (ulong)((uint)o);
				}
				else if (UnderlyingType == typeof(ulong))
				{
					m_EnumToULong = o => (ulong)(o);
				}
				else throw new ScriptRuntimeException("Unexpected enum underlying type : {0}", UnderlyingType.FullName);
			}
		}

		private DynValue PerformBinaryOperationS(string funcName, ScriptExecutionContext ctx, CallbackArguments args, Func<long, long, DynValue> operation)
		{
			if (args.Count != 2)
				throw new ScriptRuntimeException("Enum.{0} expects two arguments", funcName);

			long v1 = GetValueSigned(args[0]);
			long v2 = GetValueSigned(args[1]);
			return operation(v1, v2);
		}

		private DynValue PerformBinaryOperationU(string funcName, ScriptExecutionContext ctx, CallbackArguments args, Func<ulong, ulong, DynValue> operation)
		{
			if (args.Count != 2)
				throw new ScriptRuntimeException("Enum.{0} expects two arguments", funcName);

			ulong v1 = GetValueUnsigned(args[0]);
			ulong v2 = GetValueUnsigned(args[1]);
			return operation(v1, v2);
		}

		private DynValue PerformBinaryOperationS(string funcName, ScriptExecutionContext ctx, CallbackArguments args, Func<long, long, long> operation)
		{
			return PerformBinaryOperationS(funcName, ctx, args, (v1, v2) => CreateValueSigned(operation(v1, v2)));
		}

		private DynValue PerformBinaryOperationU(string funcName, ScriptExecutionContext ctx, CallbackArguments args, Func<ulong, ulong, ulong> operation)
		{
			return PerformBinaryOperationU(funcName, ctx, args, (v1, v2) => CreateValueUnsigned(operation(v1, v2)));
		}

		private DynValue PerformUnaryOperationS(string funcName, ScriptExecutionContext ctx, CallbackArguments args, Func<long, long> operation)
		{
			if (args.Count != 1)
				throw new ScriptRuntimeException("Enum.{0} expects one argument.", funcName);

			long v1 = GetValueSigned(args[0]);
			long r = operation(v1);
			return CreateValueSigned(r);
		}

		private DynValue PerformUnaryOperationU(string funcName, ScriptExecutionContext ctx, CallbackArguments args, Func<ulong, ulong> operation)
		{
			if (args.Count != 1)
				throw new ScriptRuntimeException("Enum.{0} expects one argument.", funcName);

			ulong v1 = GetValueUnsigned(args[0]);
			ulong r = operation(v1);
			return CreateValueUnsigned(r);
		}

		internal DynValue Callback_Or(ScriptExecutionContext ctx, CallbackArguments args)
		{
			if (IsUnsigned)
				return PerformBinaryOperationU("or", ctx, args, (v1, v2) => v1 | v2);
			else
				return PerformBinaryOperationS("or", ctx, args, (v1, v2) => v1 | v2);
		}

		internal DynValue Callback_And(ScriptExecutionContext ctx, CallbackArguments args)
		{
			if (IsUnsigned)
				return PerformBinaryOperationU("and", ctx, args, (v1, v2) => v1 & v2);
			else
				return PerformBinaryOperationS("and", ctx, args, (v1, v2) => v1 & v2);
		}

		internal DynValue Callback_Xor(ScriptExecutionContext ctx, CallbackArguments args)
		{
			if (IsUnsigned)
				return PerformBinaryOperationU("xor", ctx, args, (v1, v2) => v1 ^ v2);
			else
				return PerformBinaryOperationS("xor", ctx, args, (v1, v2) => v1 ^ v2);
		}

		internal DynValue Callback_BwNot(ScriptExecutionContext ctx, CallbackArguments args)
		{
			if (IsUnsigned)
				return PerformUnaryOperationU("not", ctx, args, v1 => ~v1);
			else
				return PerformUnaryOperationS("not", ctx, args, v1 => ~v1);
		}

		internal DynValue Callback_HasAll(ScriptExecutionContext ctx, CallbackArguments args)
		{
			if (IsUnsigned)
				return PerformBinaryOperationU("hasAll", ctx, args, (v1, v2) => DynValue.NewBoolean((v1 & v2) == v2));
			else
				return PerformBinaryOperationS("hasAll", ctx, args, (v1, v2) => DynValue.NewBoolean((v1 & v2) == v2));
		}

		internal DynValue Callback_HasAny(ScriptExecutionContext ctx, CallbackArguments args)
		{
			if (IsUnsigned)
				return PerformBinaryOperationU("hasAny", ctx, args, (v1, v2) => DynValue.NewBoolean((v1 & v2) != 0));
			else
				return PerformBinaryOperationS("hasAny", ctx, args, (v1, v2) => DynValue.NewBoolean((v1 & v2) != 0));
		}

		/// <summary>
		/// Determines whether the specified object is compatible with the specified type.
		/// </summary>
		/// <param name="type">The type.</param>
		/// <param name="obj">The object.</param>
		/// <returns></returns>
		public override bool IsTypeCompatible(Type type, object obj)
		{
			if (obj != null)
				return (Type == type);

			return base.IsTypeCompatible(type, obj);
		}

		/// <summary>
		/// Gets a "meta" operation on this userdata. 
		/// In this specific case, only the concat operator is supported, only on flags enums and it implements the
		/// 'or' operator.
		/// </summary>
		/// <param name="script"></param>
		/// <param name="obj"></param>
		/// <param name="metaname"></param>
		/// <returns></returns>
		public override DynValue MetaIndex(Script script, object obj, string metaname)
		{
			if (metaname == "__concat" && IsFlags)
				return CallbackFunction.NewInternal(Callback_Or);

			return null;
		}

		/// <summary>
		/// Prepares the descriptor for hard-wiring.
		/// </summary>
		public void PrepareForWiring(Table t)
		{
			if (Framework.Do.GetAssembly(Type) == Framework.Do.GetAssembly(typeof(Script)))
			{
				t.Set("skip", DynValue.NewBoolean(true));
				return;
			}

			t.Set("visibility", DynValue.NewString(Type.GetClrVisibility()));
			t.Set("class", DynValue.NewString(GetType().FullName));
		}
	}
}
