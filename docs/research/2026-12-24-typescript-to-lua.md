# TypeScript on MoonSharp, by TypeScriptToLua

On 2026-12-24, on `batch/2026-12-24-m` (29817b2d). [TypeScriptToLua](https://github.com/TypeScriptToLua/TypeScriptToLua) 1.37.6 (npm, MIT)
with TypeScript 6.0.2 turns TypeScript into Lua before the game is built. Marks: [S] measured here, [C] read in the code, [U] an estimate.
Linux x64, .NET 10, 4 cores. **No Unity editor, no IL2CPP and no phone ran this.**

Again: [run.sh](../../src/DevTools/Research/TypeScript/run.sh) with a folder outside the repository, 25 seconds after the installation.

## Answer

**Yes, for game rules written by people who know TypeScript; no as the way to run existing JavaScript.** The Lua it writes runs here as in
Lua 5.2. No change of the interpreter is needed. It costs twice the time of hand-written Lua, and it is a language with the types of TypeScript
and the values of Lua: `0` and `""` are true. Nothing of it belongs in our package. Worth having is a writer of `.d.ts` files from the
registry, and later source maps in the debugger.

## 1. The language

45 small programs [S]. 28 print the same as node. For the other 17 our output has the same cause as that of real Lua 5.2 (its
WebAssembly build), but for `exceptions` (the `debug` module, below) and the text of some numbers. With target 5.5 on `feat/lua-5.5` (f1d82ee0) 25 are the same as node, and real Lua 5.5 has 23.

Same as node: classes, `super`, getters, static members, generics and mixins, generators, `Map`, `Set`, `WeakMap`, `for...of`, optional
chaining, rest and spread, destructuring, `switch`, `try`/`finally` with `return`, `break` and `continue` in it, async functions with
`finally`, enums, namespaces, tuples, `using`, an own `Error` class.

What a program sees that node does not:

| In TypeScript | Here and in Lua |
|---|---|
| `0`, `""` and `NaN` in a condition, `0 \|\| 8` | true. The compiler warns when `strict` is on |
| `typeof null`, `null` and `undefined` | both are `nil`; a field that is set to `undefined` is gone |
| **a function made in `for (let i = 0; ...)`** | **all share one `i`**: 16,16,16,16 for 0,1,4,9. `for (const x of ...)` is right. No warning |
| **an array of type `any`**, `x.p[1]` | the index is not moved by one, so it is the wrong element. No warning |
| `Promise`, `await` of what is ready | goes on at once, not after the running function; there is no event loop and no `setTimeout` |
| `-7 % 3` | 2, not -1 |
| `~5`, `x \| 0` | 4294967290: no 32-bit sign (target 5.2). With 5.5, `5.9 \| 0` is an error and `>>` is refused |
| `[3, 10, 2].sort()` | by number; `sort` does not keep the order of equal elements |
| `${[1, 2]}` | `table: 0000...` |
| `const [a, b] = iterable` | nil, unless it is an array |
| `f.call(...)` on a value of type `any`, `getOwnPropertyDescriptor` of a plain field | an error, nil |

Two are better here than in real Lua: strings are UTF-16, so `length` and `slice` of "naïve €" are those of JavaScript (`toUpperCase` is
not), and `Object.keys` gives the order in which keys were added.

The compiler refuses, with a line and a reason: `var`, labels, regular expressions, `new Array(n)`, `undefined` inside an array
literal, getters in an object literal, async generators and `for await`, `Object.freeze`, `Math.hypot`, `lastIndexOf`, `string.at`,
`array.keys`. A `#private` field ends it with an exception instead of a message; write `private`.

**`new Error("x")` needs the `debug` module.** Making one works without; turning one into text does not, because the library of
TypeScriptToLua calls `debug.getinfo` there. `new Script()` has no `debug`, on purpose. This line before the first script is enough, and
gives a script nothing [S]:

```lua
debug = debug or { getinfo = function(level) return level == 3 and {} or nil end, traceback = function(m) return m or "" end }
```

Not run: the test suite of TypeScriptToLua. It is not in the npm package, and this session reads no other repository.

**Found in the interpreter:** `tostring(1e21)` is `1E+21` in a Lua 5.2 script, also with `..`; Lua writes `1e+21`, as `string.format` and our
Lua 5.5 do.

## 2. Calls to C\#

18 kinds of use through generated bindings, all right [S] but for `instanceof` with a C# type, which is an error:
constructor, method, property, optional parameter, static members, list, dictionary, `out`, callback, stored handler of an event, enum, struct with an
operator, null, a delegate as a global. The declarations are in [game.d.ts](../../src/DevTools/Research/TypeScript/game.d.ts).

The settings that fit our userdata:

- `/** @noSelfInFile */` at the top of the `.d.ts`. Methods of a class are still called with a colon, which a method of C# needs. Global
  functions and callbacks get no hidden first argument.
- `"noImplicitSelf": true` in `tsconfig.json`, so that functions of the scripts have none either, and C# calls `update(dt)`. Without it C# must
  pass nil first, and a stored handler gets its arguments moved by one; the compiler reports the second.
- `this: void` for static methods and for `add` and `remove` of an event: they are called with a dot.
- `/** @customConstructor Player.__new */` for `new Player()`. `LuaMultiReturn` for `out`, `LuaTable` for a dictionary, `LuaAdditionMethod` for an operator.

**A writer of `.d.ts` files:** the LuaCATS generator has 924 lines. Which types, members, overloads and documentation there are is the same
question for both; the text and the names of types differ. About 300 to 400 lines and two to three days with tests, if the walk is
shared first [U]. The hidden first argument is the reason to generate: by hand, each of the rules above is one more thing to get wrong.

## 3. Errors and debugging

- **Error positions work today, in C#** [S]. `InterpreterException.Line` and each `WatchItem.Location` of `CallStack` with the `.map` file of the compiler give
  `src/game/unit.ts:9` and the callers. Reading a source map takes about 15 lines (`SourceMap` in [Program.cs](../../src/DevTools/Research/TypeScript/host/Program.cs)).
- **`sourceMapTraceback` does not help.** It replaces `debug.traceback`, so it needs the `debug` module and fails without it when the file loads, and it looks for
  `file.lua:12`, while MoonSharp writes `file.lua:(12,3-9)`. The message that a player sees does not go through it.
- **The VS Code debugger shows the Lua file.** VS Code does not apply source maps for a debugger; the debug server must. It would read
  `x.lua.map` beside a source, and translate where it takes breakpoints and where it gives frames (`ScriptDebugSession.cs:435`, `:488`, `:505`) and steps
  over lines without a source. Three to five days [U]. The Lua is close to the TypeScript, with its names, so it can be debugged meanwhile.

## 4. Cost

The nine game programs, written as a TypeScript programmer would, against the Lua ones, same results. Medians of 12, ns for one round; two more runs gave 1.95 and 1.98 [S]:

| | Lua | TypeScript | | Bytes, Lua | Bytes, TypeScript |
|---|---:|---:|---:|---:|---:|
| entities | 6,740 | 9,405 | 1.40 | 91 | 105 |
| vectors | 669 | 1,243 | 1.86 | 946 | 946 |
| particles | 6,339 | 11,415 | 1.80 | 53 | 53 |
| path | 123,335 | 224,278 | 1.82 | 65,651 | 98,147 |
| events | 617 | 975 | 1.58 | 1 | 1 |
| inventory | 6,037 | 9,719 | 1.61 | 10,624 | 11,568 |
| results | 201 | 588 | 2.93 | 0 | 448 |
| behaviour | 505 | 1,177 | 2.33 | 1 | 435 |
| parse | 1,793 | 5,296 | 2.95 | 1,368 | 1,768 |
| **together** | | | **1.96** | | |

On `feat/lua-5.5` it is 1.96 too. Where the time goes: `for (let i = 0; ...)` becomes a `while` loop, an index gets `+ 1`, `new` is two calls,
`split`, `filter` and `map` are functions of the library in Lua, and a function that returns `[a, b]` makes a table. `$multi(a, b)` returns two
values: `results` then takes 1.04 times the time of Lua and makes no garbage.

The library is 89 KB. A `Script` that loads it holds 1,179 KB, against 50 KB for an empty one, and it takes 7 ms to compile on this machine. With
`"luaLibImport": "require-minimal"` only what is used goes in: 12 KB and 1 ms for the nine games. Use that.

## 5. The first day of a Unity user

1. Install Node; in a folder `Scripts~` beside `Assets`: `npm install typescript-to-lua typescript@6.0.2 @typescript-to-lua/language-extensions`.
2. Copy `tsconfig.json` and `src/` of [sample](../../src/Tools/MoonSharp.LuaCats.Tests/typescript/sample).
3. `npx tstl --watch`: each time you save, it writes one `game.lua` into `Assets/Resources/MoonSharp/Scripts`.
4. Write your types into `game.d.ts` by hand (since then: `moonsharp-luacats --typescript`).
5. In C#, as for any Lua file:

```csharp
script.Globals["player"] = player;
var update = script.DoFile("game.lua").Table.Get("update").Function.ToDelegate<Action<float>>();
```

The sample compiles, and its Lua (1.2 KB) ran here with a table in place of the C# object [S]. One file (`luaBundle`) avoids that
`UnityAssetsScriptLoader` knows a script by its file name only, so that two `index.ts` would be one.

**Since then:** the writer, the page [typescript.md](../typescript.md) and the small `e` of numbers are done. The writer found one more rule: a
function in a property or a table needs `this: void`, or it is called with a colon in spite of `@noSelfInFile`.

**Missing on our side** at the time, in this order: the writer of `game.d.ts`; a line in the documentation on `debug`; source maps for error messages, then in the debugger.
