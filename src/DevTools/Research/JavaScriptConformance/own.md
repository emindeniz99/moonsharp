# Our engine and test262

Made by `own.sh`. Runs, not files: most tests run as sloppy and as strict code.

| Folder | Runs | Passed | | Failed | Not there yet | Broken |
|---|---:|---:|---:|---:|---:|---:|
| **all** | 82908 | 66623 | 80% | 4408 | 11875 | 2 |
| **annexB** | 1255 | 621 | 49% | 263 | 371 | 0 |
| annexB/built-ins | 412 | 332 | 80% | 22 | 58 | 0 |
| annexB/language | 811 | 271 | 33% | 230 | 310 | 0 |
| annexB/language/expressions | 9 | 6 | 66% | 0 | 3 | 0 |
| annexB/language/statements | 23 | 12 | 52% | 11 | 0 | 0 |
| **built-ins** | 37873 | 25376 | 67% | 3055 | 9440 | 2 |
| built-ins/AggregateError | 50 | 46 | 92% | 2 | 2 | 0 |
| built-ins/Array | 6119 | 5000 | 81% | 739 | 380 | 0 |
| built-ins/ArrayBuffer | 442 | 0 | 0% | 46 | 396 | 0 |
| built-ins/ArrayIteratorPrototype | 46 | 26 | 56% | 0 | 20 | 0 |
| built-ins/AsyncDisposableStack | 208 | 0 | 0% | 64 | 144 | 0 |
| built-ins/AsyncFromSyncIteratorPrototype | 76 | 60 | 78% | 16 | 0 | 0 |
| built-ins/AsyncFunction | 36 | 22 | 61% | 12 | 2 | 0 |
| built-ins/AsyncGeneratorFunction | 46 | 18 | 39% | 24 | 4 | 0 |
| built-ins/AsyncGeneratorPrototype | 96 | 60 | 62% | 36 | 0 | 0 |
| built-ins/AsyncIteratorPrototype | 26 | 6 | 23% | 18 | 2 | 0 |
| built-ins/Atomics | 778 | 0 | 0% | 14 | 764 | 0 |
| built-ins/BigInt | 154 | 0 | 0% | 22 | 132 | 0 |
| built-ins/Boolean | 101 | 97 | 96% | 0 | 4 | 0 |
| built-ins/DataView | 1120 | 0 | 0% | 16 | 1104 | 0 |
| built-ins/Date | 1204 | 1198 | 99% | 0 | 6 | 0 |
| built-ins/DisposableStack | 186 | 0 | 0% | 8 | 178 | 0 |
| built-ins/Error | 186 | 116 | 62% | 58 | 12 | 0 |
| built-ins/FinalizationRegistry | 94 | 0 | 0% | 10 | 84 | 0 |
| built-ins/Function | 872 | 772 | 88% | 64 | 36 | 0 |
| built-ins/GeneratorFunction | 46 | 20 | 43% | 22 | 4 | 0 |
| built-ins/GeneratorPrototype | 122 | 102 | 83% | 20 | 0 | 0 |
| built-ins/Infinity | 10 | 10 | 100% | 0 | 0 | 0 |
| built-ins/Iterator | 1368 | 32 | 2% | 428 | 908 | 0 |
| built-ins/JSON | 332 | 264 | 79% | 52 | 16 | 0 |
| built-ins/Map | 405 | 324 | 80% | 73 | 8 | 0 |
| built-ins/MapIteratorPrototype | 22 | 22 | 100% | 0 | 0 | 0 |
| built-ins/Math | 654 | 634 | 96% | 18 | 2 | 0 |
| built-ins/NaN | 10 | 10 | 100% | 0 | 0 | 0 |
| built-ins/NativeErrors | 188 | 176 | 93% | 0 | 12 | 0 |
| built-ins/Number | 680 | 674 | 99% | 0 | 6 | 0 |
| built-ins/Object | 6802 | 6660 | 97% | 64 | 78 | 0 |
| built-ins/Promise | 1280 | 1238 | 96% | 32 | 10 | 0 |
| built-ins/Proxy | 606 | 525 | 86% | 0 | 81 | 0 |
| built-ins/Reflect | 306 | 304 | 99% | 2 | 0 | 0 |
| built-ins/RegExp | 3756 | 3236 | 86% | 462 | 58 | 0 |
| built-ins/RegExpStringIteratorPrototype | 34 | 34 | 100% | 0 | 0 | 0 |
| built-ins/Set | 764 | 442 | 57% | 274 | 48 | 0 |
| built-ins/SetIteratorPrototype | 22 | 22 | 100% | 0 | 0 | 0 |
| built-ins/SharedArrayBuffer | 208 | 0 | 0% | 42 | 166 | 0 |
| built-ins/String | 2443 | 2362 | 96% | 26 | 53 | 2 |
| built-ins/StringIteratorPrototype | 14 | 14 | 100% | 0 | 0 | 0 |
| built-ins/SuppressedError | 44 | 0 | 0% | 6 | 38 | 0 |
| built-ins/Symbol | 192 | 134 | 69% | 24 | 34 | 0 |
| built-ins/ThrowTypeError | 28 | 0 | 0% | 26 | 2 | 0 |
| built-ins/TypedArray | 2890 | 0 | 0% | 0 | 2890 | 0 |
| built-ins/TypedArrayConstructors | 1446 | 0 | 0% | 48 | 1398 | 0 |
| built-ins/Uint8Array | 140 | 0 | 0% | 26 | 114 | 0 |
| built-ins/WeakMap | 281 | 214 | 76% | 65 | 2 | 0 |
| built-ins/WeakRef | 58 | 0 | 0% | 10 | 48 | 0 |
| built-ins/WeakSet | 170 | 154 | 90% | 14 | 2 | 0 |
| built-ins/decodeURI | 110 | 2 | 1% | 70 | 38 | 0 |
| built-ins/decodeURIComponent | 112 | 2 | 1% | 72 | 38 | 0 |
| built-ins/encodeURI | 62 | 2 | 3% | 14 | 46 | 0 |
| built-ins/encodeURIComponent | 62 | 2 | 3% | 14 | 46 | 0 |
| built-ins/eval | 20 | 16 | 80% | 2 | 2 | 0 |
| built-ins/global | 56 | 36 | 64% | 0 | 20 | 0 |
| built-ins/isFinite | 30 | 30 | 100% | 0 | 0 | 0 |
| built-ins/isNaN | 30 | 30 | 100% | 0 | 0 | 0 |
| built-ins/parseFloat | 108 | 108 | 100% | 0 | 0 | 0 |
| built-ins/parseInt | 110 | 110 | 100% | 0 | 0 | 0 |
| built-ins/undefined | 12 | 10 | 83% | 0 | 2 | 0 |
| **language** | 43780 | 40626 | 92% | 1090 | 2064 | 0 |
| language/arguments-object | 458 | 408 | 89% | 44 | 6 | 0 |
| language/asi | 204 | 204 | 100% | 0 | 0 | 0 |
| language/block-scope | 287 | 285 | 99% | 0 | 2 | 0 |
| language/comments | 81 | 70 | 86% | 0 | 11 | 0 |
| language/computed-property-names | 96 | 96 | 100% | 0 | 0 | 0 |
| language/destructuring | 37 | 34 | 91% | 0 | 3 | 0 |
| language/directive-prologue | 62 | 53 | 85% | 0 | 9 | 0 |
| language/eval-code | 454 | 102 | 22% | 10 | 342 | 0 |
| language/export | 3 | 3 | 100% | 0 | 0 | 0 |
| language/expressions/addition | 95 | 81 | 85% | 0 | 14 | 0 |
| language/expressions/array | 104 | 104 | 100% | 0 | 0 | 0 |
| language/expressions/arrow-function | 643 | 627 | 97% | 2 | 14 | 0 |
| language/expressions/assignment | 850 | 834 | 98% | 4 | 12 | 0 |
| language/expressions/assignmenttargettype | 623 | 623 | 100% | 0 | 0 | 0 |
| language/expressions/async-arrow-function | 110 | 107 | 97% | 0 | 3 | 0 |
| language/expressions/async-function | 161 | 153 | 95% | 0 | 8 | 0 |
| language/expressions/async-generator | 1212 | 1202 | 99% | 0 | 10 | 0 |
| language/expressions/await | 44 | 44 | 100% | 0 | 0 | 0 |
| language/expressions/bitwise-and | 59 | 45 | 76% | 0 | 14 | 0 |
| language/expressions/bitwise-not | 32 | 26 | 81% | 0 | 6 | 0 |
| language/expressions/bitwise-or | 59 | 45 | 76% | 0 | 14 | 0 |
| language/expressions/bitwise-xor | 59 | 45 | 76% | 0 | 14 | 0 |
| language/expressions/call | 165 | 143 | 86% | 0 | 22 | 0 |
| language/expressions/class | 8110 | 7930 | 97% | 44 | 136 | 0 |
| language/expressions/coalesce | 44 | 44 | 100% | 0 | 0 | 0 |
| language/expressions/comma | 10 | 8 | 80% | 0 | 2 | 0 |
| language/expressions/compound-assignment | 788 | 715 | 90% | 0 | 73 | 0 |
| language/expressions/concatenation | 10 | 8 | 80% | 0 | 2 | 0 |
| language/expressions/conditional | 40 | 38 | 95% | 0 | 2 | 0 |
| language/expressions/delete | 103 | 93 | 90% | 7 | 3 | 0 |
| language/expressions/division | 89 | 73 | 82% | 0 | 16 | 0 |
| language/expressions/does-not-equals | 75 | 55 | 73% | 0 | 20 | 0 |
| language/expressions/dynamic-import | 1167 | 1045 | 89% | 110 | 12 | 0 |
| language/expressions/equals | 93 | 73 | 78% | 0 | 20 | 0 |
| language/expressions/exponentiation | 88 | 74 | 84% | 0 | 14 | 0 |
| language/expressions/function | 484 | 468 | 96% | 4 | 12 | 0 |
| language/expressions/generators | 546 | 526 | 96% | 8 | 12 | 0 |
| language/expressions/greater-than | 97 | 77 | 79% | 2 | 18 | 0 |
| language/expressions/greater-than-or-equal | 85 | 69 | 81% | 2 | 14 | 0 |
| language/expressions/grouping | 16 | 12 | 75% | 2 | 2 | 0 |
| language/expressions/import.meta | 27 | 26 | 96% | 0 | 1 | 0 |
| language/expressions/in | 69 | 67 | 97% | 0 | 2 | 0 |
| language/expressions/instanceof | 85 | 75 | 88% | 8 | 2 | 0 |
| language/expressions/left-shift | 89 | 75 | 84% | 0 | 14 | 0 |
| language/expressions/less-than | 89 | 71 | 79% | 0 | 18 | 0 |
| language/expressions/less-than-or-equal | 93 | 79 | 84% | 0 | 14 | 0 |
| language/expressions/logical-and | 33 | 31 | 93% | 0 | 2 | 0 |
| language/expressions/logical-assignment | 138 | 132 | 95% | 0 | 6 | 0 |
| language/expressions/logical-not | 38 | 32 | 84% | 0 | 6 | 0 |
| language/expressions/logical-or | 33 | 31 | 93% | 0 | 2 | 0 |
| language/expressions/member-expression | 2 | 0 | 0% | 2 | 0 | 0 |
| language/expressions/modulus | 79 | 63 | 79% | 2 | 14 | 0 |
| language/expressions/multiplication | 79 | 67 | 84% | 0 | 12 | 0 |
| language/expressions/new | 118 | 112 | 94% | 0 | 6 | 0 |
| language/expressions/new.target | 28 | 28 | 100% | 0 | 0 | 0 |
| language/expressions/object | 2252 | 2182 | 96% | 34 | 36 | 0 |
| language/expressions/optional-chaining | 76 | 76 | 100% | 0 | 0 | 0 |
| language/expressions/postfix-decrement | 65 | 59 | 90% | 0 | 6 | 0 |
| language/expressions/postfix-increment | 66 | 60 | 90% | 0 | 6 | 0 |
| language/expressions/prefix-decrement | 58 | 52 | 89% | 0 | 6 | 0 |
| language/expressions/prefix-increment | 57 | 51 | 89% | 0 | 6 | 0 |
| language/expressions/property-accessors | 42 | 34 | 80% | 4 | 4 | 0 |
| language/expressions/relational | 2 | 2 | 100% | 0 | 0 | 0 |
| language/expressions/right-shift | 73 | 59 | 80% | 0 | 14 | 0 |
| language/expressions/strict-does-not-equals | 59 | 39 | 66% | 0 | 20 | 0 |
| language/expressions/strict-equals | 59 | 39 | 66% | 0 | 20 | 0 |
| language/expressions/subtraction | 75 | 63 | 84% | 0 | 12 | 0 |
| language/expressions/super | 184 | 166 | 90% | 8 | 10 | 0 |
| language/expressions/tagged-template | 46 | 36 | 78% | 2 | 8 | 0 |
| language/expressions/template-literal | 114 | 112 | 98% | 0 | 2 | 0 |
| language/expressions/this | 11 | 4 | 36% | 0 | 7 | 0 |
| language/expressions/typeof | 32 | 28 | 87% | 0 | 4 | 0 |
| language/expressions/unary-minus | 28 | 22 | 78% | 0 | 6 | 0 |
| language/expressions/unary-plus | 34 | 28 | 82% | 0 | 6 | 0 |
| language/expressions/unsigned-right-shift | 89 | 75 | 84% | 0 | 14 | 0 |
| language/expressions/void | 18 | 16 | 88% | 0 | 2 | 0 |
| language/expressions/yield | 123 | 111 | 90% | 11 | 1 | 0 |
| language/function-code | 281 | 266 | 94% | 4 | 11 | 0 |
| language/future-reserved-words | 85 | 85 | 100% | 0 | 0 | 0 |
| language/global-code | 75 | 63 | 84% | 10 | 2 | 0 |
| language/identifier-resolution | 22 | 16 | 72% | 1 | 5 | 0 |
| language/identifiers | 535 | 519 | 97% | 16 | 0 | 0 |
| language/import | 26 | 6 | 23% | 20 | 0 | 0 |
| language/keywords | 50 | 50 | 100% | 0 | 0 | 0 |
| language/line-terminators | 82 | 64 | 78% | 0 | 18 | 0 |
| language/literals | 1041 | 610 | 58% | 338 | 93 | 0 |
| language/module-code | 597 | 560 | 93% | 37 | 0 | 0 |
| language/punctuators | 22 | 22 | 100% | 0 | 0 | 0 |
| language/reserved-words | 53 | 53 | 100% | 0 | 0 | 0 |
| language/rest-parameters | 22 | 22 | 100% | 0 | 0 | 0 |
| language/source-text | 2 | 2 | 100% | 0 | 0 | 0 |
| language/statementList | 160 | 80 | 50% | 0 | 80 | 0 |
| language/statements/async-function | 133 | 127 | 95% | 1 | 5 | 0 |
| language/statements/async-generator | 590 | 583 | 98% | 4 | 3 | 0 |
| language/statements/await-using | 188 | 54 | 28% | 132 | 2 | 0 |
| language/statements/block | 38 | 38 | 100% | 0 | 0 | 0 |
| language/statements/break | 40 | 38 | 95% | 0 | 2 | 0 |
| language/statements/class | 8741 | 8479 | 97% | 86 | 176 | 0 |
| language/statements/const | 271 | 269 | 99% | 0 | 2 | 0 |
| language/statements/continue | 48 | 46 | 95% | 0 | 2 | 0 |
| language/statements/debugger | 4 | 4 | 100% | 0 | 0 | 0 |
| language/statements/do-while | 69 | 57 | 82% | 0 | 12 | 0 |
| language/statements/empty | 4 | 2 | 50% | 0 | 2 | 0 |
| language/statements/expression | 6 | 2 | 33% | 0 | 4 | 0 |
| language/statements/for | 754 | 736 | 97% | 2 | 16 | 0 |
| language/statements/for-await-of | 2431 | 2420 | 99% | 11 | 0 | 0 |
| language/statements/for-in | 206 | 177 | 85% | 2 | 27 | 0 |
| language/statements/for-of | 1442 | 1373 | 95% | 10 | 59 | 0 |
| language/statements/function | 783 | 729 | 93% | 5 | 49 | 0 |
| language/statements/generators | 510 | 492 | 96% | 8 | 10 | 0 |
| language/statements/if | 123 | 105 | 85% | 0 | 18 | 0 |
| language/statements/labeled | 36 | 32 | 88% | 0 | 4 | 0 |
| language/statements/let | 287 | 285 | 99% | 0 | 2 | 0 |
| language/statements/return | 30 | 30 | 100% | 0 | 0 | 0 |
| language/statements/switch | 213 | 169 | 79% | 0 | 44 | 0 |
| language/statements/throw | 28 | 28 | 100% | 0 | 0 | 0 |
| language/statements/try | 385 | 357 | 92% | 0 | 28 | 0 |
| language/statements/using | 154 | 58 | 37% | 92 | 4 | 0 |
| language/statements/variable | 309 | 297 | 96% | 0 | 12 | 0 |
| language/statements/while | 71 | 57 | 80% | 0 | 14 | 0 |
| language/statements/with | 182 | 20 | 10% | 0 | 162 | 0 |
| language/types | 211 | 197 | 93% | 1 | 13 | 0 |
| language/white-space | 134 | 102 | 76% | 0 | 32 | 0 |

## What fails most under `language`

| Runs | Outcome | Message | One test |
|---:|---|---|---|
| 1285 | NotYet | a direct eval is not there yet | arguments-object/10.5-1-s.js |
| 338 | NotYet | an expression of the kind BigIntLiteral is not there yet | expressions/addition/bigint-and-number.js |
| 274 | NotYet | a statement of the kind WithStatement is not there yet | comments/hashbang/use-strict.js |
| 101 | Failed | Test262Error: Expected SameValue(..) to be true (<anonymous>:92:3) | arguments-object/10.6-13-a-1.js |
| 93 | Failed | SyntaxError: Unexpected token 'x' | statements/await-using/await-using-allows-null-initializer.js |
| 69 | Failed | SyntaxError: Unexpected token '_' | statements/await-using/Symbol.asyncDispose-getter.js |
| 52 | Failed | $DONE was not called | expressions/dynamic-import/catch/nested-arrow-import-catch-instn-iee-err-ambiguous-import.js |
| 29 | NotYet | $262.createRealm is not there yet | eval-code/indirect/realm.js |
| 28 | Failed | Test262Error: Expected a TypeError to be thrown but no exception was thrown at all (<anonymous>:144:3) | arguments-object/10.6-13-c-1-s.js |
| 24 | NotYet | Uint8Array is not there yet | destructuring/binding/typedarray-backed-by-resizable-buffer.js |
| 24 | Failed | SyntaxError: Unexpected token '_1' | statements/await-using/initializer-Symbol.asyncDispose-called-if-subsequent-initializer-throws-in-forstatement-head.js |
| 16 | Failed | Test262:AsyncTestFailure:Test262Error: Test262Error: Expected SameValue(..) to be true | expressions/dynamic-import/import-attributes/2nd-param-with-type-text.js |
| 16 | Failed | expected SyntaxError in the phase Parse, got it in Runtime: SyntaxError: Invalid regular expression: /(?<a>.)\ | literals/regexp/named-groups/invalid-dangling-groupname-u.js |
| 14 | Failed | Test262Error: name descriptor value should be [test262]; name value should be [test262] (<anonymous>:61:3) | expressions/object/fn-name-arrow.js |
| 12 | Failed | Test262Error: invalid access of c1 private method Expected a TypeError to be thrown but no exception was throw | expressions/class/private-getter-brand-check-multiple-evaluations-of-class-factory.js |
| 12 | NotYet | Float64Array is not there yet | expressions/class/subclass-builtins/subclass-Float64Array.js |
| 11 | Failed | Test262Error: Expected SameValue(..) to be true | import/import-attributes/json-via-namespace.js |
| 10 | Failed | expected SyntaxError in the phase Parse, got it in Runtime: SyntaxError: Invalid regular expression: /(?<a\\uD | literals/regexp/named-groups/invalid-non-id-start-groupspecifier-3.js |
| 9 | Failed | expected SyntaxError, got Test262: This statement should not be evaluated. | module-code/ambiguous-export-bindings/error-export-from-named-as.js |
| 8 | Failed | Test262Error: [[Get]] operation of an accessor without getter Expected a TypeError to be thrown but no excepti | expressions/class/elements/private-getter-shadowed-by-setter-on-nested-class.js |
| 8 | Failed | Test262Error: private getters are not installed before super returns Expected a TypeError to be thrown but no  | expressions/class/elements/prod-private-getter-before-super-return-in-constructor.js |
| 8 | Failed | Test262Error: private methods are not installed before super returns Expected a TypeError to be thrown but no  | expressions/class/elements/prod-private-method-before-super-return-in-constructor.js |
| 8 | Failed | Test262Error: private setters are not installed before super returns Expected a TypeError to be thrown but no  | expressions/class/elements/prod-private-setter-before-super-return-in-constructor.js |
| 8 | NotYet | ArrayBuffer is not there yet | expressions/class/subclass-builtins/subclass-ArrayBuffer.js |
| 8 | NotYet | DataView is not there yet | expressions/class/subclass-builtins/subclass-DataView.js |
| 8 | NotYet | Float32Array is not there yet | expressions/class/subclass-builtins/subclass-Float32Array.js |
| 8 | NotYet | Int16Array is not there yet | expressions/class/subclass-builtins/subclass-Int16Array.js |
| 8 | NotYet | Int32Array is not there yet | expressions/class/subclass-builtins/subclass-Int32Array.js |
| 8 | NotYet | Int8Array is not there yet | expressions/class/subclass-builtins/subclass-Int8Array.js |
| 8 | NotYet | Uint16Array is not there yet | expressions/class/subclass-builtins/subclass-Uint16Array.js |
| 8 | NotYet | Uint32Array is not there yet | expressions/class/subclass-builtins/subclass-Uint32Array.js |
| 8 | NotYet | Uint8ClampedArray is not there yet | expressions/class/subclass-builtins/subclass-Uint8ClampedArray.js |
| 8 | Failed | Test262:AsyncTestFailure:Test262Error: [object Object] | expressions/dynamic-import/catch/nested-async-gen-await-instn-iee-err-ambiguous-import.js |
| 8 | Failed | SyntaxError: Invalid Unicode escape sequence | identifiers/part-unicode-17.0.0-class-escaped.js |
| 8 | Failed | SyntaxError: Invalid or unexpected token | identifiers/part-unicode-17.0.0-class.js |
| 8 | Failed | expected SyntaxError in the phase Parse, got it in Runtime: SyntaxError: Invalid regular expression: /(?<a>a)( | literals/regexp/named-groups/invalid-duplicate-groupspecifier-2-u.js |
| 8 | Failed | SyntaxError: Unexpected token 'r1' | statements/await-using/puts-initializer-on-top-of-disposableresourcestack-multiple-bindings.js |
| 6 | Failed | expected SyntaxError in the phase Parse, got it in Runtime: SyntaxError: Invalid regular expression: /\\k<a>(? | literals/regexp/named-groups/invalid-dangling-groupname-4-u.js |
| 6 | Failed | expected SyntaxError in the phase Parse, got it in Runtime: SyntaxError: Invalid regular expression: /(?<a\\u{ | literals/regexp/named-groups/invalid-non-id-start-groupspecifier-6.js |
| 4 | NotYet | Test262Error: Expected TypeError, got RangeError: arrays with holes as large as this are not there yet (<anony | arguments-object/10.6-6-2.js |

## What fails most under `built-ins`

| Runs | Outcome | Message | One test |
|---:|---|---|---|
| 4130 | NotYet | Float64Array is not there yet | Array/prototype/every/callbackfn-resize-arraybuffer.js |
| 1082 | NotYet | ArrayBuffer is not there yet | Array/from/items-is-arraybuffer.js |
| 862 | NotYet | Iterator is not there yet | Iterator/concat/completed-after-abrupt-completion.js |
| 484 | NotYet | Uint8Array is not there yet | Array/prototype/at/coerced-index-resize.js |
| 416 | NotYet | an expression of the kind BigIntLiteral is not there yet | Array/fromAsync/asyncitems-arraylike-length-accessor-throws.js |
| 342 | NotYet | DataView is not there yet | ArrayBuffer/init-zero.js |
| 276 | NotYet | $262.createRealm is not there yet | AggregateError/proto-from-ctor-realm.js |
| 242 | NotYet | SharedArrayBuffer is not there yet | ArrayBuffer/prototype/resize/this-is-sharedarraybuffer.js |
| 224 | NotYet | $262.agent is not there yet | Atomics/notify/bigint/notify-all-on-loc.js |
| 194 | Failed | Test262Error: Expected a TypeError but got a ReferenceError (<anonymous>:138:7) | ArrayBuffer/options-maxbytelength-object.js |
| 180 | NotYet | Atomics is not there yet | Atomics/Symbol.toStringTag.js |
| 176 | NotYet | DisposableStack is not there yet | DisposableStack/instance-extensible.js |
| 156 | Failed | Test262Error: Expected SameValue(..) to be true (<anonymous>:92:3) | Array/prototype/exotic-array.js |
| 142 | NotYet | AsyncDisposableStack is not there yet | AsyncDisposableStack/instance-extensible.js |
| 102 | NotYet | Int32Array is not there yet | Array/prototype/flatMap/array-like-objects-nested.js |
| 100 | Failed | Test262:AsyncTestFailure:TypeError: Array.fromAsync is not a function | Array/fromAsync/async-iterable-async-mapped-awaits-once.js |
| 84 | NotYet | FinalizationRegistry is not there yet | FinalizationRegistry/instance-extensible.js |
| 77 | Failed | Test262Error: Expected a TypeError to be thrown but no exception was thrown at all (<anonymous>:144:3) | Array/prototype/filter/target-array-with-non-configurable-property.js |
| 68 | NotYet | a direct eval is not there yet | Boolean/S9.2_A1_T1.js |
| 63 | Failed | Test262Error: testResult !== true (<anonymous>:61:3) | Array/prototype/forEach/15.4.4.18-7-b-14.js |
| 56 | Failed | TypeError: Cannot convert undefined or null to object (<anonymous>:52:22) | Array/fromAsync/length.js |
| 56 | Failed | Test262:AsyncTestFailure:ReferenceError: AsyncDisposableStack is not defined | AsyncDisposableStack/prototype/adopt/adds-value-onDisposeAsync.js |
| 50 | NotYet | BigInt is not there yet | BigInt/asIntN/asIntN.js |
| 48 | NotYet | WeakRef is not there yet | Object/seal/seal-weakref.js |
| 46 | NotYet | encodeURI is not there yet | encodeURI/S15.1.3.3_A2.1_T1.js |
| 46 | NotYet | encodeURIComponent is not there yet | encodeURIComponent/S15.1.3.4_A2.1_T1.js |
| 42 | NotYet | decodeURI is not there yet | decodeURI/S15.1.3.1_A2.2_T1.js |
| 38 | Failed | Test262Error: Expected a Test262Error to be thrown but no exception was thrown at all (<anonymous>:144:3) | Array/prototype/reduceRight/15.4.4.22-9-c-i-33.js |
| 38 | NotYet | decodeURIComponent is not there yet | decodeURIComponent/S15.1.3.2_A2.2_T1.js |
| 36 | NotYet | SuppressedError is not there yet | SuppressedError/is-a-constructor.js |
| 34 | Failed | Test262Error: isConstructor invoked with a non-function value (<anonymous>:13:7) | Array/fromAsync/not-a-constructor.js |
| 32 | Failed | Test262Error: Expected a Test262Error but got a ReferenceError (<anonymous>:138:7) | ArrayBuffer/options-maxbytelength-poisoned.js |
| 32 | NotYet | BigInt64Array is not there yet | Atomics/notify/bigint/bad-range.js |
| 28 | Failed | Test262Error: Expected a RangeError but got a ReferenceError (<anonymous>:138:7) | ArrayBuffer/negative-length-throws.js |
| 22 | NotYet | TypeError: elements of an object of this kind are not there yet (<anonymous>:17:8) | Array/prototype/every/15.4.4.16-1-11.js |
| 18 | NotYet | TypeError: elements of an object of this kind are not there yet (<anonymous>:15:8) | Array/prototype/every/15.4.4.16-1-11.js |
| 18 | NotYet | Float32Array is not there yet | ArrayIteratorPrototype/next/Float32Array.js |
| 18 | NotYet | Int16Array is not there yet | ArrayIteratorPrototype/next/Int16Array.js |
| 18 | NotYet | Int8Array is not there yet | ArrayIteratorPrototype/next/Int8Array.js |
| 18 | NotYet | Uint16Array is not there yet | ArrayIteratorPrototype/next/Uint16Array.js |
