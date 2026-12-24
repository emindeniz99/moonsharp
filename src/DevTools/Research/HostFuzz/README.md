# The JSON hosts under odd input

Two scripts for [the note of 2026-12-24](../../../../docs/research/2026-12-24-errors-and-hosts.md). They need Python 3 and a
built CLI:

```sh
mise exec -- dotnet build -c Release src/Hosting/MoonSharp.Hosting.Cli
h=src/Hosting/MoonSharp.Hosting.Cli/bin/Release/net10.0/moonsharp-host.dll
python3 src/DevTools/Research/HostFuzz/worker.py $h          # broken requests, scripts that spoil or exhaust a context, locales
python3 src/DevTools/Research/HostFuzz/json_fuzz.py $h 1 4000 # the two JSON readers against Python's
```
