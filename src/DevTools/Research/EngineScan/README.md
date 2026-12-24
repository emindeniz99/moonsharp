# Six programs on our engines and real Lua

What `docs/research/2026-12-24-unity-scripting-scan.md` measured. `w.lua` holds the programs and runs on Lua 5.1 to 5.5.

- `P.cs` and `app.csproj`: the host for this library, on .NET 10 and Mono. Put `MoonSharp.Interpreter.dll` (Release, netstandard2.0) into
  `../msdll/` and run `dotnet run -c Release -f net10.0 -- w.lua`.
- `luahost.c`: runs the same file on a `libxlua` library: `cc luahost.c -ldl -o luahost && ./luahost libxlua.so w.lua`.
- Real Lua: `lua w.lua`.

`results.tsv` has every round, taken on a busy machine. `cnt-base.txt` and `cnt-nocount.txt` compare machine instructions with and without
the instruction counting of the loop.
