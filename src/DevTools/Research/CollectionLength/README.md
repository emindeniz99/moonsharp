# How long a collection takes, and why

Cited by [2026-12-24-collection-length.md](../../../../docs/research/2026-12-24-collection-length.md). `game.lua` is what a made-up game keeps.

- `kinds [objects]`: a full collection for 100,000 objects of each kind, in the order of the memory and shuffled
- `heap`: the parts of the game one after the other
- `census [part]`: what the heap is made of, by class, with the sizes of IL2CPP; .NET only
- `frames [collections]`: the steps of the incremental collector while Lua writes to the heap; IL2CPP only

```sh
d=$PWD/src/DevTools/Research/CollectionLength
dotnet build -c Release $d -o /tmp/collectionlength
dotnet /tmp/collectionlength/collectionlength.dll $d census
```

As IL2CPP code, with `U` as in [UnityLocal](../UnityLocal/README.md). `INCREMENTAL=3` needs a folder of its own.

```sh
tools/upm/stage-local-package.sh
JOBS=4 src/DevTools/Research/UnityLocal/unity-il2cpp.sh "$U" /tmp/cl $d/Program.cs $d heap
INCREMENTAL=3 JOBS=4 src/DevTools/Research/UnityLocal/unity-il2cpp.sh "$U" /tmp/cl-inc $d/Program.cs $d frames
```

The price of write barriers: build [VmLoops](../VmLoops/README.md)' `Program.cs` the same two ways, and run `app time ops.lua game_ 1 1` of both by turns.
