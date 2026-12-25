# Our engine and the test cases of TypeScript

Made by `cases.sh`; [README.md](README.md) says what the columns mean.

| Folder | Cases | Read | | To run | As in Node | | of them: types only | only define | Broken |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| **all** | 11370 | 11308 | 99.4% | 8799 | 8696 | 98.8% | 507 | 3453 | 0 |
| **compiler** | 6130 | 6100 | 99.5% | 4975 | 4917 | 98.8% | 333 | 2022 | 0 |
| **conformance** | 5240 | 5208 | 99.3% | 3824 | 3779 | 98.8% | 174 | 1431 | 0 |
| conformance/Symbols | 8 | 8 | 100.0% | 8 | 8 | 100.0% | 0 | 5 | 0 |
| conformance/additionalChecks | 1 | 1 | 100.0% | 1 | 1 | 100.0% | 0 | 0 | 0 |
| conformance/ambient | 22 | 22 | 100.0% | 16 | 16 | 100.0% | 11 | 0 | 0 |
| conformance/async | 184 | 184 | 100.0% | 129 | 129 | 100.0% | 0 | 116 | 0 |
| conformance/asyncGenerators | 3 | 3 | 100.0% | 3 | 3 | 100.0% | 0 | 2 | 0 |
| conformance/classes | 459 | 457 | 99.5% | 371 | 370 | 99.7% | 7 | 193 | 0 |
| conformance/constEnums | 9 | 8 | 88.8% | 9 | 8 | 88.8% | 0 | 1 | 0 |
| conformance/controlFlow | 54 | 54 | 100.0% | 51 | 51 | 100.0% | 0 | 25 | 0 |
| conformance/declarationEmit | 23 | 23 | 100.0% | 18 | 18 | 100.0% | 2 | 10 | 0 |
| conformance/decorators | 87 | 85 | 97.7% | 1 | 1 | 100.0% | 1 | 0 | 0 |
| conformance/directives | 4 | 4 | 100.0% | 3 | 3 | 100.0% | 0 | 0 | 0 |
| conformance/dynamicImport | 71 | 71 | 100.0% | 59 | 59 | 100.0% | 0 | 26 | 0 |
| conformance/emitter | 13 | 13 | 100.0% | 13 | 13 | 100.0% | 0 | 10 | 0 |
| conformance/enums | 14 | 14 | 100.0% | 12 | 12 | 100.0% | 0 | 1 | 0 |
| conformance/es2016 | 1 | 1 | 100.0% | 1 | 1 | 100.0% | 0 | 0 | 0 |
| conformance/es2017 | 12 | 12 | 100.0% | 12 | 12 | 100.0% | 0 | 1 | 0 |
| conformance/es2018 | 4 | 4 | 100.0% | 3 | 3 | 100.0% | 0 | 0 | 0 |
| conformance/es2019 | 11 | 11 | 100.0% | 10 | 9 | 90.0% | 2 | 1 | 0 |
| conformance/es2020 | 15 | 15 | 100.0% | 14 | 14 | 100.0% | 0 | 1 | 0 |
| conformance/es2021 | 12 | 12 | 100.0% | 12 | 12 | 100.0% | 0 | 5 | 0 |
| conformance/es2022 | 7 | 6 | 85.7% | 6 | 6 | 100.0% | 0 | 0 | 0 |
| conformance/es2023 | 2 | 2 | 100.0% | 2 | 2 | 100.0% | 0 | 0 | 0 |
| conformance/es2024 | 3 | 3 | 100.0% | 3 | 3 | 100.0% | 0 | 0 | 0 |
| conformance/es5 | 1 | 1 | 100.0% | 1 | 1 | 100.0% | 0 | 1 | 0 |
| conformance/es6 | 1039 | 1039 | 100.0% | 887 | 885 | 99.7% | 11 | 372 | 0 |
| conformance/es7 | 45 | 45 | 100.0% | 36 | 36 | 100.0% | 0 | 2 | 0 |
| conformance/esDecorators | 109 | 107 | 98.1% | 97 | 96 | 98.9% | 0 | 6 | 0 |
| conformance/esnext | 2 | 2 | 100.0% | 2 | 2 | 100.0% | 0 | 0 | 0 |
| conformance/expressions | 376 | 375 | 99.7% | 338 | 333 | 98.5% | 1 | 74 | 0 |
| conformance/externalModules | 225 | 223 | 99.1% | 102 | 97 | 95.0% | 7 | 26 | 0 |
| conformance/functions | 18 | 18 | 100.0% | 15 | 15 | 100.0% | 0 | 8 | 0 |
| conformance/generators | 15 | 15 | 100.0% | 15 | 15 | 100.0% | 0 | 13 | 0 |
| conformance/importAssertion | 5 | 5 | 100.0% | 2 | 2 | 100.0% | 1 | 0 | 0 |
| conformance/importAttributes | 10 | 8 | 80.0% | 6 | 3 | 50.0% | 2 | 3 | 0 |
| conformance/importDefer | 17 | 14 | 82.3% | 11 | 8 | 72.7% | 2 | 3 | 0 |
| conformance/interfaces | 66 | 65 | 98.4% | 61 | 60 | 98.3% | 19 | 10 | 0 |
| conformance/internalModules | 75 | 74 | 98.6% | 72 | 68 | 94.4% | 1 | 8 | 0 |
| conformance/jsdoc | 74 | 73 | 98.6% | 17 | 16 | 94.1% | 3 | 6 | 0 |
| conformance/jsx | 27 | 25 | 92.5% | 0 | 0 |  | 0 | 0 | 0 |
| conformance/moduleResolution | 49 | 49 | 100.0% | 3 | 3 | 100.0% | 1 | 0 | 0 |
| conformance/node | 82 | 79 | 96.3% | 0 | 0 |  | 0 | 0 | 0 |
| conformance/nonjsExtensions | 5 | 5 | 100.0% | 2 | 2 | 100.0% | 0 | 0 | 0 |
| conformance/override | 27 | 27 | 100.0% | 21 | 21 | 100.0% | 0 | 15 | 0 |
| conformance/parser | 817 | 813 | 99.5% | 427 | 421 | 98.5% | 69 | 171 | 0 |
| conformance/pedantic | 2 | 2 | 100.0% | 2 | 2 | 100.0% | 0 | 0 | 0 |
| conformance/references | 15 | 15 | 100.0% | 0 | 0 |  | 0 | 0 | 0 |
| conformance/salsa | 41 | 41 | 100.0% | 13 | 13 | 100.0% | 1 | 4 | 0 |
| conformance/scanner | 34 | 34 | 100.0% | 16 | 14 | 87.5% | 0 | 10 | 0 |
| conformance/statements | 201 | 198 | 98.5% | 145 | 138 | 95.1% | 0 | 68 | 0 |
| conformance/types | 833 | 832 | 99.8% | 774 | 772 | 99.7% | 33 | 234 | 0 |
| conformance/typings | 9 | 9 | 100.0% | 0 | 0 |  | 0 | 0 | 0 |

Not run, only read:

| Why | Cases |
|---|---:|
| JavaScript files | 955 |
| a syntax error that only the checker finds | 687 |
| a syntax error on purpose | 542 |
| JSX | 386 |
| packages | 344 |
| CommonJS | 313 |
| the older decorators | 181 |
| declarations only | 75 |
| options with another meaning | 69 |
| other files | 23 |
