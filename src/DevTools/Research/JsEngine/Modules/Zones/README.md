# Zones

The time zones of the world for the modules that need them, [Temporal](../Temporal/README.md) and `Intl`. It is no module with a tick of its own: Unity compiles it when one of the two is on, and it knows nothing of the engine.

```cs
Libraries = { JsTemporal.With(JsZones.Read(zones.text), "Europe/Paris") } // zones.txt as a TextAsset, and the zone of Temporal.Now
Libraries = { JsTemporal.With(JsZones.OfSystem) }                         // a server with .NET
```

| | | |
|---|---|---|
| none | UTC with its other names, and offsets such as `+05:30` | nothing to ship |
| `JsZones.Read(text)` | all 597 names of IANA's database, exact to the second, with old names (`Asia/Calcutta` equals `Asia/Kolkata`). The same on every device | `zones.txt`: 102 KB, 23 with deflate |
| `JsZones.OfSystem` | `TimeZoneInfo`. Each name is a zone of its own, and offsets are whole minutes | in Unity it reads `/usr/share/zoneinfo` or the folder that the environment names in `TZDIR`. Android has no such folder; Android and iOS were not tried. Windows knows these names only with .NET 6 or newer, not in Unity. **Look at the files of a server:** with short ones (`zic -b slim`, the default since 2020) .NET 10 is a day off each year in Cairo, Jerusalem, Nuuk, Santiago and Scoresbysund, whose rules count past midnight; Debian and Ubuntu have the long ones |

`TemporalValue.cs` is the other thing that the two modules share: what `Intl` has to know of an object of Temporal to write it. `((PlainObject)v.Object).Data as ITemporalValue` gives its kind, its milliseconds, its calendar and its zone, and
`as ITemporalDuration` the ten parts of a duration.

## zones.txt

`Tool/zones.sh` makes it from IANA's release 2026f, by its hash; the data are in the public domain. **It is not in the repository yet**: the lead decides how much history it has. Bytes, plain and with deflate:

| | | |
|---|---:|---:|
| the whole history, from the 1840s | 102,004 | 22,609 |
| the changes since 1970, `zones.sh 1970` | 72,125 | 12,850 |
| since 2000 | 35,836 | 8,579 |

The proposal is the whole history. It is 10 KB more, and only for a game that adds the file. With less a birthday in 1965 is wrong by an hour, and nobody is told.

A line has the name, the offsets, the rule for the years after the last change, and the changes, in quarters of an hour since the one before (`Tool/zones.py`). A name with the same times as another refers to it, and an old name to the new one:
that is IANA's own list, and where it leaves the country open, the rule of ECMA-402. The first line has a sum, so a damaged file is an `ArgumentException` when the game reads it. `Read` looks at the whole text once; a zone is read when a script
names it, and one object serves several engines.

## Tests

They are those of Temporal: `../Temporal/Tests/check.sh NODE` compares 597,000 offsets with Python's reader of the same files, all changes from 1800 to 2400 with Node, but for those that 2026f itself made in Cuba and Brazil, and those from 1972 to 2037 with `TimeZoneInfo`. Which old name belongs to which new one is what Node 26.15.1 says
for all 131.
