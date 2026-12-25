# Tables

Made by `table.py`. Files, not runs: a file passes when it does in each of its modes.

## Whole

| Group | Tests | QuickJS-ng passes | fails | Jint passes | fails |
|---|---:|---:|---:|---:|---:|
| All of test262 | 53,790 | 45,043 | 8,747 | 53,707 | 83 |
| What `left-out/new-engine.txt` leaves | 43,374 | 43,201 | 173 | 43,367 | 7 |
| `language` | 23,832 | 23,490 | 342 | 23,832 | - |
| `built-ins` | 23,876 | 18,964 | 4,912 | 23,870 | 6 |
| `annexB` | 1,086 | 1,053 | 33 | 1,085 | 1 |
| `intl402` | 3,393 | 23 | 3,370 | 3,336 | 57 |
| `staging` | 1,487 | 1,397 | 90 | 1,468 | 19 |
| `harness` | 116 | 116 | - | 116 | - |

## By folder

| Folder | Tests | QuickJS-ng passes | fails | Jint passes | fails |
|---|---:|---:|---:|---:|---:|
| `annexB/built-ins/Array` | 1 | 1 | - | 1 | - |
| `annexB/built-ins/Date` | 24 | 24 | - | 24 | - |
| `annexB/built-ins/Function` | 6 | 6 | - | 6 | - |
| `annexB/built-ins/Object` | 1 | 1 | - | 1 | - |
| `annexB/built-ins/RegExp` | 62 | 36 | 26 | 62 | - |
| `annexB/built-ins/String` | 111 | 111 | - | 111 | - |
| `annexB/built-ins/TypedArrayConstructors` | 1 | 1 | - | 1 | - |
| `annexB/built-ins/escape` | 16 | 16 | - | 16 | - |
| `annexB/built-ins/unescape` | 19 | 19 | - | 19 | - |
| `annexB/language/comments` | 8 | 8 | - | 8 | - |
| `annexB/language/eval-code` | 469 | 469 | - | 469 | - |
| `annexB/language/expressions` | 26 | 19 | 7 | 26 | - |
| `annexB/language/function-code` | 159 | 159 | - | 158 | 1 |
| `annexB/language/global-code` | 153 | 153 | - | 153 | - |
| `annexB/language/literals` | 8 | 8 | - | 8 | - |
| `annexB/language/statements` | 22 | 22 | - | 22 | - |
| `built-ins/AbstractModuleSource` | 8 | 0 | 8 | 8 | - |
| `built-ins/AggregateError` | 25 | 25 | - | 25 | - |
| `built-ins/Array` | 3,083 | 3,083 | - | 3,083 | - |
| `built-ins/ArrayBuffer` | 221 | 221 | - | 221 | - |
| `built-ins/ArrayIteratorPrototype` | 27 | 27 | - | 27 | - |
| `built-ins/AsyncDisposableStack` | 104 | 104 | - | 104 | - |
| `built-ins/AsyncFromSyncIteratorPrototype` | 38 | 32 | 6 | 38 | - |
| `built-ins/AsyncFunction` | 18 | 18 | - | 18 | - |
| `built-ins/AsyncGeneratorFunction` | 23 | 23 | - | 23 | - |
| `built-ins/AsyncGeneratorPrototype` | 48 | 48 | - | 48 | - |
| `built-ins/AsyncIteratorPrototype` | 13 | 13 | - | 13 | - |
| `built-ins/Atomics` | 389 | 275 | 114 | 389 | - |
| `built-ins/BigInt` | 77 | 77 | - | 77 | - |
| `built-ins/Boolean` | 51 | 51 | - | 51 | - |
| `built-ins/DataView` | 560 | 554 | 6 | 554 | 6 |
| `built-ins/Date` | 610 | 602 | 8 | 610 | - |
| `built-ins/DisposableStack` | 93 | 93 | - | 93 | - |
| `built-ins/Error` | 93 | 93 | - | 93 | - |
| `built-ins/FinalizationRegistry` | 47 | 47 | - | 47 | - |
| `built-ins/Function` | 509 | 509 | - | 509 | - |
| `built-ins/GeneratorFunction` | 23 | 23 | - | 23 | - |
| `built-ins/GeneratorPrototype` | 61 | 61 | - | 61 | - |
| `built-ins/Infinity` | 6 | 6 | - | 6 | - |
| `built-ins/Iterator` | 684 | 684 | - | 684 | - |
| `built-ins/JSON` | 166 | 166 | - | 166 | - |
| `built-ins/Map` | 204 | 204 | - | 204 | - |
| `built-ins/MapIteratorPrototype` | 11 | 11 | - | 11 | - |
| `built-ins/Math` | 327 | 327 | - | 327 | - |
| `built-ins/NaN` | 6 | 6 | - | 6 | - |
| `built-ins/NativeErrors` | 94 | 94 | - | 94 | - |
| `built-ins/Number` | 340 | 340 | - | 340 | - |
| `built-ins/Object` | 3,411 | 3,411 | - | 3,411 | - |
| `built-ins/Promise` | 732 | 643 | 89 | 732 | - |
| `built-ins/Proxy` | 311 | 311 | - | 311 | - |
| `built-ins/Reflect` | 153 | 153 | - | 153 | - |
| `built-ins/RegExp` | 1,879 | 1,879 | - | 1,879 | - |
| `built-ins/RegExpStringIteratorPrototype` | 17 | 17 | - | 17 | - |
| `built-ins/Set` | 383 | 383 | - | 383 | - |
| `built-ins/SetIteratorPrototype` | 11 | 11 | - | 11 | - |
| `built-ins/ShadowRealm` | 64 | 0 | 64 | 64 | - |
| `built-ins/SharedArrayBuffer` | 104 | 104 | - | 104 | - |
| `built-ins/String` | 1,223 | 1,223 | - | 1,223 | - |
| `built-ins/StringIteratorPrototype` | 7 | 7 | - | 7 | - |
| `built-ins/SuppressedError` | 22 | 22 | - | 22 | - |
| `built-ins/Symbol` | 98 | 98 | - | 98 | - |
| `built-ins/Temporal` | 4,613 | 0 | 4,613 | 4,613 | - |
| `built-ins/ThrowTypeError` | 14 | 14 | - | 14 | - |
| `built-ins/TypedArray` | 1,453 | 1,449 | 4 | 1,453 | - |
| `built-ins/TypedArrayConstructors` | 738 | 738 | - | 738 | - |
| `built-ins/Uint8Array` | 70 | 70 | - | 70 | - |
| `built-ins/WeakMap` | 141 | 141 | - | 141 | - |
| `built-ins/WeakRef` | 29 | 29 | - | 29 | - |
| `built-ins/WeakSet` | 85 | 85 | - | 85 | - |
| `built-ins/decodeURI` | 55 | 55 | - | 55 | - |
| `built-ins/decodeURIComponent` | 56 | 56 | - | 56 | - |
| `built-ins/encodeURI` | 31 | 31 | - | 31 | - |
| `built-ins/encodeURIComponent` | 31 | 31 | - | 31 | - |
| `built-ins/eval` | 10 | 10 | - | 10 | - |
| `built-ins/global` | 29 | 29 | - | 29 | - |
| `built-ins/isFinite` | 15 | 15 | - | 15 | - |
| `built-ins/isNaN` | 15 | 15 | - | 15 | - |
| `built-ins/parseFloat` | 54 | 54 | - | 54 | - |
| `built-ins/parseInt` | 55 | 55 | - | 55 | - |
| `built-ins/undefined` | 8 | 8 | - | 8 | - |
| `harness` | 116 | 116 | - | 116 | - |
| `intl402` | 22 | 0 | 22 | 22 | - |
| `intl402/Array` | 2 | 1 | 1 | 2 | - |
| `intl402/BigInt` | 11 | 3 | 8 | 11 | - |
| `intl402/Collator` | 65 | 0 | 65 | 63 | 2 |
| `intl402/Date` | 12 | 8 | 4 | 12 | - |
| `intl402/DateTimeFormat` | 245 | 0 | 245 | 241 | 4 |
| `intl402/DisplayNames` | 57 | 0 | 57 | 57 | - |
| `intl402/DurationFormat` | 110 | 0 | 110 | 108 | 2 |
| `intl402/FallbackSymbol` | 2 | 0 | 2 | 2 | - |
| `intl402/Intl` | 66 | 0 | 66 | 66 | - |
| `intl402/ListFormat` | 81 | 0 | 81 | 81 | - |
| `intl402/Locale` | 190 | 0 | 190 | 177 | 13 |
| `intl402/Number` | 7 | 3 | 4 | 7 | - |
| `intl402/NumberFormat` | 251 | 0 | 251 | 244 | 7 |
| `intl402/PluralRules` | 53 | 0 | 53 | 53 | - |
| `intl402/RelativeTimeFormat` | 80 | 0 | 80 | 80 | - |
| `intl402/Segmenter` | 79 | 0 | 79 | 79 | - |
| `intl402/String` | 19 | 7 | 12 | 19 | - |
| `intl402/Temporal` | 2,040 | 0 | 2,040 | 2,011 | 29 |
| `intl402/TypedArray` | 1 | 1 | - | 1 | - |
| `language/arguments-object` | 263 | 263 | - | 263 | - |
| `language/asi` | 102 | 102 | - | 102 | - |
| `language/block-scope` | 145 | 145 | - | 145 | - |
| `language/comments` | 52 | 52 | - | 52 | - |
| `language/computed-property-names` | 48 | 48 | - | 48 | - |
| `language/destructuring` | 19 | 18 | 1 | 19 | - |
| `language/directive-prologue` | 62 | 62 | - | 62 | - |
| `language/eval-code` | 347 | 347 | - | 347 | - |
| `language/export` | 3 | 3 | - | 3 | - |
| `language/expressions` | 1 | 0 | 1 | 1 | - |
| `language/expressions/addition` | 48 | 48 | - | 48 | - |
| `language/expressions/array` | 52 | 52 | - | 52 | - |
| `language/expressions/arrow-function` | 343 | 343 | - | 343 | - |
| `language/expressions/assignment` | 485 | 483 | 2 | 485 | - |
| `language/expressions/assignmenttargettype` | 324 | 324 | - | 324 | - |
| `language/expressions/async-arrow-function` | 60 | 60 | - | 60 | - |
| `language/expressions/async-function` | 93 | 93 | - | 93 | - |
| `language/expressions/async-generator` | 623 | 623 | - | 623 | - |
| `language/expressions/await` | 22 | 22 | - | 22 | - |
| `language/expressions/bitwise-and` | 30 | 30 | - | 30 | - |
| `language/expressions/bitwise-not` | 16 | 16 | - | 16 | - |
| `language/expressions/bitwise-or` | 30 | 30 | - | 30 | - |
| `language/expressions/bitwise-xor` | 30 | 30 | - | 30 | - |
| `language/expressions/call` | 92 | 86 | 6 | 92 | - |
| `language/expressions/class` | 4,109 | 4,100 | 9 | 4,109 | - |
| `language/expressions/coalesce` | 24 | 22 | 2 | 24 | - |
| `language/expressions/comma` | 6 | 5 | 1 | 6 | - |
| `language/expressions/compound-assignment` | 455 | 444 | 11 | 455 | - |
| `language/expressions/concatenation` | 5 | 5 | - | 5 | - |
| `language/expressions/conditional` | 22 | 20 | 2 | 22 | - |
| `language/expressions/delete` | 69 | 69 | - | 69 | - |
| `language/expressions/division` | 45 | 45 | - | 45 | - |
| `language/expressions/does-not-equals` | 38 | 38 | - | 38 | - |
| `language/expressions/dynamic-import` | 1,005 | 852 | 153 | 1,005 | - |
| `language/expressions/equals` | 47 | 47 | - | 47 | - |
| `language/expressions/exponentiation` | 44 | 44 | - | 44 | - |
| `language/expressions/function` | 264 | 264 | - | 264 | - |
| `language/expressions/generators` | 290 | 290 | - | 290 | - |
| `language/expressions/greater-than` | 49 | 49 | - | 49 | - |
| `language/expressions/greater-than-or-equal` | 43 | 43 | - | 43 | - |
| `language/expressions/grouping` | 9 | 9 | - | 9 | - |
| `language/expressions/import.meta` | 22 | 22 | - | 22 | - |
| `language/expressions/in` | 36 | 35 | 1 | 36 | - |
| `language/expressions/instanceof` | 43 | 43 | - | 43 | - |
| `language/expressions/left-shift` | 45 | 45 | - | 45 | - |
| `language/expressions/less-than` | 45 | 45 | - | 45 | - |
| `language/expressions/less-than-or-equal` | 47 | 47 | - | 47 | - |
| `language/expressions/logical-and` | 18 | 17 | 1 | 18 | - |
| `language/expressions/logical-assignment` | 81 | 81 | - | 81 | - |
| `language/expressions/logical-not` | 19 | 19 | - | 19 | - |
| `language/expressions/logical-or` | 18 | 17 | 1 | 18 | - |
| `language/expressions/member-expression` | 1 | 1 | - | 1 | - |
| `language/expressions/modulus` | 40 | 40 | - | 40 | - |
| `language/expressions/multiplication` | 40 | 40 | - | 40 | - |
| `language/expressions/new` | 59 | 59 | - | 59 | - |
| `language/expressions/new.target` | 14 | 14 | - | 14 | - |
| `language/expressions/object` | 1,170 | 1,169 | 1 | 1,170 | - |
| `language/expressions/optional-chaining` | 38 | 38 | - | 38 | - |
| `language/expressions/postfix-decrement` | 37 | 37 | - | 37 | - |
| `language/expressions/postfix-increment` | 38 | 38 | - | 38 | - |
| `language/expressions/prefix-decrement` | 34 | 34 | - | 34 | - |
| `language/expressions/prefix-increment` | 33 | 33 | - | 33 | - |
| `language/expressions/property-accessors` | 21 | 21 | - | 21 | - |
| `language/expressions/relational` | 1 | 1 | - | 1 | - |
| `language/expressions/right-shift` | 37 | 37 | - | 37 | - |
| `language/expressions/strict-does-not-equals` | 30 | 30 | - | 30 | - |
| `language/expressions/strict-equals` | 30 | 30 | - | 30 | - |
| `language/expressions/subtraction` | 38 | 38 | - | 38 | - |
| `language/expressions/super` | 94 | 94 | - | 94 | - |
| `language/expressions/tagged-template` | 27 | 25 | 2 | 27 | - |
| `language/expressions/template-literal` | 57 | 57 | - | 57 | - |
| `language/expressions/this` | 6 | 6 | - | 6 | - |
| `language/expressions/typeof` | 16 | 16 | - | 16 | - |
| `language/expressions/unary-minus` | 14 | 14 | - | 14 | - |
| `language/expressions/unary-plus` | 17 | 17 | - | 17 | - |
| `language/expressions/unsigned-right-shift` | 45 | 45 | - | 45 | - |
| `language/expressions/void` | 9 | 9 | - | 9 | - |
| `language/expressions/yield` | 63 | 63 | - | 63 | - |
| `language/function-code` | 217 | 217 | - | 217 | - |
| `language/future-reserved-words` | 55 | 55 | - | 55 | - |
| `language/global-code` | 42 | 41 | 1 | 42 | - |
| `language/identifier-resolution` | 14 | 13 | 1 | 14 | - |
| `language/identifiers` | 268 | 268 | - | 268 | - |
| `language/import` | 129 | 34 | 95 | 129 | - |
| `language/keywords` | 25 | 25 | - | 25 | - |
| `language/line-terminators` | 41 | 41 | - | 41 | - |
| `language/literals` | 536 | 536 | - | 536 | - |
| `language/module-code` | 599 | 587 | 12 | 599 | - |
| `language/punctuators` | 11 | 11 | - | 11 | - |
| `language/reserved-words` | 27 | 27 | - | 27 | - |
| `language/rest-parameters` | 11 | 11 | - | 11 | - |
| `language/source-text` | 1 | 1 | - | 1 | - |
| `language/statementList` | 80 | 80 | - | 80 | - |
| `language/statements/async-function` | 74 | 74 | - | 74 | - |
| `language/statements/async-generator` | 301 | 301 | - | 301 | - |
| `language/statements/await-using` | 98 | 96 | 2 | 98 | - |
| `language/statements/block` | 21 | 19 | 2 | 21 | - |
| `language/statements/break` | 20 | 20 | - | 20 | - |
| `language/statements/class` | 4,419 | 4,404 | 15 | 4,419 | - |
| `language/statements/const` | 136 | 136 | - | 136 | - |
| `language/statements/continue` | 24 | 24 | - | 24 | - |
| `language/statements/debugger` | 2 | 2 | - | 2 | - |
| `language/statements/do-while` | 36 | 35 | 1 | 36 | - |
| `language/statements/empty` | 2 | 2 | - | 2 | - |
| `language/statements/expression` | 3 | 3 | - | 3 | - |
| `language/statements/for` | 385 | 381 | 4 | 385 | - |
| `language/statements/for-await-of` | 1,234 | 1,234 | - | 1,234 | - |
| `language/statements/for-in` | 119 | 119 | - | 119 | - |
| `language/statements/for-of` | 751 | 751 | - | 751 | - |
| `language/statements/function` | 451 | 451 | - | 451 | - |
| `language/statements/generators` | 266 | 266 | - | 266 | - |
| `language/statements/if` | 69 | 67 | 2 | 69 | - |
| `language/statements/labeled` | 24 | 23 | 1 | 24 | - |
| `language/statements/let` | 145 | 145 | - | 145 | - |
| `language/statements/return` | 16 | 15 | 1 | 16 | - |
| `language/statements/switch` | 111 | 108 | 3 | 111 | - |
| `language/statements/throw` | 14 | 14 | - | 14 | - |
| `language/statements/try` | 201 | 198 | 3 | 201 | - |
| `language/statements/using` | 80 | 79 | 1 | 80 | - |
| `language/statements/variable` | 178 | 178 | - | 178 | - |
| `language/statements/while` | 38 | 37 | 1 | 38 | - |
| `language/statements/with` | 181 | 178 | 3 | 181 | - |
| `language/types` | 113 | 113 | - | 113 | - |
| `language/white-space` | 67 | 67 | - | 67 | - |
| `staging/` | 4 | 4 | - | 4 | - |
| `staging/Temporal` | 2 | 0 | 2 | 2 | - |
| `staging/Uint8Array` | 1 | 1 | - | 1 | - |
| `staging/built-ins` | 8 | 7 | 1 | 8 | - |
| `staging/decorators` | 7 | 5 | 2 | 7 | - |
| `staging/explicit-resource-management` | 53 | 53 | - | 53 | - |
| `staging/set-methods` | 3 | 3 | - | 3 | - |
| `staging/sm` | 1,406 | 1,324 | 82 | 1,387 | 19 |
| `staging/source-phase-imports` | 2 | 0 | 2 | 2 | - |
| `staging/top-level-await` | 1 | 0 | 1 | 1 | - |

## By feature of the front matter

A test can have several. Features came with ES2015, so older things have none.

| Feature | Tests | QuickJS-ng passes | fails | Jint passes | fails |
|---|---:|---:|---:|---:|---:|
| `AggregateError` | 31 | 31 | - | 31 | - |
| `Array.fromAsync` | 95 | 95 | - | 95 | - |
| `Array.prototype.at` | 12 | 12 | - | 12 | - |
| `Array.prototype.flat` | 15 | 15 | - | 15 | - |
| `Array.prototype.flatMap` | 21 | 21 | - | 21 | - |
| `Array.prototype.includes` | 69 | 44 | 25 | 69 | - |
| `Array.prototype.values` | 4 | 4 | - | 4 | - |
| `ArrayBuffer` | 278 | 272 | 6 | 278 | - |
| `Atomics` | 386 | 271 | 115 | 386 | - |
| `Atomics.pause` | 5 | 5 | - | 5 | - |
| `Atomics.waitAsync` | 101 | 0 | 101 | 101 | - |
| `BigInt` | 1,506 | 1,261 | 245 | 1,506 | - |
| `DataView` | 193 | 191 | 2 | 193 | - |
| `DataView.prototype.getFloat32` | 7 | 7 | - | 7 | - |
| `DataView.prototype.getFloat64` | 5 | 5 | - | 5 | - |
| `DataView.prototype.getInt16` | 7 | 7 | - | 7 | - |
| `DataView.prototype.getInt32` | 7 | 7 | - | 7 | - |
| `DataView.prototype.getInt8` | 5 | 5 | - | 5 | - |
| `DataView.prototype.getUint16` | 7 | 7 | - | 7 | - |
| `DataView.prototype.getUint32` | 7 | 7 | - | 7 | - |
| `DataView.prototype.setUint8` | 56 | 56 | - | 56 | - |
| `Error.isError` | 13 | 13 | - | 13 | - |
| `FinalizationRegistry` | 49 | 49 | - | 49 | - |
| `Float16Array` | 51 | 51 | - | 51 | - |
| `Float32Array` | 7 | 5 | 2 | 7 | - |
| `Float64Array` | 7 | 5 | 2 | 7 | - |
| `Int16Array` | 2 | 2 | - | 2 | - |
| `Int32Array` | 4 | 4 | - | 4 | - |
| `Int8Array` | 38 | 36 | 2 | 38 | - |
| `Intl-enumeration` | 35 | 0 | 35 | 35 | - |
| `Intl.DateTimeFormat-datetimestyle` | 16 | 0 | 16 | 10 | 6 |
| `Intl.DateTimeFormat-dayPeriod` | 12 | 0 | 12 | 12 | - |
| `Intl.DateTimeFormat-extend-timezonename` | 2 | 0 | 2 | 2 | - |
| `Intl.DateTimeFormat-formatRange` | 37 | 0 | 37 | 37 | - |
| `Intl.DateTimeFormat-fractionalSecondDigits` | 10 | 0 | 10 | 10 | - |
| `Intl.DisplayNames` | 47 | 0 | 47 | 47 | - |
| `Intl.DisplayNames-v2` | 12 | 0 | 12 | 12 | - |
| `Intl.DurationFormat` | 111 | 0 | 111 | 109 | 2 |
| `Intl.Era-monthcode` | 1,566 | 0 | 1,566 | 1,542 | 24 |
| `Intl.ListFormat` | 81 | 0 | 81 | 81 | - |
| `Intl.Locale` | 205 | 0 | 205 | 192 | 13 |
| `Intl.Locale-info` | 77 | 0 | 77 | 64 | 13 |
| `Intl.NumberFormat-unified` | 68 | 0 | 68 | 63 | 5 |
| `Intl.NumberFormat-v3` | 99 | 0 | 99 | 98 | 1 |
| `Intl.RelativeTimeFormat` | 79 | 0 | 79 | 79 | - |
| `Intl.Segmenter` | 79 | 0 | 79 | 79 | - |
| `IsHTMLDDA` | 42 | 42 | - | 42 | - |
| `Iterator.prototype.join` | 18 | 18 | - | 18 | - |
| `Map` | 40 | 40 | - | 40 | - |
| `Math.sumPrecise` | 10 | 10 | - | 10 | - |
| `Object.fromEntries` | 25 | 25 | - | 25 | - |
| `Object.hasOwn` | 62 | 62 | - | 62 | - |
| `Object.is` | 2 | 2 | - | 2 | - |
| `Promise` | 4 | 4 | - | 4 | - |
| `Promise.allSettled` | 102 | 102 | - | 102 | - |
| `Promise.any` | 92 | 92 | - | 92 | - |
| `Promise.prototype.finally` | 29 | 29 | - | 29 | - |
| `Proxy` | 479 | 467 | 12 | 479 | - |
| `Reflect` | 478 | 441 | 37 | 478 | - |
| `Reflect.construct` | 704 | 552 | 152 | 704 | - |
| `Reflect.set` | 46 | 45 | 1 | 46 | - |
| `Reflect.setPrototypeOf` | 23 | 23 | - | 23 | - |
| `RegExp.escape` | 21 | 20 | 1 | 21 | - |
| `Set` | 38 | 38 | - | 38 | - |
| `ShadowRealm` | 64 | 0 | 64 | 64 | - |
| `SharedArrayBuffer` | 467 | 381 | 86 | 467 | - |
| `String.fromCodePoint` | 22 | 22 | - | 22 | - |
| `String.prototype.at` | 11 | 11 | - | 11 | - |
| `String.prototype.endsWith` | 27 | 27 | - | 27 | - |
| `String.prototype.includes` | 26 | 26 | - | 26 | - |
| `String.prototype.isWellFormed` | 8 | 8 | - | 8 | - |
| `String.prototype.matchAll` | 16 | 16 | - | 16 | - |
| `String.prototype.replaceAll` | 41 | 41 | - | 41 | - |
| `String.prototype.toWellFormed` | 8 | 8 | - | 8 | - |
| `String.prototype.trimEnd` | 24 | 24 | - | 24 | - |
| `String.prototype.trimStart` | 23 | 23 | - | 23 | - |
| `Symbol` | 1,494 | 1,062 | 432 | 1,494 | - |
| `Symbol.asyncIterator` | 538 | 538 | - | 538 | - |
| `Symbol.hasInstance` | 17 | 17 | - | 17 | - |
| `Symbol.isConcatSpreadable` | 34 | 34 | - | 34 | - |
| `Symbol.iterator` | 1,867 | 1,867 | - | 1,867 | - |
| `Symbol.match` | 88 | 88 | - | 88 | - |
| `Symbol.matchAll` | 63 | 63 | - | 63 | - |
| `Symbol.prototype.description` | 8 | 8 | - | 8 | - |
| `Symbol.replace` | 98 | 98 | - | 98 | - |
| `Symbol.search` | 37 | 37 | - | 37 | - |
| `Symbol.species` | 284 | 284 | - | 284 | - |
| `Symbol.split` | 58 | 58 | - | 58 | - |
| `Symbol.toPrimitive` | 233 | 206 | 27 | 233 | - |
| `Symbol.toStringTag` | 131 | 102 | 29 | 131 | - |
| `Symbol.unscopables` | 45 | 45 | - | 45 | - |
| `Temporal` | 6,735 | 0 | 6,735 | 6,705 | 30 |
| `TypedArray` | 2,531 | 2,430 | 101 | 2,531 | - |
| `TypedArray.prototype.at` | 13 | 13 | - | 13 | - |
| `Uint16Array` | 6 | 4 | 2 | 6 | - |
| `Uint32Array` | 2 | 2 | - | 2 | - |
| `Uint8Array` | 13 | 11 | 2 | 13 | - |
| `Uint8ClampedArray` | 6 | 4 | 2 | 6 | - |
| `WeakMap` | 79 | 79 | - | 79 | - |
| `WeakRef` | 37 | 37 | - | 37 | - |
| `WeakSet` | 34 | 34 | - | 34 | - |
| `__getter__` | 27 | 27 | - | 27 | - |
| `__proto__` | 20 | 20 | - | 20 | - |
| `__setter__` | 27 | 27 | - | 27 | - |
| `align-detached-buffer-semantics-with-web-reality` | 158 | 158 | - | 158 | - |
| `arbitrary-module-namespace-names` | 16 | 14 | 2 | 16 | - |
| `array-find-from-last` | 109 | 109 | - | 109 | - |
| `array-grouping` | 28 | 28 | - | 28 | - |
| `arraybuffer-transfer` | 59 | 59 | - | 59 | - |
| `arrow-function` | 950 | 712 | 238 | 950 | - |
| `async-functions` | 705 | 657 | 48 | 705 | - |
| `async-iteration` | 4,971 | 4,953 | 18 | 4,971 | - |
| `await-dictionary` | 89 | 2 | 87 | 89 | - |
| `caller` | 23 | 23 | - | 23 | - |
| `canonical-tz` | 19 | 0 | 19 | 19 | - |
| `change-array-by-copy` | 137 | 133 | 4 | 137 | - |
| `class` | 4,916 | 4,884 | 32 | 4,916 | - |
| `class-fields-private` | 1,144 | 1,143 | 1 | 1,144 | - |
| `class-fields-private-in` | 19 | 18 | 1 | 19 | - |
| `class-fields-public` | 2,159 | 2,157 | 2 | 2,159 | - |
| `class-methods-private` | 1,709 | 1,709 | - | 1,709 | - |
| `class-static-block` | 66 | 66 | - | 66 | - |
| `class-static-fields-private` | 345 | 345 | - | 345 | - |
| `class-static-fields-public` | 295 | 294 | 1 | 295 | - |
| `class-static-methods-private` | 1,513 | 1,513 | - | 1,513 | - |
| `coalesce-expression` | 26 | 24 | 2 | 26 | - |
| `computed-property-names` | 488 | 467 | 21 | 488 | - |
| `const` | 15 | 15 | - | 15 | - |
| `cross-realm` | 203 | 183 | 20 | 203 | - |
| `decorators` | 31 | 7 | 24 | 31 | - |
| `default-parameters` | 2,269 | 2,269 | - | 2,269 | - |
| `destructuring-assignment` | 141 | 141 | - | 141 | - |
| `destructuring-binding` | 6,637 | 6,631 | 6 | 6,637 | - |
| `dynamic-import` | 1,011 | 862 | 149 | 1,011 | - |
| `error-cause` | 5 | 5 | - | 5 | - |
| `error-stack-accessor` | 35 | 35 | - | 35 | - |
| `explicit-resource-management` | 483 | 480 | 3 | 483 | - |
| `exponentiation` | 105 | 103 | 2 | 105 | - |
| `export-star-as-namespace-from-module` | 19 | 19 | - | 19 | - |
| `for-in-order` | 9 | 9 | - | 9 | - |
| `for-of` | 5 | 5 | - | 5 | - |
| `generators` | 4,129 | 4,128 | 1 | 4,129 | - |
| `globalThis` | 148 | 148 | - | 148 | - |
| `hashbang` | 29 | 29 | - | 29 | - |
| `host-gc-required` | 15 | 15 | - | 13 | 2 |
| `immutable-arraybuffer` | 66 | 58 | 8 | 66 | - |
| `import-attributes` | 101 | 100 | 1 | 101 | - |
| `import-bytes` | 5 | 5 | - | 5 | - |
| `import-defer` | 252 | 94 | 158 | 252 | - |
| `import-text` | 6 | 6 | - | 6 | - |
| `import.meta` | 23 | 23 | - | 23 | - |
| `intl-normative-optional` | 8 | 0 | 8 | 8 | - |
| `iterator-chunking` | 82 | 82 | - | 82 | - |
| `iterator-helpers` | 586 | 580 | 6 | 586 | - |
| `iterator-includes` | 44 | 44 | - | 44 | - |
| `iterator-sequencing` | 40 | 40 | - | 40 | - |
| `joint-iteration` | 82 | 82 | - | 82 | - |
| `json-modules` | 14 | 13 | 1 | 14 | - |
| `json-parse-with-source` | 22 | 21 | 1 | 22 | - |
| `json-superset` | 4 | 4 | - | 4 | - |
| `legacy-regexp` | 26 | 0 | 26 | 26 | - |
| `let` | 77 | 77 | - | 77 | - |
| `logical-assignment-operators` | 111 | 111 | - | 111 | - |
| `new.target` | 63 | 61 | 2 | 63 | - |
| `nonextensible-applies-to-private` | 4 | 3 | 1 | 4 | - |
| `numeric-separator-literal` | 159 | 159 | - | 159 | - |
| `object-rest` | 358 | 358 | - | 358 | - |
| `object-spread` | 135 | 135 | - | 135 | - |
| `optional-catch-binding` | 5 | 5 | - | 5 | - |
| `optional-chaining` | 56 | 56 | - | 56 | - |
| `promise-try` | 15 | 13 | 2 | 15 | - |
| `promise-with-resolvers` | 10 | 8 | 2 | 10 | - |
| `proxy-missing-checks` | 3 | 3 | - | 3 | - |
| `regexp-dotall` | 17 | 17 | - | 17 | - |
| `regexp-duplicate-named-groups` | 19 | 19 | - | 19 | - |
| `regexp-lookbehind` | 19 | 19 | - | 19 | - |
| `regexp-match-indices` | 31 | 31 | - | 31 | - |
| `regexp-modifiers` | 230 | 230 | - | 230 | - |
| `regexp-named-groups` | 100 | 100 | - | 100 | - |
| `regexp-unicode-property-escapes` | 681 | 681 | - | 681 | - |
| `regexp-v-flag` | 187 | 187 | - | 187 | - |
| `resizable-arraybuffer` | 471 | 458 | 13 | 467 | 4 |
| `rest-parameters` | 96 | 96 | - | 96 | - |
| `set-methods` | 193 | 193 | - | 193 | - |
| `source-phase-imports` | 253 | 149 | 104 | 253 | - |
| `source-phase-imports-module-source` | 109 | 63 | 46 | 109 | - |
| `stable-array-sort` | 4 | 4 | - | 4 | - |
| `stable-typedarray-sort` | 1 | 1 | - | 1 | - |
| `string-trimming` | 54 | 54 | - | 54 | - |
| `super` | 19 | 19 | - | 19 | - |
| `symbols-as-weakmap-keys` | 29 | 29 | - | 29 | - |
| `tail-call-optimization` | 35 | 1 | 34 | 35 | - |
| `template` | 1 | 1 | - | 1 | - |
| `top-level-await` | 277 | 260 | 17 | 277 | - |
| `u180e` | 25 | 25 | - | 25 | - |
| `uint8array-base64` | 71 | 71 | - | 71 | - |
| `upsert` | 72 | 72 | - | 72 | - |
| `well-formed-json-stringify` | 1 | 1 | - | 1 | - |

## By what the text needs

From the syntax tree of each test and of the harness files that it includes ("bench census"), without what every test needs through
`assert.js` and `sta.js`: ++ and --, arithmetic and comparison, compound assignment, function declarations, function expressions, if and ?:, instanceof and in, library Array, library JSON, library Object, library String, loops, new, switch, try and throw, typeof, var.

| Need | Tests | QuickJS-ng passes | fails | Jint passes | fails |
|---|---:|---:|---:|---:|---:|
| $262 | 809 | 710 | 99 | 805 | 4 |
| &&= \|\|= ??= | 110 | 110 | - | 110 | - |
| ** | 316 | 103 | 213 | 315 | 1 |
| ?. | 54 | 48 | 6 | 54 | - |
| ?? | 3,084 | 97 | 2,987 | 3,073 | 11 |
| BigInt | 5,216 | 1,157 | 4,059 | 5,202 | 14 |
| RegExp | 5,870 | 2,831 | 3,039 | 5,858 | 12 |
| arguments | 9,409 | 5,860 | 3,549 | 9,388 | 21 |
| array literals | 23,570 | 17,423 | 6,147 | 23,523 | 47 |
| arrow functions | 12,483 | 6,983 | 5,500 | 12,465 | 18 |
| async functions | 1,828 | 1,719 | 109 | 1,827 | 1 |
| async generators | 4,124 | 4,106 | 18 | 4,124 | - |
| await | 985 | 871 | 114 | 985 | - |
| bitwise operators | 349 | 348 | 1 | 349 | - |
| class fields | 1,500 | 1,483 | 17 | 1,500 | - |
| class static blocks | 41 | 39 | 2 | 41 | - |
| class static fields | 585 | 577 | 8 | 585 | - |
| classes | 11,226 | 8,352 | 2,874 | 11,214 | 12 |
| comma operator | 767 | 748 | 19 | 766 | 1 |
| computed names | 5,133 | 2,014 | 3,119 | 5,122 | 11 |
| decorators | 20 | 0 | 20 | 20 | - |
| delete | 6,093 | 5,341 | 752 | 6,091 | 2 |
| destructuring | 12,931 | 9,171 | 3,760 | 12,899 | 32 |
| for await | 1,193 | 1,193 | - | 1,193 | - |
| for-in | 5,843 | 5,104 | 739 | 5,841 | 2 |
| for-of | 6,003 | 1,871 | 4,132 | 5,965 | 38 |
| generators | 4,289 | 4,266 | 23 | 4,287 | 2 |
| getters and setters | 6,722 | 3,694 | 3,028 | 6,711 | 11 |
| import attributes | 31 | 30 | 1 | 31 | - |
| import() | 650 | 487 | 163 | 650 | - |
| import.meta | 7 | 7 | - | 7 | - |
| labels | 112 | 101 | 11 | 112 | - |
| let and const | 13,182 | 6,310 | 6,872 | 13,127 | 55 |
| library ArrayBuffer and typed arrays | 3,884 | 3,749 | 135 | 3,877 | 7 |
| library Atomics | 391 | 276 | 115 | 391 | - |
| library Boolean | 798 | 601 | 197 | 796 | 2 |
| library Date | 1,182 | 1,011 | 171 | 1,176 | 6 |
| library DisposableStack | 278 | 278 | - | 278 | - |
| library FinalizationRegistry | 48 | 48 | - | 48 | - |
| library Function | 6,364 | 5,453 | 911 | 6,363 | 1 |
| library Intl | 1,375 | 6 | 1,369 | 1,347 | 28 |
| library Iterator | 668 | 662 | 6 | 668 | - |
| library Map | 359 | 348 | 11 | 358 | 1 |
| library Math | 7,808 | 6,948 | 860 | 7,808 | - |
| library Number and its functions | 6,589 | 3,709 | 2,880 | 6,576 | 13 |
| library Promise | 1,899 | 1,719 | 180 | 1,898 | 1 |
| library Proxy | 3,504 | 666 | 2,838 | 3,494 | 10 |
| library Reflect | 4,303 | 1,279 | 3,024 | 4,291 | 12 |
| library Set | 549 | 521 | 28 | 548 | 1 |
| library ShadowRealm | 63 | 0 | 63 | 63 | - |
| library Symbol | 9,809 | 6,161 | 3,648 | 9,797 | 12 |
| library Temporal | 6,742 | 12 | 6,730 | 6,712 | 30 |
| library URI functions, escape, unescape | 233 | 229 | 4 | 233 | - |
| library WeakMap | 289 | 281 | 8 | 287 | 2 |
| library WeakRef | 36 | 36 | - | 36 | - |
| library WeakSet | 186 | 178 | 8 | 185 | 1 |
| library error types | 21,039 | 15,045 | 5,994 | 21,024 | 15 |
| library eval | 1,982 | 1,941 | 41 | 1,977 | 5 |
| library globalThis | 667 | 503 | 164 | 667 | - |
| modules | 638 | 512 | 126 | 638 | - |
| new.target | 116 | 114 | 2 | 116 | - |
| object literals | 27,687 | 21,096 | 6,591 | 27,632 | 55 |
| parameters: defaults, rest, patterns | 10,274 | 7,278 | 2,996 | 10,259 | 15 |
| private names | 3,528 | 3,520 | 8 | 3,528 | - |
| short object literals | 9,175 | 4,926 | 4,249 | 9,140 | 35 |
| spread | 3,655 | 599 | 3,056 | 3,644 | 11 |
| super | 3,103 | 282 | 2,821 | 3,091 | 12 |
| tagged templates | 128 | 119 | 9 | 127 | 1 |
| templates | 5,713 | 1,194 | 4,519 | 5,674 | 39 |
| using | 145 | 145 | - | 145 | - |
| void | 215 | 210 | 5 | 215 | - |
| with | 330 | 316 | 14 | 330 | - |
| yield* | 1,305 | 1,297 | 8 | 1,305 | - |

## An order for a new engine

Only the tests that `left-out/new-engine.txt` leaves, without the 3,777 that have to be refused (they need the parser alone; see README.md).

What every test needs, through `assert.js` and `sta.js`: ++ and --, arithmetic and comparison, compound assignment, function declarations, function expressions, if and ?:, instanceof and in, library Array, library JSON, library Object, library String, loops, new, switch, try and throw, typeof, var.

### Language: `test/language` (19,505 tests)

| | Add | New tests that can run | All so far |
|---:|---|---:|---:|
| 0 | what every test needs | 1,147 | 1,147, 6% |
| 1 | object literals | 1,562 | 2,709, 14% |
| 2 | destructuring | 125 | 2,834, 15% |
| 3 | classes | 187 | 3,021, 15% |
| 4 | parameters: defaults, rest, patterns | 258 | 3,279, 17% |
| 5 | array literals | 537 | 3,816, 20% |
| 6 | generators | 1,071 | 4,887, 25% |
| 7 | short object literals | 947 | 5,834, 30% |
| 8 | let and const | 589 | 6,423, 33% |
| 9 | arrow functions | 324 | 6,747, 35% |
| 10 | async generators | 1,427 | 8,174, 42% |
| 11 | getters and setters | 118 | 8,292, 43% |
| 12 | private names | 1,559 | 9,851, 51% |
| 13 | arguments | 488 | 10,339, 53% |
| 14 | for-of | 592 | 10,931, 56% |
| 15 | for await | 365 | 11,296, 58% |
| 16 | async functions | 620 | 11,916, 61% |
| 17 | yield* | 418 | 12,334, 63% |
| 18 | computed names | 921 | 13,255, 68% |
| 19 | class fields | 386 | 13,641, 70% |
| 20 | delete | 168 | 13,809, 71% |
| 21 | for-in | 1,431 | 15,240, 78% |
| 22 | class static fields | 536 | 15,776, 81% |
| 23 | comma operator | 533 | 16,309, 84% |
| 24 | spread | 327 | 16,636, 85% |
| 25 | import() | 245 | 16,881, 87% |
| 26 | await | 353 | 17,234, 88% |
| 27 | modules | 420 | 17,654, 91% |
| 28 | with | 280 | 17,934, 92% |
| 29 | RegExp | 263 | 18,197, 93% |
| 30 | bitwise operators | 202 | 18,399, 94% |
| 31 | super | 186 | 18,585, 95% |
| 32 | BigInt | 170 | 18,755, 96% |
| 33 | using | 113 | 18,868, 97% |
| 34 | &&= \|\|= ??= | 102 | 18,970, 97% |
| 35 | void | 95 | 19,065, 98% |
| 36 | labels | 90 | 19,155, 98% |
| 37 | templates | 79 | 19,234, 99% |
| 38 | ** | 59 | 19,293, 99% |
| 39 | tagged templates | 43 | 19,336, 99% |
| 40 | new.target | 38 | 19,374, 99% |
| 41 | class static blocks | 38 | 19,412, 100% |
| 42 | import attributes | 30 | 19,442, 100% |
| 43 | ?. | 29 | 19,471, 100% |
| 44 | ?? | 28 | 19,499, 100% |
| 45 | import.meta | 6 | 19,505, 100% |

Parts of the library that these tests name too, and how many do: error types 5,684, Symbol 1,983, Function 1,957, Math 1,837, eval 1,167, Promise 723, Number and its functions 509, globalThis 268, Boolean 211, Reflect 74, ArrayBuffer and typed arrays 70, Proxy 39, Date 15, Set 13.

### Library: `test/built-ins`, with the language complete (19,072 tests)

| | Add | New tests that can run | All so far |
|---:|---|---:|---:|
| 0 | what every test needs | 6,059 | 6,059, 32% |
| 1 | library error types | 1,309 | 7,368, 39% |
| 2 | library Symbol | 738 | 8,106, 43% |
| 3 | library ArrayBuffer and typed arrays | 813 | 8,919, 47% |
| 4 | library Math | 276 | 9,195, 48% |
| 5 | library Number and its functions | 2,256 | 11,451, 60% |
| 6 | library Function | 2,386 | 13,837, 73% |
| 7 | library Reflect | 671 | 14,508, 76% |
| 8 | library Date | 744 | 15,252, 80% |
| 9 | library Promise | 654 | 15,906, 83% |
| 10 | library Iterator | 520 | 16,426, 86% |
| 11 | library Proxy | 466 | 16,892, 89% |
| 12 | library Set | 366 | 17,258, 90% |
| 13 | library Atomics | 335 | 17,593, 92% |
| 14 | library Boolean | 297 | 17,890, 94% |
| 15 | library Map | 226 | 18,116, 95% |
| 16 | library DisposableStack | 213 | 18,329, 96% |
| 17 | library URI functions, escape, unescape | 188 | 18,517, 97% |
| 18 | library WeakMap | 154 | 18,671, 98% |
| 19 | library globalThis | 138 | 18,809, 99% |
| 20 | library WeakSet | 99 | 18,908, 99% |
| 21 | library eval | 73 | 18,981, 100% |
| 22 | library FinalizationRegistry | 44 | 19,025, 100% |
| 23 | library WeakRef | 34 | 19,059, 100% |
| 24 | library Temporal | 12 | 19,071, 100% |
| 25 | library Intl | 1 | 19,072, 100% |

The first line is the tests of what is in the base, by folder: Array 2,058, Object 1,552, RegExp 1,327, String 760, Iterator 96, JSON 62, Number 50, Function 36.
