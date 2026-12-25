# TypeScript

This is about the JavaScript engine in [src/DevTools/Research/JsEngine](../src/DevTools/Research/JsEngine/README.md), which is research and not part of a release. MoonSharp itself runs Lua.

- **What runs:** `.ts` files as they are, without a build step. The engine drops the types while it reads the file, and an error names the file, line and column that you wrote.
- That includes all types and generics, `enum`, `namespace`, parameter properties, `satisfies`, `import type`, `accessor`, and the decorators that TypeScript 5 has without a flag.
- **How sure that is:** of TypeScript 5.9.3's own test cases, 99.4% are read as TypeScript reads them, and 98.9% of those that can run print what they print in Node ([table](../src/DevTools/Research/JsEngine/Tests/typescript-cases/cases.md)).
- **What is refused, with its place:** decorators on parameters, `import x = require()`, `export =`, and JSX.
- **What behaves differently:** a decorator written for `experimentalDecorators` gets a value and a context, not a target and a key. On anything but a parameter the engine sees that only when it runs.
- **Types are not checked:** `let n: number = "no"` runs, and `n` is a text. This is so in Node, esbuild and Babel too.
- **Why not:** the types have no effect on what a program does, so a player's device would pay for a check whose result only the author can use.
- The checker is also large: `tsc` is 6 MB of JavaScript, the whole engine 0.8 MB. It has no specification, so a second one would disagree with the editor.
- **What to do instead:** let the editor and `tsc --noEmit` check the scripts, on your machine and in CI. A `tsconfig.json` and the types of what the engine has are ready to copy.
- **How:** [Writing a game's scripts in TypeScript](../src/DevTools/Research/JsEngine/TypeScript.md).
