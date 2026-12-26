namespace JsEngine
{
	/// <summary>Temporal, the dates and times of the language since 2026: <c>new EngineOptions { Libraries = { JsTemporal.Library } }</c>.</summary>
	public static class JsTemporal
	{
		/// <summary>Temporal, with what it needs of <see cref="JsLibrary.BigIntegers"/>. It knows UTC and offsets such as +05:30.</summary>
		public static JsLibrary Library { get { return With(null); } }

		/// <summary>Temporal with time zones that have names, such as Europe/Paris.</summary>
		/// <param name="zones">Those of zones.txt or of the system, or null.</param>
		/// <param name="here">The name of the zone of Temporal.Now. Null: the offset <see cref="EngineOptions.TimeZoneMinutes"/>. One that nobody knows is an ArgumentException when the engine is made.</param>
		public static JsLibrary With(JsZones zones, string here = null)
		{
			return new JsLibrary(runtime =>
			{
				// Nanoseconds since 1970 are a big integer in the language, and new Temporal.Instant(..) takes nothing else.
				if (runtime.BigInts == null)
					JsEngine.Library.BigInts.Install(runtime);

				new TemporalLibrary(runtime, zones).Setup(here);
			});
		}
	}
}
