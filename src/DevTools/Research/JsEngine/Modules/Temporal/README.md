# Temporal

The dates and times that the language has since 2026, by [the text of the standard](https://tc39.es/proposal-temporal/) of 2026-12-21, as a [module](../README.md): `Instant`, `PlainDate`, `PlainTime`,
`PlainDateTime`, `PlainYearMonth`, `PlainMonthDay`, `Duration`, `ZonedDateTime`, `Now` and `Date.prototype.toTemporalInstant`.

```cs
var engine = new Engine(new EngineOptions { Libraries = { JsTemporal.Library } });
engine.Run("Temporal.PlainDate.from('2024-01-31').add({ months: 1 }).toString()"); // 2024-02-29
```

**Big integers come with it.** `epochNanoseconds` is one, and `new Temporal.Instant(..)` takes nothing else, so Temporal without them would be another language. `JsTemporal.Library` therefore adds `JsLibrary.BigIntegers` when the game
did not, instead of failing in the middle of a script. It does not matter which of the two a game names first.

**[Dates and times in a game](guide.md)** is the page for users: a daily reward, a season, a cooldown, and the player's time zone in Unity.

## Time zones

UTC, its other names (`GMT`, `Etc/UTC` ..) and offsets such as `+05:30` are always there. Zones with a name come from [Zones](../Zones/README.md), which says what each way costs:

```cs
JsTemporal.With(JsZones.Read(zones.text), "Europe/Paris") // zones.txt, the same on every device: for Unity. Temporal.Now is there
JsTemporal.With(JsZones.OfSystem)                         // TimeZoneInfo of .NET, for a server only
```

Without the second argument `Temporal.Now` has the offset `EngineOptions.TimeZoneMinutes`, as `Date` has it. A name that nobody knows is a `RangeError` in a script, and an `ArgumentException` when the game gave it for `Now`.

## Calendars

ISO 8601, and the four whose months and days are the same and only the years are counted in another way: `gregory` (with `ce` and `bce`), `buddhist`, `japanese` (`reiwa`, `heisei` .. since 1873) and `roc`. In all of them a
year can be given and read as `year` or as `era` and `eraYear`. Any other calendar, such as the Hebrew, the Islamic and the Chinese one, is a `RangeError` until a user asks for it: these have months of their own, and two of
them tables of data.

## How it is made

- **Nanoseconds are a struct of 128 bits**, `Wide`. Since 1970 they need 74 bits, in a duration 84, and rounding multiplies them with up to 20 more. A `double` has 53, a `long` 64. The engine's big integers would be an object for each
  step, and `decimal` or `BigInteger` code of .NET that no game has otherwise. `total` divides two of them and gives the nearest `double`.
- **One class for all kinds**, `Moment`, behind the object of the script: a date, a time, and for a time zone the instant and its offset, which are worked out once. Only `Duration` has its own, with ten numbers.
- **A calendar is a number of years and a list of eras** (`Calendar.cs`), because all arithmetic of these five is that of ISO 8601. `toLocaleString` gives the text of `toString`, as the standard wants it from an engine without `Intl`.
- **In two places the text is not followed**, because test262 wants something else and Node gives that too: the start of a week after whole months, when months and weeks are rounded (`Window` in `Relative.cs`), and the round of a day
  that comes a second time because the clock goes back over midnight (`RoundZoned` in `Instants.cs`).

## Tests

```sh
Tests/check.sh [NODE]                        # 20 seconds: the side of the host, limits, hostile calls, and with a Node that has Temporal random calls and zones against it
Tests/test262.sh RUNNER [--intl402]          # test262, with the runner of the branch research/javascript-conformance: 10 seconds
Tests/test262.sh RUNNER --shorten            # before a commit: takes what passes now out of Tests/expected.txt
Tests/faults.py                              # 30 planted faults, which the tests have to notice: 3 minutes
PROGRAM=". ../Zones" ../../Tests/il2cpp.sh DATA OUT     # the tests as an IL2CPP program, OUT/app host; ../../Tests/unity-mono.sh the same on Unity's Mono
```

| | |
|---|---|
| test262, `built-ins/Temporal` and `Date/prototype/toTemporalInstant` | all 9,242 runs pass |
| test262, `intl402/Temporal` (`expected-intl402.txt`) | 1,468 of 1,842. The 374 others want `Intl`, or ask all calendars one after the other and stop at the first that is left out. 2,188 runs whose names have such a calendar are not in the number |
| random calls against Node 26.15.1, whose V8 has Temporal without a flag | 3,000,000 with UTC and offsets, 600,000 with zones that have names, many near a change of the clock: the same |
| random calls with the four calendars (`calendars.js`) against Node | 480,000, many around the start of an era: the same, but that V8 does not look at an era beside a year in `PlainMonthDay.toPlainDate`, and takes an empty `era` as none |
| hostile calls against Node | 400,000: the same, but that V8 looks at the size of a number before it reads the next one, and cuts years of more than 31 bits |
| texts that are nearly right (`texts.js`) | 1,000,000: the same as in Node, where the grammar of the standard, written as patterns, says which texts are good. Node itself takes `P1Y2Y` and what follows a `]` |
| offsets of 597 zones against Python's reader of IANA's files | 597,000: the same |
| as an IL2CPP program (Unity 6000.0.85f1, x64) and on Unity's Mono | the side of the host passes, and 80,000 random and hostile calls give what .NET gives |

## What is open

- **Why `TimeZoneInfo` does not know `Europe/Istanbul` in Unity 2022.3 on macOS** is being looked at there. On Linux only a missing folder of zones gives that message; long and short files are both read.
- **`toLocaleString` in the player's language** is there with the module [Intl](../Intl/README.md), added after this one, which knows the values by `TemporalValue.cs` of [Zones](../Zones/README.md). Without it `toLocaleString` is `toString`: 374 runs of test262
  wait for that or for other calendars.
- **The runner of `research/javascript-conformance`** knows no modules yet. `Tests/test262.sh` gives it Temporal from outside. When it compiles `Modules/**/*.cs` itself, `feature Temporal` goes out of `left-out/new-engine.txt`.
- **On a phone** nothing was run yet: neither the times nor the way to the player's zone in [guide.md](guide.md).
