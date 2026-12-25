# JavaScript on registers

A trial of 2026-12-25: does the design of this repository's register engine run JavaScript as fast as it runs Lua? A small engine, compiled from
JavaScript source, for the part of the language that [games.js](../VmLoops/games.js) uses. Nothing here is for use in a game.

Work in progress. The page with the numbers, what surprised, and what it means for a whole engine follows on this branch.

```sh
dotnet build -c Release -o out && dotnet out/app.dll check ../VmLoops/games.js      # what each game returns
DOTNET_TieredCompilation=0 dotnet out/app.dll games ../VmLoops/games.js 40 0.3       # best and median ns per step
dotnet out/app.dll run semantics.js                                                  # a text that Node gives too
python3 fuzz.py programs 2000 1 > f.js                                               # random programs, or regexp: for both, too
```
