# Unity's compiler, linker, il2cpp and Mono without a Unity licence

Local checks from [register-vm-spike.md](../../../../docs/research/register-vm-spike.md), "How to
measure on IL2CPP" ("Checked without Unity"):

| File | What it does |
|---|---|
| `unity-compile.sh` | Compiles the Unity test bed (`src/Unity/UnityTestBed`) as Unity does: Unity's own Roslyn (`DotNetSdkRoslyn/csc.dll`), C# 9, `netstandard` 2.1 with Unity's shims, Unity's engine assemblies, editor or player defines, the source generator as an analyzer. Output: `MoonSharp.Interpreter.dll`, `MoonSharp.Interpreter.Tests.dll`, `Assembly-CSharp.dll` (and `Assembly-CSharp-Editor.dll` in editor mode) |
| `unity-link.sh` | Strips the package with Unity's own linker (`il2cpp/build/deploy/UnityLinker`) at one stripping level and says whether the members that only reflection reaches are left |
| `unity-il2cpp.sh`, `il2cpp/` | Builds a console program from the package with Unity's own linker, il2cpp and libil2cpp, and runs it: the test suite, or a `main.cs` of yours. `il2cpp/EngineStub.cs` stands in for the four engine types the package uses |
| `stack.sh`, `il2cpp/Stack.cs` | The native stack that nested calls into C# take, on a program that `unity-il2cpp.sh DATA OUT il2cpp/Stack.cs gsub 90` built (`OUT/build/app`) |
| `mono/` | `bench.exe`: the `workloads-tsv` runner of `src/DevTools/Benchmarks` (the same three files the test bed compiles) as a net48 executable, to run on Unity's Mono |
| `rounds.sh` | Interleaved rounds of `workloads-tsv` on .NET and Unity's Mono for two builds plus an A/A copy; `src/Unity/UnityTestBed/bench-summary.sh` summarizes the files |
| `registry-manifest.sh` | Prints a `unityci/editor` image manifest from Docker Hub, to find the layers when no Docker daemon is available |

This does not replace the Unity workflow: it shows the code compiles with each editor's compiler and
references, what stripping removes, and that the code runs on Unity's Mono and IL2CPP on Linux x64. It says nothing
about the engine, players, phones or the editor.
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
- The staged package and the synced test bed: `tools/upm/stage-local-package.sh` (writes `.upm-staging/`)
  and `src/Unity/UnityTestBed/sync.sh`.
- Unity's Mono for `bench.exe`: `unity-mono-linux-2026-02-24.3.tar.gz` from
  <https://github.com/Benjamin-Dobell/unity-mono>, the archive the `Dockerfile` pins, checked against the
  SHA-256 there and unpacked into a private prefix.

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
  src/DevTools/Benchmarks/bin/Release/net8.0/Benchmarks.dll <baseline>/src/DevTools/Benchmarks/bin/Release/net8.0/Benchmarks.dll \
  /tmp/uc/mono-this/bench.exe /tmp/uc/mono-base/bench.exe
```

`unity-compile.sh` needs the staged package's `Runtime/Analyzers` (the source generator). The scripts print
their usage when called without arguments; `rounds.sh` takes the shared benchmark lock (`BENCH_LOCK`,
default `/tmp/moonsharp-bench.lock`). The two `mono/` builds share `obj/`, so run them one after the other.
