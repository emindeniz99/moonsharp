# JSX

Elements such as `<Button color="red">Buy</Button>` in files whose name ends in `.jsx` or `.tsx`, as a [module](../README.md). The parser reads them and makes the calls that TypeScript 5.9 writes for them; no other JavaScript
text is made, so an error has the line and column that you wrote. What the calls do is up to a library such as React or Preact, or to forty lines of your own.

```cs
var engine = new Engine(new EngineOptions { Libraries = { JsJsx.Library }, ModuleLoader = .. });
engine.Import("./menu.tsx");
```

| | `<a b="1">{x}</a>` is | |
|---|---|---|
| `JsJsx.Library` | `jsx("a", { b: "1", children: x })`, with `import { jsx } from "react/jsx-runtime"` | TypeScript's `"jsx": "react-jsx"`. Only in modules, since a script cannot import |
| `JsJsx.From("preact")` | the same, from `"preact/jsx-runtime"` | `"jsxImportSource": "preact"`. A path does too: `From("./ui")` imports `"./ui/jsx-runtime"` |
| `JsJsx.Classic("h", "Fragment")` | `h("a", { b: "1" }, x)` | the older `"jsx": "react"` with `"jsxFactory"`. Without arguments `React.createElement`. The name is one that the file knows. In scripts of `Engine.Run` too, if their file name is given: `Run(code, "menu.jsx")` |

A file can choose for itself, in a comment before its first line of code: `/** @jsxImportSource preact */`, `/** @jsxRuntime classic */`, `/** @jsx h */` and `/** @jsxFrag Fragment */`.
**In Unity** that comment is the way, because the editor, the build and the game then agree: [Unity/README.md](../../Unity/README.md#jsx-and-packages-of-npm).

Without the module, and in a `.js` or `.ts` file, an element is a mistake in the syntax whose message says which of the two it is. TypeScript's `<T>x`, a cast, is not in `.tsx`, as with TypeScript: `x as T`. A function with a type
parameter is `<T,>(x: T) => x` there.

## What differs from TypeScript

- `async <T>(a: T) => a` in `.tsx` is a function here; TypeScript refuses it.
- `<a-b.c />` is refused. TypeScript takes it and writes `a - b.c`.
- A page that nests deeper than 66 elements in one expression is an error, "The script nests too deep"; 39 with a `{..}` between each two. A component of its own begins anew.
- Attributes are not checked: that is the work of `tsc` and of the code editor.

## Tests

```sh
Tests/jsx.sh dotnet out/app.dll          # 30 files by hand, random ones and wrong ones against TypeScript's transpileModule and Node 24: SEEDS=2000 FROM=1
../faults.py Jsx                         # 18 planted faults, which the tests have to notice: a minute
```

TypeScript's own cases with JSX are in [typescript-cases](../../Tests/typescript-cases/README.md): all 115 that can run give the same values. In 12,000 random files none differed.

`cases.txt` has the files by hand and `errors.txt` the wrong ones with their messages. The random files compare objects with sorted names, because V8 puts a getter behind a spread at another place than the standard says.
