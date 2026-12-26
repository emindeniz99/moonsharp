# Unity's compiler, linker, il2cpp and Mono without a Unity licence

Local checks from [register-vm-spike.md](../../../../docs/research/register-vm-spike.md), "How to
measure on IL2CPP" ("Checked without Unity"):

| File | What it does |
|---|---|
| `unity-compile.sh` | Compiles the Unity test bed (`src/Unity/UnityTestBed`) as Unity does: Unity's own Roslyn (`DotNetSdkRoslyn/csc.dll`), C# 9, `netstandard` 2.1 with Unity's shims, Unity's engine assemblies, editor or player defines, the source generator as an analyzer. Output: `MoonSharp.Interpreter.dll`, `MoonSharp.Interpreter.Tests.dll`, `Assembly-CSharp.dll` (and `Assembly-CSharp-Editor.dll` in editor mode) |
| `unity-link.sh` | Strips the package with Unity's own linker (`il2cpp/build/deploy/UnityLinker`) at one stripping level and says whether the members that only reflection reaches are left |
| `unity-il2cpp.sh`, `il2cpp/` | Builds a console program from the package with Unity's own linker, il2cpp and libil2cpp, and runs it: the test suite, or a `main.cs` of yours. `il2cpp/EngineStub.cs` stands in for the engine types the package uses |
| `size.sh` | The size of one program: machine code, metadata, compressed. An empty one against `tools/size/probe/Program.cs` is what the library adds ([numbers](../../../../docs/research/2026-12-25-binding-size.md#the-library)) |
| `il2cpp/build.py`, `il2cpp/Baselib.cpp` | With `ARCH=x64` or `ARCH=arm64`, `unity-il2cpp.sh` compiles il2cpp's C++ with these instead of Unity's build driver. `OPT=-Os`, Android's flag, instead of `-O3` |
| `gc-check.sh` | A small program with weak references, the suite, the samples and the soak with `il2cpp/GcCheck.cpp`, in one command |
| `il2cpp/GcCheck.cpp` | With `GC_CHECK=1 INCREMENTAL=3 ARCH=x64`, `unity-il2cpp.sh` builds a program that searches its heap for missing write barriers while it runs, and ends with exit code 97 when there is one ([incremental-collector.md](../../../../docs/research/2026-12-24-incremental-collector.md)). `GC_DROP=1000000` leaves out one of a million, which has to be noticed |
| `il2cpp/WeakTables.cs` | A program with many weak references, whose table the collector replaces again and again: `GcCheck.cpp` searches the present one |
| `il2cpp/MemoryLimit.cs` | A script fills `Script.MemoryLimit` with one kind of value: what MoonSharp counts, what the heap holds, and its size ([memory-limit-il2cpp.md](../../../../docs/research/2026-12-25-memory-limit-il2cpp.md)) |
| `il2cpp/Samples.cs` | Plays the samples of the package as a player does: `STUB=src/TestRunners/PhoneCheck/UnityStub.cs unity-il2cpp.sh DATA OUT @FILES src/Unity/Samples`, where `FILES` lists this file, `src/TestRunners/UnitySamplesCheck/UpdatesCheck.cs` and `src/Unity/Samples/*/*.cs` with full paths |
| `il2cpp/barriers.py` | With `COUNT_BARRIERS=1`, `unity-il2cpp.sh` builds a program that counts its write barriers; [VmLoops](../VmLoops/README.md) uses it |
| `il2cpp/DebuggedGame.cs`, `debug-client.py` | The debug server in an IL2CPP program: attach, breakpoints, a condition, steps, variables, a pause, also while the script allocates without an end, and an error. Build with `DEFINES="...;MOONSHARP_DEBUG_SERVER" RUN=true unity-il2cpp.sh DATA OUT il2cpp/DebuggedGame.cs`, then `debug-client.py OUT/build/app`, and once more with `leave` behind it: the program then ends without disposing the server. The client works with a .NET build of the program too |
| `il2cpp/EventTable.cs` | What event handlers of scripts, or a plain `ConditionalWeakTable`, leave behind after millions of objects ([soak.md](../../../../docs/research/2026-12-24-soak.md)) |
| `il2cpp/Load.cs`, `load-times.py` | What the load of a Lua text costs, first or later, from source or from bytecode, with an empty heap or a full one; the times of two builds in random order beside a copy of the first ([late-compiling](../../../../docs/research/2026-12-25-late-compiling.md)) |
| `stack.sh`, `il2cpp/Stack.cs` | The native stack that nested calls into C# take, on a program that `unity-il2cpp.sh DATA OUT il2cpp/Stack.cs gsub 90` built (`OUT/build/app`) |
| `mono/` | `bench.exe`: the `workloads-tsv` runner of `src/DevTools/Benchmarks` (the same three files the test bed compiles) as a net48 executable, to run on Unity's Mono |
| `rounds.sh` | Interleaved rounds of `workloads-tsv` on .NET and Unity's Mono for two builds plus an A/A copy; `src/Unity/UnityTestBed/bench-summary.sh` summarizes the files |
| `registry-manifest.sh` | Prints a `unityci/editor` image manifest from Docker Hub, to find the layers when no Docker daemon is available |

This does not replace the Unity workflow: it shows the code compiles with each editor's compiler and
references, what stripping removes, and that the code runs on Unity's Mono on Linux x64 and on IL2CPP on Linux x64 and ARM64. It says
nothing about the engine, players, phones or the editor.
The project is standalone: no solution, test runner or Dockerfile builds it.

## Inputs

- Unity's editor data for each version: `/opt/unity/Editor/Data/{Managed,NetStandard,DotNetSdkRoslyn}` from
  the images `.github/workflows/unity.yml` pins (`unityci/editor:ubuntu-2021.3.45f2-linux-il2cpp-3.2.2`,
  `ubuntu-2022.3.62f3-...`, `ubuntu-6000.0.85f1-...`, with their digests). With Docker:

  ```sh
  id=$(docker create unityci/editor:ubuntu-2021.3.45f2-linux-il2cpp-3.2.2@sha256:903ced48a1d4f415b597280b76c4f01f1bd38f66c654805fb3ffd16874d7d2ee)
  mkdir -p /tmp/unity-2021.3 && for d in Managed NetStandard DotNetSdkRoslyn; do docker cp $id:/opt/unity/Editor/Data/$d /tmp/unity-2021.3/; done
  docker rm $id
  ```

  Without Docker: `registry-manifest.sh <digest>` lists the image's platform manifests; run it again on the
  linux/amd64 one to get its layers. Download the layer that holds `opt/unity/Editor/Data` from
  `https://registry-1.docker.io/v2/unityci/editor/blobs/<layer digest>` (with the same bearer token, `curl -L`)
  and extract only those three folders, for example
  `curl ... | tar -xz -C /tmp/unity-2021.3 opt/unity/Editor/Data/Managed opt/unity/Editor/Data/NetStandard opt/unity/Editor/Data/DotNetSdkRoslyn`.
  Each version's three folders take about 100 MB; the layer download is several GB. 2022.3 was not
  extracted for the note.
  `unity-link.sh` needs three more folders of the same layer: `il2cpp`, `MonoBleedingEdge/lib/mono/unityaot-linux` and
  `PlaybackEngines/LinuxStandaloneSupport`. The linker of 6000.0 runs as it is. The one of 2021.3 carries .NET 5, which
  needs OpenSSL 1.1. To run it on .NET 8, copy `il2cpp/build/deploy` to `il2cpp/build/deploy8`, delete there every
  file that the shared framework has too, `*.deps.json`, `libcoreclr.so` and `libhost*.so`, name
  `Microsoft.NETCore.App` 8.0.0 as the `framework` in the `.runtimeconfig.json` of `UnityLinker` and `il2cpp`, and set
  `LINKER="dotnet <deploy8>/UnityLinker.dll"` for `unity-link.sh`, `TOOLS=<deploy8>` for `unity-il2cpp.sh`.
  There il2cpp wrote the program and then did not end, in both full builds (its `bee_backend` waits), and a build after a
  change did not start. End it and run `OUT/build/app` yourself, for the suite with `OUT/scripts results.tsv`. Delete
  `OUT/cache` before the next build.
  With `ARCH=x64` the build of 2021.3 ends by itself: only il2cpp's own driver waits. 2022.3 needs no copy.
- For the soak, `@FILES` with `src/DevTools/Soak/*.cs`, and `300000 15000 objects coroutines events errors values scripts heap`.
- The staged package and the synced test bed: `tools/upm/stage-local-package.sh` (writes `.upm-staging/`)
  and `src/Unity/UnityTestBed/sync.sh`.
- Unity's Mono for `bench.exe`: `unity-mono-linux-2026-02-24.3.tar.gz` from
  <https://github.com/Benjamin-Dobell/unity-mono>, the archive the `Dockerfile` pins, checked against the
  SHA-256 there and unpacked into a private prefix.

## IL2CPP for ARM64

Phones are ARM64. The editor image for Linux has il2cpp and libil2cpp for every platform, but no compiler for ARM64
Linux and no baselib for it: `Baselib.cpp` has the eleven functions that libil2cpp links to. The rest comes from Ubuntu
24.04, unpacked into a folder of its own:

```sh
mkdir -p /tmp/arm64/root && cd /tmp/arm64
apt-get download libc6-arm64-cross libc6-dev-arm64-cross linux-libc-dev-arm64-cross libgcc-13-dev-arm64-cross \
  libstdc++-13-dev-arm64-cross libstdc++6-arm64-cross libgcc-s1-arm64-cross qemu-user
for f in *.deb; do dpkg -x "$f" root; done
```

```sh
export ARCH=arm64 CROSS_ROOT=/tmp/arm64/root RUN="/tmp/arm64/root/usr/bin/qemu-aarch64 -L /tmp/arm64/root/usr/aarch64-linux-gnu"
src/DevTools/Research/UnityLocal/unity-il2cpp.sh <Editor/Data> /tmp/il2cpp-arm64
```

qemu shows what ARM64 code computes and how much stack it takes. It says nothing about speed.
Everything that is built this way contains Unity's libil2cpp: keep it on your machine.

## Comparing two builds

The order in which the linker lays out the functions changes how they share the instruction cache, and any change of the
code changes that order. So before you say that a commit made something slower as IL2CPP code, link both builds in three
more orders and compare those. This takes a second per order and compiles nothing:

```sh
# after: ARCH=x64 unity-il2cpp.sh DATA OUT main.cs
for n in 1 2 3; do
  ORDER=$n python3 src/DevTools/Research/UnityLocal/il2cpp/build.py DATA/il2cpp OUT/cpp OUT/build x64 && cp OUT/build/app OUT/build/app-$n
done
```

Measured on 2026-12-24 with one build in four orders, the 84 loops of [ClrCalls](../ClrCalls/README.md), best of 8 runs, an
Intel Xeon at 2.10 GHz. The numbers hold the noise of the measurement too:

| | `Reflection` | Generated |
|---|---:|---:|
| Slowest order against fastest, median loop | 3.5% | 6% |
| the same, worst loop | 16% | 41% |
| Loops with more than 10% | 3 | 15 |
| Geometric mean of all loops, between the orders | 2% | 4% |

So one row of one build says little below 10%, and a mean of a whole table little below 4%. Counts do not have this
problem: `valgrind --tool=callgrind --cache-sim=yes --branch-sim=yes` on the program shows whether the instructions or
the misses of the instruction cache changed.

## Build and run

From the repository root:

```sh
u=src/DevTools/Research/UnityLocal
mise exec -- tools/upm/stage-local-package.sh && src/Unity/UnityTestBed/sync.sh
mise exec -- $u/unity-compile.sh /tmp/unity-2021.3 "UNITY_2021_3;UNITY_2021_3_OR_NEWER" player /tmp/uc/2021.3-player
mise exec -- $u/unity-compile.sh /tmp/unity-2021.3 "UNITY_2021_3;UNITY_2021_3_OR_NEWER" editor /tmp/uc/2021.3-editor

# Unity's Mono against .NET, this branch against a baseline worktree (both with their Benchmarks and net45 interpreter built)
mise exec -- dotnet build -c Release -f net45 src/MoonSharp.Interpreter
mise exec -- dotnet build -c Release $u/mono -o /tmp/uc/mono-this
mise exec -- dotnet build -c Release $u/mono -p:MoonSharpDll=<baseline>/src/MoonSharp.Interpreter/bin/Release/net45/MoonSharp.Interpreter.dll -o /tmp/uc/mono-base
MONO=<unity-mono prefix>/bin/mono mise exec -- $u/rounds.sh /tmp/uc/rounds 5 \
  src/DevTools/Benchmarks/bin/Release/net10.0/Benchmarks.dll <baseline>/src/DevTools/Benchmarks/bin/Release/net10.0/Benchmarks.dll \
  /tmp/uc/mono-this/bench.exe /tmp/uc/mono-base/bench.exe
```

`unity-compile.sh` needs the staged package's `Runtime/Analyzers` (the source generator). The scripts print
their usage when called without arguments; `rounds.sh` takes the shared benchmark lock (`BENCH_LOCK`,
default `/tmp/moonsharp-bench.lock`). The two `mono/` builds share `obj/`, so run them one after the other.
