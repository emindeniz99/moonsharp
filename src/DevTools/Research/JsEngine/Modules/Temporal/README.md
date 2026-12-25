# Temporal

The dates and times that the language has since 2026, by [the text of the standard](https://tc39.es/proposal-temporal/), as a [module](../README.md). In work: `Temporal.PlainTime` is there.

```cs
var engine = new Engine(new EngineOptions { Libraries = { JsTemporal.Library } });
engine.Run("Temporal.PlainTime.from('12:30').round('hour').toString()"); // 13:00:00
```

**Big integers come with it.** `epochNanoseconds` is one, and `new Temporal.Instant(..)` takes nothing else, so Temporal without them would be another language. `JsTemporal.Library` therefore adds `JsLibrary.BigIntegers` when the game
did not, instead of failing in the middle of a script.

## Tests

```sh
Tests/test262.sh RUNNER                      # test262, with the runner of the branch research/javascript-conformance: 10 seconds
Tests/test262.sh RUNNER --shorten            # before a commit: takes what passes now out of Tests/expected.txt
```
