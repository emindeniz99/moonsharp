# Lua in the browser: an editor with tests

For somebody who wants to write and test a game's scripts in an admin panel or another web page. The playground of the browser host is a working example:
it has the editor, the errors, the completion and the tests, in about 1,300 lines of TypeScript that you can take. It is a trial, not a package with a stable interface.

```sh
cd src/Hosting/browser
dotnet workload install wasm-tools --version 10.0.402
npm ci && npm run build && dotnet publish -c Release
node test/serve.mjs bin/Release/net10.0/publish/wwwroot ../fixtures   # http://127.0.0.1:8080/
```

Choose the sample "a game's rule, with tests".

## What it does

- **Editor.** Monaco, the editor of VS Code, with its colours for Lua.
- **Errors while typing.** 300 ms after the last key the text is compiled in a Web Worker. A syntax error has a red mark and a line below the text. An error of a
  run marks its line too.
- **Completion, hover, help for a call.** For Lua's library, for the names of your game, and for the variables of the script.
- **Tests.** A list of cases with input, expected result and limits. Each is green, or red with the difference. A script without an end is stopped by the suite's
  limits, or by the button Stop.

Scripts run in the page, on the same interpreter as in the game. Nothing is sent to a server, so saving a script is up to your page.

![The editor with a rule of a game: an "end" is missing, the line below has a red mark, and its text is under the editor](images/browser-editor.png)

![The tab Tests with the suite, and six cases of which one failed: expected 40, got 30](images/browser-editor-tests.png)

## What it cannot do

- **Call the game's C# classes.** There is no Unity in the page. A script that says `player:Heal(20)` needs a stand-in: a Lua table with the methods that the rule calls. A test then
  shows that the rule is right, and not that the real `Heal` does what the stand-in does. The next section has an example.
- **Check types.** Completion follows variables, `---@param`, `---@type`, fields, calls and loops over lists. It does not say that `player.Helth` is wrong, nor does it know what a function of
  the script returns. In an editor on a computer [lua-language-server](luacats.md) does both with the same files. We found none for Lua that runs in a browser (npm, 2026-12-25).
- **Phones and tablets.** Monaco does not support them. There the page has a plain text box, with errors and tests and without completion.
- **Step through a script.** There is no debugger in the page.
- **Say how fast a script is on a phone.** WebAssembly has another speed. An instruction limit counts the same everywhere, a time limit does not.

## Tests that run everywhere

A suite is a JSON file, and its scripts lie beside it. [The format](../src/Hosting/fixtures/README.md#suite-format) is the one of MoonSharp's own tests:

```json
{
  "suite": "healing",
  "context": { "instructionLimit": 1000000, "timeLimitMs": 1000, "memoryLimit": 16777216 },
  "modules": {
    "healing": "scripts/healing.lua",
    "healing_standins": "scripts/healing_standins.lua",
    "healing_test": "scripts/healing_test.lua"
  },
  "cases": [
    { "name": "a low player gets 20", "module": "healing_test", "function": "help",
      "args": [{ "Health": 10 }, "patrol"], "expect": { "healed": 20, "health": 30 } }
  ]
}
```

Three scripts have three tasks:

| File | Task | In the game |
|---|---|---|
| [healing.lua](../src/Hosting/fixtures/scripts/healing.lua) | the rule, which calls `player:IsAlive()` and `player:Heal(20)` | the same file |
| [healing_standins.lua](../src/Hosting/fixtures/scripts/healing_standins.lua) | a player as a Lua table with those two methods | not there |
| [healing_test.lua](../src/Hosting/fixtures/scripts/healing_test.lua) | makes a player from JSON, calls the rule, gives JSON back | not there |

The same files run in three places. The suite is part of MoonSharp's own tests, so CI runs it in all three:

- **In the page:** the tab Tests.
- **On a build machine,** with the exit code 1 when a case fails:

  ```sh
  dotnet build -c Release src/Hosting/MoonSharp.Hosting.Cli
  dotnet src/Hosting/MoonSharp.Hosting.Cli/bin/Release/net10.0/moonsharp-host.dll test src/Hosting/fixtures/healing.suite.json
  ```

- **In a Java backend:** [`FixtureConformanceTest`](../src/Hosting/java/client/src/test/java/org/moonsharp/hosting/FixtureConformanceTest.java) reads the file and runs it on a `MoonSharpHost`. It is code of our tests and not a part of the client: copy what you need.

## The names of your game

`moonsharp-luacats` writes [LuaCATS files](luacats.md) from the types that your game registers. `api.mjs` makes one JSON file of them and of Lua's library:

```sh
cd src/Hosting/browser
npm run build:ts
node api.mjs game.json api/library.lua ../../Tools/MoonSharp.LuaCats.Tests/expected   # your folder in place of the last
```

Put it on your server and give it to the editor, as `know` in `ts/playground.ts` does. The generated folder has `_stdlib.lua`, with the global functions that your script has. `api/library.lua` adds
`string`, `table`, `math`, `coroutine` and `utf8` of Lua 5.5. Where your scripts have fewer, such as no `load`, take the lines out.

## What to take

| File in `src/Hosting/browser` | What it is |
|---|---|
| `ts/moonsharp.ts`, `ts/worker.ts`, `ts/worker-client.ts` | MoonSharp in the page and in a Web Worker ([hosting.md](hosting.md#browser-notes)) |
| `monaco/monaco.ts`, `build.mjs` | the editor as one file, with only the parts of Monaco that Lua needs |
| `ts/editor.ts`, `ts/checker.ts` | the text box until the editor is there; the check while somebody types |
| `ts/luacats.ts`, `ts/language.ts`, `api.mjs` | the names: read, complete, explain. No part of Monaco in them |
| `ts/fixtures.ts`, `ts/tests.ts` | run a suite |

A page that uses Monaco already takes `ts/language.ts` and the three providers at the end of `monaco/monaco.ts`.

**For an admin panel:**

- A script that somebody writes there runs for all players. Who may save one, and who looks at it first, is a question for your server. It should also run the tests again: the page can be changed by whoever has it open.
- Players' own scripts need the limits of [safe-scripts.md](safe-scripts.md), in the page too.
- A content security policy that works, tried in Chromium: `default-src 'self'; script-src 'self' 'wasm-unsafe-eval'; style-src 'self' 'unsafe-inline'; img-src 'self' data:`.
  Without the first exception nothing runs. The other two are for Monaco's styles and its red marks.
- `npm audit` names DOMPurify inside Monaco 0.58.0. The two reports are about its option `SAFE_FOR_TEMPLATES`, which Monaco does not use.

## Size

What a page downloads, compressed with brotli as `dotnet publish` prepares it, 2026-12-25:

| | Bytes |
|---|---:|
| MoonSharp and the page, before a script can run | 1,379,686 |
| Monaco, after that: 722 KB of code, 80 KB for its worker, 20 KB of styles, 155 KB for its icons (`dotnet publish` does not compress the font) | 977,289 |
| Lua's library for completion; with the names of a small game | 2,118; 3,336 |

In Chromium on a desktop, from a server on the same machine, a script can run after 0.3 s and the editor is there after 0.6 s. A cache serves later visits. The check while typing and a run of
the tests each have a Web Worker with a runtime of its own, from the same files.

