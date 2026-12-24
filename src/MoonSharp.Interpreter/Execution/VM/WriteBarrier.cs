namespace MoonSharp.Interpreter.Execution.VM
{
	/// <summary>
	/// For a field that holds a reference and is written in every call:
	/// <c>if (WriteBarrier.IsFree || !ReferenceEquals(field, value)) field = value;</c>. <see cref="LuaValue.StoreObject"/>
	/// has the reason. Where the constant is true the compiler leaves only the store.
	/// </summary>
	internal static class WriteBarrier
	{
#if ENABLE_IL2CPP
		internal const bool IsFree = false;
#else
		internal const bool IsFree = true;
#endif
	}
}
