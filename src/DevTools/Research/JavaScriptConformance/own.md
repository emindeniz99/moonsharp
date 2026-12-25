# Our engine and test262

Made by `own.sh`. Runs, not files: most tests run as sloppy and as strict code.

| Folder | Runs | Passed | | Failed | Not there yet | Broken |
|---|---:|---:|---:|---:|---:|---:|
| **all** | 82908 | 22206 | 26% | 20764 | 39894 | 44 |
| **annexB** | 1255 | 190 | 15% | 413 | 648 | 4 |
| annexB/built-ins | 412 | 4 | 0% | 270 | 136 | 2 |
| annexB/language | 811 | 172 | 21% | 132 | 507 | 0 |
| annexB/language/expressions | 9 | 2 | 22% | 0 | 5 | 2 |
| annexB/language/statements | 23 | 12 | 52% | 11 | 0 | 0 |
| **built-ins** | 37873 | 3048 | 8% | 15935 | 18890 | 0 |
| built-ins/AggregateError | 50 | 0 | 0% | 26 | 24 | 0 |
| built-ins/Array | 6119 | 613 | 10% | 3016 | 2490 | 0 |
| built-ins/ArrayBuffer | 442 | 0 | 0% | 120 | 322 | 0 |
| built-ins/ArrayIteratorPrototype | 46 | 0 | 0% | 26 | 20 | 0 |
| built-ins/AsyncDisposableStack | 208 | 0 | 0% | 56 | 152 | 0 |
| built-ins/AsyncFromSyncIteratorPrototype | 76 | 0 | 0% | 0 | 76 | 0 |
| built-ins/AsyncFunction | 36 | 2 | 5% | 2 | 32 | 0 |
| built-ins/AsyncGeneratorFunction | 46 | 0 | 0% | 2 | 44 | 0 |
| built-ins/AsyncGeneratorPrototype | 96 | 0 | 0% | 0 | 96 | 0 |
| built-ins/AsyncIteratorPrototype | 26 | 0 | 0% | 0 | 26 | 0 |
| built-ins/Atomics | 778 | 0 | 0% | 102 | 676 | 0 |
| built-ins/BigInt | 154 | 0 | 0% | 56 | 98 | 0 |
| built-ins/Boolean | 101 | 8 | 7% | 23 | 70 | 0 |
| built-ins/DataView | 1120 | 0 | 0% | 132 | 988 | 0 |
| built-ins/Date | 1204 | 0 | 0% | 332 | 872 | 0 |
| built-ins/DisposableStack | 186 | 0 | 0% | 56 | 130 | 0 |
| built-ins/Error | 186 | 41 | 22% | 103 | 42 | 0 |
| built-ins/FinalizationRegistry | 94 | 0 | 0% | 32 | 62 | 0 |
| built-ins/Function | 872 | 174 | 19% | 369 | 329 | 0 |
| built-ins/GeneratorFunction | 46 | 0 | 0% | 2 | 44 | 0 |
| built-ins/GeneratorPrototype | 122 | 0 | 0% | 0 | 122 | 0 |
| built-ins/Infinity | 10 | 4 | 40% | 4 | 2 | 0 |
| built-ins/Iterator | 1368 | 0 | 0% | 302 | 1066 | 0 |
| built-ins/JSON | 332 | 0 | 0% | 126 | 206 | 0 |
| built-ins/Map | 405 | 0 | 0% | 174 | 231 | 0 |
| built-ins/MapIteratorPrototype | 22 | 0 | 0% | 6 | 16 | 0 |
| built-ins/Math | 654 | 18 | 2% | 632 | 4 | 0 |
| built-ins/NaN | 10 | 6 | 60% | 4 | 0 | 0 |
| built-ins/NativeErrors | 188 | 32 | 17% | 120 | 36 | 0 |
| built-ins/Number | 680 | 210 | 30% | 268 | 202 | 0 |
| built-ins/Object | 6802 | 1109 | 16% | 4625 | 1068 | 0 |
| built-ins/Promise | 1280 | 0 | 0% | 370 | 910 | 0 |
| built-ins/Proxy | 606 | 0 | 0% | 68 | 538 | 0 |
| built-ins/Reflect | 306 | 0 | 0% | 166 | 140 | 0 |
| built-ins/RegExp | 3756 | 434 | 11% | 1257 | 2065 | 0 |
| built-ins/RegExpStringIteratorPrototype | 34 | 0 | 0% | 32 | 2 | 0 |
| built-ins/Set | 764 | 0 | 0% | 270 | 494 | 0 |
| built-ins/SetIteratorPrototype | 22 | 0 | 0% | 6 | 16 | 0 |
| built-ins/SharedArrayBuffer | 208 | 0 | 0% | 80 | 128 | 0 |
| built-ins/String | 2443 | 310 | 12% | 1888 | 245 | 0 |
| built-ins/StringIteratorPrototype | 14 | 0 | 0% | 14 | 0 | 0 |
| built-ins/SuppressedError | 44 | 0 | 0% | 22 | 22 | 0 |
| built-ins/Symbol | 192 | 54 | 28% | 102 | 36 | 0 |
| built-ins/ThrowTypeError | 28 | 0 | 0% | 26 | 2 | 0 |
| built-ins/TypedArray | 2890 | 0 | 0% | 248 | 2642 | 0 |
| built-ins/TypedArrayConstructors | 1446 | 0 | 0% | 186 | 1260 | 0 |
| built-ins/Uint8Array | 140 | 0 | 0% | 62 | 78 | 0 |
| built-ins/WeakMap | 281 | 0 | 0% | 150 | 131 | 0 |
| built-ins/WeakRef | 58 | 0 | 0% | 26 | 32 | 0 |
| built-ins/WeakSet | 170 | 0 | 0% | 106 | 64 | 0 |
| built-ins/decodeURI | 110 | 0 | 0% | 14 | 96 | 0 |
| built-ins/decodeURIComponent | 112 | 0 | 0% | 14 | 98 | 0 |
| built-ins/encodeURI | 62 | 0 | 0% | 22 | 40 | 0 |
| built-ins/encodeURIComponent | 62 | 0 | 0% | 22 | 40 | 0 |
| built-ins/eval | 20 | 0 | 0% | 8 | 12 | 0 |
| built-ins/global | 56 | 28 | 50% | 3 | 25 | 0 |
| built-ins/isFinite | 30 | 0 | 0% | 18 | 12 | 0 |
| built-ins/isNaN | 30 | 0 | 0% | 20 | 10 | 0 |
| built-ins/parseFloat | 108 | 0 | 0% | 6 | 102 | 0 |
| built-ins/parseInt | 110 | 0 | 0% | 8 | 102 | 0 |
| built-ins/undefined | 12 | 5 | 41% | 5 | 2 | 0 |
| **language** | 43780 | 18968 | 43% | 4416 | 20356 | 40 |
| language/arguments-object | 458 | 151 | 32% | 51 | 256 | 0 |
| language/asi | 204 | 204 | 100% | 0 | 0 | 0 |
| language/block-scope | 287 | 285 | 99% | 0 | 2 | 0 |
| language/comments | 81 | 61 | 75% | 2 | 18 | 0 |
| language/computed-property-names | 96 | 34 | 35% | 44 | 18 | 0 |
| language/destructuring | 37 | 30 | 81% | 0 | 7 | 0 |
| language/directive-prologue | 62 | 52 | 83% | 1 | 9 | 0 |
| language/eval-code | 454 | 8 | 1% | 37 | 409 | 0 |
| language/export | 3 | 3 | 100% | 0 | 0 | 0 |
| language/expressions/addition | 95 | 35 | 36% | 22 | 38 | 0 |
| language/expressions/array | 104 | 30 | 28% | 64 | 10 | 0 |
| language/expressions/arrow-function | 643 | 500 | 77% | 63 | 78 | 2 |
| language/expressions/assignment | 850 | 607 | 71% | 163 | 80 | 0 |
| language/expressions/assignmenttargettype | 623 | 623 | 100% | 0 | 0 | 0 |
| language/expressions/async-arrow-function | 110 | 60 | 54% | 0 | 50 | 0 |
| language/expressions/async-function | 161 | 67 | 41% | 0 | 94 | 0 |
| language/expressions/async-generator | 1212 | 164 | 13% | 0 | 1048 | 0 |
| language/expressions/await | 44 | 10 | 22% | 0 | 34 | 0 |
| language/expressions/bitwise-and | 59 | 19 | 32% | 10 | 30 | 0 |
| language/expressions/bitwise-not | 32 | 20 | 62% | 2 | 10 | 0 |
| language/expressions/bitwise-or | 59 | 19 | 32% | 10 | 30 | 0 |
| language/expressions/bitwise-xor | 59 | 19 | 32% | 10 | 30 | 0 |
| language/expressions/call | 165 | 105 | 63% | 32 | 28 | 0 |
| language/expressions/class | 8110 | 2858 | 35% | 832 | 4412 | 8 |
| language/expressions/coalesce | 44 | 44 | 100% | 0 | 0 | 0 |
| language/expressions/comma | 10 | 8 | 80% | 0 | 2 | 0 |
| language/expressions/compound-assignment | 788 | 351 | 44% | 172 | 265 | 0 |
| language/expressions/concatenation | 10 | 6 | 60% | 0 | 4 | 0 |
| language/expressions/conditional | 40 | 24 | 60% | 4 | 12 | 0 |
| language/expressions/delete | 103 | 72 | 69% | 12 | 19 | 0 |
| language/expressions/division | 89 | 23 | 25% | 24 | 42 | 0 |
| language/expressions/does-not-equals | 75 | 29 | 38% | 8 | 38 | 0 |
| language/expressions/dynamic-import | 1167 | 277 | 23% | 0 | 890 | 0 |
| language/expressions/equals | 93 | 49 | 52% | 8 | 36 | 0 |
| language/expressions/exponentiation | 88 | 68 | 77% | 6 | 14 | 0 |
| language/expressions/function | 484 | 354 | 73% | 58 | 69 | 3 |
| language/expressions/generators | 546 | 77 | 14% | 0 | 469 | 0 |
| language/expressions/greater-than | 97 | 47 | 48% | 16 | 34 | 0 |
| language/expressions/greater-than-or-equal | 85 | 37 | 43% | 18 | 30 | 0 |
| language/expressions/grouping | 16 | 6 | 37% | 2 | 8 | 0 |
| language/expressions/import.meta | 27 | 13 | 48% | 2 | 12 | 0 |
| language/expressions/in | 69 | 56 | 81% | 5 | 8 | 0 |
| language/expressions/instanceof | 85 | 41 | 48% | 10 | 34 | 0 |
| language/expressions/left-shift | 89 | 41 | 46% | 14 | 34 | 0 |
| language/expressions/less-than | 89 | 41 | 46% | 14 | 34 | 0 |
| language/expressions/less-than-or-equal | 93 | 47 | 50% | 16 | 30 | 0 |
| language/expressions/logical-and | 33 | 21 | 63% | 6 | 6 | 0 |
| language/expressions/logical-assignment | 138 | 117 | 84% | 15 | 6 | 0 |
| language/expressions/logical-not | 38 | 22 | 57% | 6 | 10 | 0 |
| language/expressions/logical-or | 33 | 17 | 51% | 6 | 10 | 0 |
| language/expressions/member-expression | 2 | 0 | 0% | 2 | 0 | 0 |
| language/expressions/modulus | 79 | 19 | 24% | 14 | 46 | 0 |
| language/expressions/multiplication | 79 | 19 | 24% | 20 | 40 | 0 |
| language/expressions/new | 118 | 74 | 62% | 32 | 12 | 0 |
| language/expressions/new.target | 28 | 18 | 64% | 2 | 8 | 0 |
| language/expressions/object | 2252 | 1025 | 45% | 101 | 1122 | 4 |
| language/expressions/optional-chaining | 76 | 56 | 73% | 0 | 20 | 0 |
| language/expressions/postfix-decrement | 65 | 30 | 46% | 8 | 27 | 0 |
| language/expressions/postfix-increment | 66 | 31 | 46% | 8 | 27 | 0 |
| language/expressions/prefix-decrement | 58 | 23 | 39% | 8 | 27 | 0 |
| language/expressions/prefix-increment | 57 | 22 | 38% | 8 | 27 | 0 |
| language/expressions/property-accessors | 42 | 16 | 38% | 18 | 8 | 0 |
| language/expressions/relational | 2 | 2 | 100% | 0 | 0 | 0 |
| language/expressions/right-shift | 73 | 33 | 45% | 10 | 30 | 0 |
| language/expressions/strict-does-not-equals | 59 | 25 | 42% | 8 | 26 | 0 |
| language/expressions/strict-equals | 59 | 25 | 42% | 8 | 26 | 0 |
| language/expressions/subtraction | 75 | 17 | 22% | 20 | 38 | 0 |
| language/expressions/super | 184 | 100 | 54% | 42 | 42 | 0 |
| language/expressions/tagged-template | 46 | 0 | 0% | 0 | 46 | 0 |
| language/expressions/template-literal | 114 | 84 | 73% | 0 | 30 | 0 |
| language/expressions/this | 11 | 3 | 27% | 1 | 7 | 0 |
| language/expressions/typeof | 32 | 12 | 37% | 8 | 12 | 0 |
| language/expressions/unary-minus | 28 | 8 | 28% | 2 | 18 | 0 |
| language/expressions/unary-plus | 34 | 10 | 29% | 4 | 20 | 0 |
| language/expressions/unsigned-right-shift | 89 | 41 | 46% | 14 | 34 | 0 |
| language/expressions/void | 18 | 6 | 33% | 0 | 12 | 0 |
| language/expressions/yield | 123 | 6 | 4% | 0 | 117 | 0 |
| language/function-code | 281 | 174 | 61% | 74 | 33 | 0 |
| language/future-reserved-words | 85 | 85 | 100% | 0 | 0 | 0 |
| language/global-code | 75 | 39 | 52% | 34 | 2 | 0 |
| language/identifier-resolution | 22 | 12 | 54% | 4 | 6 | 0 |
| language/identifiers | 535 | 519 | 97% | 16 | 0 | 0 |
| language/import | 26 | 4 | 15% | 0 | 22 | 0 |
| language/keywords | 50 | 50 | 100% | 0 | 0 | 0 |
| language/line-terminators | 82 | 64 | 78% | 0 | 18 | 0 |
| language/literals | 1041 | 530 | 50% | 378 | 133 | 0 |
| language/module-code | 597 | 168 | 28% | 0 | 429 | 0 |
| language/punctuators | 22 | 21 | 95% | 1 | 0 | 0 |
| language/reserved-words | 53 | 53 | 100% | 0 | 0 | 0 |
| language/rest-parameters | 22 | 20 | 90% | 2 | 0 | 0 |
| language/source-text | 2 | 0 | 0% | 2 | 0 | 0 |
| language/statementList | 160 | 80 | 50% | 0 | 80 | 0 |
| language/statements/async-function | 133 | 51 | 38% | 0 | 82 | 0 |
| language/statements/async-generator | 590 | 64 | 10% | 0 | 526 | 0 |
| language/statements/await-using | 188 | 51 | 27% | 130 | 7 | 0 |
| language/statements/block | 38 | 38 | 100% | 0 | 0 | 0 |
| language/statements/break | 40 | 38 | 95% | 0 | 2 | 0 |
| language/statements/class | 8741 | 3217 | 36% | 950 | 4566 | 8 |
| language/statements/const | 271 | 207 | 76% | 32 | 32 | 0 |
| language/statements/continue | 48 | 46 | 95% | 0 | 2 | 0 |
| language/statements/debugger | 4 | 4 | 100% | 0 | 0 | 0 |
| language/statements/do-while | 69 | 57 | 82% | 0 | 12 | 0 |
| language/statements/empty | 4 | 2 | 50% | 0 | 2 | 0 |
| language/statements/expression | 6 | 2 | 33% | 0 | 4 | 0 |
| language/statements/for | 754 | 548 | 72% | 82 | 124 | 0 |
| language/statements/for-await-of | 2431 | 178 | 7% | 0 | 2253 | 0 |
| language/statements/for-in | 206 | 154 | 74% | 18 | 28 | 6 |
| language/statements/for-of | 1442 | 858 | 59% | 263 | 315 | 6 |
| language/statements/function | 783 | 551 | 70% | 93 | 136 | 3 |
| language/statements/generators | 510 | 62 | 12% | 0 | 448 | 0 |
| language/statements/if | 123 | 101 | 82% | 0 | 22 | 0 |
| language/statements/labeled | 36 | 32 | 88% | 0 | 4 | 0 |
| language/statements/let | 287 | 223 | 77% | 32 | 32 | 0 |
| language/statements/return | 30 | 28 | 93% | 2 | 0 | 0 |
| language/statements/switch | 213 | 159 | 74% | 0 | 54 | 0 |
| language/statements/throw | 28 | 26 | 92% | 2 | 0 | 0 |
| language/statements/try | 385 | 297 | 77% | 32 | 56 | 0 |
| language/statements/using | 154 | 58 | 37% | 91 | 5 | 0 |
| language/statements/variable | 309 | 214 | 69% | 37 | 58 | 0 |
| language/statements/while | 71 | 57 | 80% | 0 | 14 | 0 |
| language/statements/with | 182 | 17 | 9% | 2 | 163 | 0 |
| language/types | 211 | 150 | 71% | 36 | 25 | 0 |
| language/white-space | 134 | 102 | 76% | 0 | 32 | 0 |

## What fails most under `language`

| Runs | Outcome | Message | One test |
|---:|---|---|---|
| 15832 | NotYet | an async function or a generator is not there yet | arguments-object/async-gen-meth-args-trailing-comma-multiple.js |
| 1629 | Failed | TypeError: bind is not a function | arguments-object/10.6-11-b-1.js |
| 1282 | NotYet | a direct eval is not there yet | arguments-object/10.5-1-s.js |
| 506 | NotYet | a module is not there yet | comments/hashbang/module.js |
| 491 | NotYet | an expression of the kind ImportExpression is not there yet | expressions/dynamic-import/always-create-new-promise.js |
| 400 | Failed | Test262Error: Expected a Test262Error but got a TypeError | expressions/array/spread-err-mult-err-itr-get-call.js |
| 342 | NotYet | Boolean is not there yet | expressions/addition/S11.6.1_A3.1_T1.1.js |
| 338 | NotYet | an expression of the kind BigIntLiteral is not there yet | expressions/addition/bigint-and-number.js |
| 330 | Failed | no error, expected SyntaxError | global-code/decl-lex-restricted-global.js |
| 255 | NotYet | a statement of the kind WithStatement is not there yet | comments/hashbang/use-strict.js |
| 227 | Failed | TypeError: String is not a constructor | expressions/addition/S11.6.1_A3.2_T1.1.js |
| 220 | Failed | TypeError: object is not iterable (only arrays and texts are so far) | expressions/array/spread-mult-iter.js |
| 206 | NotYet | TypeError: new Number is not there yet | expressions/addition/S11.6.1_A3.1_T1.2.js |
| 197 | NotYet | isNaN is not there yet | comments/S7.4_A1_T1.js |
| 158 | Failed | Test262Error: Expected SameValue(..) to be true | arguments-object/10.6-5-1.js |
| 152 | Failed | Test262Error: Expected a SyntaxError but got a ReferenceError | eval-code/indirect/parse-failure-1.js |
| 136 | NotYet | TypeError: a getter with a number as its name is not there yet | computed-property-names/object/accessor/getter-super.js |
| 126 | Failed | Test262Error: Expected a TypeError to be thrown but no exception was thrown at all | arguments-object/10.6-13-c-1-s.js |
| 114 | NotYet | TypeError: a function from a text is not there yet | directive-prologue/10.1.1-29-s.js |
| 103 | NotYet | eval is not there yet | comments/hashbang/eval-indirect.js |
| 93 | Failed | SyntaxError: Unexpected token 'x' | statements/await-using/await-using-allows-null-initializer.js |
| 74 | NotYet | an expression of the kind TaggedTemplateExpression is not there yet | expressions/dynamic-import/syntax/valid/callexpression-templateliteral.js |
| 72 | Failed | TypeError: apply is not a function | expressions/array/spread-mult-empty.js |
| 69 | Failed | SyntaxError: Unexpected token '_' | statements/await-using/Symbol.asyncDispose-getter.js |
| 68 | Failed | Test262Error: Expected a TypeError but got a Test262Error | expressions/compound-assignment/S11.13.2_A7.10_T1.js |
| 66 | Failed | TypeError: getOwnPropertyDescriptor is not a function | arguments-object/10.6-12-2.js |
| 54 | Failed | TypeError: getOwnPropertyNames is not a function | computed-property-names/basics/number.js |
| 43 | NotYet | TypeError: Object.defineProperty for an element or the length of an array is not there yet | arguments-object/mapped/enumerable-configurable-accessor-descriptor.js |
| 34 | NotYet | an assignment to super.x is not there yet | expressions/assignment/target-super-computed-reference-null.js |
| 32 | NotYet | Proxy is not there yet | expressions/class/elements/fields-multiple-definitions-static-private-methods-proxy.js |
| 30 | Failed | Test262Error: ToPropertyKey(prop) is performed once Expected SameValue(..) to be true | expressions/compound-assignment/left-hand-side-property-reference-topropertykey-once-add.js |
| 27 | NotYet | $262.createRealm is not there yet | eval-code/indirect/realm.js |
| 25 | Failed | TypeError: preventExtensions is not a function | expressions/assignment/11.13.1-3-s.js |
| 24 | NotYet | Uint8Array is not there yet | destructuring/binding/typedarray-backed-by-resizable-buffer.js |
| 24 | Failed | Test262Error: Expected a ReferenceError to be thrown but no exception was thrown at all | expressions/arrow-function/dflt-params-ref-self.js |
| 24 | Failed | SyntaxError: Unexpected token '_1' | statements/await-using/initializer-Symbol.asyncDispose-called-if-subsequent-initializer-throws-in-forstatement-head.js |
| 22 | Failed | Test262Error: ?ToNumeric(lhs) throws. Expected a TypeError but got a Test262Error | expressions/bitwise-and/order-of-evaluation.js |
| 22 | NotYet | TypeError: Array with arguments is not there yet | expressions/class/poisoned-underscore-proto.js |
| 22 | Failed | TypeError: fromCharCode is not a function | literals/string/S7.8.4_A4.1_T1.js |
| 19 | NotYet | RegExp is not there yet | expressions/class/subclass-builtins/subclass-RegExp.js |

## What fails most under `built-ins`

| Runs | Outcome | Message | One test |
|---:|---|---|---|
| 5018 | Failed | TypeError: bind is not a function | AggregateError/cause-property.js |
| 3050 | NotYet | Float64Array is not there yet | Array/prototype/every/callbackfn-resize-arraybuffer.js |
| 1408 | NotYet | an async function or a generator is not there yet | Array/from/iter-set-elem-prop-non-writable.js |
| 1181 | NotYet | an expression of the kind BigIntLiteral is not there yet | Array/prototype/map/resizable-buffer-shrink-mid-iteration.js |
| 1164 | Failed | TypeError: Cannot read properties of undefined (reading 'call') | Array/from/Array.from_forwards-length-for-array-likes.js |
| 1110 | NotYet | Date is not there yet | Array/isArray/15.4.3.2-1-9.js |
| 1046 | NotYet | TypeError: Object.defineProperty for an element or the length of an array is not there yet | Array/of/does-not-use-prototype-properties.js |
| 1006 | NotYet | this trial has no flag u | Array/fromAsync/asyncitems-arraylike-promise.js |
| 1000 | NotYet | ArrayBuffer is not there yet | Array/from/items-is-arraybuffer.js |
| 998 | Failed | TypeError: getOwnPropertyDescriptor is not a function | Array/Symbol.species/return-value.js |
| 896 | NotYet | Promise is not there yet | Object/prototype/toString/symbol-tag-promise-builtin.js |
| 762 | Failed | Test262Error: Expected a TypeError but got a ReferenceError | ArrayBuffer/options-maxbytelength-object.js |
| 678 | NotYet | Proxy is not there yet | AggregateError/newtarget-proto-custom.js |
| 650 | NotYet | Iterator is not there yet | Iterator/concat/completed-after-abrupt-completion.js |
| 577 | NotYet | RegExp is not there yet | Array/isArray/15.4.3.2-1-10.js |
| 532 | Failed | TypeError: String is not a constructor | Array/S15.4_A1.1_T8.js |
| 460 | NotYet | TypeError: the methods of arrays are there for arrays only | Array/prototype/forEach/15.4.4.18-1-10.js |
| 446 | NotYet | TypeError: Array with arguments is not there yet | Array/S15.4.1_A1.1_T2.js |
| 420 | NotYet | Uint8Array is not there yet | Array/prototype/at/coerced-index-resize.js |
| 414 | Failed | TypeError: defineProperties is not a function | Object/defineProperties/15.2.3.7-2-10.js |
| 406 | NotYet | Set is not there yet | Map/prototype/getOrInsertComputed/does-not-have-mapdata-internal-slot-set.js |
| 384 | Failed | no error, expected SyntaxError | RegExp/property-escapes/binary-property-with-value-ASCII_-_F-negated.js |
| 362 | NotYet | Boolean is not there yet | Array/S15.4_A1.1_T6.js |
| 288 | NotYet | JSON is not there yet | Array/isArray/15.4.3.2-1-11.js |
| 286 | Failed | Test262Error: Expected a Test262Error but got a TypeError | Array/prototype/copyWithin/return-abrupt-from-end.js |
| 266 | Failed | Test262Error: isConstructor invoked with a non-function value | Array/from/not-a-constructor.js |
| 248 | NotYet | $262.createRealm is not there yet | AggregateError/proto-from-ctor-realm.js |
| 246 | NotYet | this trial has no flag v | RegExp/property-escapes/generated/strings/Basic_Emoji.js |
| 235 | NotYet | Map is not there yet | Map/Symbol.species/return-value.js |
| 224 | NotYet | TypeError: new Number is not there yet | Array/S15.4.5.2_A3_T2.js |
| 212 | NotYet | DataView is not there yet | ArrayBuffer/init-zero.js |
| 201 | Failed | Test262Error: Expected SameValue(..) to be true | Array/prototype/exotic-array.js |
| 198 | NotYet | SharedArrayBuffer is not there yet | ArrayBuffer/prototype/resize/this-is-sharedarraybuffer.js |
| 180 | NotYet | this trial has no such group in a regular expression | RegExp/S15.10.2.13_A1_T3.js |
| 176 | Failed | TypeError: undefined is not a function | Array/prototype/entries/returns-iterator.js |
| 174 | NotYet | URIError is not there yet | NativeErrors/URIError/instance-proto.js |
| 171 | NotYet | TypeError: a function from a text is not there yet | Function/15.3.2.1-11-1.js |
| 158 | NotYet | Reflect is not there yet | Array/length/define-own-prop-length-no-value-order.js |
| 154 | Failed | Test262Error: Expected a Test262Error but got a ReferenceError | ArrayBuffer/options-maxbytelength-poisoned.js |
| 152 | Failed | Test262:AsyncTestFailure:Test262Error: The promise should be rejected, but threw an exception: Promise is not  | Promise/all/iter-arg-is-false-reject.js |
