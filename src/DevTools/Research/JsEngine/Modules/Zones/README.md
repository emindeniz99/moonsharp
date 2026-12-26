# Zones

The time zones of the world for the modules that need them, [Temporal](../Temporal/README.md) and `Intl`. It is no module with a tick of its own: Unity compiles it when one of the two is on, and it knows nothing of the engine.

```cs
Libraries = { JsTemporal.With(JsZones.Read(zones.text), "Europe/Paris") } // in a game: zones.txt as a TextAsset, and the zone of Temporal.Now
Libraries = { JsTemporal.With(JsZones.OfSystem) }                         // a server with .NET
Libraries = { JsIntl.For("fr-FR", zones, "Europe/Paris", files) }         // Intl takes the same object
```

| | | |
|---|---|---|
| none | UTC with its other names, and offsets such as `+05:30` | nothing to ship |
| **`JsZones.Read(text)`, for Unity** | all 597 names of IANA's database, exact to the second, with old names (`Asia/Calcutta` equals `Asia/Kolkata`). The same on every device | `zones.txt`: 36 KB, 9 with deflate |
| `JsZones.OfSystem`, for servers | `TimeZoneInfo`. Each name is a zone of its own, and offsets are whole minutes | **do not count on it in Unity**, see below |

Where each way works, as far as it was tried:

| | `zones.txt` | `TimeZoneInfo` |
|---|---|---|
| .NET 10 on Linux | yes | yes, with the files of the system. With short ones (`zic -b slim`, the default since 2020) it is a day off each year in Cairo, Jerusalem, Nuuk, Santiago and Scoresbysund, whose rules count past midnight; Debian and Ubuntu have the long ones |
| Unity's Mono and IL2CPP on Linux, without the editor | yes | yes, from `/usr/share/zoneinfo` or the folder in the environment variable `TZDIR`. Without the folder it knows no name |
| Unity 2022.3 on macOS | not tried | **no**: it did not know `Europe/Istanbul`. The reason is not found yet |
| the editor on Windows | not tried | not tried. Windows has names of its own, and .NET knows IANA's there since version 6 |
| Android, iOS | not tried | not tried |

`Read` asks the system for nothing: it is C# that reads a text, so there is no known reason why it should differ anywhere.

`TemporalValue.cs` is the other thing that the two modules share: what `Intl` has to know of an object of Temporal to write it. `((PlainObject)v.Object).Data as ITemporalValue` gives its kind, its milliseconds, its calendar and its zone, and
`as ITemporalDuration` the ten parts of a duration.

## zones.txt

**The repository has the tool and not the file.** The tool takes IANA's release 2026f, by its hash, and writes the file from the year that you name. The data are in the public domain, and the first line of the file says so.

```sh
src/DevTools/Research/JsEngine/Modules/Zones/Tool/zones.sh 2000   # prints where the file is; without a year it has the whole history
```

It needs bash, curl, Python 3.9 and `zic`, which a Linux has, also WSL on Windows. macOS was not tried. Put the file into the project, `Assets/zones.txt` for example. Bytes, plain and with deflate:

| | | |
|---|---:|---:|
| **`zones.sh 2000`, for most games** | 35,836 | 8,579 |
| `zones.sh 1970` | 72,125 | 12,850 |
| `zones.sh`, the whole history from the 1840s | 102,004 | 22,609 |

**Before the year that you name** a zone keeps the offset that it had on the first of January of that year, summer and winter: with 2000, noon in Paris in July 1995 is an hour off. It is no error, because a script that only shows an old
date should not stop there. A `PlainDate`, such as a birthday, has no zone and is always right.

A line has the name, the offsets, the rule for the years after the last change, and the changes, in quarters of an hour since the one before (`Tool/zones.py`). A name with the same times as another refers to it, and an old name to the new one:
that is IANA's own list, and where it leaves the country open, the rule of ECMA-402. The first line has a sum, so a damaged file is an `ArgumentException` when the game reads it. `Read` looks at the whole text once; a zone is read when a script
names it, and one object serves several engines.

## Tests

They are those of Temporal: `../Temporal/Tests/check.sh NODE` compares 597,000 offsets with Python's reader of the same files, all changes from 1800 to 2400 with Node, but for those that 2026f itself made in Cuba and Brazil, and those from 1972 to 2037 with `TimeZoneInfo`. Which old name belongs to which new one is what Node 26.15.1 says
for all 131.
