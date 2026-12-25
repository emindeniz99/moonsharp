# Our engine and test262

Made by `own.sh`. Runs, not files: most tests run as sloppy and as strict code.

| Folder | Runs | Passed | | Failed | Not there yet | Broken |
|---|---:|---:|---:|---:|---:|---:|
| **all** | 82908 | 75933 | 91% | 1604 | 5371 | 0 |
| **annexB** | 1255 | 937 | 74% | 1 | 317 | 0 |
| annexB/built-ins | 412 | 408 | 99% | 0 | 4 | 0 |
| annexB/language | 811 | 501 | 61% | 0 | 310 | 0 |
| annexB/language/expressions | 9 | 6 | 66% | 0 | 3 | 0 |
| annexB/language/statements | 23 | 22 | 95% | 1 | 0 | 0 |
| **built-ins** | 37873 | 32921 | 86% | 1518 | 3434 | 0 |
| built-ins/AggregateError | 50 | 48 | 96% | 0 | 2 | 0 |
| built-ins/Array | 6119 | 5555 | 90% | 272 | 292 | 0 |
| built-ins/ArrayBuffer | 442 | 366 | 82% | 58 | 18 | 0 |
| built-ins/ArrayIteratorPrototype | 46 | 46 | 100% | 0 | 0 | 0 |
| built-ins/AsyncDisposableStack | 208 | 206 | 99% | 0 | 2 | 0 |
| built-ins/AsyncFromSyncIteratorPrototype | 76 | 60 | 78% | 16 | 0 | 0 |
| built-ins/AsyncFunction | 36 | 34 | 94% | 0 | 2 | 0 |
| built-ins/AsyncGeneratorFunction | 46 | 42 | 91% | 0 | 4 | 0 |
| built-ins/AsyncGeneratorPrototype | 96 | 92 | 95% | 4 | 0 | 0 |
| built-ins/AsyncIteratorPrototype | 26 | 26 | 100% | 0 | 0 | 0 |
| built-ins/Atomics | 778 | 0 | 0% | 64 | 714 | 0 |
| built-ins/BigInt | 154 | 152 | 98% | 0 | 2 | 0 |
| built-ins/Boolean | 101 | 97 | 96% | 0 | 4 | 0 |
| built-ins/DataView | 1120 | 912 | 81% | 128 | 80 | 0 |
| built-ins/Date | 1204 | 1198 | 99% | 0 | 6 | 0 |
| built-ins/DisposableStack | 186 | 184 | 98% | 0 | 2 | 0 |
| built-ins/Error | 186 | 136 | 73% | 40 | 10 | 0 |
| built-ins/FinalizationRegistry | 94 | 92 | 97% | 0 | 2 | 0 |
| built-ins/Function | 872 | 816 | 93% | 20 | 36 | 0 |
| built-ins/GeneratorFunction | 46 | 42 | 91% | 0 | 4 | 0 |
| built-ins/GeneratorPrototype | 122 | 122 | 100% | 0 | 0 | 0 |
| built-ins/Infinity | 10 | 10 | 100% | 0 | 0 | 0 |
| built-ins/Iterator | 1368 | 880 | 64% | 486 | 2 | 0 |
| built-ins/JSON | 332 | 274 | 82% | 54 | 4 | 0 |
| built-ins/Map | 405 | 352 | 86% | 49 | 4 | 0 |
| built-ins/MapIteratorPrototype | 22 | 22 | 100% | 0 | 0 | 0 |
| built-ins/Math | 654 | 634 | 96% | 20 | 0 | 0 |
| built-ins/NaN | 10 | 10 | 100% | 0 | 0 | 0 |
| built-ins/NativeErrors | 188 | 176 | 93% | 0 | 12 | 0 |
| built-ins/Number | 680 | 678 | 99% | 0 | 2 | 0 |
| built-ins/Object | 6802 | 6748 | 99% | 28 | 26 | 0 |
| built-ins/Promise | 1280 | 1268 | 99% | 10 | 2 | 0 |
| built-ins/Proxy | 606 | 525 | 86% | 0 | 81 | 0 |
| built-ins/Reflect | 306 | 304 | 99% | 2 | 0 | 0 |
| built-ins/RegExp | 3756 | 3716 | 98% | 2 | 38 | 0 |
| built-ins/RegExpStringIteratorPrototype | 34 | 34 | 100% | 0 | 0 | 0 |
| built-ins/Set | 764 | 760 | 99% | 0 | 4 | 0 |
| built-ins/SetIteratorPrototype | 22 | 22 | 100% | 0 | 0 | 0 |
| built-ins/SharedArrayBuffer | 208 | 0 | 0% | 44 | 164 | 0 |
| built-ins/String | 2443 | 2410 | 98% | 2 | 31 | 0 |
| built-ins/StringIteratorPrototype | 14 | 14 | 100% | 0 | 0 | 0 |
| built-ins/SuppressedError | 44 | 42 | 95% | 0 | 2 | 0 |
| built-ins/Symbol | 192 | 156 | 81% | 2 | 34 | 0 |
| built-ins/ThrowTypeError | 28 | 26 | 92% | 0 | 2 | 0 |
| built-ins/TypedArray | 2890 | 1750 | 60% | 20 | 1120 | 0 |
| built-ins/TypedArrayConstructors | 1446 | 730 | 50% | 16 | 700 | 0 |
| built-ins/Uint8Array | 140 | 16 | 11% | 124 | 0 | 0 |
| built-ins/WeakMap | 281 | 232 | 82% | 47 | 2 | 0 |
| built-ins/WeakRef | 58 | 56 | 96% | 0 | 2 | 0 |
| built-ins/WeakSet | 170 | 168 | 98% | 0 | 2 | 0 |
| built-ins/decodeURI | 110 | 108 | 98% | 2 | 0 | 0 |
| built-ins/decodeURIComponent | 112 | 110 | 98% | 2 | 0 | 0 |
| built-ins/encodeURI | 62 | 60 | 96% | 2 | 0 | 0 |
| built-ins/encodeURIComponent | 62 | 60 | 96% | 2 | 0 | 0 |
| built-ins/eval | 20 | 16 | 80% | 2 | 2 | 0 |
| built-ins/global | 56 | 40 | 71% | 0 | 16 | 0 |
| built-ins/isFinite | 30 | 30 | 100% | 0 | 0 | 0 |
| built-ins/isNaN | 30 | 30 | 100% | 0 | 0 | 0 |
| built-ins/parseFloat | 108 | 108 | 100% | 0 | 0 | 0 |
| built-ins/parseInt | 110 | 110 | 100% | 0 | 0 | 0 |
| built-ins/undefined | 12 | 10 | 83% | 0 | 2 | 0 |
| **language** | 43780 | 42075 | 96% | 85 | 1620 | 0 |
| language/arguments-object | 458 | 456 | 99% | 0 | 2 | 0 |
| language/asi | 204 | 204 | 100% | 0 | 0 | 0 |
| language/block-scope | 287 | 285 | 99% | 0 | 2 | 0 |
| language/comments | 81 | 70 | 86% | 0 | 11 | 0 |
| language/computed-property-names | 96 | 96 | 100% | 0 | 0 | 0 |
| language/destructuring | 37 | 34 | 91% | 0 | 3 | 0 |
| language/directive-prologue | 62 | 53 | 85% | 0 | 9 | 0 |
| language/eval-code | 454 | 108 | 23% | 4 | 342 | 0 |
| language/export | 3 | 3 | 100% | 0 | 0 | 0 |
| language/expressions/addition | 95 | 93 | 97% | 0 | 2 | 0 |
| language/expressions/array | 104 | 104 | 100% | 0 | 0 | 0 |
| language/expressions/arrow-function | 643 | 629 | 97% | 0 | 14 | 0 |
| language/expressions/assignment | 850 | 840 | 98% | 2 | 8 | 0 |
| language/expressions/assignmenttargettype | 623 | 623 | 100% | 0 | 0 | 0 |
| language/expressions/async-arrow-function | 110 | 107 | 97% | 0 | 3 | 0 |
| language/expressions/async-function | 161 | 153 | 95% | 0 | 8 | 0 |
| language/expressions/async-generator | 1212 | 1202 | 99% | 0 | 10 | 0 |
| language/expressions/await | 44 | 44 | 100% | 0 | 0 | 0 |
| language/expressions/bitwise-and | 59 | 57 | 96% | 0 | 2 | 0 |
| language/expressions/bitwise-not | 32 | 30 | 93% | 0 | 2 | 0 |
| language/expressions/bitwise-or | 59 | 57 | 96% | 0 | 2 | 0 |
| language/expressions/bitwise-xor | 59 | 57 | 96% | 0 | 2 | 0 |
| language/expressions/call | 165 | 143 | 86% | 0 | 22 | 0 |
| language/expressions/class | 8110 | 7998 | 98% | 0 | 112 | 0 |
| language/expressions/coalesce | 44 | 44 | 100% | 0 | 0 | 0 |
| language/expressions/comma | 10 | 8 | 80% | 0 | 2 | 0 |
| language/expressions/compound-assignment | 788 | 715 | 90% | 0 | 73 | 0 |
| language/expressions/concatenation | 10 | 8 | 80% | 0 | 2 | 0 |
| language/expressions/conditional | 40 | 38 | 95% | 0 | 2 | 0 |
| language/expressions/delete | 103 | 100 | 97% | 0 | 3 | 0 |
| language/expressions/division | 89 | 85 | 95% | 0 | 4 | 0 |
| language/expressions/does-not-equals | 75 | 71 | 94% | 0 | 4 | 0 |
| language/expressions/dynamic-import | 1167 | 1153 | 98% | 2 | 12 | 0 |
| language/expressions/equals | 93 | 89 | 95% | 0 | 4 | 0 |
| language/expressions/exponentiation | 88 | 88 | 100% | 0 | 0 | 0 |
| language/expressions/function | 484 | 472 | 97% | 0 | 12 | 0 |
| language/expressions/generators | 546 | 534 | 97% | 0 | 12 | 0 |
| language/expressions/greater-than | 97 | 95 | 97% | 0 | 2 | 0 |
| language/expressions/greater-than-or-equal | 85 | 83 | 97% | 0 | 2 | 0 |
| language/expressions/grouping | 16 | 14 | 87% | 0 | 2 | 0 |
| language/expressions/import.meta | 27 | 26 | 96% | 0 | 1 | 0 |
| language/expressions/in | 69 | 67 | 97% | 0 | 2 | 0 |
| language/expressions/instanceof | 85 | 75 | 88% | 8 | 2 | 0 |
| language/expressions/left-shift | 89 | 87 | 97% | 0 | 2 | 0 |
| language/expressions/less-than | 89 | 87 | 97% | 0 | 2 | 0 |
| language/expressions/less-than-or-equal | 93 | 91 | 97% | 0 | 2 | 0 |
| language/expressions/logical-and | 33 | 31 | 93% | 0 | 2 | 0 |
| language/expressions/logical-assignment | 138 | 138 | 100% | 0 | 0 | 0 |
| language/expressions/logical-not | 38 | 34 | 89% | 0 | 4 | 0 |
| language/expressions/logical-or | 33 | 31 | 93% | 0 | 2 | 0 |
| language/expressions/member-expression | 2 | 0 | 0% | 2 | 0 | 0 |
| language/expressions/modulus | 79 | 77 | 97% | 0 | 2 | 0 |
| language/expressions/multiplication | 79 | 77 | 97% | 0 | 2 | 0 |
| language/expressions/new | 118 | 112 | 94% | 0 | 6 | 0 |
| language/expressions/new.target | 28 | 28 | 100% | 0 | 0 | 0 |
| language/expressions/object | 2252 | 2216 | 98% | 2 | 34 | 0 |
| language/expressions/optional-chaining | 76 | 76 | 100% | 0 | 0 | 0 |
| language/expressions/postfix-decrement | 65 | 61 | 93% | 0 | 4 | 0 |
| language/expressions/postfix-increment | 66 | 62 | 93% | 0 | 4 | 0 |
| language/expressions/prefix-decrement | 58 | 54 | 93% | 0 | 4 | 0 |
| language/expressions/prefix-increment | 57 | 53 | 92% | 0 | 4 | 0 |
| language/expressions/property-accessors | 42 | 36 | 85% | 2 | 4 | 0 |
| language/expressions/relational | 2 | 2 | 100% | 0 | 0 | 0 |
| language/expressions/right-shift | 73 | 71 | 97% | 0 | 2 | 0 |
| language/expressions/strict-does-not-equals | 59 | 55 | 93% | 0 | 4 | 0 |
| language/expressions/strict-equals | 59 | 55 | 93% | 0 | 4 | 0 |
| language/expressions/subtraction | 75 | 73 | 97% | 0 | 2 | 0 |
| language/expressions/super | 184 | 170 | 92% | 4 | 10 | 0 |
| language/expressions/tagged-template | 46 | 38 | 82% | 0 | 8 | 0 |
| language/expressions/template-literal | 114 | 112 | 98% | 0 | 2 | 0 |
| language/expressions/this | 11 | 4 | 36% | 0 | 7 | 0 |
| language/expressions/typeof | 32 | 30 | 93% | 0 | 2 | 0 |
| language/expressions/unary-minus | 28 | 26 | 92% | 0 | 2 | 0 |
| language/expressions/unary-plus | 34 | 30 | 88% | 0 | 4 | 0 |
| language/expressions/unsigned-right-shift | 89 | 87 | 97% | 0 | 2 | 0 |
| language/expressions/void | 18 | 16 | 88% | 0 | 2 | 0 |
| language/expressions/yield | 123 | 114 | 92% | 8 | 1 | 0 |
| language/function-code | 281 | 270 | 96% | 0 | 11 | 0 |
| language/future-reserved-words | 85 | 85 | 100% | 0 | 0 | 0 |
| language/global-code | 75 | 65 | 86% | 8 | 2 | 0 |
| language/identifier-resolution | 22 | 16 | 72% | 1 | 5 | 0 |
| language/identifiers | 535 | 535 | 100% | 0 | 0 | 0 |
| language/import | 26 | 16 | 61% | 10 | 0 | 0 |
| language/keywords | 50 | 50 | 100% | 0 | 0 | 0 |
| language/line-terminators | 82 | 64 | 78% | 0 | 18 | 0 |
| language/literals | 1041 | 988 | 94% | 0 | 53 | 0 |
| language/module-code | 597 | 585 | 97% | 12 | 0 | 0 |
| language/punctuators | 22 | 22 | 100% | 0 | 0 | 0 |
| language/reserved-words | 53 | 53 | 100% | 0 | 0 | 0 |
| language/rest-parameters | 22 | 22 | 100% | 0 | 0 | 0 |
| language/source-text | 2 | 2 | 100% | 0 | 0 | 0 |
| language/statementList | 160 | 80 | 50% | 0 | 80 | 0 |
| language/statements/async-function | 133 | 128 | 96% | 0 | 5 | 0 |
| language/statements/async-generator | 590 | 585 | 99% | 2 | 3 | 0 |
| language/statements/await-using | 188 | 186 | 98% | 0 | 2 | 0 |
| language/statements/block | 38 | 38 | 100% | 0 | 0 | 0 |
| language/statements/break | 40 | 38 | 95% | 0 | 2 | 0 |
| language/statements/class | 8741 | 8597 | 98% | 10 | 134 | 0 |
| language/statements/const | 271 | 269 | 99% | 0 | 2 | 0 |
| language/statements/continue | 48 | 46 | 95% | 0 | 2 | 0 |
| language/statements/debugger | 4 | 4 | 100% | 0 | 0 | 0 |
| language/statements/do-while | 69 | 57 | 82% | 0 | 12 | 0 |
| language/statements/empty | 4 | 2 | 50% | 0 | 2 | 0 |
| language/statements/expression | 6 | 2 | 33% | 0 | 4 | 0 |
| language/statements/for | 754 | 736 | 97% | 2 | 16 | 0 |
| language/statements/for-await-of | 2431 | 2425 | 99% | 6 | 0 | 0 |
| language/statements/for-in | 206 | 181 | 87% | 0 | 25 | 0 |
| language/statements/for-of | 1442 | 1419 | 98% | 0 | 23 | 0 |
| language/statements/function | 783 | 734 | 93% | 0 | 49 | 0 |
| language/statements/generators | 510 | 500 | 98% | 0 | 10 | 0 |
| language/statements/if | 123 | 105 | 85% | 0 | 18 | 0 |
| language/statements/labeled | 36 | 32 | 88% | 0 | 4 | 0 |
| language/statements/let | 287 | 285 | 99% | 0 | 2 | 0 |
| language/statements/return | 30 | 30 | 100% | 0 | 0 | 0 |
| language/statements/switch | 213 | 169 | 79% | 0 | 44 | 0 |
| language/statements/throw | 28 | 28 | 100% | 0 | 0 | 0 |
| language/statements/try | 385 | 357 | 92% | 0 | 28 | 0 |
| language/statements/using | 154 | 150 | 97% | 0 | 4 | 0 |
| language/statements/variable | 309 | 297 | 96% | 0 | 12 | 0 |
| language/statements/while | 71 | 57 | 80% | 0 | 14 | 0 |
| language/statements/with | 182 | 20 | 10% | 0 | 162 | 0 |
| language/types | 211 | 198 | 93% | 0 | 13 | 0 |
| language/white-space | 134 | 102 | 76% | 0 | 32 | 0 |

## What fails most under `language`

| Runs | Outcome | Message | One test |
|---:|---|---|---|
| 1282 | NotYet | a direct eval is not there yet | arguments-object/10.5-1-s.js |
| 274 | NotYet | a statement of the kind WithStatement is not there yet | comments/hashbang/use-strict.js |
| 29 | NotYet | $262.createRealm is not there yet | eval-code/indirect/realm.js |
| 16 | NotYet | BigInt64Array is not there yet | destructuring/binding/typedarray-backed-by-resizable-buffer.js |
| 8 | Failed | Test262Error: Expected SameValue(..) to be true (<anonymous>:92:3) | expressions/object/computed-property-name-topropertykey-before-value-evaluation.js |
| 8 | Failed | Test262Error: Expected a TypeError to be thrown but no exception was thrown at all (<anonymous>:144:3) | statements/class/elements/privatefieldadd-typeerror.js |
| 5 | Failed | TypeError: Import attribute type 'text' is not supported | import/import-attributes/text-empty.js |
| 5 | Failed | TypeError: Import attribute type 'bytes' is not supported | import/import-bytes/bytes-from-empty.js |
| 4 | Failed | Test262Error: declaration preceding Expected SameValue(..) to be true (<anonymous>:92:3) | eval-code/indirect/non-definable-function-with-function.js |
| 4 | NotYet | BigUint64Array is not there yet | expressions/class/subclass-builtins/subclass-BigUint64Array.js |
| 4 | NotYet | SharedArrayBuffer is not there yet | expressions/class/subclass-builtins/subclass-SharedArrayBuffer.js |
| 4 | Failed | Test262Error: access count (second iteration) Expected SameValue(..) to be true (<anonymous>:92:3) | expressions/yield/star-rhs-iter-rtrn-res-done-no-value.js |
| 3 | Failed | Test262Error: Expected a ReferenceError to be thrown but no exception was thrown at all | module-code/namespace/internals/object-hasOwnProperty-binding-uninit.js |
| 2 | NotYet | SyntaxError: a direct eval is not there yet (<anonymous>:14:22) | directive-prologue/10.1.1-29-s.js |
| 2 | Failed | Test262Error: Actual [source, source-key, target, target-key, source-key-tostring, get, target-key-tostring, s | expressions/assignment/destructuring/keyed-destructuring-property-reference-target-evaluation-order.js |
| 2 | Failed | Test262:AsyncTestFailure:TypeError: Import attribute type 'text' is not supported | expressions/dynamic-import/import-attributes/2nd-param-with-type-text.js |
| 2 | Failed | Test262Error: Expected a DummyError but got a TypeError (<anonymous>:138:7) | expressions/instanceof/prototype-getter-with-object-throws.js |
| 2 | Failed | Test262Error: Expected a TypeError but got a Test262Error (<anonymous>:138:7) | expressions/member-expression/computed-reference-null-or-undefined.js |
| 2 | Failed | Test262Error: First result `done` flag Expected SameValue(..) to be true (<anonymous>:92:3) | expressions/yield/star-iterable.js |
| 2 | Failed | Test262Error: access count (first iteration) Expected SameValue(..) to be true (<anonymous>:92:3) | expressions/yield/star-rhs-iter-nrml-res-done-no-value.js |
| 2 | Failed | Test262Error: bindings not created for writable, non-enumerable data property Expected a ReferenceError to be  | global-code/script-decl-func-err-non-configurable.js |
| 2 | Failed | Test262Error: `const` binding Expected a SyntaxError but got a ReferenceError (<anonymous>:138:7) | global-code/script-decl-lex-lex.js |
| 2 | Failed | Test262Error: function Expected a SyntaxError but got a ReferenceError (<anonymous>:138:7) | global-code/script-decl-lex-var.js |
| 2 | Failed | Test262Error: `var` on `const` binding Expected a SyntaxError but got a ReferenceError (<anonymous>:138:7) | global-code/script-decl-var-collision.js |
| 2 | Failed | Test262Error: Expected SameValue(..) to be true | module-code/export-expname-binding-index.js |
| 2 | Failed | Test262:AsyncTestFailure:Test262Error: Test262Error: Actual [start, tick 1, get return, get then, tick 2, tick | statements/async-generator/yield-star-return-then-getter-ticks.js |
| 2 | Failed | Test262:AsyncTestFailure:Test262Error: Test262Error: Actual [start, tick 1, catch, tick 2] and expected [start | statements/for-await-of/async-from-sync-iterator-continuation-abrupt-completion-get-constructor.js |
| 2 | Failed | Test262:AsyncTestFailure:Test262Error: Test262Error: Promise should be rejected, got: undefined | statements/for-await-of/iterator-close-non-throw-get-method-abrupt.js |
| 2 | Failed | Test262:AsyncTestFailure:Test262Error: Test262Error: Actual [pre, constructor, tick 1, loop, tick 2, post, tic | statements/for-await-of/ticks-with-sync-iter-resolved-promise-and-constructor-lookup.js |
| 1 | NotYet | SyntaxError: a direct eval is not there yet (<anonymous>:13:22) | directive-prologue/10.1.1-32-s.js |
| 1 | NotYet | SyntaxError: a direct eval is not there yet (/test/language/eval-code/direct/export.js) | eval-code/direct/export.js |
| 1 | NotYet | SyntaxError: a direct eval is not there yet (/test/language/eval-code/direct/import.js) | eval-code/direct/import.js |
| 1 | NotYet | SyntaxError: a statement of the kind WithStatement is not there yet (<anonymous>:21:9) | eval-code/indirect/always-non-strict.js |
| 1 | NotYet | SyntaxError: a direct eval is not there yet (/test/language/expressions/import.meta/not-accessible-from-direct | expressions/import.meta/not-accessible-from-direct-eval.js |
| 1 | Failed | TypeError: Right-hand side of 'instanceof' is not callable (<anonymous>:27:16) | expressions/instanceof/primitive-prototype-with-primitive.js |
| 1 | Failed | TypeError: Right-hand side of 'instanceof' is not callable (<anonymous>:29:16) | expressions/instanceof/primitive-prototype-with-primitive.js |
| 1 | Failed | TypeError: Right-hand side of 'instanceof' is not callable (<anonymous>:44:17) | expressions/instanceof/prototype-getter-with-object.js |
| 1 | Failed | TypeError: Right-hand side of 'instanceof' is not callable (<anonymous>:46:17) | expressions/instanceof/prototype-getter-with-object.js |
| 1 | Failed | TypeError: Right-hand side of 'instanceof' is not callable (<anonymous>:32:16) | expressions/instanceof/prototype-getter-with-primitive.js |
| 1 | Failed | TypeError: Right-hand side of 'instanceof' is not callable (<anonymous>:34:16) | expressions/instanceof/prototype-getter-with-primitive.js |

## What fails most under `built-ins`

| Runs | Outcome | Message | One test |
|---:|---|---|---|
| 1846 | NotYet | BigInt64Array is not there yet | Array/prototype/at/typed-array-resizable-buffer.js |
| 554 | NotYet | SharedArrayBuffer is not there yet | ArrayBuffer/prototype/byteLength/this-is-sharedarraybuffer.js |
| 326 | NotYet | $262.createRealm is not there yet | AggregateError/proto-from-ctor-realm.js |
| 230 | NotYet | Atomics is not there yet | Atomics/Symbol.toStringTag.js |
| 224 | NotYet | $262.agent is not there yet | Atomics/notify/bigint/notify-all-on-loc.js |
| 124 | Failed | Test262:AsyncTestFailure:TypeError: Array.fromAsync is not a function | Array/fromAsync/async-iterable-async-mapped-awaits-once.js |
| 90 | Failed | TypeError: Cannot convert undefined or null to object (<anonymous>:52:22) | Array/fromAsync/length.js |
| 68 | NotYet | a direct eval is not there yet | Boolean/S9.2_A1_T1.js |
| 54 | Failed | Test262Error: Expected SameValue(..) to be true (<anonymous>:92:3) | Array/prototype/exotic-array.js |
| 42 | Failed | Test262Error: isConstructor invoked with a non-function value (<anonymous>:13:7) | Array/fromAsync/not-a-constructor.js |
| 36 | Failed | Test262Error: no arg factories match include immutable and exclude undefined (<anonymous>:274:5) | Atomics/add/immutable-buffer.js |
| 34 | Failed | Test262Error: Expected a TypeError but got a ReferenceError (<anonymous>:138:7) | Atomics/notify/non-int32-typedarray-throws.js |
| 30 | NotYet | BigUint64Array is not there yet | Atomics/notify/bigint/non-bigint64-typedarray-throws.js |
| 24 | Failed | Test262Error: Expected a Test262Error but got a TypeError (<anonymous>:138:7) | DataView/prototype/setBigInt64/detached-buffer-after-bigint-value.js |
| 24 | Failed | Test262Error: Expected a Test262Error to be thrown but no exception was thrown at all (<anonymous>:144:3) | Function/prototype/Symbol.hasInstance/value-get-prototype-of-err.js |
| 22 | NotYet | TypeError: elements of an object of this kind are not there yet (<anonymous>:17:8) | Array/prototype/every/15.4.4.16-1-11.js |
| 18 | NotYet | TypeError: elements of an object of this kind are not there yet (<anonymous>:15:8) | Array/prototype/every/15.4.4.16-1-11.js |
| 18 | Failed | Test262Error: Expected a SyntaxError but got a TypeError (<anonymous>:138:7) | JSON/rawJSON/illegal-empty-and-start-end-chars.js |
| 16 | Failed | Test262Error: Expected a RangeError but got a TypeError (<anonymous>:138:7) | Iterator/prototype/chunks/argument-effect-order.js |
| 14 | Failed | Test262Error: Method must exist. Expected SameValue(..) to be true (<anonymous>:92:3) | ArrayBuffer/prototype/sliceToImmutable/this-becomes-detached.js |
| 14 | Failed | Test262Error: Expected a ExpectedError but got a TypeError (<anonymous>:138:7) | Iterator/zip/iterables-iteration-iterator-step-value-abrupt-completion.js |
| 12 | Failed | Test262:AsyncTestFailure:Test262Error: Test262Error: Expected SameValue(..) to be true | Array/fromAsync/sync-iterable-with-rejecting-thenable-closes.js |
| 12 | NotYet | TypeError: elements of an object of this kind are not there yet (<anonymous>:11:8) | Array/prototype/indexOf/15.4.4.14-1-11.js |
| 12 | NotYet | TypeError: elements of an object of this kind are not there yet (<anonymous>:13:8) | Array/prototype/indexOf/15.4.4.14-1-11.js |
| 12 | Failed | Test262Error: Expected a RangeError but got a ReferenceError (<anonymous>:138:7) | Atomics/notify/retrieve-length-before-index-coercion-non-shared.js |
| 12 | Failed | Test262Error: stack descriptor should be enumerable (<anonymous>:61:3) | Error/prototype/stack/setter-creates-own-property.js |
| 12 | NotYet | a statement of the kind WithStatement is not there yet | Proxy/has/call-with.js |
| 11 | Failed | TypeError: (intermediate value).transferToImmutable is not a function (<anonymous>:24:32) | DataView/prototype/setBigInt64/immutable-buffer.js |
| 11 | Failed | TypeError: (intermediate value).transferToImmutable is not a function (<anonymous>:26:32) | DataView/prototype/setBigInt64/immutable-buffer.js |
| 10 | Failed | Test262Error: DataView access at index Infinity should throw Expected a RangeError but got a TypeError (<anony | DataView/prototype/getBigInt64/detached-buffer-after-toindex-byteoffset.js |
| 9 | Failed | Test262Error: Expected a TypeError to be thrown but no exception was thrown at all (<anonymous>:144:3) | DataView/custom-proto-access-detaches-buffer.js |
| 8 | Failed | Test262:AsyncTestFailure:TypeError: Cannot read properties of undefined (reading 'call') | Array/fromAsync/this-constructor-operations.js |
| 8 | Failed | Test262Error: Expected a Test262Error but got a ReferenceError (<anonymous>:138:7) | Atomics/notify/non-shared-bufferdata-count-evaluation-throws.js |
| 8 | Failed | Test262Error: valueOf Expected a Test262Error but got a TypeError (<anonymous>:138:7) | DataView/prototype/getBigInt64/return-abrupt-from-tonumber-byteoffset.js |
| 6 | Failed | Test262:AsyncTestFailure:Test262Error: Test262Error: async mapfn rejecting should cause fromAsync to reject Ex | Array/fromAsync/mapfn-async-throws-close-async-iterator.js |
| 6 | Failed | Test262:AsyncTestFailure:Test262Error: Test262Error: sync mapfn throwing should cause fromAsync to reject Expe | Array/fromAsync/mapfn-sync-throws-close-async-iterator.js |
| 6 | Failed | Test262:AsyncTestFailure:Test262Error: Test262Error: Promise rejected if defining element fails Expected a Typ | Array/fromAsync/this-constructor-with-unsettable-element-closes-async-iterator.js |
| 6 | Failed | Test262:AsyncTestFailure:Test262Error: Test262Error: iterator closed properly Expected SameValue(..) to be tru | AsyncFromSyncIteratorPrototype/next/iterator-result-poisoned-wrapper.js |
| 6 | Failed | Test262Error: DataView access at index -1 should throw Expected a RangeError but got a TypeError (<anonymous>: | DataView/prototype/getBigInt64/negative-byteoffset-throws.js |
| 6 | Failed | Test262Error: context should be an object Expected SameValue(..) to be true (<anonymous>:92:3) | JSON/parse/reviver-context-source-array-literal.js |
