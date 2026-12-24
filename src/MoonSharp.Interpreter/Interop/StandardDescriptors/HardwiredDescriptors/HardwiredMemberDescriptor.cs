using System;
using MoonSharp.Interpreter.Execution.VM;
using MoonSharp.Interpreter.Interop.BasicDescriptors;
using MoonSharp.Interpreter.Interop.Converters;

namespace MoonSharp.Interpreter.Interop.StandardDescriptors.HardwiredDescriptors
{
	/// <summary>
	/// The base of the property and field descriptors that Hardwire and the source generator write. A subclass
	/// overrides either the two methods with objects, or the two with a context and arguments, through which a
	/// number needs no box and no value a <see cref="DynValue"/>.
	/// </summary>
	public abstract class HardwiredMemberDescriptor : IValueMemberDescriptor
	{
		public Type MemberType { get; private set; }

		protected HardwiredMemberDescriptor(Type memberType, string name, bool isStatic, MemberDescriptorAccess access)
		{
			IsStatic = isStatic;
			Name = name;
			MemberAccess = access;
			MemberType = memberType;
		}

		public bool IsStatic { get; private set; }

		public string Name { get; private set; }

		public MemberDescriptorAccess MemberAccess { get; private set; }


		public DynValue GetValue(Script script, object obj)
		{
			this.CheckAccess(MemberDescriptorAccess.CanRead, obj);
			return GetValueImpl(script, obj, null);
		}

		bool IValueMemberDescriptor.TryGetLuaValue(Script script, object obj, out LuaValue value)
		{
			this.CheckAccess(MemberDescriptorAccess.CanRead, obj);
			ScriptExecutionContext context = script.MemberContext;
			DynValue result = GetValueImpl(script, obj, context);
			value = ReferenceEquals(result, ScriptExecutionContext.ResultInContext) ? context.TakeResult() : result.ToLuaValue(script);
			return true;
		}

		bool IValueMemberDescriptor.TrySetLuaValue(Script script, object obj, LuaValue value)
		{
			this.CheckAccess(MemberDescriptorAccess.CanWrite, obj);

			// A setter that runs a script may get here again: that call finds null and makes its own.
			CallbackArguments.StackArguments args = script.FreeValueArguments ?? CallbackArguments.StackArguments.ForValue(script);
			script.FreeValueArguments = null;
			args.SetValue(value);

			SetValueImpl(script, obj, args);

			args.SetValue(Execution.VM.LuaValue.Nil);
			script.FreeValueArguments = args;
			return true;
		}

		public void SetValue(Script script, object obj, DynValue value)
		{
			this.CheckAccess(MemberDescriptorAccess.CanWrite, obj);

			// A tuple among arguments counts as its first value.
			if (value.Type == DataType.Tuple)
				throw ScriptRuntimeException.ConvertObjectFailed(value.Type, MemberType);

			SetValueImpl(script, obj, new CallbackArguments(new[] { value, DynValue.Nil }, false) { Lua55 = script != null && script.Lua55, IsValue = true });
		}

		/// <summary>
		/// Reads the member. With a context, a result can go to the VM as
		/// <see cref="ScriptExecutionContext.Return(double)"/> gives it; without one it is an ordinary DynValue.
		/// </summary>
		protected virtual DynValue GetValueImpl(Script script, object obj, ScriptExecutionContext context)
		{
			object result = GetValueImpl(script, obj);
			return context != null ? context.Return(result) : ClrToScriptConversions.ObjectToDynValue(script, result);
		}

		/// <summary>
		/// Writes the member: the value is argument 0, and is valid only during the call.
		/// </summary>
		protected virtual void SetValueImpl(Script script, object obj, CallbackArguments value)
		{
			SetValueImpl(script, obj, ScriptToClrConversions.LuaValueToObjectOfType(script, value.ValueAt(0), MemberType, Name));
		}

		protected virtual object GetValueImpl(Script script, object obj)
		{
			throw new InvalidOperationException("GetValue on write-only hardwired descriptor " + Name);
		}

		protected virtual void SetValueImpl(Script script, object obj, object value)
		{
			throw new InvalidOperationException("SetValue on read-only hardwired descriptor " + Name);
		}
	}
}
