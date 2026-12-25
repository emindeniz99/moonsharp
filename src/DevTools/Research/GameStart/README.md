# What a game pays before its first frame of Lua

Three parts of a start, each in a process of its own, so that the first call is a first call: `new Script(preset)` for the
four presets, 50 C# types registered and used, 200 KB of Lua loaded from source and from bytecode. A line per step: the
time of the first run in microseconds, KB allocated, KB kept, the median of later runs, and on IL2CPP the KB that the
collector took from the system. A load has a line more: what is kept and taken ten collections later.

Cited by [2026-12-24-game-start.md](../../../../docs/research/2026-12-24-game-start.md).

Four steps that `run.sh` does not run: `cache FOLDER FILE...` (texts through a `ScriptCache` in that folder, or without one for
`none`; `inputs.py DIR 5 20 200 640` writes files of these sizes), `load base64` (bytecode as text), `parts source|bytecode` (chunks of 20 KB: the longest
and all, in microseconds) and `thread source|bytecode` (a load on another thread: the longest pause of the first one, and all).

`inputs.py` writes the same types and the same Lua text each time. `Census.cs` says what a load keeps and allocates, by type
(.NET only).

## .NET 8, NativeAOT, Mono

`WORK` is a scratch folder.

```sh
export WORK=/tmp/gamestart
src/DevTools/Research/GameStart/run.sh 5                                  # about a minute
dotnet $WORK/core/gamestart.dll $WORK/in census source                    # or bytecode, stripped
dotnet $WORK/core/gamestart.dll $WORK/in garbage source
```

Another interpreter: `-p:Interpreter=<path of its MoonSharp.Interpreter.csproj>` when you build; delete `obj` between two.

## IL2CPP

Needs the tools of an editor image ([UnityLocal](../UnityLocal/README.md)); `U` is its `Editor/Data`. The first build took
about 5 minutes with four jobs, one after a change half a minute. The staged package in `.upm-staging` is what is measured.

```sh
tools/upm/stage-local-package.sh
cat src/DevTools/Research/GameStart/Program.cs $WORK/in/Types.cs > $WORK/main.cs
JOBS=4 src/DevTools/Research/UnityLocal/unity-il2cpp.sh "$U" $WORK/il2cpp $WORK/main.cs $WORK/in nothing
IL2CPP=$WORK/il2cpp/build src/DevTools/Research/GameStart/run.sh 9
```

IL2CPP does not count allocated bytes. The second table comes from runs with the collector off during the first run of a step,
where the heap grows by what is allocated. Only its second column is meant to be read.
