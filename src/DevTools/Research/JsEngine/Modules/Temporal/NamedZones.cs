using System;
using System.Collections.Generic;

namespace JsEngine
{
	// A zone with a name, in the nanoseconds of Temporal.
	sealed class NamedZone : Zone
	{
		readonly ZoneRules m_Rules;

		public NamedZone(ZoneRules rules) : base(rules.Id, 0) { m_Rules = rules; }

		public int Bytes { get { return 32 + m_Rules.Bytes; } }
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
		readonly Dictionary<string, NamedZone> m_Zones = new Dictionary<string, NamedZone>(StringComparer.OrdinalIgnoreCase); // those that were found: some hundred names at most

		// For the memory limit, which finds this object as the target of its functions: a host can have a zone for every name that a script makes up.
		public void Visit(MemoryMeter meter)
		{
			foreach (NamedZone zone in m_Zones.Values)
				meter.Count(zone.Bytes + 48);
		}

		// GetAvailableNamedTimeZoneIdentifier.
		bool FindNamed(string name, out Zone zone)
		{
			NamedZone found;
			bool isThere = m_Zones.TryGetValue(name, out found);
			zone = found;

			if (isThere)
				return true;

			if (!R.Work(1000))
				return false;

			ZoneRules rules = ZoneRules.OfUtc(name) ?? m_Source?.Find(name);

			if (rules == null)
				return FailRange("The time zone '" + Runtime.Shortened(name) + "' is not known" + JsZones.Advice(m_Source));

			R.Charge(rules.Bytes);
			m_Zones[name] = found = new NamedZone(rules);
			zone = found;
			return true;
		}
	}
}
