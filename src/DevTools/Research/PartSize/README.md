# What a part of the library costs

`PartSize` empties the methods of a part in `MoonSharp.Interpreter.dll`: each only throws. Unity's linker and il2cpp then leave out
what nothing else needs. The difference to a program with the whole DLL is what the part costs a game.
[parts.txt](parts.txt) names the parts. `file:Proxy.cs` stands for every method of that source file, if the DLL was compiled with `-debug:embedded`. Void methods of such a
part return and do not throw: at High, Unity's linker drops all that comes after a call which always throws, and one part then seemed to cost half the engine. [UnityLocal/size.sh](../UnityLocal/size.sh) builds and measures; it needs Unity's files, see
[UnityLocal](../UnityLocal/README.md).

```sh
dotnet build -c Release src/DevTools/Research/PartSize -o /tmp/partsize
tools/upm/stage-local-package.sh
export PARTSIZE=/tmp/partsize/PartSize.dll ARGS="arm64 Experimental tools/size/probe/Program.cs"   # and OPT, CROSS_ROOT, RUN for arm64
WITHOUT="" src/DevTools/Research/UnityLocal/size.sh DATA /tmp/parts whole $ARGS
WITHOUT="json" src/DevTools/Research/UnityLocal/size.sh DATA /tmp/parts json $ARGS
WITHOUT="json io os" src/DevTools/Research/UnityLocal/size.sh DATA /tmp/parts three $ARGS
```

The last column is the last line that the program wrote: `abab42`, or an error when it needs the part. The size counts either way.
A minute for each with ccache.

Cited by [2026-12-25-binding-size.md](../../../../docs/research/2026-12-25-binding-size.md#what-each-part-costs-a-download).
