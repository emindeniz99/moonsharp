# What a part of the library costs

`PartSize` empties the methods of a part in `MoonSharp.Interpreter.dll`: each only throws. Unity's linker and il2cpp then leave out
what nothing else needs. The difference to a program with the whole DLL is what the part costs a game.
[parts.txt](parts.txt) names the parts. [UnityLocal/size.sh](../UnityLocal/size.sh) builds and measures; it needs Unity's files, see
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

For another library, `LIBRARY` of `size.sh` is a folder with its DLLs, and the tool runs on a copy of them before. [jint.txt](jint.txt) has
the parts of Jint 4.18.2; `~` in it is a pattern for a whole class name with its namespace. Neither Jint nor Acornima is in this folder.

```sh
REFERENCES=DATA/NetStandard/ref/2.1.0:DATA/NetStandard/compat/2.1.0/shims/netfx:COPY \
  dotnet /tmp/partsize/PartSize.dll COPY/Jint.dll src/DevTools/Research/PartSize/jint.txt intl temporal   # and COPY/Acornima.dll
LIBRARY=COPY src/DevTools/Research/UnityLocal/size.sh DATA /tmp/parts jint arm64 Experimental main.cs
```

Cited by [2026-12-25-javascript-size.md](../../../../docs/research/2026-12-25-javascript-size.md) and [2026-12-25-binding-size.md](../../../../docs/research/2026-12-25-binding-size.md#what-each-part-costs-a-download).
