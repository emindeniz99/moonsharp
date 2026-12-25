using System;
using System.Collections.Generic;

namespace JsEngine
{
	// A zone with a name, in the nanoseconds of Temporal.
	sealed class NamedZone : Zone
	{
		readonly ZoneRules m_Rules;

		public NamedZone(ZoneRules rules) : base(rules.Id, 0) { m_Rules = rules; }

		public override string Primary { get { return m_Rules.Primary; } }

		public override long OffsetAt(Wide epoch) { return m_Rules.OffsetAt(SecondOf(epoch)) * NsPerSecond; }

		public override bool FindChange(Wide epoch, bool isNext, out Wide at)
		{
			long second;
			bool isFound = m_Rules.FindChange(SecondOf(isNext ? epoch : epoch - 1), isNext, out second);
			at = (Wide)second * NsPerSecond;
			return isFound;
		}

		static long SecondOf(Wide epoch) { return unchecked((long)epoch.DivideDown(NsPerSecond, out _).Low); }
	}

	sealed partial class TemporalLibrary
	{
		readonly JsZones m_Source; // or null
		readonly Dictionary<string, Zone> m_Zones = new Dictionary<string, Zone>(StringComparer.OrdinalIgnoreCase); // those that were found: some hundred names at most

		// GetAvailableNamedTimeZoneIdentifier.
		bool FindNamed(string name, out Zone zone)
		{
			if (m_Zones.TryGetValue(name, out zone))
				return true;

			if (!R.Work(1000))
				return false;

			ZoneRules rules = ZoneRules.OfUtc(name) ?? m_Source?.Find(name);

			if (rules == null)
				return FailRange("The time zone '" + Runtime.Shortened(name) + "' is not known here. The game can give time zones with JsTemporal.With");

			R.Charge(rules.Bytes);
			m_Zones[name] = zone = new NamedZone(rules);
			return true;
		}
	}
}
