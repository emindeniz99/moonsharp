# SourceMaps

When a bundler or a minifier made a script, errors, profiles, the debugger and [the count of objects](../../Heap.md) name the file, the line and the function that a person wrote. A [module](../README.md):

```cs
var engine = new Engine(new EngineOptions { Libraries = { JsSourceMaps.Library }, ModuleLoader = Load });
engine.Run(bundle, "dist/game.js");
```

```
without:  RangeError: wolf had 0 (dist/game.js:1:131)          with:  RangeError: wolf had 0 (src/enemy.ts:14:10)
              at r.hit (dist/game.js:1:131)                              at Enemy.hit (src/enemy.ts:14:10)
              at i (dist/game.js:1:336)                                  at attack (src/main.ts:12:18)
```

`.ts`, `.tsx` and `.jsx` files need none of this: the engine reads them itself, and the places are those of the file.

- **Where the map is:** the last line of the script says it, `//# sourceMappingURL=`. The map can be in that line as `data:`, which `esbuild --sourcemap=inline` and `tsc --inlineSourceMap` write. Or it is a file, and
  `EngineOptions.ModuleLoader` is asked for `./game.js.map` with the script `dist/game.js` as the one that asks. In Unity's editor `JsGame` finds the file beside the script. A finished game has no such file, so take `data:` there
  or a loader of your own; a map is 3 to 6 times as large as a minified script.
- **When it is read:** when somebody asks for a place. That is the first exception that C# gets or `error.stack` that a script reads, the end of a profile, or a debugger that connects. A script whose errors nobody looks at costs nothing,
  and what runs is the same code as without the module (the nine games: 0.005% more instructions). A map of 5 MB with a million places was read in 30 ms (.NET 10, x64) and keeps 1 MB beside its text; a search takes a microsecond. It goes when its script does.
- **What it changes:** `FileName`, `Line`, `Column`, `Message` and `ScriptStack` of a `JsException`, `error.stack`, `console.trace`, links in Unity's Console, both forms of `JsProfile`, and in the debugger breakpoints, steps, the stack and
  the text of a file that the editor does not have. The debugger takes breakpoints in the files of the map and those in the bundle.
- **The names of files** are those of the map, beside the map: `../src/enemy.ts` of `dist/game.js.map` is `src/enemy.ts`. `webpack://game/./src/enemy.ts` is `src/enemy.ts` too.
- **A map that is missing or broken** changes nothing: the place is that of the script, and nobody is told. The same goes for code that the bundler added. Such code is not a stop for a step.

**As [bytecode](../../Bytecode.md)** a script needs `JsBytecode.Source` for its map, since the place in the text is what a map knows. `EngineOptions.Cache` keeps the text, so there all is the same.

**Not there:** the variables in the debugger have their short names; an error in the syntax of a bundle has the place in the bundle; what `new Function` makes has no map; the message of an error keeps the short names (`e.x is not a
function`), as in Node.

## What it costs

With the tick a game downloads 18 KB more at the stripping level High, 14 KB at Minimal. Without it a finished game has 652 bytes of machine code more than before the module, at Minimal: a stack also looks whether a
script has given a function another name, and the loader is asked in a method of its own.

## Against Node

`Tests/random.sh` makes random programs of several TypeScript files, 7 scripts of each: esbuild 0.28.2 in six ways (a bundle, minified, `keepNames`, for ES2015, without the sources, in short lines) and TypeScript 5.9.3 file by file, with
maps in the script and beside it. 3,220 scripts printed 455,000 lines of stacks: each place is that of `node --enable-source-maps` (22.24). Names differ in one line of 25, where ours is that of the declaration in the source: Node has the
name of a parameter for `const f = value => ..`, the short name for `new C`, and does not look at the map in the last call of a stack. For a function without any name Node can have that of its parameter, and we have none.

## Tests

`Tests/check.sh` runs what needs no Node: the cases of `Host.cs`, which also compares 200,000 searches in random maps with a search that looks at each place; broken maps (`Broken.cs`; 40,000 of them gave the error of the script and
nothing else, the longest in 0.1 s); and `debugger.py`, an editor that steps through `bundle/`. `Tests/faults.py` plants the 23 faults of `faults.txt`.
