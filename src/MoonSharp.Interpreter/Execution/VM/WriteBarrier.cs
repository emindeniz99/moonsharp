using System.Runtime.CompilerServices;

namespace MoonSharp.Interpreter.Execution.VM
{
	/// <summary>
	/// <see cref="LuaValue.StoreObject"/>, which has the reason, for any other field that holds a reference.
	/// </summary>
	internal static class WriteBarrier
	{
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		internal static void Store<T>(ref T field, T value) where T : class
		{
#if ENABLE_IL2CPP
			if (!ReferenceEquals(field, value))
#endif
				field = value;
		}
	}
}
