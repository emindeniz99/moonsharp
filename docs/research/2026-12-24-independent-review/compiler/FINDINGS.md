# Review: Table storage, compiler passes, dump and undump

Runtime: .NET 8 on Linux x64, the prebuilt `ms` runner and the `netstandard2.0` Release DLL.
Reference: Lua 5.2.4. Nothing was run on Mono, NativeAOT, Unity or IL2CPP.

## 1. Confirmed bugs, by severity

### 1.1 `\z` also swallows whitespace after the next escape (wrong string constant, silent)

- Repro: `01-z-escape-eats-whitespace.lua`
- Expected (Lua 5.2.4): `"\z   \n  x"` is newline, two spaces, `x`. Actual: newline, `x`. The same happens
  when the escape after the skipped whitespace is `\r`, `\t`, `\b`, `\f`, `\v` or a backslash-newline.
- Cause: `src/MoonSharp.Interpreter/Tree/Lexer/LexerUtils.cs:147` sets `zmode = true` for `\z`. `zmode` is
  cleared only where an ordinary character is appended (line 247) and in the branches for `\a`, `\\`,
  `\"`, `\'`, `\[`, `\]`, `\/`, `\x..` and `\ddd`. The branches for a newline, `\b`, `\f`, `\n`, `\r`,
  `\t`, `\v` (lines 132 to 138) and for `\u{...}` leave it set, so the whitespace after that escape is
  skipped too. The lexer has already removed the whitespace after `\z`
  (`Tree/Lexer/Lexer.cs:517-526`), so `zmode` in the unescaper has nothing left to do.
- Smallest fix: clear `zmode` in every escape branch, or remove `zmode` from `UnescapeLuaString`
  altogether (the lexer does the skipping). Add the four lines of the repro as a test.
- The bug is older than the fork (it is in `origin/master` too), but none of the hunts recorded it.

### 1.2 A string constant with an unpaired surrogate changes in a dump (wrong data from bytecode only)

- Repro: `02-dump-lone-surrogate.lua`
- Expected: a function gives the same results from source and from `load(string.dump(f))`.
  Actual: `"a\u{D800}b"` comes back as `"a\u{FFFD}b"`; a table constructor with the keys `"k\u{D800}"`
  and `"k\u{D801}"` has two keys from source and one key from the dump (the second value wins).
- Cause: the dump writes strings through `BinaryWriter` with `Encoding.UTF8`
  (`src/MoonSharp.Interpreter/Execution/VM/Processor/Processor_BinaryDump.cs:49` and `:206`,
  `src/MoonSharp.Interpreter/IO/BinDumpBinaryWriter.cs:81`). UTF-8 cannot encode a lone surrogate, so .NET
  writes U+FFFD. The fork accepts such strings on purpose (`\u{d800}` to `\u{dfff}`, MIGRATING.md, "as in
  json"), and the hosting documents treat them as real values, so the dump is the odd one out.
  The same loss hits every name in a dump (symbols, `Call` names), which does not matter in practice.
- Smallest fix: write string constants as a length and UTF-16 code units (or use a `UTF8Encoding` that
  throws, and make `string.dump` fail with a clear message). Either needs a new dump version number.
- Reach: small. Only scripts that hold lone surrogates in literals and are shipped as bytecode.

### 1.3 Refilling the first empty slot of an array costs O(n) per store (performance cliff)

- Repro: `03-refill-below-length-is-linear.lua`
- Expected (Lua 5.2.4): 2000 times `t[i] = nil; t[i] = 1` on an array of 400,000 takes about 0.001 s.
  Actual: 0.31 s for 100,000 elements, 0.63 s for 200,000, 1.11 s for 400,000 (linear in n per store,
  about 150 to 1000 times Lua).
- Cause: `#t` is kept exact on every store. `t[i] = nil` with `i <= #t` cuts the length to `i - 1`
  (`src/MoonSharp.Interpreter/DataTypes/Table.cs:955-966`). The store that refills key `#t + 1` then
  calls `ExtendLength` (`Table.cs:969-986`, called from `:946`, `:685` and `:1026`), which walks from
  that key to the next nil: the whole rest of the array. Each clear and refill pair repeats the walk.
  The work-bound tests (`src/MoonSharp.Interpreter.Tests/EndToEnd/TableStorageTests.cs:161-202`)
  cover append and churn at the end of the array only, where the walk is one step.
- Who meets it: any dense array whose cells are emptied and filled again (a board, a slot pool, a
  record that is "reset" with nil and reassigned). The cost shows whenever the refilled key is the
  lowest hole.
- Smallest fix: do not walk in the store. Keep `m_Length` as a hint that may be too small, and let
  `Length` finish the job when somebody asks: if `t[m_Length + 1]` is nil the hint is a border;
  otherwise search for a border in the array part by binary search, as `luaH_getn` does (any border is
  allowed), and store it. `table.insert`, `Append` and the constructor path then pay O(log n) once
  instead of O(n) per store. A work-bound test for "clear and refill at the front" should go with it.

### 1.4 A lone carriage return is not a line break (minor)

- Repro: `04-lone-cr-is-not-a-newline.lua`
- Expected (Lua 5.2.4): `\r`, `\r\n`, `\n\r` and `\n` all end a line. Actual: `\r\n` works; a lone `\r`
  does not end a `--` comment (the code after it is swallowed without an error), is dropped from long
  strings (`[[a\rb]]` has length 2, Lua gives 3), does not count as a line in error positions, and
  `\` + `\r` (also `\` + `\n\r`) in a quoted string gives "unfinished string".
- Cause: `src/MoonSharp.Interpreter/Tree/Lexer/Lexer.cs:327` (long strings skip every `\r`),
  `:482` (comments skip `\r` and end only at `\n`), `:509-516` and `:529` (quoted strings),
  `CursorNext` at `:98-113` (only `\n` advances the line).
- Smallest fix: normalise `\r\n`, `\n\r` and lone `\r` to `\n` once, in the lexer's cursor, as `inclinenumber`
  does in `llex.c`. Files with classic Mac line endings are rare, so this ranks last.

## 2. Unproven suspicions

- `Script.LoadStream` on a stream that cannot seek. `Processor.IsDumpStream`
  (`Processor_BinaryDump.cs:33-45`) reads `stream.Length` and seeks back 8 bytes. A network or
  decompression stream would throw `NotSupportedException` before any text is read. Read only, not run.
- Field caches and `Shape`. `Table.Shape` is not raised when a dead key is unlinked (`Purge`, `Remove`)
  or revived in place (`UpdateEntry`). I walked `FieldCache.Follow` for these cases and found each one
  safe (an unlinked entry reads nil, a revived entry is read live), but only by reading; my fuzzer
  drives the public API and does not go through the caches.
- `Table.Set(DynValue key, ...)` accepts a tuple `DynValue` as key and stores it by identity
  (`Table.cs:1100-1114`). Not reachable from Lua as far as I can see. Not tested.
- Iterating `Table.Pairs` in C# while storing new keys: positions can shift (prefix explosion, rebuild),
  so pairs can repeat or be skipped. No crash by reading. Lua leaves this undefined too.

## 3. Design remarks

- **Length kept on every store** (`Table.cs:30-32`, `955-986`). The rule "first border, exact after
  every store" is what makes 1.3 possible. It also makes `t[1] = nil` on a full array set `#t` to 0,
  where Lua gives n. Both are borders, but scripts that lean on Lua's habit behave differently. A lazy
  length (see 1.3) removes the cost and most of the difference.
- **Two unescapers, one of them half done.** The lexer already understands `\z` and backslash-newline
  (`Lexer.cs:502-527`) and then hands the raw text to `LexerUtils.UnescapeLuaString`, a second state
  machine with its own `zmode`. Bug 1.1 lives in the gap. The `\x` error message drops a character
  (`'\xZZ'` reports `near '\Z'`; `hexprefix` is never set, `LexerUtils.cs:119`), `\x4"` reports
  "unfinished string", and each `\ddd` or `\x..` builds its value by string concatenation.
- **Order of the dictionary in `BuildTimeScopeBlock`.** `ResolveLRefs` gives locals their slots in the
  enumeration order of `m_DefinedNames` (`Execution/Scopes/BuildTimeScopeBlock.cs`, `ResolveLRefs`),
  and `LabelStatement.Compile` relies on "the first n slots are the locals defined before the label".
  After `Rename` (remove, then add) this holds only because `Dictionary` reuses the freed slot for the
  next insert. That is an implementation detail of the runtime, not a promise. A `List<SymbolRef>` beside
  the dictionary would make the order explicit.
- **Upvalues are matched by name** (`Tree/Expressions/FunctionDefinitionExpression.cs`, `CreateUpvalue`).
  It is correct today because a function body is parsed while the outer scopes cannot change, so one
  name means one variable. Any future change that resolves names later would break it without a test
  noticing. Matching on the `SymbolRef` itself costs the same.
- **A failed binary load keeps its `SourceCode`.** `Script.LoadStream` adds the source before `Undump`
  and removes only the byte code on failure (`Script.cs:292`, `:304`). A script that keeps calling
  `load` on bad dumps grows `m_Sources` without limit. Minor.
- **Dumps are still not verified**, as `docs/research/2026-12-23-hostile-scripts.md` says. My run of
  6,000 damaged dumps (`tools-dump-mutation-fuzz.cs`, 1 to 3 changed bytes or a cut) gave: loading always
  failed cleanly ("bad binary format") or succeeded; running the loaded chunk raised
  `IndexOutOfRangeException` (about 4%), `NullReferenceException`, `ArgumentOutOfRangeException`,
  `OverflowException` and a bare `Exception("unsupported symbol type")`; in 14 cases the `Script` then
  failed on an unrelated small program; 16 ran longer than 3 s (changed jumps, not checked further).
  This is the same class as the "Still open" entry for dumps, not a new one. No process abort and no
  huge allocation occurred in this run.
- **Parser leniency that can hide typos**: `return 1;;` loads, a `#!` first line is skipped inside
  `load` too, `!=` and names with non-ASCII letters are accepted, `1..2` is read as two numbers. Lua
  rejects all of them. The random-programs note records `1..2` and similar as accepted; `;;` after
  `return` and `#!` in `load` are not listed there.
- **The `ms` command line tool prints a full C# stack trace and aborts** on a syntax error in a file
  (`src/MoonSharp/Program.cs:118`). Not my area, but it got in the way of every differential run.
- **Test gaps**: no test for `\z` followed by an escape; none for dumping strings that UTF-8 cannot
  hold; the work-bound tests do not cover a store below the end of the array.

## 4. What is good

- The table. 3,000 random histories of 400 operations each (set, nil, `Remove`, `Append`,
  `CollectDeadKeys`, traversal with `NextKey` while clearing, keys in and out of the array part, floats,
  negative and 2^31-size keys) matched a simple model at every step: values, the documented insertion
  order with dead keys, and `Length` always a border. 4,000 generated constructors (nil holes, calls in
  every position, keyed and positional mixed) gave the contents of Lua 5.2.4 except for the recorded
  `{ ..., n = 1 }` question, and `#t` was a border each time, also after append, remove and insert.
- `table.insert/remove/concat/unpack/sort/pack` edge cases (bad positions, float positions, huge
  ranges, `__len` and `__index` proxies) match Lua 5.2.4 apart from the function name in messages.
- Numerals: 5,900 generated decimal and hexadecimal literals (long mantissas, exponents past the
  range, subnormals, halfway cases) gave the same 17-digit value as Lua 5.2.4, without exception.
- Operator precedence and associativity, constant folding (`-0`, infinities, nan kept for run time),
  shadowing, `repeat ... until` scope, goto and label rules with closures in loops, more than 200 locals
  and upvalues, deep nesting, method definitions, multiple assignment order, calls in operands: about
  400 hand-written cases, no difference from Lua 5.2.4 beyond message text and the recorded ones.
- Dump and load: constants (nan, -0, infinities, 2^53, 2^63, the one-byte and two-byte integer edges
  127, 126, -128, 32767), strings with `\0` and bytes 128 to 255, varargs, goto, nested closures, a dump
  of a function from a dump, `load` modes and environments all round-trip. A load of a damaged dump no
  longer leaves byte code behind.

## 5. Coverage

Looked at: `DataTypes/Table.cs` (all of it, read and fuzzed), `Execution/VM/FieldCache.cs` (read),
`Tree/Lexer/Lexer.cs` and `LexerUtils.cs` (strings, long brackets, comments, numerals),
`Tree/Expression_.cs`, `BinaryOperatorExpression.cs` (chain building and folding),
`UnaryOperatorExpression.cs`, `LiteralExpression.cs`, `TableConstructor.cs`, `AssignmentStatement.cs`,
`ForLoopStatement.cs` (diff), `GotoStatement.cs`, `LabelStatement.cs`, `Execution/Scopes/*`,
`FunctionDefinitionExpression.cs` (diff), `Processor_BinaryDump.cs`, `Instruction.cs` (read and write),
`IO/BinDumpBinaryWriter.cs` and `BinDumpBinaryReader.cs`, `Script.LoadStream` and `Script.Dump`.

Not reached: a source-against-bytecode run over the whole fixture corpus with my own harness (the
host CLI's `test --bytecode` already does this in CI, and I did not rerun it); `InstructionFusion.cs`
beyond its use after load; dumps of the old formats 0x151 and 0x152; dumps written without source
locations; `Table` under the field caches with a targeted fuzzer; the JSON side of the lexer;
`DynamicExprExpression`; Mono, NativeAOT, Unity. The disk of the machine filled up near the end
(files of other work), which stopped further large runs.
