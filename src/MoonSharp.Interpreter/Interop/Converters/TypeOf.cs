using System;

namespace MoonSharp.Interpreter.Interop.Converters
{
	/// <summary>
	/// <c>typeof(T)</c> for code that runs in every call between a script and C#. On IL2CPP the operator is a search in
	/// a hash table under a lock, at each use; a reflected call with two numbers did it 30 times.
	/// </summary>
	internal static class TypeOf<T>
	{
		public static readonly Type Value = typeof(T);
	}
}
