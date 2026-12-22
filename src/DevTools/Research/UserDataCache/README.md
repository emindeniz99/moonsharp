# Userdata identity cache

`udcache` measures `ScriptOptions.UserDataCache`: time, bytes and collections per conversion of a C# object
to Lua, and the memory and collection time of 100,000 cached objects. All modes run from one build. Cited by
[2026-12-22-userdata-identity-cache.md](../../../../docs/research/2026-12-22-userdata-identity-cache.md).

It needs the prototype on `spike/userdata-identity-cache`; no solution, test runner or Dockerfile builds it.

## Build and run

From the repository root, with a scratch folder in `WORK`:

```sh
u=src/DevTools/Research/UserDataCache
mise exec -- dotnet build -c Release $u -f net8.0 -o $WORK/net8
mise exec -- dotnet build -c Release $u -f net45 -o $WORK/net45
mise exec -- flock -o /tmp/moonsharp-heavy.lock $u/run.sh 15 dotnet $WORK/net8/udcache.dll
flock -o /tmp/moonsharp-heavy.lock $u/run.sh 15 mono $WORK/net45/udcache.exe
```

For Unity's Mono, unpack the archive the `Dockerfile` pins and pass its `bin/mono-boehm` instead of `mono`
(with `LD_LIBRARY_PATH` set to its `lib`). It looks for its class library in `lib/mono/net_4_x-linux`; if you
unpack only part of the archive, link that name to `4.5`.

`run.sh` prints the tables of the note. One case alone: `udcache typed_same 15`; its bytes and collections:
`udcache count typed_same WeakTable`. Set `DOTNET_GCgen0size=0x400000` to see gen 0 collections on a machine
with a large cache.
