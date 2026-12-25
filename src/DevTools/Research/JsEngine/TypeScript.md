# Writing a game's scripts in TypeScript

The engine runs `.ts` files as they are: no build step, no `.js` files, and an error names the file, line and column that you wrote. It drops the types and does not check them. Checking is the work of
`tsc --noEmit` and of the editor, and both need to know what the engine has. That is what the folder [types](types) is for.

## Setting it up

Copy the three files of [types](types) to the folder with the scripts:

| | |
|---|---|
| `tsconfig.json` | the settings below. VS Code reads it by itself |
| `engine.d.ts` | what the engine has besides the language's library: `console`, `queueMicrotask`, `Error.captureStackTrace`, `import.meta.url` |
| `timers.d.ts` | `setTimeout` and its like. The engine has them; the host makes their time pass with `Engine.Tick` (`JsGame` in Unity does) |
| `abort.d.ts` | `AbortController` and `AbortSignal`, as on the web, but a listener is a function. With `JsWeb.Events` take [web.d.ts](Modules/Web/web.d.ts) in its place |

What your host defines goes into a file of your own beside them:

```ts
// game.d.ts
declare function spawn(kind: string, x: number, y: number): number;
```

Then `npx -p typescript@5.9.3 tsc -p .` in that folder checks all scripts and writes nothing.

## The settings, and why

| Setting | |
|---|---|
| `"target": "ES2022"` | the syntax that the engine knows. `using` works in both too |
| `"lib": [..]` | the parts of the library that the engine has, one by one. `"ES2023"` alone brings `Intl`, `SharedArrayBuffer` and `Atomics` too, and leaving `lib` out brings the DOM |
| `"types": []` | an installed `@types/node` stays out, so `process` and `require` are errors here too |
| `"module": "ESNext"`, `"moduleResolution": "Bundler"`, `"allowImportingTsExtensions": true` | `import { Wolf } from "./enemy"`, `"./enemy.ts"` and `"./enemy.js"` all mean `enemy.ts`, and `"./items"` can be `items/index.ts` |
| `"isolatedModules": true` | the engine reads each file alone, as Babel and esbuild do. A type that you export again needs `export type { Unit } from "./unit"` |
| `"noEmit": true` | nothing is built |
| `"jsx": "react-jsx"` | how `.tsx` files are checked. They run in a game that has the module [Jsx](Modules/Jsx/README.md), which makes the same calls |

`strict` is a matter of taste; the engine does not care.

Big integers are there only if the host adds `JsLibrary.BigIntegers` to `EngineOptions.Libraries`; `1n` passes the check without it too. The typed arrays and `ArrayBuffer` are there only if it adds `JsLibrary.TypedArrays`. If yours does not, delete `"ES2017.TypedArrays"`, `"ES2017.ArrayBuffer"`, `"ES2024.ArrayBuffer"` and `"ESNext.Float16"`;
`tsc` still knows the old names, since they are part of ES5.

## Where tsc says yes and the engine no

- **The older decorators** (`experimentalDecorators`): those of the standard run, which TypeScript 5 has without a flag, on classes, methods, getters, setters, fields and `accessor`. A decorator on a parameter exists only in the older kind: the file is refused, with its place. `context.metadata` is there if the script sets `Symbol.metadata` first, as with tsc.
- **`import x = require("x")` and `export =`**: refused, with what to write instead.
- **`import { x } from "package"`** of npm: `tsc` finds it in `node_modules`, the engine only with the module [Packages](Modules/Packages/README.md).
- **Names of ES5 that the engine does not have**: `Intl`, and `RegExp.$1` and its like. ES5 is one file in TypeScript, so they cannot be
  left out one by one. `Tests/typescript-library.txt` has the whole list, and `Tests/typescript.sh` fails when it changes.

## Several files

The host gives the files: `ModuleLoader` gets what stands behind `from` and the name of the file that says it, and answers with a name and a text, or null. [Host/GameFiles.cs](Host/GameFiles.cs) is one for a dictionary of
texts, which finds files as `"moduleResolution": "Bundler"` says; copy it into your host. `console.log` goes where the host says.

```csharp
var runtime = new Runtime();
runtime.Console = (level, text) => Console.WriteLine(text);
runtime.ModuleLoader = new GameFiles(texts).Load;                                         // "main.ts", "items/index.ts" .. and their texts
runtime.UnhandledRejection = v => Console.WriteLine(runtime.ErrorFor(v).ScriptStack);     // File, Line and Column are there too
runtime.ImportModule("./main");
runtime.RunJobs();
```

A file runs once, however many ask for it. Files can import each other in a circle as long as none needs the other while it starts: `class B extends A` in such a circle is an error, as in Node.
A file of which only types are imported is never loaded.

| What is wrong | What the host gets |
|---|---|
| a text that cannot be read | `SyntaxError: Unexpected token ';' (combat.ts:2:23)` |
| a file that is not there | `Error: Cannot find module '../enemi' imported from a/b.ts` |
| a name that the file does not export | `SyntaxError: The requested module './enemy' does not provide an export named 'Bear' (main.ts:1:16)` |
| an error while a file starts | `Error: broken (data/rules.ts:4:28)` |

`Tests/typescript/game` is a small game in 14 files, and `Tests/typescript/game-errors.txt` has the errors.
