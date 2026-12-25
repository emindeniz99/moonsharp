using System;

namespace JsEngine
{
	/// <summary>Temporal, the dates and times of the language since 2026: <c>new EngineOptions { Libraries = { JsTemporal.Library } }</c>.</summary>
	public static class JsTemporal
	{
		/// <summary>Temporal, with what it needs of <see cref="JsLibrary.BigIntegers"/>. Time zones with a name, such as Europe/Paris, are those of <see cref="TimeZoneInfo"/>.</summary>
		public static JsLibrary Library { get { return new JsLibrary(runtime => Install(runtime, SystemZone.Find, null)); } }

		/// <summary>Temporal with time zones that the host gives, for a system that has none or where all players must get the same ones.</summary>
		/// <param name="zones">Gets a name such as Europe/Paris and returns the file of that zone, as it is in /usr/share/zoneinfo and in the packages of tzdata (RFC 9636), or null when
		/// there is none. Null: the zones of <see cref="TimeZoneInfo"/>.</param>
		/// <param name="here">The name of the zone of Temporal.Now. Null: the offset <see cref="EngineOptions.TimeZoneMinutes"/>.</param>
		public static JsLibrary With(Func<string, byte[]> zones, string here = null)
		{
			ZoneSource source;

			if (zones == null)
				source = SystemZone.Find;
			else
				source = name =>
				{
					byte[] data = zones(name);
					return data != null ? DataZone.Read(name, data) : null;
				};

			return new JsLibrary(runtime => Install(runtime, source, here));
		}

		static void Install(Runtime runtime, ZoneSource zones, string here)
		{
			// Nanoseconds since 1970 are a big integer in the language, and new Temporal.Instant(..) takes nothing else.
			if (runtime.BigInts == null)
				JsEngine.Library.BigInts.Install(runtime);

			new TemporalLibrary(runtime, zones).Setup(here);
		}
	}
}
