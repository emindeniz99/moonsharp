using MoonSharp.Interpreter.Execution.VM;

namespace MoonSharp.Interpreter.Interop.BasicDescriptors
{
	/// <summary>
	/// A field or property that gives its value to the VM without a <see cref="DynValue"/> around it, which
	/// <see cref="IMemberDescriptor.GetValue"/> needs (40 bytes per read). MoonSharp's reflection and hardwired
	/// descriptors implement it; members with any other descriptor are read through GetValue.
	/// </summary>
	internal interface IValueMemberDescriptor : IMemberDescriptor
	{
		/// <summary>
		/// <see cref="IMemberDescriptor.GetValue"/> as a VM value; false, with nothing read, for a subclass that
		/// may have a GetValue of its own.
		/// </summary>
		bool TryGetLuaValue(Script script, object obj, out LuaValue value);
	}
}
