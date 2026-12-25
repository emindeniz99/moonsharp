# Temporal

The dates and times that the language has since 2026, by [the text of the standard](https://tc39.es/proposal-temporal/) of 2026-12-21, as a [module](../README.md): `Instant`, `PlainDate`, `PlainTime`,
`PlainDateTime`, `PlainYearMonth`, `PlainMonthDay`, `Duration`, `ZonedDateTime`, `Now` and `Date.prototype.toTemporalInstant`.

```cs
var engine = new Engine(new EngineOptions { Libraries = { JsTemporal.Library } });
engine.Run("Temporal.PlainDate.from('2024-01-31').add({ months: 1 }).toString()"); // 2024-02-29
```

**Big integers come with it.** `epochNanoseconds` is one, and `new Temporal.Instant(..)` takes nothing else, so Temporal without them would be another language. `JsTemporal.Library` therefore adds `JsLibrary.BigIntegers` when the game
did not, instead of failing in the middle of a script. It does not matter which of the two a game names first.

## Time zones

UTC, its other names (`GMT`, `Etc/UTC` ..) and offsets such as `+05:30` are always there. Zones with a name come from one of two places:

| | where from | exact | |
|---|---|---|---|
| `JsTemporal.Library` | `TimeZoneInfo` | from 1972 to 2037; .NET rounds offsets to minutes, and older ones had seconds | what the system has. Unity's library reads `/usr/share/zoneinfo` or the folder that the environment names in `TZDIR`; Android and iOS were not tried, and Android has no such folder. Windows knows these names only with .NET 6 or newer, not in Unity |
| `JsTemporal.With(name => bytes)` | the host: a file of the time zone database (RFC 9636) | always | the same on every device. A zone has 100 to 3,000 bytes, and most games need few |

```cs
// Files of /usr/share/zoneinfo as TextAssets: Resources/zones/Europe/Paris.bytes
var temporal = JsTemporal.With(name => Resources.Load<TextAsset>("zones/" + name)?.bytes, "Europe/Paris"); // and Temporal.Now is there
```

- The host gets a name with the right capitals, once for each, and never one with a dot or longer than 64 characters. It returns null for a zone that it does not have. A script gets a `RangeError` then, which says what the game can do.
  An exception of the host is an `Error` that the script can catch.
- `Temporal.Now` has the offset `EngineOptions.TimeZoneMinutes`, as `Date` has it, or the zone that the second argument names. A name that nobody knows is an `ArgumentException` when the engine is made.
- **No data are in the module.** So old names of zones are zones of their own: `Asia/Calcutta` has the same times as `Asia/Kolkata`, but `equals` says no, and `until` with days between the two is an error. In the standard they are the same.

**What a file with all zones would take**, `zones.txt`, for this module and `Intl`; not there yet. All 597 names of IANA's 2026f (public domain), in its main form, whose changes from 1800 to 2400 are those of Node's ICU but for the zones that
2026f itself changed:

| | bytes | with deflate |
|---|---:|---:|
| the whole history, from the 1840s | 97,610 | 21,812 |
| from 1970 | 66,148 | 11,739 |
| from 2000 | 28,149 | 7,465 |

Closer packings save up to 2,400 bytes of the first and need more code. **The proposal is the whole history:** only a game that adds the file pays the 10 KB, and with less a birthday in 1965 is wrong by an hour and nobody is told.

## How it is made

- **Nanoseconds are a struct of 128 bits**, `Wide`. Since 1970 they need 74 bits, in a duration 84, and rounding multiplies them with up to 20 more. A `double` has 53, a `long` 64. The engine's big integers would be an object for each
  step, and `decimal` or `BigInteger` code of .NET that no game has otherwise. `total` divides two of them and gives the nearest `double`.
- **One class for all kinds**, `Moment`, behind the object of the script: a date, a time, and for a time zone the instant and its offset, which are worked out once. Only `Duration` has its own, with ten numbers.
- **The calendar is that of ISO 8601.** Another one is a `RangeError`. `toLocaleString` gives the text of `toString`, as the standard wants it from an engine without `Intl`.
- **In two places the text is not followed**, because test262 wants something else and Node gives that too: the start of a week after whole months, when months and weeks are rounded (`Window` in `Relative.cs`), and the round of a day
  that comes a second time because the clock goes back over midnight (`RoundZoned` in `Instants.cs`).

## Tests

```sh
Tests/check.sh [NODE]                        # 15 seconds: the side of the host, limits, hostile calls, and with a Node that has Temporal random calls and zones against it
Tests/test262.sh RUNNER [--intl402]          # test262, with the runner of the branch research/javascript-conformance: 10 seconds
Tests/test262.sh RUNNER --shorten            # before a commit: takes what passes now out of Tests/expected.txt
Tests/faults.py                              # 24 planted faults, which the tests have to notice: 2 minutes
PROGRAM=. ../../Tests/il2cpp.sh DATA OUT     # the tests as an IL2CPP program, OUT/app host; ../../Tests/unity-mono.sh the same on Unity's Mono
```

| | |
|---|---|
| test262, `built-ins/Temporal` and `Date/prototype/toTemporalInstant` | all 9,242 runs pass |
| test262, `intl402/Temporal` (`expected-intl402.txt`) | 344 of 4,030: the rest wants other calendars (3,500), `Intl` or, in 12 runs, the old names of zones |
| random calls against Node 26.15.1, whose V8 has Temporal without a flag | 3,000,000 with UTC and offsets: the same. 1,600,000 with named zones: the same but for zones whose data changed between its database (2026e) and that of the test (2026f) |
| hostile calls against Node | 400,000: the same, but that V8 looks at the size of a number before it reads the next one, and cuts years of more than 31 bits |
| texts that are nearly right (`texts.js`) | 1,000,000: the same as in Node, where the grammar of the standard, written as patterns, says which texts are good. Node itself takes `P1Y2Y` and what follows a `]` |
| offsets of 598 zones against Python's reader of the same files | 598,000: the same |
| as an IL2CPP program (Unity 6000.0.85f1, x64) and on Unity's Mono | the side of the host passes, and 80,000 random and hostile calls give what .NET gives |
