
namespace MoonSharp.Interpreter
{
	/// <summary>
	/// Class wrapping a request to yield a coroutine
	/// </summary>
	public class YieldRequest
	{
		/// <summary>
		/// The return values of the coroutine
		/// </summary>
		public DynValue[] ReturnValues;

		/// <summary>
		/// Gets or sets a value indicating whether this <see cref="YieldRequest"/> is a forced yield.
		/// </summary>
		public bool Forced { get; internal set; }

		/// <summary>
		/// The work of C# code that the coroutine waits for, or null: a forced yield that the script did not ask
		/// for. Resume the coroutine without arguments when <see cref="ScriptAwaitable.IsCompleted"/> is true; a
		/// resume before that runs nothing.
		/// </summary>
		public ScriptAwaitable Awaited { get; internal set; }
	}
}
