# What the library leaves out, for the count of test262

A proposal in the form of `left-out/new-engine.txt` of `research/javascript-conformance`, to be added to that list. These tests are not counted as failing.

```
feature upsert # Map.prototype.getOrInsert and its three relatives: newer than ES2025
feature iterator-sequencing # Iterator.concat: newer than ES2025
feature joint-iteration # Iterator.zip and zipKeyed: newer than ES2025
feature iterator-includes # Iterator.prototype.includes: a proposal
feature iterator-join # Iterator.prototype.join: a proposal
feature immutable-arraybuffer # a proposal
feature SharedArrayBuffer # a Runtime belongs to one thread
feature iterator-chunking # Iterator.prototype.chunks and windows: a proposal
feature Error.isError # newer than ES2025
feature error-stack-accessor # a proposal; `stack` is a property here, as in V8 before
feature json-parse-with-source # JSON.rawJSON, isRawJSON and the third argument of a reviver: newer than ES2025
feature Math.sumPrecise # newer than ES2025
feature uint8array-base64 # newer than ES2025
feature import-bytes # a proposal
feature legacy-regexp # a proposal: RegExp.$1 and the like
feature cross-realm # one Runtime is one realm; a second one is a second Runtime
```

The names of the features were written from memory of test262 and have to be compared with its `features.txt`.

Lengths above what fits: an array has at most a million new holes at once, so `new Array(4294967295)`, `a.length = 4294967295` and `a[4294967294] = 1` are a `RangeError`.
About 14 tests need them (`Object/defineProperty/15.2.3.6-4-154` and the like). The length of an array is an `int`, which the loop reads without a question; a second kind
of array would need one at every `length`. Objects that are like arrays may have any length up to 2^53 - 1.

Typed arrays: an array with elements cannot be sealed, `with` and a write look at the length that the buffer has after the value was read; this version of Node does neither as the standard says.

Different from Node on purpose, in the `.txt` files beside this page: this version of Node does not close an iterator whose helper got a bad argument, or one that is not async and
gave a promise that is rejected; does not read the flags of a RegExp in the order of the standard; does not know `Promise.try` and `RegExp.escape`; and asks numbers and texts for `[Symbol.match]`
and the like too, which this engine asks of objects only (which of the two ES2025 wants was not looked up).
