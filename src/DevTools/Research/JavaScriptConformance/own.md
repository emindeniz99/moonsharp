# Our engine and test262

Made by `own.sh`. Runs, not files: most tests run as sloppy and as strict code.

| Folder | Runs | Passed | | Failed | Not there yet | Broken |
|---|---:|---:|---:|---:|---:|---:|
| **all** | 82908 | 78396 | 94% | 1226 | 3286 | 0 |
| **annexB** | 1255 | 1252 | 99% | 0 | 3 | 0 |
| annexB/built-ins | 412 | 412 | 100% | 0 | 0 | 0 |
| annexB/language | 811 | 811 | 100% | 0 | 0 | 0 |
| annexB/language/expressions | 9 | 6 | 66% | 0 | 3 | 0 |
| annexB/language/statements | 23 | 23 | 100% | 0 | 0 | 0 |
| **built-ins** | 37873 | 33474 | 88% | 1170 | 3229 | 0 |
| built-ins/AggregateError | 50 | 48 | 96% | 0 | 2 | 0 |
| built-ins/Array | 6119 | 5925 | 96% | 26 | 168 | 0 |
| built-ins/ArrayBuffer | 442 | 368 | 83% | 56 | 18 | 0 |
| built-ins/ArrayIteratorPrototype | 46 | 46 | 100% | 0 | 0 | 0 |
| built-ins/AsyncDisposableStack | 208 | 206 | 99% | 0 | 2 | 0 |
| built-ins/AsyncFromSyncIteratorPrototype | 76 | 76 | 100% | 0 | 0 | 0 |
| built-ins/AsyncFunction | 36 | 34 | 94% | 0 | 2 | 0 |
| built-ins/AsyncGeneratorFunction | 46 | 42 | 91% | 0 | 4 | 0 |
| built-ins/AsyncGeneratorPrototype | 96 | 96 | 100% | 0 | 0 | 0 |
| built-ins/AsyncIteratorPrototype | 26 | 26 | 100% | 0 | 0 | 0 |
| built-ins/Atomics | 778 | 0 | 0% | 64 | 714 | 0 |
| built-ins/BigInt | 154 | 152 | 98% | 0 | 2 | 0 |
| built-ins/Boolean | 101 | 99 | 98% | 0 | 2 | 0 |
| built-ins/DataView | 1120 | 918 | 81% | 122 | 80 | 0 |
| built-ins/Date | 1204 | 1198 | 99% | 0 | 6 | 0 |
| built-ins/DisposableStack | 186 | 184 | 98% | 0 | 2 | 0 |
| built-ins/Error | 186 | 138 | 74% | 38 | 10 | 0 |
| built-ins/FinalizationRegistry | 94 | 92 | 97% | 0 | 2 | 0 |
| built-ins/Function | 872 | 844 | 96% | 0 | 28 | 0 |
| built-ins/GeneratorFunction | 46 | 42 | 91% | 0 | 4 | 0 |
| built-ins/GeneratorPrototype | 122 | 122 | 100% | 0 | 0 | 0 |
| built-ins/Infinity | 10 | 10 | 100% | 0 | 0 | 0 |
| built-ins/Iterator | 1368 | 880 | 64% | 486 | 2 | 0 |
| built-ins/JSON | 332 | 286 | 86% | 42 | 4 | 0 |
| built-ins/Map | 405 | 352 | 86% | 49 | 4 | 0 |
| built-ins/MapIteratorPrototype | 22 | 22 | 100% | 0 | 0 | 0 |
| built-ins/Math | 654 | 634 | 96% | 20 | 0 | 0 |
| built-ins/NaN | 10 | 10 | 100% | 0 | 0 | 0 |
| built-ins/NativeErrors | 188 | 176 | 93% | 0 | 12 | 0 |
| built-ins/Number | 680 | 678 | 99% | 0 | 2 | 0 |
| built-ins/Object | 6802 | 6770 | 99% | 8 | 24 | 0 |
| built-ins/Promise | 1280 | 1274 | 99% | 4 | 2 | 0 |
| built-ins/Proxy | 606 | 534 | 88% | 0 | 72 | 0 |
| built-ins/Reflect | 306 | 304 | 99% | 2 | 0 | 0 |
| built-ins/RegExp | 3756 | 3732 | 99% | 0 | 24 | 0 |
| built-ins/RegExpStringIteratorPrototype | 34 | 34 | 100% | 0 | 0 | 0 |
| built-ins/Set | 764 | 760 | 99% | 0 | 4 | 0 |
| built-ins/SetIteratorPrototype | 22 | 22 | 100% | 0 | 0 | 0 |
| built-ins/SharedArrayBuffer | 208 | 0 | 0% | 44 | 164 | 0 |
| built-ins/String | 2443 | 2435 | 99% | 2 | 6 | 0 |
| built-ins/StringIteratorPrototype | 14 | 14 | 100% | 0 | 0 | 0 |
| built-ins/SuppressedError | 44 | 42 | 95% | 0 | 2 | 0 |
| built-ins/Symbol | 192 | 158 | 82% | 0 | 34 | 0 |
| built-ins/ThrowTypeError | 28 | 26 | 92% | 0 | 2 | 0 |
| built-ins/TypedArray | 2890 | 1750 | 60% | 20 | 1120 | 0 |
| built-ins/TypedArrayConstructors | 1446 | 731 | 50% | 16 | 699 | 0 |
| built-ins/Uint8Array | 140 | 16 | 11% | 124 | 0 | 0 |
| built-ins/WeakMap | 281 | 232 | 82% | 47 | 2 | 0 |
| built-ins/WeakRef | 58 | 56 | 96% | 0 | 2 | 0 |
| built-ins/WeakSet | 170 | 168 | 98% | 0 | 2 | 0 |
| built-ins/decodeURI | 110 | 110 | 100% | 0 | 0 | 0 |
| built-ins/decodeURIComponent | 112 | 112 | 100% | 0 | 0 | 0 |
| built-ins/encodeURI | 62 | 62 | 100% | 0 | 0 | 0 |
| built-ins/encodeURIComponent | 62 | 62 | 100% | 0 | 0 | 0 |
| built-ins/eval | 20 | 20 | 100% | 0 | 0 | 0 |
| built-ins/global | 56 | 56 | 100% | 0 | 0 | 0 |
| built-ins/isFinite | 30 | 30 | 100% | 0 | 0 | 0 |
| built-ins/isNaN | 30 | 30 | 100% | 0 | 0 | 0 |
| built-ins/parseFloat | 108 | 108 | 100% | 0 | 0 | 0 |
| built-ins/parseInt | 110 | 110 | 100% | 0 | 0 | 0 |
| built-ins/undefined | 12 | 12 | 100% | 0 | 0 | 0 |
| **language** | 43780 | 43670 | 99% | 56 | 54 | 0 |
| language/arguments-object | 458 | 458 | 100% | 0 | 0 | 0 |
| language/asi | 204 | 204 | 100% | 0 | 0 | 0 |
| language/block-scope | 287 | 287 | 100% | 0 | 0 | 0 |
| language/comments | 81 | 81 | 100% | 0 | 0 | 0 |
| language/computed-property-names | 96 | 96 | 100% | 0 | 0 | 0 |
| language/destructuring | 37 | 34 | 91% | 1 | 2 | 0 |
| language/directive-prologue | 62 | 62 | 100% | 0 | 0 | 0 |
| language/eval-code | 454 | 446 | 98% | 6 | 2 | 0 |
| language/export | 3 | 3 | 100% | 0 | 0 | 0 |
| language/expressions/addition | 95 | 95 | 100% | 0 | 0 | 0 |
| language/expressions/array | 104 | 104 | 100% | 0 | 0 | 0 |
| language/expressions/arrow-function | 643 | 643 | 100% | 0 | 0 | 0 |
| language/expressions/assignment | 850 | 847 | 99% | 3 | 0 | 0 |
| language/expressions/assignmenttargettype | 623 | 623 | 100% | 0 | 0 | 0 |
| language/expressions/async-arrow-function | 110 | 110 | 100% | 0 | 0 | 0 |
| language/expressions/async-function | 161 | 161 | 100% | 0 | 0 | 0 |
| language/expressions/async-generator | 1212 | 1210 | 99% | 0 | 2 | 0 |
| language/expressions/await | 44 | 44 | 100% | 0 | 0 | 0 |
| language/expressions/bitwise-and | 59 | 59 | 100% | 0 | 0 | 0 |
| language/expressions/bitwise-not | 32 | 32 | 100% | 0 | 0 | 0 |
| language/expressions/bitwise-or | 59 | 59 | 100% | 0 | 0 | 0 |
| language/expressions/bitwise-xor | 59 | 59 | 100% | 0 | 0 | 0 |
| language/expressions/call | 165 | 164 | 99% | 0 | 1 | 0 |
| language/expressions/class | 8110 | 8091 | 99% | 0 | 19 | 0 |
| language/expressions/coalesce | 44 | 44 | 100% | 0 | 0 | 0 |
| language/expressions/comma | 10 | 10 | 100% | 0 | 0 | 0 |
| language/expressions/compound-assignment | 788 | 788 | 100% | 0 | 0 | 0 |
| language/expressions/concatenation | 10 | 10 | 100% | 0 | 0 | 0 |
| language/expressions/conditional | 40 | 40 | 100% | 0 | 0 | 0 |
| language/expressions/delete | 103 | 103 | 100% | 0 | 0 | 0 |
| language/expressions/division | 89 | 89 | 100% | 0 | 0 | 0 |
| language/expressions/does-not-equals | 75 | 75 | 100% | 0 | 0 | 0 |
| language/expressions/dynamic-import | 1167 | 1167 | 100% | 0 | 0 | 0 |
| language/expressions/equals | 93 | 93 | 100% | 0 | 0 | 0 |
| language/expressions/exponentiation | 88 | 88 | 100% | 0 | 0 | 0 |
| language/expressions/function | 484 | 484 | 100% | 0 | 0 | 0 |
| language/expressions/generators | 546 | 544 | 99% | 0 | 2 | 0 |
| language/expressions/greater-than | 97 | 97 | 100% | 0 | 0 | 0 |
| language/expressions/greater-than-or-equal | 85 | 85 | 100% | 0 | 0 | 0 |
| language/expressions/grouping | 16 | 16 | 100% | 0 | 0 | 0 |
| language/expressions/import.meta | 27 | 27 | 100% | 0 | 0 | 0 |
| language/expressions/in | 69 | 69 | 100% | 0 | 0 | 0 |
| language/expressions/instanceof | 85 | 85 | 100% | 0 | 0 | 0 |
| language/expressions/left-shift | 89 | 89 | 100% | 0 | 0 | 0 |
| language/expressions/less-than | 89 | 89 | 100% | 0 | 0 | 0 |
| language/expressions/less-than-or-equal | 93 | 93 | 100% | 0 | 0 | 0 |
| language/expressions/logical-and | 33 | 33 | 100% | 0 | 0 | 0 |
| language/expressions/logical-assignment | 138 | 138 | 100% | 0 | 0 | 0 |
| language/expressions/logical-not | 38 | 38 | 100% | 0 | 0 | 0 |
| language/expressions/logical-or | 33 | 33 | 100% | 0 | 0 | 0 |
| language/expressions/member-expression | 2 | 2 | 100% | 0 | 0 | 0 |
| language/expressions/modulus | 79 | 79 | 100% | 0 | 0 | 0 |
| language/expressions/multiplication | 79 | 79 | 100% | 0 | 0 | 0 |
| language/expressions/new | 118 | 116 | 98% | 0 | 2 | 0 |
| language/expressions/new.target | 28 | 28 | 100% | 0 | 0 | 0 |
| language/expressions/object | 2252 | 2250 | 99% | 2 | 0 | 0 |
| language/expressions/optional-chaining | 76 | 76 | 100% | 0 | 0 | 0 |
| language/expressions/postfix-decrement | 65 | 65 | 100% | 0 | 0 | 0 |
| language/expressions/postfix-increment | 66 | 66 | 100% | 0 | 0 | 0 |
| language/expressions/prefix-decrement | 58 | 58 | 100% | 0 | 0 | 0 |
| language/expressions/prefix-increment | 57 | 57 | 100% | 0 | 0 | 0 |
| language/expressions/property-accessors | 42 | 42 | 100% | 0 | 0 | 0 |
| language/expressions/relational | 2 | 2 | 100% | 0 | 0 | 0 |
| language/expressions/right-shift | 73 | 73 | 100% | 0 | 0 | 0 |
| language/expressions/strict-does-not-equals | 59 | 59 | 100% | 0 | 0 | 0 |
| language/expressions/strict-equals | 59 | 59 | 100% | 0 | 0 | 0 |
| language/expressions/subtraction | 75 | 75 | 100% | 0 | 0 | 0 |
| language/expressions/super | 184 | 178 | 96% | 4 | 2 | 0 |
| language/expressions/tagged-template | 46 | 44 | 95% | 0 | 2 | 0 |
| language/expressions/template-literal | 114 | 114 | 100% | 0 | 0 | 0 |
| language/expressions/this | 11 | 11 | 100% | 0 | 0 | 0 |
| language/expressions/typeof | 32 | 32 | 100% | 0 | 0 | 0 |
| language/expressions/unary-minus | 28 | 28 | 100% | 0 | 0 | 0 |
| language/expressions/unary-plus | 34 | 34 | 100% | 0 | 0 | 0 |
| language/expressions/unsigned-right-shift | 89 | 89 | 100% | 0 | 0 | 0 |
| language/expressions/void | 18 | 18 | 100% | 0 | 0 | 0 |
| language/expressions/yield | 123 | 123 | 100% | 0 | 0 | 0 |
| language/function-code | 281 | 281 | 100% | 0 | 0 | 0 |
| language/future-reserved-words | 85 | 85 | 100% | 0 | 0 | 0 |
| language/global-code | 75 | 69 | 92% | 6 | 0 | 0 |
| language/identifier-resolution | 22 | 21 | 95% | 1 | 0 | 0 |
| language/identifiers | 535 | 535 | 100% | 0 | 0 | 0 |
| language/import | 26 | 21 | 80% | 5 | 0 | 0 |
| language/keywords | 50 | 50 | 100% | 0 | 0 | 0 |
| language/line-terminators | 82 | 82 | 100% | 0 | 0 | 0 |
| language/literals | 1041 | 1041 | 100% | 0 | 0 | 0 |
| language/module-code | 597 | 585 | 97% | 12 | 0 | 0 |
| language/punctuators | 22 | 22 | 100% | 0 | 0 | 0 |
| language/reserved-words | 53 | 53 | 100% | 0 | 0 | 0 |
| language/rest-parameters | 22 | 22 | 100% | 0 | 0 | 0 |
| language/source-text | 2 | 2 | 100% | 0 | 0 | 0 |
| language/statementList | 160 | 160 | 100% | 0 | 0 | 0 |
| language/statements/async-function | 133 | 133 | 100% | 0 | 0 | 0 |
| language/statements/async-generator | 590 | 588 | 99% | 2 | 0 | 0 |
| language/statements/await-using | 188 | 188 | 100% | 0 | 0 | 0 |
| language/statements/block | 38 | 38 | 100% | 0 | 0 | 0 |
| language/statements/break | 40 | 40 | 100% | 0 | 0 | 0 |
| language/statements/class | 8741 | 8729 | 99% | 6 | 6 | 0 |
| language/statements/const | 271 | 271 | 100% | 0 | 0 | 0 |
| language/statements/continue | 48 | 48 | 100% | 0 | 0 | 0 |
| language/statements/debugger | 4 | 4 | 100% | 0 | 0 | 0 |
| language/statements/do-while | 69 | 69 | 100% | 0 | 0 | 0 |
| language/statements/empty | 4 | 4 | 100% | 0 | 0 | 0 |
| language/statements/expression | 6 | 6 | 100% | 0 | 0 | 0 |
| language/statements/for | 754 | 754 | 100% | 0 | 0 | 0 |
| language/statements/for-await-of | 2431 | 2425 | 99% | 6 | 0 | 0 |
| language/statements/for-in | 206 | 206 | 100% | 0 | 0 | 0 |
| language/statements/for-of | 1442 | 1432 | 99% | 0 | 10 | 0 |
| language/statements/function | 783 | 783 | 100% | 0 | 0 | 0 |
| language/statements/generators | 510 | 510 | 100% | 0 | 0 | 0 |
| language/statements/if | 123 | 123 | 100% | 0 | 0 | 0 |
| language/statements/labeled | 36 | 36 | 100% | 0 | 0 | 0 |
| language/statements/let | 287 | 287 | 100% | 0 | 0 | 0 |
| language/statements/return | 30 | 30 | 100% | 0 | 0 | 0 |
| language/statements/switch | 213 | 213 | 100% | 0 | 0 | 0 |
| language/statements/throw | 28 | 28 | 100% | 0 | 0 | 0 |
| language/statements/try | 385 | 385 | 100% | 0 | 0 | 0 |
| language/statements/using | 154 | 154 | 100% | 0 | 0 | 0 |
| language/statements/variable | 309 | 308 | 99% | 1 | 0 | 0 |
| language/statements/while | 71 | 71 | 100% | 0 | 0 | 0 |
| language/statements/with | 182 | 181 | 99% | 1 | 0 | 0 |
| language/types | 211 | 207 | 98% | 0 | 4 | 0 |
| language/white-space | 134 | 134 | 100% | 0 | 0 | 0 |

## What fails most under `language`

| Runs | Outcome | Message | One test |
|---:|---|---|---|
| 30 | NotYet | $262.createRealm is not there yet | eval-code/indirect/realm.js |
| 16 | NotYet | BigInt64Array is not there yet | destructuring/binding/typedarray-backed-by-resizable-buffer.js |
| 8 | Failed | Test262Error: Expected SameValue(..) to be true (<anonymous>:92:3) | expressions/object/computed-property-name-topropertykey-before-value-evaluation.js |
| 6 | Failed | Test262Error: globalThis.arguments unchanged Expected SameValue(..) to be true (<anonymous>:92:3) | eval-code/direct/arrow-fn-body-cntns-arguments-func-decl-arrow-func-declare-arguments-assign-incl-def-param-arrow-arguments.js |
| 6 | Failed | Test262Error: Expected a TypeError to be thrown but no exception was thrown at all (<anonymous>:144:3) | statements/class/subclass/derived-class-return-override-catch-super-arrow.js |
| 5 | Failed | TypeError: Import attribute type 'bytes' is not supported | import/import-bytes/bytes-from-empty.js |
| 4 | NotYet | BigUint64Array is not there yet | expressions/class/subclass-builtins/subclass-BigUint64Array.js |
| 4 | NotYet | SharedArrayBuffer is not there yet | expressions/class/subclass-builtins/subclass-SharedArrayBuffer.js |
| 3 | Failed | Test262Error: Expected a ReferenceError to be thrown but no exception was thrown at all | module-code/namespace/internals/object-hasOwnProperty-binding-uninit.js |
| 2 | Failed | Test262Error: Actual [source, source-key, target, target-key, source-key-tostring, get, target-key-tostring, s | expressions/assignment/destructuring/keyed-destructuring-property-reference-target-evaluation-order.js |
| 2 | Failed | Test262Error: `const` binding Expected a SyntaxError but got a ReferenceError (<anonymous>:138:7) | global-code/script-decl-lex-lex.js |
| 2 | Failed | Test262Error: function Expected a SyntaxError but got a ReferenceError (<anonymous>:138:7) | global-code/script-decl-lex-var.js |
| 2 | Failed | Test262Error: `var` on `const` binding Expected a SyntaxError but got a ReferenceError (<anonymous>:138:7) | global-code/script-decl-var-collision.js |
| 2 | Failed | Test262Error: Expected SameValue(..) to be true | module-code/export-expname-binding-index.js |
| 2 | Failed | Test262:AsyncTestFailure:Test262Error: Test262Error: Actual [start, tick 1, get return, get then, tick 2, tick | statements/async-generator/yield-star-return-then-getter-ticks.js |
| 2 | Failed | Test262:AsyncTestFailure:Test262Error: Test262Error: Actual [start, tick 1, catch, tick 2] and expected [start | statements/for-await-of/async-from-sync-iterator-continuation-abrupt-completion-get-constructor.js |
| 2 | Failed | Test262:AsyncTestFailure:Test262Error: Test262Error: Promise should be rejected, got: undefined | statements/for-await-of/iterator-close-non-throw-get-method-abrupt.js |
| 2 | Failed | Test262:AsyncTestFailure:Test262Error: Test262Error: Actual [pre, constructor, tick 1, loop, tick 2, post, tic | statements/for-await-of/ticks-with-sync-iter-resolved-promise-and-constructor-lookup.js |
| 1 | Failed | Test262Error: Actual [binding::source, binding::sourceKey, sourceKey, get source, binding::defaultValue, bindi | destructuring/binding/keyed-destructuring-property-reference-target-evaluation-order-with-bindings.js |
| 1 | Failed | Test262Error: Actual [binding::source, binding::sourceKey, binding::target, binding::targetKey, sourceKey, get | expressions/assignment/destructuring/keyed-destructuring-property-reference-target-evaluation-order-with-bindings.js |
| 1 | Failed | no error, expected ReferenceError | identifier-resolution/assign-to-global-undefined.js |
| 1 | Failed | ReferenceError: Cannot access 'f' before initialization | module-code/instn-named-bndng-dflt-fun-anon.js |
| 1 | Failed | ReferenceError: Cannot access 'g' before initialization | module-code/instn-named-bndng-dflt-gen-anon.js |
| 1 | Failed | Test262Error: Object.freeze: 1 Expected a TypeError to be thrown but no exception was thrown at all | module-code/namespace/internals/define-own-property.js |
| 1 | Failed | Test262Error: Expected a ReferenceError but got a Test262Error | module-code/namespace/internals/enumerate-binding-uninit.js |
| 1 | Failed | Test262Error: hasOwnProperty: local1 Expected a ReferenceError to be thrown but no exception was thrown at all | module-code/namespace/internals/get-own-property-str-found-uninit.js |
| 1 | Failed | Test262Error: Expected a ReferenceError but got a TypeError | module-code/namespace/internals/super-access-to-tdz-binding.js |
| 1 | Failed | TypeError: check is not a function | module-code/verify-dfs.js |

## What fails most under `built-ins`

| Runs | Outcome | Message | One test |
|---:|---|---|---|
| 1847 | NotYet | BigInt64Array is not there yet | Array/prototype/at/typed-array-resizable-buffer.js |
| 554 | NotYet | SharedArrayBuffer is not there yet | ArrayBuffer/prototype/byteLength/this-is-sharedarraybuffer.js |
| 326 | NotYet | $262.createRealm is not there yet | AggregateError/proto-from-ctor-realm.js |
| 230 | NotYet | Atomics is not there yet | Atomics/Symbol.toStringTag.js |
| 224 | NotYet | $262.agent is not there yet | Atomics/notify/bigint/notify-all-on-loc.js |
| 84 | Failed | TypeError: Cannot convert undefined or null to object (<anonymous>:52:22) | DataView/prototype/getBigInt64/length.js |
| 40 | Failed | Test262Error: isConstructor invoked with a non-function value (<anonymous>:13:7) | ArrayBuffer/prototype/sliceToImmutable/not-a-constructor.js |
| 36 | Failed | Test262Error: no arg factories match include immutable and exclude undefined (<anonymous>:274:5) | Atomics/add/immutable-buffer.js |
| 34 | Failed | Test262Error: Expected a TypeError but got a ReferenceError (<anonymous>:138:7) | Atomics/notify/non-int32-typedarray-throws.js |
| 32 | Failed | Test262Error: Expected SameValue(..) to be true (<anonymous>:92:3) | ArrayBuffer/prototype/immutable/return-immutable.js |
| 30 | NotYet | BigUint64Array is not there yet | Atomics/notify/bigint/non-bigint64-typedarray-throws.js |
| 24 | Failed | Test262Error: Expected a Test262Error but got a TypeError (<anonymous>:138:7) | DataView/prototype/setBigInt64/detached-buffer-after-bigint-value.js |
| 18 | Failed | Test262Error: Expected a SyntaxError but got a TypeError (<anonymous>:138:7) | JSON/rawJSON/illegal-empty-and-start-end-chars.js |
| 16 | Failed | Test262Error: Expected a RangeError but got a TypeError (<anonymous>:138:7) | Iterator/prototype/chunks/argument-effect-order.js |
| 14 | Failed | Test262Error: Method must exist. Expected SameValue(..) to be true (<anonymous>:92:3) | ArrayBuffer/prototype/sliceToImmutable/this-becomes-detached.js |
| 14 | Failed | Test262Error: Expected a ExpectedError but got a TypeError (<anonymous>:138:7) | Iterator/zip/iterables-iteration-iterator-step-value-abrupt-completion.js |
| 12 | Failed | Test262Error: Expected a RangeError but got a ReferenceError (<anonymous>:138:7) | Atomics/notify/retrieve-length-before-index-coercion-non-shared.js |
| 12 | Failed | Test262Error: stack descriptor should be enumerable (<anonymous>:61:3) | Error/prototype/stack/setter-creates-own-property.js |
| 11 | Failed | TypeError: (intermediate value).transferToImmutable is not a function (<anonymous>:24:32) | DataView/prototype/setBigInt64/immutable-buffer.js |
| 11 | Failed | TypeError: (intermediate value).transferToImmutable is not a function (<anonymous>:26:32) | DataView/prototype/setBigInt64/immutable-buffer.js |
| 10 | Failed | Test262Error: DataView access at index Infinity should throw Expected a RangeError but got a TypeError (<anony | DataView/prototype/getBigInt64/detached-buffer-after-toindex-byteoffset.js |
| 8 | Failed | Test262Error: Expected a Test262Error but got a ReferenceError (<anonymous>:138:7) | Atomics/notify/non-shared-bufferdata-count-evaluation-throws.js |
| 8 | Failed | Test262Error: valueOf Expected a Test262Error but got a TypeError (<anonymous>:138:7) | DataView/prototype/getBigInt64/return-abrupt-from-tonumber-byteoffset.js |
| 6 | Failed | Test262Error: DataView access at index -1 should throw Expected a RangeError but got a TypeError (<anonymous>: | DataView/prototype/getBigInt64/negative-byteoffset-throws.js |
| 6 | Failed | Test262Error: context should be an object Expected SameValue(..) to be true (<anonymous>:92:3) | JSON/parse/reviver-context-source-array-literal.js |
| 6 | Failed | Test262Error: Expected a Error but got a TypeError (<anonymous>:138:7) | Map/prototype/getOrInsertComputed/callbackfn-throws.js |
| 6 | Failed | TypeError: (intermediate value).buffer.transferToImmutable is not a function (Testing with Float64Array and ma | TypedArray/prototype/filter/speciesctor-destination-backed-by-immutable-buffer.js |
| 5 | Failed | TypeError: Iterator.concat is not a function (<anonymous>:41:25) | Iterator/concat/next-method-called-with-zero-arguments.js |
| 5 | Failed | TypeError: Iterator.concat is not a function (<anonymous>:43:25) | Iterator/concat/next-method-called-with-zero-arguments.js |
| 5 | Failed | TypeError: Math.sumPrecise is not a function (<anonymous>:10:23) | Math/sumPrecise/sum-is-NaN.js |
| 5 | Failed | TypeError: Math.sumPrecise is not a function (<anonymous>:12:23) | Math/sumPrecise/sum-is-NaN.js |
| 4 | Failed | Test262Error: ToIndex: throw when integerIndex < 0 Expected a RangeError but got a TypeError (<anonymous>:138: | DataView/prototype/getBigInt64/toindex-byteoffset-errors.js |
| 4 | Failed | Test262Error: undefined Expected a TypeError to be thrown but no exception was thrown at all (<anonymous>:144: | Error/prototype/stack/getter-this-not-object.js |
| 4 | Failed | TypeError: map.getOrInsertComputed is not a function (<anonymous>:22:5) | Map/prototype/getOrInsertComputed/append-new-values-normalizes-zero-key.js |
| 4 | Failed | Test262Error: getOrInsertComputed should be a function Expected SameValue(..) to be true (<anonymous>:92:3) | Map/prototype/getOrInsertComputed/getOrInsertComputed.js |
| 4 | NotYet | RangeError: arrays with holes as large as this are not there yet (<anonymous>:14:8) | Object/defineProperties/15.2.3.7-6-a-150.js |
| 4 | NotYet | RangeError: arrays with holes as large as this are not there yet (<anonymous>:16:8) | Object/defineProperties/15.2.3.7-6-a-150.js |
| 4 | Failed | Test262Error: Expected a DummyError but got a ReferenceError (<anonymous>:138:7) | SharedArrayBuffer/data-allocation-after-object-creation.js |
| 4 | Failed | Test262Error: `this` value cannot be an ArrayBuffer Expected a TypeError but got a ReferenceError (<anonymous> | SharedArrayBuffer/prototype/grow/this-is-sharedarraybuffer.js |
| 4 | Failed | TypeError: map.getOrInsert is not a function (<anonymous>:24:22) | WeakMap/prototype/getOrInsert/returns-value-if-key-is-not-present-object-key.js |
