# Checked bytecode: design

2026-12-24, on `feat/lua-5.5` f6711ee6. A design, written before the code; "As built" at the end is filled in
when the code exists. Marks: [C] read in the source at the place named, [U] expected and not yet shown.

## The gap

A dump (`string.dump`, `Script.Dump`) is read and run as it is. `Undump` checks the magic number, the version
and that the first instruction is a `Meta` with the right count (`Processor_BinaryDump.cs`, `Undump`) [C]. Nothing
looks at the code. Random changes of one to four bytes ended the process in 4 of 10,000 dumps and raised an
exception that is no Lua error in 550 ([2026-12-23-hostile-scripts.md](2026-12-23-hostile-scripts.md)) [C]. A host
can only refuse dumps (`ScriptOptions.BinaryChunks`).

What a changed dump can do today, each read in the code and none of them possible from source:

| What | Where |
|---|---|
| Read and write the locals of other functions, of the host's frames included. A local is `Items[basePointer + Slot]` in the one value stack of the script; the index comes from the dump | `Processor_InstructionLoop.cs:824`, `:843` [C] |
| Take values from below its own frame: `Pop`, `Swap`, `Copy`, `StoreLcl` count from the top of the same stack | `:115`, `ExecSwap`, `:118` [C] |
| Make a reference to any place of the stack. `...` is a value that names a start and a count in the stack (`ValueStack.VarArgs`); `Incr` and `ForLoop` add to the number of whatever is on top without looking at its type | `:1804`, `:625`, `ValueStack.cs:233` [C] |
| Keep `...` after its function returned, through a closure that names the `...` local as an upvalue (source refuses that) | `ExecClosure`, `:1336` [C] |
| Leave a sandbox: the index of a local is not checked, so a negative one reads and writes the frame of the caller, its `_ENV` (ten places below) included. One changed byte does it (test `Checked_OneChangedByteDoesNotLeaveTheSandbox`). An earlier version of this row named the symbol type `DefaultEnv`; that was wrong: only the debugger and dynamic expressions read that type, and the instruction loop gains nothing from it | `Processor_InstructionLoop.cs` (`Local`, `StoreLcl`), `Processor_Scope.cs:38` [C] |
| Jump anywhere in the code of the whole script, into other chunks too: a target is an index into one array | `:256` [C] |
| Use an upvalue the function does not have, a symbol that is not in the dump, a symbol that is null | `:833`, `Instruction.cs:123`, `ByteCode.cs:195` [C] |
| Be taken for compiler output by the fusion pass, which recognises a generic `for` by the *name* of a call ("for..in") and `...` by the *name* of a symbol, and then runs its own short form of what the compiler would have written there | `InstructionFusion.cs:286`, `Processor_InstructionLoop.cs:2048`, `:1926` [C] |
| Loop without end where no instruction is counted, or recurse in the reader | [U], to be attacked |

MoonSharp is safe C#: none of this corrupts memory. It ends in the wrong exception, a `Script` whose stacks are
not unwound, or values a script must not see.

## What a dump must prove

One function per `Meta` of kind function entry; a dump is the range of one function with its nested functions
inside it. The checker accepts a dump when all of this holds, and refuses it otherwise with a message
("bad binary format (...)", a `SyntaxErrorException`, as a cut dump gives today). It never repairs.

1. **Shape.** Every opcode is one that a dump may hold: no fused opcode, no `Invalid`, no `ExpTuple`, and only the
   opcodes of the format the header names (Luau's, Lua 5.5's). Functions nest properly: each `Meta` range lies
   inside its parent's, ends with the parent's range at most, and is entered by nothing but a call (no jump into
   it, no fall into it from the instruction before).
2. **Operands.** Symbols exist, are not null where the instruction reads one, and have the type the instruction
   needs (`Local` for `Local`, `StoreLcl`, the loop instructions; `Upvalue` for `Upvalue`, `StoreUpv`). A local's
   index is below the count of `BeginFn`; an upvalue's index is below the number of upvalues that the `Closure`
   which makes this function gives it (one for a main chunk with `_ENV`, none without). The same for the lists of
   `Args`, `BeginFn` and `Closure`. Counts are not negative and not larger than the dump can hold.
3. **Jumps.** A target is an instruction of the same function, outside its nested functions.
4. **The value stack.** One pass over each function follows every way through it and keeps, per instruction, the
   depth of the operand stack above the locals and the kind of each of its values. The depth never goes below
   zero, every instruction finds the operands it takes, and two ways that meet at an instruction arrive with the
   same depth and kinds. Each instruction's state is set once and compared afterwards, so the pass is linear.
   A function ends only in `Ret` or a jump; it cannot run off its end.
5. **Kinds.** Three kinds are enough: *any value*; *number*, made by `ToNum`, `ForPrep` and a numeric `Literal`,
   and the only thing `JFor`, `Incr`, `ForLoop` and `ForLoop55` take; and *`...`*, made only by loading the local
   that `Args` declares as `...`, taken only by the instructions the compiler gives it to (the last value of
   `MkTuple`, of a call's arguments, of a table constructor; `StoreLcl`; `Scalar`; `Ret`; `VarArgTbl`; `Pop`).
   That local is never stored to, cleared, or named by a `Closure`.
6. **Names that mean something.** The name `...` only on the `...` local of `Args`; the call name "for..in" only
   in the exact instructions of a generic `for`; `_ENV` as the compiler gives it: symbol type `DefaultEnv`
   nowhere, a `Table` constant nowhere (the compiler writes neither into a function body; to be confirmed on the
   corpus [U]).
7. **Blocks.** `Clean` ranges inside the locals and above the `...` local; `ToClose` and `Close` keys that fit
   the function, each `ToClose` of a generic `for` on the fourth value of that loop.
8. **Sizes before they are made.** Counts of symbols, of list entries and of instructions are compared with the
   bytes left in the stream before an array is made; strings are counted against the memory limit as the
   compiler counts them. The reader does not recurse.

**Fusion.** The pass that runs after a load replaces short sequences by one instruction. Wherever a fused
instruction does anything else than its sequence would on *checked* code, that is a hole. Two patterns rest on
names (point 6); the others are to be read one by one, and each is either made exact (it compares every operand
it relies on) or its shape becomes a rule of the checker. This is the part of the work I expect to be largest.

## Where and when

- In `Undump`, after the instructions are read and before `Seal` (before fusion): on the compact code array, with
  one `int` of state per instruction plus one small array per distinct stack shape. Source never passes through
  it; nothing is added to the instruction loop.
- **Cost.** The gain of a dump over source is the budget: the check may take a fifth of
  (time to compile the source - time to load the dump). Measured on the corpus and on a large file, with an A/A
  run, before it is called cheap. If it is not, it is said here and the setting below decides.

## The setting

`BinaryChunks` keeps its three values and its meaning (who may hand a dump to the script). The check is not a
fourth value: if the cost is within the budget it is always on and there is nothing to choose. If a host must be
able to load dumps of older formats that cannot pass (see below), that is one more option, off by default, and
the docs name what it gives up.

## The sentence, and what stands in its way

"A checked dump can do no more than the source it could have come from." The checker does not show that a source
exists; it shows that the dump keeps the rules the VM relies on. Three things can keep the sentence from being
true, and each is tested or named:

- **Old formats** (0x151 to 0x158). They load today when they hold no generic `for`. Their instructions are the
  same, so the same rules apply; if their shapes differ where a rule is exact, they are refused and MIGRATING
  says so. [U]
- **Names and locations.** A dump may carry any function name, variable name and line number. They reach error
  messages and the debugger and nothing else; a source could not lie about its lines. Named in the docs as not
  covered.
- **Instructions that source cannot order that way** but that keep every rule (a `goto` into a block, a read of a
  local before its declaration). The VM has no rule there to break: an undeclared local reads as nil. To be
  attacked rather than assumed. [U]

## Proof

1. Every dump of the conformance corpus, of the unit suite's scripts and of the 2,034 host calls passes the
   check, loads, and runs with the same result as without the check.
2. A million random changes of bytes, and a million changes by a writer that knows the format (one field of one
   instruction at a time: opcode, each number, each symbol index, counts, names, constants, symbol types; whole
   instructions inserted, removed and swapped). For each: refused at load, or loaded and run under an instruction
   limit and a memory limit. Allowed outcomes: a result, `SyntaxErrorException`, `ScriptRuntimeException`.
   Anything else, a hang, a `Script` that is not usable afterwards, or a value from outside the sandbox the
   chunk was loaded in (a canary in the host's globals and in the caller's locals) is a failure.
3. Hand-made dumps for each row of the first table, one test each, failing before the checker exists.

## As built

`Execution/VM/DumpCheck.cs`, called by `Undump` after the instructions are read and before the fusion pass and
the source locations. Per function: one pass over every instruction for the operands (dead code too), then the
flow in the order of the addresses, with the shapes of the stack kept as a tree so that two ways are compared by
one number; a jump back to code that no way had reached starts one more walk from there. Walks down a stack shape
are counted against `64 * length + 4096` steps, and a dump that needs more is refused. [C]

That count refused code of the compiler once (found on 2026-12-25 by the register engine's author: 10 of 10,373
random Luau programs; 22 of 16,806 chunks here). A table constructor with a call among its values and a field that
is no constant is evaluated as written: every value waits on the stack, and each store copies the table from below
all of them. The walk down the shapes took one step for each value, so about 400 values in such a constructor used
the budget up. Each shape now has a jump pointer besides its parent (a skip list in two arrays: a look `n` values
down takes about `2 log n` steps), and `Swap` pays for the depth it rebuilds. A constructor of 3,000 such values
loads (`Checked_ALongConstructorWithACallLoads`); the dump of 100,000 nested functions (3.07 MB) is checked in
131 ms. [C]

**What differs from the design above.**

- Kinds are five, not three: *any*, *number*, *`...`*, *table of a constructor* (`TblInitN`, `TblInitI` and
  `InitFieldF` cast the value below without looking) and *what `LessEq` leaves for `CNot`*. `...` is an ordinary
  value everywhere except under `VarArgTbl 1`, which reads its packed number: the compiler gives `...` and call
  results to almost every instruction, and each scalarizes what it takes. [C]
- Rules that only reading the fusion pass and the shortcuts of a returning call brought out, each with a test
  that fails without it: a comparison is followed by its `ToBool` (or `CNot` for `LessEq`); the `Swap` after
  `Copy 0; IndexN` is `0 1`; a call named "for..in" stands in the exact nine instructions of a generic `for`;
  `ToClose -1` is followed by `IterPrep`, and in Lua 5.5 `IterPrep 1` is preceded by it; `MkTuple` has two values
  or more (the fused return of a list gives its caller the first one without looking whether there is one);
  `ForLoop` clears a range of locals that exists (a negative one cleared the caller's part of the stack); every
  number that is added to a depth is checked for overflow. [C]
- To-be-closed markers are paired at the ways out of a function only (point 7). A frame that ends takes nothing
  from the list of the values that wait, and `Close` stops at the first entry of another frame
  (`Processor_ToBeClosed.cs`, `ExecClose`): a function that returned with a value still waiting left its
  **caller's** `<close>` variables unclosed. The flow pass therefore carries the lowest key that may wait
  (`ToClose` lowers it, `Close n` clears it when `n` is not above it, two ways meet in the lower one) and refuses a
  `Ret` that is reached with anything waiting. Inside a function a `ToClose` in a loop without its `Close` only
  makes the list grow, so the list counts against the memory limit, as the lists of upvalues of a `Closure` do
  (`ByteCode.AddSymbolList`). [C]
- Constants are nil, booleans, numbers, strings and, in Lua 5.5, integers; the one `Table` constant is the
  `Meta` of the main chunk. A chunk without `_ENV` is refused unless it is a function of its own. [C]
- Old formats do not go through the checker: they are not read. There is one format, 0x170, with a byte of
  flags (source locations, Luau's instructions, Lua 5.5, one more block with its length in front that this
  version passes over: the place of register code), and every other number is refused with "made by another
  version of MoonSharp: compile it again". The reading code of 0x151 to 0x158 and the instructions `Incr` and
  `ExpTuple` are gone. [C]
- Point 6 is marks, not names. The call of a generic `for` is the instruction `IterCall`, and the `...` of a
  function has a flag on its symbol (the high bit of the type byte in a dump). The checker's rule about names is
  gone; what stays is about places: `...` is loaded through a symbol with the flag, the flag stands on locals
  only, and `IterCall` stands in the instructions of a generic `for`. The rule about names also refused a dump
  that the compiler writes: `function(..., a)`, which Lua 5.2 mode accepts, where `...` is one value. [C]
- Three faults outside the checker were found by running changed dumps and are fixed where they are: a symbol
  count and a symbol list length were believed before the bytes were there (`Processor_BinaryDump.cs`,
  `Instruction.cs`), and `VarArgTbl 0` on a value that is no table was a `NullReferenceException`
  (`Processor_Declarations55.cs`). [C]

**The setting.** Unchanged, and decided so: `BinaryChunks` (Allowed, FromScriptLoader, Refused) keeps its default
and the hosts keep `allowBytecode` off, so that a host which needs no dumps does not have to trust the check.
Both say which dumps are loaded at all; the check is on for every dump that is, with no switch. The owner can
reverse the decision. [C]

**Two readers.** The check was read twice by others after its author's attacks had found nothing more. Neither
reader got a value out of a sandbox, a .NET exception into a script or a way in that skips the check. What they
found, each now with a test in `CheckedBytecodeTests`:

| Found | Now |
|---|---|
| Time: the last loop of the flow pass walked a nested function once for every function around it. 100,000 levels (2.77 MB) took 15 s, and no interrupt handler was asked | Nested functions are skipped there; the check asks the handler every 4,096 instructions when a running script loads the dump (`load`), as library work does. A host's own `LoadStream` is not interrupted, as its compiling is not |
| Memory: the tree of stack shapes was not counted. A `Swap` deep in a long stack makes a shape per value above it: a 900 KB dump allocated 505 MB under a 16 MB limit | At most `4 * length + 1024` shapes, else "the dump takes too much to check". The arrays of the check, the shapes and the table of symbols are charged to the memory limit before they are allocated, and given back when the load ends |
| `<close>`: a function that pops instead of closing left its caller's variable unclosed | The rule above: every way out closes what the function made wait |
| Fused and unfused code differed: `InitFieldF` used the field cache of its `TblInitN` for a key that a jump had brought to that `TblInitN`; the fused step of `pairs` left the loop's variables at their last values when `JNil`'s target was not the `Clean` | Fixed in the engine: the cache is asked whether it is for this key, as the unfused instruction asks; the end of the fused step stores the nils |
| A script with `LuauFeatures.None` refused the source and ran its dump | Refused, as a dump of the other Lua version is |
| A stream with fewer than 8 bytes left was `EndOfStreamException`; bytes after a dump were ignored; `MoonSharp_dump_b64::` in front of source text loaded under mode `t` | A short rest is text. A string or a file is one dump and nothing after it; a stream of the host can hold the next thing to read after a dump, which an older test documents. A text with that start is a dump for the mode, and "bad binary format" when it holds none |
| `Args` with an empty list passed, and the fusion of a function's start reads its last parameter | "ARGS: no parameter" |
| `Call; Ret 0` passed. A call that returns to a `Ret` hands its results to the caller's caller without looking at the count, so fused and unfused code differed | "RET: returns nothing after a call": the compiler writes a `Pop` between them |
| The names of `BeginFn` were checked for their type only | The k-th name is the local of slot k, which is how a debugger reads them |
| A jump to `Args` passed | Refused: `Args` runs once |
| In a Luau dump, `Copy` and `StoreLcl` reached the hidden function that walks a table in order. Called from elsewhere with a state of the script's choosing it casts what it finds | A sixth kind in the flow pass: what `IterPrepLuau` leaves in the place of the iterator is taken by `IterCall` and `Pop` only |
| The symbol on `Index` and `IndexSet` has no rule | None needed: nothing reads it at run time (it is written back by `Script.Dump` only), and the reader takes it from the table of symbols, in range |
| Whether a refused dump's instructions are taken back | Yes: `ByteCode.EndLoad(first, false)` removes them and `Script.UncountCode` gives their count back; `Checked_TheTableOfSymbolsCountsAsMemory` measures a `Script` before and after loads that fail |

**What the attacks could not see.** They counted results: an exception, a leak, a broken `Script`, a difference
of the stack depth. Time and memory were no result, and every changed dump was as short as its seed, so the two
faults that grow with the length of a dump were out of reach. The tool now fails a try that takes more than two
seconds or allocates more than four times the memory limit of its `Script`, and one change in 23 repeats an
instruction 16 to 16,384 times in place. [C]

**Cost.** Commit of this note's branch, 4 cores of a Xeon at 2.1 GHz, .NET 8,
`CheckedBytecode time 21 <the repository's 170 Lua files>` under the benchmark lock, 129 files that compile as
Lua 5.2, 340,634 bytes of source, medians of 21 rounds, with `research.patch` for the switch:

| | With source locations | Without |
|---|---:|---:|
| From source | 36.75 ms | 38.02 ms |
| Dump, no check (twice: A/A 2.6% and 1.2%) | 18.67 and 18.18 ms | 16.79 and 16.59 ms |
| Dump, checked | 20.33 ms | 18.69 ms |
| The check, of what the dump saves | **10.4%** | **9.4%** |
| The check, of the load without it | 10.3% | 12.0% |

Loading these dumps is 2.0 to 2.3 times faster than compiling, not three (the files are small and many); the
check takes a tenth of the gain against a budget of a fifth. The interpreter DLL grows from 685,056 to
697,856 bytes (12,800). [C]

**Proof.** [C] unless marked.

1. `CheckedBytecode run` over the repository's 170 Lua files in both versions: 297 compile, 295 dumps accepted and
   run, 2 are refused by `Dump` itself (a string with an unpaired surrogate, as before). The 194 dumps of the
   attack's seeds run unchanged. The conformance corpus from bytecode: 454 of 454. The binding matrix of host
   calls with every chunk and every `load` going through a dump: 6,136 results per version, equal to the run
   from source but for the reference numbers of tables and functions. The unit suite: 2,356 of 2,356 on .NET 8, 2,277 of 2,278 run (3 skipped) as Unity compiles it, 2,168 run and none failed on Mono.
2. Changed dumps, each loaded and run by a script inside a table of its own under an instruction limit and a
   64 MB limit, with canaries in the host's globals and the caller's locals: 

   | Changes | Dumps | Refused | Ran | Interrupted | Anything else |
   |---|---:|---:|---:|---:|---:|
   | 1 to 4 random bytes (seeds 2,000,001 to 3,000,000) | 1,000,000 | 812,250 | 185,023 | 2,727 | 0 |
   | 1 to 3 changes by a tool that knows the format (seeds 1 to 7,000,000) | 7,000,000 | 4,012,576 | 2,975,255 | 12,169 | 0 |

   "Ran" includes script errors. Both rows are from the final code, with the depth trace and the poisoned slots
   of point 3 on. Rules were added while earlier millions ran; the last change that found anything was the
   one refused by the `MkTuple` rule, at seed 5,955,060.
   Without the check, 20,000 of the same changes gave `IndexOutOfRangeException`, `NullReferenceException`,
   `InvalidCastException`, `InternalErrorException`, `NotImplementedException`, one stack overflow that ended the
   process and one changed local of the caller.
3. With `research.patch` the instruction loop compares the depth of the stack with the checked one before every
   instruction of a dump: 817,165,909 instructions in the two rows above and 304,110,130 in the repository's scripts
   run from dumps, none differ. With popped slots poisoned the unit suite passes
   (source never reads above the top), and so do the attacks above.
4. `CheckedBytecodeTests`: 12 tests, one or more hand-made dumps per rule, each asserting the message.
5. After the two readers' repairs and the join with the later work (fused instructions with a literal, integer
   `for` loops, waits across `<close>`, scripts compiled at a build): `CheckedBytecode run` accepts and runs 309
   of 311 dumps (the same two cannot be dumped), 304,050,780 instructions compared and none differ; the 194
   seeds run; the corpus from bytecode is 454 of 454. One more million of each kind, with new seeds and both
   detectors, where a try that takes over two seconds or allocates over 256 MB is a failure too:

   | Changes | Dumps | Refused | Ran | Interrupted | Anything else |
   |---|---:|---:|---:|---:|---:|
   | 1 to 4 random bytes (seeds 6,000,001 to 7,000,000) | 1,000,000 | 816,883 | 180,646 | 2,471 | 0 |
   | By the tool that knows the format, with long dumps (seeds 12,000,001 to 13,000,000) | 1,000,000 | 605,857 | 390,961 | 3,182 | 0 |

   197,847,698 instructions compared, none differ. The dumps of a build (compiled without the library, with the
   game's Lua version, Luau options, Lua error lines and with or without locations) and a dump that waits for C#
   between `<close>` variables have a test each (`Checked_TheDumpsOfABuildLoadAndRun`,
   `AwaitClose_ADumpOfTheScriptDoesWhatItsSourceDoes`). The eight million of point 2 were not run again.

**The sentence.** "A checked dump can do no more than the source it could have come from" holds for what a
script can reach and break: values, the stacks, the sandbox table, the limits and the kinds of error. It is
tested by the attacks, not proved; one hole (the `MkTuple` rule) showed only in the sixth million of format-aware
changes and only after 60 other dumps had run in the same `Script`, so the next one may need more than eight. What keeps it from being
true as written:

- **Names and line numbers** are what the dump says. An error message, a traceback and the debugger show them.
- **Orders of instructions that no source compiles to** but that keep every rule: a jump into a loop body, a
  read of a local before its declaration (nil), code after a `Ret`. They run as the instructions say and reach
  nothing a source could not; "the source it could have come from" does not exist for them.
- **A number left in a popped slot** could in principle be read where a later rule is missing; an object could
  not (popped slots keep no object). [U]
- **The register engine** has its own instructions and no rules here; its code is not dumped today.
- `BinaryChunks` stays `Allowed` by default and the hosts keep refusing dumps as text: both are the owner's to
  change (ROADMAP, "Needs the owner").
