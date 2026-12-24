# What a Script keeps of the chunks it compiled

Loads many different chunks into one `Script`, once with the functions held and once without, and prints for each
chunk the bytes that stay after a full collection and what the memory limit counts. Also the time to load and run the
first and the last tenth, a full collection at the end, and the time and memory of a `Script` per chunk instead.

Cited by [2026-12-24-chunk-code-structs.md](../../../../docs/research/2026-12-24-chunk-code-structs.md). The parts of a
chunk in [2026-12-23-chunk-memory.md](../../../../docs/research/2026-12-23-chunk-memory.md) are from this folder at `f3093699`,
which read the fields of the interpreter then.

```sh
mise exec -- dotnet build -c Release -f net8.0 src/DevTools/Research/ChunkGrowth -o /tmp/chunks
mise exec -- dotnet /tmp/chunks/ChunkGrowth.dll 1000     # chunks per row, default 2000
```
