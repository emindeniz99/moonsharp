# TypeScript's own test cases against our engine

`cases.sh` runs the folders `tests/cases/conformance` and `tests/cases/compiler` of TypeScript 5.9.3: 11,370 cases with 14,338 `.ts` files. It takes about half a minute with 4 cores; the first time it downloads the cases
and asks the judge, which takes three minutes more. The result by folder is in [cases.md](cases.md), and what fails today in `expected.txt`. The script ends with 1 when something else fails.

```sh
Tests/typescript-cases/cases.sh                          # builds the host and compares with expected.txt
Tests/typescript-cases/cases.sh --only enums --show 100  # the cases with this in their name
Tests/typescript-cases/cases.sh --shorten                # after a repair: takes it out of expected.txt and writes cases.md
```

**Read.** The judge is the parser of the package `typescript`. What it takes ours has to take, and what it refuses ours has to refuse. A type error is no syntax error, so a case full of them has to be read. Some syntax
errors only TypeScript's checker finds, with the numbers 1000 to 1999 and 2369; those files, and those that V8 refuses, may be refused by ours too, or not.

**As in Node.** The case runs in our engine as it is, and in Node after `transpileModule` for ES2022. Both have to end alike: it ran, it waits, it is endless, or the same kind of error. Then they have to say the same: what
`console` prints, rejections that nobody handles, and at the end of each file the names at its top with their values, two levels deep: members and their order, getters, names and parameters of functions. Most cases define
things and call nothing, so the table counts apart those that have types only and those that only define.

**JSX** runs with the module [Jsx](../../Modules/Jsx/README.md) and a `react` that notes the calls, in the form that the case asks for.

**Not run, only read**, with the numbers in cases.md: JavaScript files, the older decorators, CommonJS, packages in `node_modules`, options that give the code another meaning, declarations only, and files with a syntax error.

**Broken** is an exception of .NET, the end of the process, or 10 seconds without an answer.

What fails, by cause: `BigInt64Array`, `Intl`; `enum`s and imports with errors in their types, where `transpileModule` makes something else of them.
Class text differs on purpose: `String(C)` is the TypeScript as written.
