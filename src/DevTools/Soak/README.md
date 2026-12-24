# Soak

A made-up game that runs for hours in minutes, to find memory that is lost a little in every frame. No test
does that: a test ends before 100 bytes per frame show.

```sh
dotnet build -c Release src/DevTools/Soak
dotnet src/DevTools/Soak/bin/Release/net10.0/Soak.dll                  # 1,000,000 frames, about 90 seconds
mono src/DevTools/Soak/bin/Release/net45/Soak.exe                     # about 3 minutes
dotnet src/DevTools/Soak/bin/Release/net10.0/Soak.dll 100000 5000 events values   # frames, frames between samples, parts
```

| Part | What it does in every frame |
|---|---|
| `objects` | A C# object is made, kept in Lua tables by id and by name, changed, and removed after 200 frames |
| `coroutines` | Coroutines wait some frames and end, or are dropped while they wait; made by scripts and by the host |
| `events` | Lua functions become handlers of an instance event and a static one and C# delegates. Every second object goes with its handler still on it |
| `errors` | Errors of scripts and of C#, caught by `pcall`, by `xpcall` and by the host |
| `values` | Tables with new keys all the time, strings, JSON, collections and delegates in both directions |
| `scripts` | Every 100 frames a new `Script` with an event handler and a waiting coroutine; three stay, the oldest is dropped |
| `reload` | One `Script` compiles a file again and again. It grows by design (ROADMAP, "A `Script` keeps every chunk"), so it runs only when it is named |
| `heap` | 500,000 other small objects, of which five are replaced: a table or a collection can cost more beside a heap of a game's size. Only when it is named. On IL2CPP the number then moves by 1 to 2 MB by itself: run 1,000,000 frames or more there |

Every sample is taken after full collections, at a frame where each part keeps what it kept at the sample
before. The program prints a table and then `SOAK_FLAT`, or `SOAK_GROWS` and exit code 1 when the managed
memory grows by 1 byte per frame or more after the first quarter. The slope is the median over all pairs of samples.
The time per frame is printed for a reader and fails nothing.

When it grows: run the parts one by one, then make the smallest program of the part.

CI runs 100,000 frames on .NET and on Mono (`devtools-build`). The results of 2026-12-24 are in [docs/research/2026-12-24-soak.md](../../../docs/research/2026-12-24-soak.md).
