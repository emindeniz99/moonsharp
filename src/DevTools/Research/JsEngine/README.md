# A JavaScript engine in C#: the core

The start of the engine that the trial in [JavaScriptOnRegisters](../JavaScriptOnRegisters/README.md) was for, by the design of
`docs/research/2026-12-25-javascript-engine-design.md` (branch `research/javascript-design`). It stands here until it moves to a place of its own.

`Engine/` is the library (C# 9, `netstandard2.1`, no `unsafe`), `Host/` the program for tests and benchmarks, `Tests/` what judges it. [PARSER.md](PARSER.md) says what
the compiler expects of a parser.

```sh
dotnet build Host -c Release -o out && Tests/check.sh dotnet out/app.dll     # against Node: the games, semantics.js, errors.js, random programs and expressions
dotnet publish Host -c Release -r linux-x64 -p:NativeAot=true                # NativeAOT; -p:Variant=JS_VALUE24 for the other layout of a value
Tests/bench.sh 7 a=PROGRAM b=PROGRAM again=PROGRAM                           # medians of seven processes, in a new order each round
```
