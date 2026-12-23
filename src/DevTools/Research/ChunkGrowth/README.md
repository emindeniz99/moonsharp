# What a Script keeps of the chunks it compiled

Loads many different chunks into one `Script` and prints, per chunk, the bytes that stay after a full
collection: source text, source locations, inline caches and code (each part is taken away by reflection and
the heap measured again). Also the time to load and run the first and the last tenth, a full collection at the
end, and the time and memory of a `Script` per chunk instead.

Cited by [2026-12-23-chunk-memory.md](../../../../docs/research/2026-12-23-chunk-memory.md).

```sh
mise exec -- dotnet build -c Release -f net8.0 src/DevTools/Research/ChunkGrowth -o /tmp/chunks
mise exec -- dotnet /tmp/chunks/ChunkGrowth.dll 1000     # chunks per row, default 2000
```
