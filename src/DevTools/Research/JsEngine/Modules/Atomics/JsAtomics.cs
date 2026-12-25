namespace JsEngine
{
	/// <summary>SharedArrayBuffer and Atomics: <c>new EngineOptions { Libraries = { JsAtomics.Library } }</c>.</summary>
	public static class JsAtomics
	{
		/// <summary>SharedArrayBuffer and Atomics, with <see cref="JsLibrary.TypedArrays"/>, for one thread: nothing is shared between two engines.</summary>
		public static JsLibrary Library { get { return new JsLibrary(Install); } }

		static void Install(Runtime runtime)
		{
			JsEngine.Library.Buffers.Install(runtime);
			new AtomicsLibrary(runtime);
		}
	}
}
