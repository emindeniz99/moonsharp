# Our engine and the test cases of TypeScript

Made by `cases.sh`; [README.md](README.md) says what the columns mean.

| Folder | Cases | Read | | To run | As in Node | | of them: types only | only define | Broken |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| **all** | 11670 | 11608 | 99.4% | 9036 | 8952 | 99.0% | 510 | 3502 | 0 |
| **compiler** | 6242 | 6212 | 99.5% | 5090 | 5044 | 99.0% | 333 | 2059 | 0 |
| **conformance** | 5428 | 5396 | 99.4% | 3946 | 3908 | 99.0% | 177 | 1443 | 0 |
| conformance/Symbols | 8 | 8 | 100.0% | 8 | 8 | 100.0% | 0 | 5 | 0 |
| conformance/additionalChecks | 1 | 1 | 100.0% | 1 | 1 | 100.0% | 0 | 0 | 0 |
| conformance/ambient | 22 | 22 | 100.0% | 16 | 16 | 100.0% | 11 | 0 | 0 |
| conformance/async | 184 | 184 | 100.0% | 129 | 129 | 100.0% | 0 | 116 | 0 |
| conformance/asyncGenerators | 3 | 3 | 100.0% | 3 | 3 | 100.0% | 0 | 2 | 0 |
| conformance/classes | 459 | 457 | 99.5% | 371 | 370 | 99.7% | 7 | 193 | 0 |
| conformance/constEnums | 9 | 8 | 88.8% | 9 | 8 | 88.8% | 0 | 1 | 0 |
| conformance/controlFlow | 55 | 55 | 100.0% | 52 | 52 | 100.0% | 0 | 26 | 0 |
| conformance/declarationEmit | 23 | 23 | 100.0% | 18 | 18 | 100.0% | 2 | 10 | 0 |
| conformance/decorators | 87 | 85 | 97.7% | 1 | 1 | 100.0% | 1 | 0 | 0 |
| conformance/directives | 4 | 4 | 100.0% | 4 | 4 | 100.0% | 0 | 0 | 0 |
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
| conformance/expressions | 376 | 375 | 99.7% | 338 | 335 | 99.1% | 1 | 74 | 0 |
| conformance/externalModules | 225 | 223 | 99.1% | 104 | 99 | 95.1% | 7 | 28 | 0 |
| conformance/functions | 18 | 18 | 100.0% | 15 | 15 | 100.0% | 0 | 8 | 0 |
| conformance/generators | 15 | 15 | 100.0% | 15 | 15 | 100.0% | 0 | 13 | 0 |
| conformance/importAssertion | 5 | 5 | 100.0% | 2 | 2 | 100.0% | 1 | 0 | 0 |
| conformance/importAttributes | 10 | 8 | 80.0% | 6 | 3 | 50.0% | 2 | 3 | 0 |
| conformance/importDefer | 17 | 14 | 82.3% | 11 | 8 | 72.7% | 2 | 3 | 0 |
| conformance/interfaces | 66 | 65 | 98.4% | 61 | 60 | 98.3% | 19 | 10 | 0 |
| conformance/internalModules | 75 | 74 | 98.6% | 72 | 68 | 94.4% | 1 | 8 | 0 |
| conformance/jsdoc | 74 | 73 | 98.6% | 17 | 16 | 94.1% | 3 | 6 | 0 |
| conformance/jsx | 211 | 209 | 99.0% | 115 | 115 | 100.0% | 2 | 9 | 0 |
| conformance/moduleResolution | 49 | 49 | 100.0% | 4 | 4 | 100.0% | 2 | 0 | 0 |
| conformance/node | 82 | 79 | 96.3% | 0 | 0 |  | 0 | 0 | 0 |
| conformance/nonjsExtensions | 5 | 5 | 100.0% | 2 | 2 | 100.0% | 0 | 0 | 0 |
| conformance/override | 27 | 27 | 100.0% | 21 | 21 | 100.0% | 0 | 15 | 0 |
| conformance/parser | 817 | 813 | 99.5% | 427 | 424 | 99.2% | 69 | 171 | 0 |
| conformance/pedantic | 2 | 2 | 100.0% | 2 | 2 | 100.0% | 0 | 0 | 0 |
| conformance/references | 15 | 15 | 100.0% | 0 | 0 |  | 0 | 0 | 0 |
| conformance/salsa | 41 | 41 | 100.0% | 13 | 13 | 100.0% | 1 | 4 | 0 |
| conformance/scanner | 34 | 34 | 100.0% | 16 | 15 | 93.7% | 0 | 10 | 0 |
| conformance/statements | 201 | 198 | 98.5% | 145 | 139 | 95.8% | 0 | 68 | 0 |
| conformance/types | 836 | 835 | 99.8% | 776 | 774 | 99.7% | 33 | 234 | 0 |
| conformance/typings | 9 | 9 | 100.0% | 0 | 0 |  | 0 | 0 | 0 |

Not run, only read:

| Why | Cases |
|---|---:|
| JavaScript files | 972 |
| a syntax error that only the checker finds | 688 |
| a syntax error on purpose | 566 |
| CommonJS | 396 |
| packages | 361 |
| the older decorators | 182 |
| declarations only | 75 |
| options with another meaning | 75 |
| other files | 23 |
