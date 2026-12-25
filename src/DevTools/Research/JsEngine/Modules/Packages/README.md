# Packages of npm

Packages as `npm install` leaves them, without a bundler: `import { produce } from "immer"` finds the file in the folders `node_modules` as Node.js does, and files of CommonJS run, with `require` and `module.exports`. A
[module](../README.md) of the engine. It opens no file itself: two functions of the host say which files there are and what is in them.

```cs
var packages = new JsPackages(path => File.Exists(path), path => File.ReadAllText(path));
var engine = new Engine(new EngineOptions { Libraries = { packages.Library } });
engine.Import("./main.ts");
```

If the host has a `ModuleLoader`, it is asked first, and it alone answers for the game's own files; those in `node_modules` find each other without it. `packages.NodeEnv` is what a package reads as `process.env.NODE_ENV`: `"production"`, or
`"development"` for the warnings of React. `packages.Conditions` are more words for `"exports"` in a package.json, such as `"browser"`.

## A game needs few of the files

`Collect` gives those that the scripts reach, with their text. Nothing runs for it:

```cs
IDictionary<string, string> files = packages.Collect(engine, new[] { "./main.ts" }, mistakes); // when you build
var small = new JsPackages(files.ContainsKey, path => files[path]);                            // in the game
```

| | in `node_modules` | reached |
|---|---:|---:|
| rxjs, for a script with `import * from "rxjs"` | 4,592 KB | 337 KB |
| Preact with its hooks | | 39 KB |
| React 19.3 with react-reconciler | | 497 KB; 899 KB for `"development"` |

It follows `import`, and `import()` and `require()` with a text in quotes. `if (process.env.NODE_ENV === "production") .. else ..` at the top of a file is followed on the side that holds. A name that is made while the script runs,
`require("./locale/" + name)`, nobody can see: import such a file yourself in a script. The Unity package does all this by itself: [Unity/README.md](../../Unity/README.md#jsx-and-packages-of-npm).

**The licence of a package goes with it.** Most ask that its text comes with every copy, and `LICENSE` files are not among those that scripts reach. A list of them for a game's credits is up to you.

## Which file, and what it exports

The rules are those of Node.js 24: `exports` with its conditions and patterns, `imports`, `main`, folders with an `index`, a package that imports itself by name. `import` and `require` can get different files of one package. Beyond Node:

- `import "./a"` finds `a.js` and `a/index.js` also in a module, where Node wants the whole name, and the endings of TypeScript outside of `node_modules`. If `main` finds nothing, `module` counts, which only bundlers read.
- A `.js` file of which no package.json says what it is, is CommonJS if it can be. If it has `import` or `export`, it is a module, also where the package.json says `commonjs`: some packages have such files for bundlers.
- **`import x from` a file of CommonJS** is its `module.exports`. If a compiler made the file from a module and noted that with `__esModule`, it is `exports.default`, as with bundlers and TypeScript; but in a `.mjs` file, or in a
  package with `"type": "module"`, it is `module.exports`, as in Node.
- **Any name can be imported from CommonJS.** Node guesses the names from the text before it runs and refuses the others. Here the names are those that are there when the file has run, and one that is missing is a `SyntaxError` just before the
  importing file would run.
- `require` of a module works, as in Node 22 and later, unless it waits with `await` at its top.
- A `.json` file can be imported without `with { type: "json" }`, also one that the `ModuleLoader` gives.

**Not there:** what belongs to Node itself, `fs`, `path`, `crypto` and so on. Such an import is an error that says so, and a `require` in a `try` lets the package go on without. `process` has only `env.NODE_ENV`, and `global` is the global
object. Links in `node_modules`, which `pnpm` makes, are not followed to where they lead: `npm install`, or `pnpm install --node-linker=hoisted`. Native addons (`.node`) and WebAssembly cannot run.

An `exists` or `read` that throws comes out of `Import` as it is, and the next `Import` begins again. Text of packages counts for `MemoryLimit`, and their code for `TimeLimitMs`.

From a new engine to the first screen of the app in [Tests/Screen](Tests/Screen), in ms, on x64 with 4 cores; a phone is slower. `screen PACKAGES react time` measures it:

| | React | Preact |
|---|---:|---:|
| IL2CPP (Unity 2022.3.62f3, `-O3`), the first time | 49 | 25 |
| the thirtieth | 24 | 10 |
| .NET 10, the first time, when it compiles the engine too | 218 | 179 |
| the thirtieth | 32 | 15 |

## Tests

```sh
Tests/packages.sh dotnet out/app.dll     # with Node.js 24: 33 lines of modules that import each other, wrong packages, what Collect finds, 400 random packages, and the two apps below
../../Tests/packages/run.py -- dotnet out/app.dll   # 23 packages of npm by require, by import, without the condition "node", and with the files of Collect alone, against Node
../faults.py Packages                    # 21 planted faults, which the tests have to notice: a minute
```

The random packages ask 48 questions each, "which file is this specifier", of Node's `import.meta.resolve` and `require.resolve`. Of 289,296 none differed; about 7,000 only ours finds, by the first point above.

**[Tests/Screen](Tests/Screen)** is one app in `.tsx`, with state, effects, context, `memo`, keys and an error boundary, on Preact and on React with a renderer of its own. Both draw on boxes that are C# objects
(`Box.cs`), and a click there runs the handler of the script. `app/preact.tsx` gives Preact the few members of a document that it uses, and `app/react.tsx` is a renderer for react-reconciler: copy the one that you need for a
UI of your own. Its ten screens are the same on both, also as an IL2CPP program: `Tests/Screen/il2cpp.sh DATA OUT`, then `Tests/Screen/screen.sh OUT/app`.
