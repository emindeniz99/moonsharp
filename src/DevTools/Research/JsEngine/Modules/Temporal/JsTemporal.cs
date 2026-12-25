namespace JsEngine
{
	/// <summary>Temporal, the dates and times of the language since 2026: <c>new EngineOptions { Libraries = { JsTemporal.Library } }</c>.</summary>
	public static class JsTemporal
	{
		/// <summary>Temporal, with what it needs of <see cref="JsLibrary.BigIntegers"/>.</summary>
		public static JsLibrary Library { get { return new JsLibrary(Install); } }

		static void Install(Runtime runtime)
		{
			// Nanoseconds since 1970 are a big integer in the language, and new Temporal.Instant(..) takes nothing else.
			if (runtime.BigInts == null)
				JsEngine.Library.BigInts.Install(runtime);

			new TemporalLibrary(runtime).Setup();
		}
	}
}
