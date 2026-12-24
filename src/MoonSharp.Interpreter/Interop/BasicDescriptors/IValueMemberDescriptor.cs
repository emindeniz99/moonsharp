using MoonSharp.Interpreter.Execution.VM;

namespace MoonSharp.Interpreter.Interop.BasicDescriptors
{
	/// <summary>
	/// A field or property that gives its value to the VM, and takes one, without a <see cref="DynValue"/> around
	/// it, which <see cref="IMemberDescriptor.GetValue"/> and SetValue need (40 bytes per use). MoonSharp's
	/// reflection and hardwired descriptors implement it; members with any other descriptor are used through
	/// GetValue and SetValue.
	/// </summary>
	internal interface IValueMemberDescriptor : IMemberDescriptor
	{
		/// <summary>
		/// <see cref="IMemberDescriptor.GetValue"/> as a VM value; false, with nothing read, for a subclass that
		/// may have a GetValue of its own.
		/// </summary>
		bool TryGetLuaValue(Script script, object obj, out LuaValue value);

		/// <summary>
		/// <see cref="IMemberDescriptor.SetValue"/> of a VM value; false, with nothing written, for a subclass that
		/// may have a SetValue of its own.
		/// </summary>
		bool TrySetLuaValue(Script script, object obj, LuaValue value);
	}
}
