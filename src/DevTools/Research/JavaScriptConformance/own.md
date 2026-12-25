# Our engine and test262

Made by `own.sh`. Runs, not files: most tests run as sloppy and as strict code.

| Folder | Runs | Passed | | Failed | Not there yet | Broken |
|---|---:|---:|---:|---:|---:|---:|
| **all** | 82908 | 36138 | 43% | 23349 | 23361 | 60 |
| **annexB** | 1255 | 193 | 15% | 417 | 641 | 4 |
| annexB/built-ins | 412 | 4 | 0% | 274 | 132 | 2 |
| annexB/language | 811 | 175 | 21% | 132 | 504 | 0 |
| annexB/language/expressions | 9 | 2 | 22% | 0 | 5 | 2 |
| annexB/language/statements | 23 | 12 | 52% | 11 | 0 | 0 |
| **built-ins** | 37873 | 4390 | 11% | 16599 | 16884 | 0 |
| built-ins/AggregateError | 50 | 16 | 32% | 28 | 6 | 0 |
| built-ins/Array | 6119 | 645 | 10% | 3128 | 2346 | 0 |
| built-ins/ArrayBuffer | 442 | 0 | 0% | 120 | 322 | 0 |
| built-ins/ArrayIteratorPrototype | 46 | 16 | 34% | 10 | 20 | 0 |
| built-ins/AsyncDisposableStack | 208 | 0 | 0% | 112 | 96 | 0 |
| built-ins/AsyncFromSyncIteratorPrototype | 76 | 6 | 7% | 4 | 66 | 0 |
| built-ins/AsyncFunction | 36 | 12 | 33% | 18 | 6 | 0 |
| built-ins/AsyncGeneratorFunction | 46 | 2 | 4% | 24 | 20 | 0 |
| built-ins/AsyncGeneratorPrototype | 96 | 58 | 60% | 38 | 0 | 0 |
| built-ins/AsyncIteratorPrototype | 26 | 0 | 0% | 24 | 2 | 0 |
| built-ins/Atomics | 778 | 0 | 0% | 102 | 676 | 0 |
| built-ins/BigInt | 154 | 0 | 0% | 56 | 98 | 0 |
| built-ins/Boolean | 101 | 8 | 7% | 23 | 70 | 0 |
| built-ins/DataView | 1120 | 0 | 0% | 132 | 988 | 0 |
| built-ins/Date | 1204 | 0 | 0% | 332 | 872 | 0 |
| built-ins/DisposableStack | 186 | 0 | 0% | 56 | 130 | 0 |
| built-ins/Error | 186 | 41 | 22% | 135 | 10 | 0 |
| built-ins/FinalizationRegistry | 94 | 0 | 0% | 32 | 62 | 0 |
| built-ins/Function | 872 | 202 | 23% | 369 | 301 | 0 |
| built-ins/GeneratorFunction | 46 | 2 | 4% | 24 | 20 | 0 |
| built-ins/GeneratorPrototype | 122 | 100 | 81% | 22 | 0 | 0 |
| built-ins/Infinity | 10 | 4 | 40% | 4 | 2 | 0 |
| built-ins/Iterator | 1368 | 26 | 1% | 570 | 772 | 0 |
| built-ins/JSON | 332 | 0 | 0% | 126 | 206 | 0 |
| built-ins/Map | 405 | 0 | 0% | 174 | 231 | 0 |
| built-ins/MapIteratorPrototype | 22 | 0 | 0% | 6 | 16 | 0 |
| built-ins/Math | 654 | 18 | 2% | 634 | 2 | 0 |
| built-ins/NaN | 10 | 6 | 60% | 4 | 0 | 0 |
| built-ins/NativeErrors | 188 | 52 | 27% | 124 | 12 | 0 |
| built-ins/Number | 680 | 210 | 30% | 268 | 202 | 0 |
| built-ins/Object | 6802 | 1109 | 16% | 4657 | 1036 | 0 |
| built-ins/Promise | 1280 | 1014 | 79% | 248 | 18 | 0 |
| built-ins/Proxy | 606 | 0 | 0% | 68 | 538 | 0 |
| built-ins/Reflect | 306 | 0 | 0% | 166 | 140 | 0 |
| built-ins/RegExp | 3756 | 434 | 11% | 1257 | 2065 | 0 |
| built-ins/RegExpStringIteratorPrototype | 34 | 0 | 0% | 32 | 2 | 0 |
| built-ins/Set | 764 | 0 | 0% | 270 | 494 | 0 |
| built-ins/SetIteratorPrototype | 22 | 0 | 0% | 6 | 16 | 0 |
| built-ins/SharedArrayBuffer | 208 | 0 | 0% | 80 | 128 | 0 |
| built-ins/String | 2443 | 314 | 12% | 1892 | 237 | 0 |
| built-ins/StringIteratorPrototype | 14 | 8 | 57% | 6 | 0 | 0 |
| built-ins/SuppressedError | 44 | 0 | 0% | 22 | 22 | 0 |
| built-ins/Symbol | 192 | 54 | 28% | 102 | 36 | 0 |
| built-ins/ThrowTypeError | 28 | 0 | 0% | 26 | 2 | 0 |
| built-ins/TypedArray | 2890 | 0 | 0% | 248 | 2642 | 0 |
| built-ins/TypedArrayConstructors | 1446 | 0 | 0% | 186 | 1260 | 0 |
| built-ins/Uint8Array | 140 | 0 | 0% | 62 | 78 | 0 |
| built-ins/WeakMap | 281 | 0 | 0% | 150 | 131 | 0 |
| built-ins/WeakRef | 58 | 0 | 0% | 26 | 32 | 0 |
| built-ins/WeakSet | 170 | 0 | 0% | 106 | 64 | 0 |
| built-ins/decodeURI | 110 | 0 | 0% | 78 | 32 | 0 |
| built-ins/decodeURIComponent | 112 | 0 | 0% | 80 | 32 | 0 |
| built-ins/encodeURI | 62 | 0 | 0% | 32 | 30 | 0 |
| built-ins/encodeURIComponent | 62 | 0 | 0% | 32 | 30 | 0 |
| built-ins/eval | 20 | 0 | 0% | 8 | 12 | 0 |
| built-ins/global | 56 | 28 | 50% | 3 | 25 | 0 |
| built-ins/isFinite | 30 | 0 | 0% | 18 | 12 | 0 |
| built-ins/isNaN | 30 | 0 | 0% | 20 | 10 | 0 |
| built-ins/parseFloat | 108 | 0 | 0% | 6 | 102 | 0 |
| built-ins/parseInt | 110 | 0 | 0% | 8 | 102 | 0 |
| built-ins/undefined | 12 | 5 | 41% | 5 | 2 | 0 |
| **language** | 43780 | 31555 | 72% | 6333 | 5836 | 56 |
| language/arguments-object | 458 | 381 | 83% | 51 | 26 | 0 |
| language/asi | 204 | 204 | 100% | 0 | 0 | 0 |
| language/block-scope | 287 | 285 | 99% | 0 | 2 | 0 |
| language/comments | 81 | 62 | 76% | 4 | 15 | 0 |
| language/computed-property-names | 96 | 40 | 41% | 48 | 8 | 0 |
| language/destructuring | 37 | 34 | 91% | 0 | 3 | 0 |
| language/directive-prologue | 62 | 52 | 83% | 1 | 9 | 0 |
| language/eval-code | 454 | 8 | 1% | 39 | 407 | 0 |
| language/export | 3 | 3 | 100% | 0 | 0 | 0 |
| language/expressions/addition | 95 | 35 | 36% | 22 | 38 | 0 |
| language/expressions/array | 104 | 50 | 48% | 48 | 6 | 0 |
| language/expressions/arrow-function | 643 | 584 | 90% | 35 | 22 | 2 |
| language/expressions/assignment | 850 | 701 | 82% | 129 | 20 | 0 |
| language/expressions/assignmenttargettype | 623 | 623 | 100% | 0 | 0 | 0 |
| language/expressions/async-arrow-function | 110 | 98 | 89% | 9 | 3 | 0 |
| language/expressions/async-function | 161 | 139 | 86% | 12 | 10 | 0 |
| language/expressions/async-generator | 1212 | 912 | 75% | 52 | 248 | 0 |
| language/expressions/await | 44 | 44 | 100% | 0 | 0 | 0 |
| language/expressions/bitwise-and | 59 | 19 | 32% | 10 | 30 | 0 |
| language/expressions/bitwise-not | 32 | 20 | 62% | 2 | 10 | 0 |
| language/expressions/bitwise-or | 59 | 19 | 32% | 10 | 30 | 0 |
| language/expressions/bitwise-xor | 59 | 19 | 32% | 10 | 30 | 0 |
| language/expressions/call | 165 | 129 | 78% | 12 | 24 | 0 |
| language/expressions/class | 8110 | 5634 | 69% | 1663 | 801 | 12 |
| language/expressions/coalesce | 44 | 44 | 100% | 0 | 0 | 0 |
| language/expressions/comma | 10 | 8 | 80% | 0 | 2 | 0 |
| language/expressions/compound-assignment | 788 | 351 | 44% | 172 | 265 | 0 |
| language/expressions/concatenation | 10 | 6 | 60% | 0 | 4 | 0 |
| language/expressions/conditional | 40 | 24 | 60% | 4 | 12 | 0 |
| language/expressions/delete | 103 | 72 | 69% | 12 | 19 | 0 |
| language/expressions/division | 89 | 23 | 25% | 24 | 42 | 0 |
| language/expressions/does-not-equals | 75 | 29 | 38% | 8 | 38 | 0 |
| language/expressions/dynamic-import | 1167 | 940 | 80% | 164 | 63 | 0 |
| language/expressions/equals | 93 | 49 | 52% | 8 | 36 | 0 |
| language/expressions/exponentiation | 88 | 68 | 77% | 6 | 14 | 0 |
| language/expressions/function | 484 | 439 | 90% | 30 | 12 | 3 |
| language/expressions/generators | 546 | 491 | 89% | 40 | 12 | 3 |
| language/expressions/greater-than | 97 | 47 | 48% | 16 | 34 | 0 |
| language/expressions/greater-than-or-equal | 85 | 37 | 43% | 18 | 30 | 0 |
| language/expressions/grouping | 16 | 6 | 37% | 2 | 8 | 0 |
| language/expressions/import.meta | 27 | 17 | 62% | 9 | 1 | 0 |
| language/expressions/in | 69 | 62 | 89% | 5 | 2 | 0 |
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
| language/expressions/new | 118 | 98 | 83% | 12 | 8 | 0 |
| language/expressions/new.target | 28 | 22 | 78% | 2 | 4 | 0 |
| language/expressions/object | 2252 | 1924 | 85% | 146 | 176 | 6 |
| language/expressions/optional-chaining | 76 | 70 | 92% | 2 | 4 | 0 |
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
| language/expressions/super | 184 | 124 | 67% | 22 | 38 | 0 |
| language/expressions/tagged-template | 46 | 32 | 69% | 2 | 12 | 0 |
| language/expressions/template-literal | 114 | 112 | 98% | 0 | 2 | 0 |
| language/expressions/this | 11 | 3 | 27% | 1 | 7 | 0 |
| language/expressions/typeof | 32 | 12 | 37% | 8 | 12 | 0 |
| language/expressions/unary-minus | 28 | 8 | 28% | 2 | 18 | 0 |
| language/expressions/unary-plus | 34 | 10 | 29% | 4 | 20 | 0 |
| language/expressions/unsigned-right-shift | 89 | 41 | 46% | 14 | 34 | 0 |
| language/expressions/void | 18 | 6 | 33% | 0 | 12 | 0 |
| language/expressions/yield | 123 | 107 | 86% | 11 | 5 | 0 |
| language/function-code | 281 | 174 | 61% | 74 | 33 | 0 |
| language/future-reserved-words | 85 | 85 | 100% | 0 | 0 | 0 |
| language/global-code | 75 | 39 | 52% | 34 | 2 | 0 |
| language/identifier-resolution | 22 | 12 | 54% | 4 | 6 | 0 |
| language/identifiers | 535 | 519 | 97% | 16 | 0 | 0 |
| language/import | 26 | 6 | 23% | 20 | 0 | 0 |
| language/keywords | 50 | 50 | 100% | 0 | 0 | 0 |
| language/line-terminators | 82 | 64 | 78% | 0 | 18 | 0 |
| language/literals | 1041 | 530 | 50% | 378 | 133 | 0 |
| language/module-code | 597 | 525 | 87% | 40 | 32 | 0 |
| language/punctuators | 22 | 21 | 95% | 1 | 0 | 0 |
| language/reserved-words | 53 | 53 | 100% | 0 | 0 | 0 |
| language/rest-parameters | 22 | 20 | 90% | 2 | 0 | 0 |
| language/source-text | 2 | 0 | 0% | 2 | 0 | 0 |
| language/statementList | 160 | 80 | 50% | 0 | 80 | 0 |
| language/statements/async-function | 133 | 120 | 90% | 6 | 7 | 0 |
| language/statements/async-generator | 590 | 432 | 73% | 25 | 133 | 0 |
| language/statements/await-using | 188 | 54 | 28% | 132 | 2 | 0 |
| language/statements/block | 38 | 38 | 100% | 0 | 0 | 0 |
| language/statements/break | 40 | 38 | 95% | 0 | 2 | 0 |
| language/statements/class | 8741 | 6046 | 69% | 1799 | 884 | 12 |
| language/statements/const | 271 | 249 | 91% | 20 | 2 | 0 |
| language/statements/continue | 48 | 46 | 95% | 0 | 2 | 0 |
| language/statements/debugger | 4 | 4 | 100% | 0 | 0 | 0 |
| language/statements/do-while | 69 | 57 | 82% | 0 | 12 | 0 |
| language/statements/empty | 4 | 2 | 50% | 0 | 2 | 0 |
| language/statements/expression | 6 | 2 | 33% | 0 | 4 | 0 |
| language/statements/for | 754 | 688 | 91% | 40 | 26 | 0 |
| language/statements/for-await-of | 2431 | 1566 | 64% | 157 | 708 | 0 |
| language/statements/for-in | 206 | 154 | 74% | 18 | 28 | 6 |
| language/statements/for-of | 1442 | 1204 | 83% | 145 | 87 | 6 |
| language/statements/function | 783 | 636 | 81% | 65 | 79 | 3 |
| language/statements/generators | 510 | 455 | 89% | 42 | 10 | 3 |
| language/statements/if | 123 | 101 | 82% | 0 | 22 | 0 |
| language/statements/labeled | 36 | 32 | 88% | 0 | 4 | 0 |
| language/statements/let | 287 | 265 | 92% | 20 | 2 | 0 |
| language/statements/return | 30 | 28 | 93% | 2 | 0 | 0 |
| language/statements/switch | 213 | 165 | 77% | 0 | 48 | 0 |
| language/statements/throw | 28 | 26 | 92% | 2 | 0 | 0 |
| language/statements/try | 385 | 343 | 89% | 14 | 28 | 0 |
| language/statements/using | 154 | 58 | 37% | 92 | 4 | 0 |
| language/statements/variable | 309 | 256 | 82% | 25 | 28 | 0 |
| language/statements/while | 71 | 57 | 80% | 0 | 14 | 0 |
| language/statements/with | 182 | 17 | 9% | 2 | 163 | 0 |
| language/types | 211 | 150 | 71% | 36 | 25 | 0 |
| language/white-space | 134 | 102 | 76% | 0 | 32 | 0 |

## What fails most under `language`

| Runs | Outcome | Message | One test |
|---:|---|---|---|
| 3502 | Failed | TypeError: bind is not a function | arguments-object/10.6-11-b-1.js |
| 2256 | NotYet | yield* in an async generator is not there yet | expressions/async-generator/expression-yield-star-before-newline.js |
| 1285 | NotYet | a direct eval is not there yet | arguments-object/10.5-1-s.js |
| 344 | NotYet | Boolean is not there yet | expressions/addition/S11.6.1_A3.1_T1.1.js |
| 338 | NotYet | an expression of the kind BigIntLiteral is not there yet | expressions/addition/bigint-and-number.js |
| 330 | Failed | no error, expected SyntaxError | global-code/decl-lex-restricted-global.js |
| 320 | Failed | Test262Error: Expected SameValue(..) to be true | arguments-object/10.6-5-1.js |
| 274 | NotYet | a statement of the kind WithStatement is not there yet | comments/hashbang/use-strict.js |
| 227 | Failed | TypeError: String is not a constructor | expressions/addition/S11.6.1_A3.2_T1.1.js |
| 207 | NotYet | TypeError: new Number is not there yet | expressions/addition/S11.6.1_A3.1_T1.2.js |
| 197 | NotYet | isNaN is not there yet | comments/S7.4_A1_T1.js |
| 184 | NotYet | TypeError: a function from a text is not there yet | directive-prologue/10.1.1-29-s.js |
| 154 | Failed | Test262Error: Expected a SyntaxError but got a ReferenceError | eval-code/indirect/export.js |
| 136 | NotYet | TypeError: a getter with a number as its name is not there yet | computed-property-names/object/accessor/getter-super.js |
| 132 | Failed | Test262:AsyncTestFailure:Test262Error: Test262Error: Expected SameValue(..) to be true | expressions/async-generator/dstr/ary-ptrn-elem-id-init-fn-name-cover.js |
| 103 | NotYet | eval is not there yet | comments/hashbang/eval-indirect.js |
| 94 | Failed | Test262Error: Expected a TypeError to be thrown but no exception was thrown at all | arguments-object/10.6-13-c-1-s.js |
| 93 | Failed | TypeError: getOwnPropertyDescriptor is not a function | arguments-object/10.6-12-2.js |
| 93 | Failed | SyntaxError: Unexpected token 'x' | statements/await-using/await-using-allows-null-initializer.js |
| 88 | Failed | TypeError: getOwnPropertyNames is not a function | computed-property-names/basics/number.js |
| 77 | Failed | Test262:AsyncTestFailure:TypeError: getOwnPropertyDescriptor is not a function | expressions/async-arrow-function/forbidden-ext/b2/async-arrow-function-forbidden-ext-indirect-access-own-prop-caller-get.js |
| 76 | Failed | TypeError: apply is not a function | expressions/array/spread-mult-empty.js |
| 69 | Failed | SyntaxError: Unexpected token '_' | statements/await-using/Symbol.asyncDispose-getter.js |
| 68 | Failed | Test262Error: Expected a TypeError but got a Test262Error | expressions/compound-assignment/S11.13.2_A7.10_T1.js |
| 57 | Failed | Test262Error: Expected a ReferenceError to be thrown but no exception was thrown at all | expressions/arrow-function/dflt-params-ref-self.js |
| 52 | Failed | $DONE was not called | expressions/dynamic-import/catch/nested-arrow-import-catch-instn-iee-err-ambiguous-import.js |
| 43 | NotYet | TypeError: Object.defineProperty for an element or the length of an array is not there yet | arguments-object/mapped/enumerable-configurable-accessor-descriptor.js |
| 40 | NotYet | Proxy is not there yet | expressions/class/elements/fields-multiple-definitions-static-private-methods-proxy.js |
| 40 | Failed | Test262:AsyncTestFailure:ReferenceError: Reflect is not defined | expressions/dynamic-import/namespace/await-ns-define-own-property.js |
| 38 | NotYet | Reflect is not there yet | expressions/class/elements/private-methods/prod-private-async-generator.js |
| 36 | NotYet | an assignment to super.x is not there yet | expressions/assignment/target-super-computed-reference-null.js |
| 34 | Broken | InvalidCastException: Unable to cast object of type 'JsEngine.JsFunction' to type 'JsEngine.Cell'. | expressions/arrow-function/scope-paramsbody-var-open.js |
| 30 | Failed | Test262Error: ToPropertyKey(prop) is performed once Expected SameValue(..) to be true | expressions/compound-assignment/left-hand-side-property-reference-topropertykey-once-add.js |
| 29 | NotYet | $262.createRealm is not there yet | eval-code/indirect/realm.js |
| 26 | NotYet | new.target in an arrow function is not there yet | expressions/arrow-function/lexical-new.target-closure-returned.js |
| 26 | Failed | TypeError: preventExtensions is not a function | expressions/assignment/11.13.1-3-s.js |
| 24 | NotYet | Uint8Array is not there yet | destructuring/binding/typedarray-backed-by-resizable-buffer.js |
| 24 | Failed | SyntaxError: Unexpected token '_1' | statements/await-using/initializer-Symbol.asyncDispose-called-if-subsequent-initializer-throws-in-forstatement-head.js |
| 22 | Failed | Test262Error: Expected a Test262Error to be thrown but no exception was thrown at all | expressions/assignment/dstr/array-elem-trlg-iter-list-rtrn-close-err.js |
| 22 | Failed | Test262Error: ?ToNumeric(lhs) throws. Expected a TypeError but got a Test262Error | expressions/bitwise-and/order-of-evaluation.js |

## What fails most under `built-ins`

| Runs | Outcome | Message | One test |
|---:|---|---|---|
| 5176 | Failed | TypeError: bind is not a function | AggregateError/cause-property.js |
| 3056 | NotYet | Float64Array is not there yet | Array/prototype/every/callbackfn-resize-arraybuffer.js |
| 1287 | NotYet | an expression of the kind BigIntLiteral is not there yet | Array/fromAsync/asyncitems-arraylike-length-accessor-throws.js |
| 1160 | Failed | TypeError: Cannot read properties of undefined (reading 'call') | Array/from/Array.from_forwards-length-for-array-likes.js |
| 1110 | NotYet | Date is not there yet | Array/isArray/15.4.3.2-1-9.js |
| 1046 | NotYet | TypeError: Object.defineProperty for an element or the length of an array is not there yet | Array/of/does-not-use-prototype-properties.js |
| 1036 | Failed | TypeError: getOwnPropertyDescriptor is not a function | Array/Symbol.species/return-value.js |
| 1006 | NotYet | this trial has no flag u | Array/fromAsync/asyncitems-arraylike-promise.js |
| 1000 | NotYet | ArrayBuffer is not there yet | Array/from/items-is-arraybuffer.js |
| 762 | Failed | Test262Error: Expected a TypeError but got a ReferenceError | ArrayBuffer/options-maxbytelength-object.js |
| 722 | NotYet | Iterator is not there yet | Iterator/concat/completed-after-abrupt-completion.js |
| 697 | NotYet | Proxy is not there yet | AggregateError/newtarget-proto-custom.js |
| 577 | NotYet | RegExp is not there yet | Array/isArray/15.4.3.2-1-10.js |
| 532 | Failed | TypeError: String is not a constructor | Array/S15.4_A1.1_T8.js |
| 468 | NotYet | Set is not there yet | Map/prototype/getOrInsertComputed/does-not-have-mapdata-internal-slot-set.js |
| 460 | NotYet | TypeError: the methods of arrays are there for arrays only | Array/prototype/forEach/15.4.4.18-1-10.js |
| 446 | NotYet | TypeError: Array with arguments is not there yet | Array/S15.4.1_A1.1_T2.js |
| 420 | NotYet | Uint8Array is not there yet | Array/prototype/at/coerced-index-resize.js |
| 414 | Failed | TypeError: defineProperties is not a function | Object/defineProperties/15.2.3.7-2-10.js |
| 384 | Failed | no error, expected SyntaxError | RegExp/property-escapes/binary-property-with-value-ASCII_-_F-negated.js |
| 362 | NotYet | Boolean is not there yet | Array/S15.4_A1.1_T6.js |
| 296 | NotYet | JSON is not there yet | Array/isArray/15.4.3.2-1-11.js |
| 290 | Failed | Test262Error: Expected a Test262Error but got a TypeError | Array/prototype/copyWithin/return-abrupt-from-end.js |
| 258 | Failed | Test262Error: isConstructor invoked with a non-function value | Array/from/not-a-constructor.js |
| 254 | NotYet | $262.createRealm is not there yet | AggregateError/proto-from-ctor-realm.js |
| 246 | NotYet | this trial has no flag v | RegExp/property-escapes/generated/strings/Basic_Emoji.js |
| 235 | NotYet | Map is not there yet | Map/Symbol.species/return-value.js |
| 225 | Failed | Test262Error: Expected SameValue(..) to be true | AggregateError/proto.js |
| 224 | NotYet | TypeError: new Number is not there yet | Array/S15.4.5.2_A3_T2.js |
| 223 | NotYet | TypeError: a function from a text is not there yet | AggregateError/newtarget-proto-fallback.js |
| 212 | NotYet | DataView is not there yet | ArrayBuffer/init-zero.js |
| 198 | NotYet | SharedArrayBuffer is not there yet | ArrayBuffer/prototype/resize/this-is-sharedarraybuffer.js |
| 180 | NotYet | this trial has no such group in a regular expression | RegExp/S15.10.2.13_A1_T3.js |
| 161 | Failed | TypeError: filter is not a function | Array/prototype/filter/15.4.4.20-10-1.js |
| 158 | NotYet | Reflect is not there yet | Array/length/define-own-prop-length-no-value-order.js |
| 150 | NotYet | TypeError: Number.prototype.toString of something else, or with a radix, is not there yet | Number/prototype/S15.7.3.1_A3.js |
| 148 | NotYet | $262.agent is not there yet | Atomics/notify/count-defaults-to-infinity-missing.js |
| 144 | Failed | TypeError: every is not a function | Array/prototype/every/15.4.4.16-2-2.js |
| 143 | Failed | TypeError: some is not a function | Array/prototype/some/15.4.4.17-2-2.js |
| 138 | Failed | TypeError: trim is not a function | String/prototype/trim/15.5.4.20-1-8.js |
