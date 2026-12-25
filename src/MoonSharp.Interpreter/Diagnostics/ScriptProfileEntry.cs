namespace MoonSharp.Interpreter.Diagnostics
{
	/// <summary>
	/// What one function cost while a <see cref="ScriptProfiler"/> looked.
	/// </summary>
	public sealed class ScriptProfileEntry
	{
		internal ScriptProfileEntry(string functionName, string chunkName, int line)
		{
			FunctionName = functionName;
			ChunkName = chunkName;
			Line = line;
		}

		// What it is found by: the chunk and the address of a Lua function; the name of a C# function, and the type it was called on.
		internal object Owner;
		internal int Address;
		internal Interop.IUserDataDescriptor Type;
		// The next one in the same place of the profiler's table.
		internal ScriptProfileEntry Next;

		// The last sample that counted this function, so that a recursion counts once.
		internal int LastSample;
		internal double SelfTicks, TotalTicks;

		/// <summary>
		/// The name of the function, or null for the main chunk, as in <see cref="ScriptStackFrame.FunctionName"/>. A method that
		/// a script calls on a C# object has the name of the type in front: "Hero.Move".
		/// </summary>
		public string FunctionName { get; private set; }

		/// <summary>The name of the chunk, or null for a C# function.</summary>
		public string ChunkName { get; private set; }

		/// <summary>The line where the function begins, from 1, or 0 for a C# function.</summary>
		public int Line { get; private set; }

		/// <summary>How many samples found the function at work itself: with few of them the times are a guess.</summary>
		public int Samples { get; internal set; }

		/// <summary>The time in the function itself, without the functions it called.</summary>
		public double SelfMilliseconds { get { return ScriptProfiler.ToMilliseconds(SelfTicks); } }

		/// <summary>The time in the function and in everything it called.</summary>
		public double TotalMilliseconds { get { return ScriptProfiler.ToMilliseconds(TotalTicks); } }

		/// <summary>The function as "name (chunk:line)", or "name [C#]".</summary>
		public override string ToString()
		{
			return (FunctionName ?? "main chunk") + (ChunkName == null ? " [C#]"
				: " (" + ChunkName + ":" + Line.ToString(System.Globalization.CultureInfo.InvariantCulture) + ")");
		}
	}
}
