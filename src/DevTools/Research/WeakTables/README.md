# What a weak table can rely on

For [2026-12-24-weak-tables.md](../../../../docs/research/2026-12-24-weak-tables.md). One program without MoonSharp: entries of a table are taken out for
one blocking collection, as ephemerons, and put back when their key lives. It prints which are left, the time of that and what a weak read costs. The
argument is the number of other objects in the heap. "WRONG" for one dropped chain on IL2CPP is chance: an old word on the stack held a link.

```sh
cd src/DevTools/Research/WeakTables
dotnet run -c Release -- 500000                                                # .NET 10
dotnet publish -c Release -r linux-x64 -p:NativeAot=true -o /tmp/weak && /tmp/weak/WeakTables 500000
mcs -optimize -langversion:latest -out:/tmp/weak.exe Program.cs && mono /tmp/weak.exe 500000    # Mono
ARCH=x64 ../UnityLocal/unity-il2cpp.sh UNITY_DATA_DIR OUT "$PWD/Program.cs" 500000         # IL2CPP
```
