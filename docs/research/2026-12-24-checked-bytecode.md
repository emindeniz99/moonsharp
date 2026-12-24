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
| Leave a sandbox: a symbol of type `DefaultEnv` is the globals of the script, whatever table `load` was given | `Processor_Scope.cs:38` [C] |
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

Not built yet.
