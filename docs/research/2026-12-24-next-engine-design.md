# The next engine: values, dispatch, code ahead of time

An AI agent researched and wrote this note on 2026-12-24. It is a design study on paper. It builds on
[2026-12-24-register-vm-2.md](2026-12-24-register-vm-2.md) (on `feat/register-vm-lua55`), [2026-12-24-vm-designs.md](2026-12-24-vm-designs.md),
[2026-12-24-collection-length.md](2026-12-24-collection-length.md) and the notes they name, and repeats none of their tables.

Marks: [C] read in the code or in machine code that I compiled here, [S] taken from another note, [U] a guess or a sum of guesses.
I timed nothing. Every number of mine is a count of ARM64 or x64 instructions on the fast path of one operation.
No phone ran anything, and no other agent's literature is used.

## The answer

1. The interpreter is not at its limit. One `a = b + c` costs about 60 ARM64 instructions as IL2CPP code, 21 of them before the
   case starts. One `t.x` costs about 105, 15 of them a call that il2cpp cannot inline [C]. C Lua needs 15 to 35 [U].
2. Three small changes take the add to 53 and the field read to 83: inline four leaf methods for IL2CPP, count limits per
   block, give the switch 256 cases. That is the first step. It also settles what an "instruction" of a limit means, which has
   to be settled before the first release.
3. Values stay one struct with a managed reference. A 16-byte form saves 6 of 39 instructions of an add and every multiply by
   24 on ARM64 [C], and a third of table memory. It can wait: no user sees it.
4. Code translated to C# in the build is the only step left that gives a factor: about 0.4 of the instructions on field code and
   0.1 on arithmetic [U, computed]. It is a trap in three forms: translate everything, translate without a rule about yields,
   or start before the stack engine is gone. As an opt-in per function with a fallback by content hash it is step 4.
5. I refuse an own heap of Lua objects with handles and an own collector. It gives up the one heap that C# and Lua share, which
   is the reason to pick this engine over xlua-ng.

**A correction to the brief:** the value is 24 bytes on 64-bit targets, not 16: object at 0, number or integer at 8, type at 16
(`LuaValue.cs`, explicit layout) [C]. The 16-byte form exists only as `MOONSHARP_COMPACT_VALUES` for 32-bit targets.

## What the machine code says

Three sources. (a) The newest register build found on this machine as IL2CPP x64 (based on 13fb5233, Unity 6000.0, clang 18), disassembled. (b) The
generated C++ of an earlier register build (73 opcodes), compiled here for ARM64 with the flags of the fork's own ARM64 build:
5 seconds per file, so reading ARM64 code needs no device. (c) A model of one add in il2cpp's shape (array header, null check,
bounds check), compiled for ARM64, for layouts that do not exist yet. Commands at the end.

| Fact | Where | Mark |
|---|---|---|
| The loop is one function of 31,046 bytes with a 312-byte frame and 128 call sites | (a) | C |
| On x64 nothing of the loop's state stays in a register: program counter, base, code, stack array and `this` are loaded from the frame for each instruction. The head is 28 instructions | (a) | C |
| On ARM64 code, stack array, base, `this` and the debug context sit in registers. The head is 23 instructions, 21 since `pc` left memory | (b), register-vm-2 | C, S |
| Of those 21: countdown 5 (a load, a subtract and a store into a heap object), null and bounds check of the code array 4, range check of the switch 2, fetch and jump 10 | (b) | C |
| The body of `AddRR` is 39 to 40 instructions with 6 multiplies by 24, 3 bounds checks, 2 type tests | (b), (c) | C |
| `FieldCache.TryGet`, `Upvalue.Slot`, `Table.TryGetArrayValue` and `TrySetArrayValue` are real calls in the loop | (a) | C |
| il2cpp compiles each generated file alone: the lump files of Unity 6000.0's build driver hold only libil2cpp. A method of another file is inlined only when it carries `AggressiveInlining`, which makes il2cpp write a copy into each file | Unity's build cache on Linux, (a) | C |
| `TryGet` on ARM64: 44 instructions on its fast path, 12 of them saving and restoring 7 registers | (b) | C |
| A switch over a byte with all 256 values as cases has no range check; with 73 cases it has `cmp, b.hi` | (c) | C for C++, U for C# through il2cpp |

The same add in other forms, ARM64 instructions of the body alone (model c):

| Form | Instructions | Multiplies |
|---|---:|---:|
| Today: 24 bytes, type field | 39 | 6 |
| 24 bytes, operands known to be numbers, target known to hold no object | 23 | 3 |
| 16 bytes, null object means float | 30 | 0 |
| 16 bytes, null means nil, a float carries a marker object held in a register | 33 | 0 |
| Registers in a `double[]` | 19 | 0 |
| C# locals in generated code: two type tests and the add | 4 to 6 | 0 |

## 1. Values

Position: keep one struct that holds a managed reference. Shrink it to 16 bytes after the first release if step 4 or a phone
asks for it. Give tables typed parts. Take no own heap.

| Alternative | What it buys on ARM64 | What it costs | At the border to C# | Verdict |
|---|---|---|---|---|
| 16 bytes: object and 8 bytes; null is nil; float, integer, true and false are marker objects | Add body 39 to 33, no multiply (`lsl #4` in the address) [C]. Tables, stack and constants take a third less. In generated code ARM64 passes 16 bytes in two registers and 24 bytes through memory | 482 type tests change (count of vm-designs [S]). The loop holds two markers in registers. A float written over a table is a reference store, as a null is today | None: `DynValue` hides it | Later |
| The same with null as float | Add body 30 [C] | A new array reads as 0.0, not nil. A forgotten fill is a wrong number, not an error | None | No |
| Numbers and references in separate arrays | Number stores need no test and no barrier | Three arrays to index and to check. A number over a table leaves the table referenced, or needs the test we have. Every `ref LuaValue` in the code base stops working | None | No for registers |
| Tables with typed parts: a list of numbers as `double[]` | No marking for its length (126 to 6 ms for 100,000 lists [S]), 4,224 to 1,493 bytes [S], index by shift | A second form of the array part; one copy when another type arrives | None | Yes, step 3 |
| Number registers proven by the compiler, in a `double[]` | Add body 19 [C] | A second register file and moves between the two at each call, field and table access. `p.x = p.x + v * dt` gains nothing | None | No |
| The same proof on today's slots: instructions without type test and without type store | Add body 23 [C] | More cases in the loop; a guard where a parameter enters | None | Yes, step 5 |
| Own heap: Lua objects in large arrays, values are numbers and handles, own collector | No barrier, no marking by Boehm, exact limits, weak tables, `__gc`, state that can be saved, a loop that Burst could compile | See below | `Table` and `Closure` become handles that a host must release | Refused |

**The own heap.** A value without a reference forces an own tracing collector: something must decide when a handle is free.
With it come four costs that I do not accept:

- A cycle through both heaps is never freed. A C# object holds a Lua function, the function's table holds the C# object.
  Today Boehm frees it. Event handlers make this cycle in every game.
- A host that keeps a `Table` must release it, by `Dispose` or a finalizer. That is xLua's `LuaTable`, with its leaks.
- Strings and C# objects stay managed, so each lives in a list of references that the own collector must clear.
- It is a rewrite of `Table`, closures, coroutines and the library: months, with a collector of our own to make correct.

Burst is the strongest form of this idea. A loop without managed references can be compiled by Burst, without null and bounds
checks, also on iOS. It needs pointers, a Unity package and a second path for .NET, and every string and C# call leaves it.
A team that wants that trade has xlua-ng.

What the own heap would give can be had in parts. The memory limit's walk is a mark phase already [S, memory-limit]. Weak
tables can use it: an entry that the walk did not reach moves behind a `WeakReference` and goes when the managed collector
clears it [U, not built]. Saving state is a walk that writes: frames and registers are arrays, and Lua calls hold no C# stack [C].

**Barriers.** A number store pays none since `StoreObject` looks first [S]. What is left are stores of a reference that
differs. A call writes its closure into the frame and clears it: step 2 removes both. What an atomic `or` costs on a phone
core is unknown [U]. It decides how much of the 1.27 against 1.05 [S] is left to win there.

## 2. Dispatch and specialisation

Position: no new dispatch technique. Remove what each instruction pays for nothing, then specialise calls and arithmetic.

| Idea | Finding | Verdict |
|---|---|---|
| The switch as IL2CPP compiles it | One jump table with 16-bit offsets on ARM64, state in registers [C]. On x64 everything is in the frame [C], which hurts the editor and desktop players, not phones | Keep one switch |
| Limits counted per block | The countdown is 5 of 21 head instructions and a store that the next instruction waits for [C]. A count at each jump, loop, call and return, weighted with the length of the block, gives the same totals. A block of more than 255 gets a count of its own | Step 1 |
| 256 cases | Removes 2 instructions [C on the model] | Step 1, after one look at the generated C++ |
| Inlining for IL2CPP | `AggressiveInlining` under `#if ENABLE_IL2CPP` on the four leaf methods: 15 of 105 instructions of a field read [C]. .NET inlines them by itself and has a budget in this method [S], hence the `#if` | Step 1 |
| Quickening of calls | The call case runs about a dozen tests and fourteen stores, seven of them into a frame of 72 bytes with reference fields [C]. A site that saw a Lua closure with a fixed number of arguments rewrites itself to a case without the tests | Step 2 |
| A frame without references | The closure stands in the stack slot below the frame, as in C Lua. Handlers and C# functions move to a side list. The frame array is then not marked and a call has no barrier [U] | Step 2 |
| Builtins as instructions | `math.floor(x)` goes through the general call into `TryFastCall` [C]. An instruction that writes its target register saves the call's entry | Step 2 |
| Inlining of small local functions | Removes a whole call. Tracebacks lose a frame, so it is an option and a decision of section 4 | Step 2 |
| Known-number instructions | Add 53 to 37 after step 1 [C]. The compiler proves numbers from literals and loop counters, or tests a parameter once | Step 5 |
| Cases generated from a table | The 21 arithmetic cases differ in two tokens. A generated file keeps new variants from doubling hand-written code | With step 5 |
| Inline caches | Exist. The cache is an object per site behind an array of references: two loads and a null test [C]. A slot hint in an `int[]` beside the code saves 4 to 6 instructions [U] | Step 7 |
| Superinstructions | A fused pair saves one head of 14 after step 1. The nearest measurement: one opcode per operand combination cost the stack engine 38 KB for 0.97 on games [S] | No |
| Tables with shared field names | Would save about 4 instructions of a field read beside the slot hint we have | No, as collection-length says |
| `delegate*` threaded code | Needs `unsafe`. Each instruction becomes a call and a return, and the state lives in memory. C# has no tail call that il2cpp must keep | No |
| A second small loop for numeric code | About 0.5 on `nbody` and `mandelbrot`, nothing on a game [U] | No. It serves benchmarks |
| Checks off in the loop (`Il2CppSetOption`) | Null and bounds checks are 12 of 60 instructions of an add [C]. A checker of register code would make it sound, and a bug of ours would then corrupt memory | No. Measure once to know the price |

A correction to vm-designs: it holds that a switch is nearly as good as threaded code. The jump itself is. The 21 instructions
around it are a third of an add, and 7 of them can go in safe C#.

## 3. Code ahead of time

Position: build it as an opt-in per function with a rule that both engines enforce. Do it after the stack engine is deleted.
Run a one-day experiment now, because its result decides steps 5 and 6.

**Two forms.** (1) The interpreter unrolled per function, registers still on the Lua stack, as LuaAOT does. It keeps yields,
limits and the debugger's frames. It removes only the head and the operand decoding: an add 60 to about 28. For 40 to 150 bytes of
code per instruction that is a poor trade. (2) Locals as C# locals. The add falls to 4 to 6 instructions. A function of this
form cannot be suspended, because its state is on the C# stack. I choose (2) and make the limit a rule.

**The rule.** A function marked native (`---@native`, or an attribute in Luau syntax) promises that no yield, no forced yield
and no `await` passes through it. The interpreter enforces the same rule on a marked function, with a counter per coroutine
that the function raises at entry. So a script fails in the editor at the place where it would fail in the player, and translation
changes speed only.

**How the two mix.**

| Question | Answer |
|---|---|
| Which code runs | The generator stores a hash per function: its register code, constants and language version. `load` compares. A chunk that came by download with a changed function runs that function in the interpreter. Nothing is configured |
| Calls | Interpreter to native: one test in the call case, then a delegate. Native to native, callee known at build time: a direct C# call. Native to unknown: `n.Call`, which enters the loop again. A depth counter guards the C# stack |
| Upvalues | The same `Upvalue` class. A captured local is a closed `Upvalue` from its declaration. Other locals are C# locals |
| Coroutines | A native function may create and resume them. A yield through it is the error of the rule |
| Errors with lines | Errors travel as return values, as in the loop. Each failing site passes its line, known at build time |
| Stack traces | A shadow frame per native call: function number and the line of the last call, two stores at entry and one per call. `debug.traceback` and `getinfo` read it. Locals of a native frame are not visible |
| Limits | One countdown per loop round and per call. A stop raises an error at that point. `AutoYieldCounter` cannot suspend it, so a script with that option runs marked functions in the interpreter |
| Debugger | With a debugger attached nothing native is bound |
| `<close>` | The generator writes the calls on each way out, also on the error return |
| Hot update | By hash, see the first row. An unchanged function in a changed chunk stays native when its upvalues are the same |

**Three functions.** `n` is the runtime's context; `S0`... are field sites with their caches; `Num` is `DataType.Number`.

```csharp
// local function lerp(a, b, t) return a + (b - a) * t end
static bool lerp(Native n, in LuaValue a, in LuaValue b, in LuaValue t, out LuaValue r) {
    if (a.Type == Num && b.Type == Num && t.Type == Num) {            // one guard for the whole body
        r = LuaValue.FromNumber(a.Number + (b.Number - a.Number) * t.Number); return true; }
    return n.Interpret(F_lerp, a, b, t, out r);                       // strings, metamethods, errors: the same function as register code
}

// function Enemy:update(dt)  self.x = self.x + self.vx * dt;  if self.x > self.limit then self:turn() end  end
static bool Enemy_update(Native n, in LuaValue self, in LuaValue dt, out LuaValue r) {
    r = default; if (!n.Enter(F_update)) return false;                // shadow frame, depth
    LuaValue x, vx, s, lim, f;
    if (!n.GetField(self, S0, out x) || !n.GetField(self, S1, out vx)) return n.Fail(1);
    if (x.Type == Num && vx.Type == Num && dt.Type == Num) s = LuaValue.FromNumber(x.Number + vx.Number * dt.Number);
    else if (!n.MulAdd(vx, dt, x, out s)) return n.Fail(1);
    if (!n.SetField(self, S2, s)) return n.Fail(1);
    if (!n.GetField(self, S3, out x) || !n.GetField(self, S4, out lim)) return n.Fail(2);   // read again: __newindex may have run
    bool gt; if (x.Type == Num && lim.Type == Num) gt = x.Number > lim.Number; else if (!n.Less(lim, x, out gt)) return n.Fail(2);
    if (gt) { if (!n.GetMethod(self, S5, out f) || !n.Call(f, self) || !n.Tick()) return n.Fail(2); }
    return n.Leave();
}

// local function sum_alive(list)  local n = 0;  for i = 1, #list do local e = list[i]; if e.alive then n = n + e.hp end end;  return n  end
static bool sum_alive(Native n, in LuaValue list, out LuaValue r) {
    r = default; if (!n.Enter(F_sum)) return false;
    LuaValue acc = LuaValue.FromNumber(0), e, alive, hp;
    if (!n.Length(list, out long limit)) return n.Fail(2);            // #list once, as Lua does
    for (long i = 1; i <= limit; i++) {                               // the counter is proven: a C# long
        if (!n.Tick()) return n.Fail(2);                              // limits and the host's interrupt
        if (!n.GetIndex(list, i, out e) || !n.GetField(e, S0, out alive)) return n.Fail(3);
        if (!alive.IsTrue) continue;
        if (!n.GetField(e, S1, out hp)) return n.Fail(3);
        if (acc.Type == Num && hp.Type == Num) acc.Number += hp.Number; else if (!n.Add(acc, hp, out acc)) return n.Fail(3);
    }
    r = acc; return n.Leave();
}
```

Only what the compiler proves gets a C# type: loop counters, literals, the result of `#`. A guess about a local would need a
way back into the interpreter in the middle of a function, and after a side effect there is none. Parameters get one guard at
the entry, where falling back is still free.

**The gain** [U, from the counts above]. `Enemy:update` without the call: four field reads, a field write, two operations and a
comparison are about 705 instructions in the loop today. Native, with `GetField` as a call of 44 plus 8: about 290, so 0.4.
`sum_alive`: about 440 a round against 170. `lerp` called from native code: about 450 against 25. Field code would run near the
speed of C Lua, arithmetic and small calls above it. The library, allocation and C# calls gain nothing.

**The size** [U]. 40 bytes of ARM64 code per register instruction when field accesses are calls, up to 150 when their fast paths
are inline. The 2,871 instructions of `ops.lua` [S] would be 115 to 430 KB beside 34 KB of register code. So a game marks its
hot functions, by hand or from a profile, and does not translate all scripts.

**Why not now.** Three engines would have to agree while the stack code exists. The generated code needs `LuaValue` and the
runtime's helpers as public, hidden members of one version, like `GeneratedUserDataDescriptor`. The Unity side needs an editor
step that writes `.cs` files before the build. All of it belongs in a package of its own.

## 4. Decide before the first release

| Decision | Why it cannot wait | Position |
|---|---|---|
| The unit of `AutoYieldCounter`, the interrupt handler and host limits | Block counting, inlining, quickening and native functions each change the count. Hosts tune limits and write tests on it | Call it work units. Promise that each loop round and each call costs at least one, and that numbers change between versions |
| What a dump is | Each new instruction form would need a translator | A cache for one exact version, refused by every other. It holds plain instructions, never rewritten ones, and a checker reads it at load |
| Code addresses in the API: `InterpreterException.InstructionPtr`, `Closure.EntryPointByteCodeLocation`, `IDebugger.SetByteCode`, addresses in breakpoints [C, all public] | They fix one array of code per `Script`. Code per function, already the register form, makes them wrong | Replace them by chunk, function and line before the release |
| The `debug` library | Inlining and native frames remove frames and locals | Say now: tracebacks may leave out inlined functions; `getlocal`, `setlocal`, `sethook` and `upvaluejoin` are for debugging and may see less |
| `Table` and `Closure` as managed objects that a host holds without releasing | An own heap would break every host | Promise it. It closes that door, which I want closed |
| A public value struct | Hosts will ask for calls without `DynValue`. A published layout would fix 24 bytes | Keep `LuaValue` internal. The generic `Call<T...>` covers the need |
| `ScriptOptions.RegisterVm`, `TailCallOptimizationThreshold` | Options that name an engine detail stay for good | Mark the first as temporary in its documentation now |
| Weak tables and `__gc` | Scripts that rely on them leak without a word | Document that `__mode` and `__gc` do nothing. Adding them later breaks nobody |
| The order of `pairs` | Users of 2.0.0 rely on insertion order, and each table layout must then keep it | Promise the same order for the same program on every platform. Promise insertion order only if [table-order.md](table-order.md) already did |
| The name of the native mark | None: it is additive | Reserve `---@native` |

## 5. Ranking

| # | Step | Expected gain | Where the number comes from | Work | Risk | An experiment of a day that could prove it wrong |
|---|---|---|---|---|---|---|
| 1 | Less per instruction: four methods inlined for IL2CPP, limits per block, 256 cases | Field read 105 to 83, add 60 to 53; games about 0.9 | Counted in ARM64 code [C]; the mix of a game is my guess [U] | 3 to 5 days | Low. Limit numbers change once more | Put the attribute on the four methods and take the countdown out of the head. Build as IL2CPP x64, count the nine games with callgrind. Under 4% fewer instructions: stop |
| 2 | Calls: frame without references, quickened call and return, builtins as instructions, inlining as an option | Call-heavy games 0.85 to 0.9; barriers per call from 4 (stack engine [S]) to 0 or 1 | Read in the call case [C]; the gain is a guess [U] | 2 weeks | Medium: tracebacks, coroutines, `pcall` frames | Count `call_2_ret1` in ARM64 code. Write the quick case for a fixed number of arguments only. Under 10% on `function_call` and `fib`: stop |
| 3 | Tables with less to mark: number lists as `double[]`, buckets in the entries, positions as numbers | A collection 5.0 to 4.3 ms, a list of 100 numbers 4,224 to 1,493 bytes; no speed | Measured, with patches [S] | 1 week | Low | Done in collection-length |
| 4 | Native functions ahead of time, in a package of its own | 0.4 on field code, 0.1 on arithmetic, for marked functions of shipped chunks | Computed from counts [U] | 6 to 10 weeks | High: two engines, a build step, size | Write the C# above by hand for three functions of the game programs, link them into the IL2CPP harness, count instructions and bytes. Under 1.5 times on the field-heavy one: stop |
| 5 | Known-number instructions, cases generated from a table | Add 53 to 37; numeric loops 0.7, games 0.95 or less | Counted on the model [C]; the rest [U] | 1 to 2 weeks | Low to medium: method size, .NET's inlining budget | Add `AddNN`, `MulNN`, `LtNN` by hand for loop counters and literals. Count `float_math` and `nbody` |
| 6 | The 16-byte value | Add body 39 to 33 and no multiply; tables and stack a third smaller | Counted on the model [C] | 4 to 6 weeks | High: 482 type tests | A loop of five opcodes in both layouts as IL2CPP ARM64 code, counted. Then one run on a phone, because multiplies cost time, not instructions |
| 7 | Field sites as numbers beside the code | 4 to 6 instructions of a field access; one object less per site | Read in the code [C]; the count is an estimate [U] | Days | Low | Count `field_get` before and after |

Steps 1, 2, 5 and 7 together would bring an add to 37 and a field read near 78 [U]. That is 0.6 to 0.75 of today's instructions on
ARM64, and still 2 to 3 times what I guess for C Lua. Beyond that only step 4 moves the number.

## First, and refused

**First: step 1.** It is the cheapest, each script gains, and it forces the decision on limit units while that is still free.
Its experiment takes a morning and needs no phone.

**Refused: the own heap with handles and its own collector**, the idea that promises the most. Each of its gains is real. Its
price is the cycle that no collector frees, the handle a host must release, and months of work on a collector. A user who
accepts that price is served by xlua-ng today. This engine's place is the other one: one heap, nothing to release, safe C#.

## Where I am least sure

1. **Instructions are not time.** No count here was timed, and none ran on a phone. A multiply or a mispredicted jump costs
   more than a move. The order of steps 5 and 6 could turn.
2. **The cost of a write barrier on ARM64.** If the atomic `or` is dear on phone cores, step 2's frame without references is
   worth more than I say and should lead.
3. **The mix of a real game.** The 0.9 of step 1 assumes that a third of executed instructions are field, array or upvalue
   accesses and a fifth end a block.
4. **The ARM64 listing is of an earlier commit** (73 opcodes, `pc` still in memory, `Table` not sealed). I corrected for the
   three changes that register-vm-2 names. The newest build exists here as x64 only.
5. **The 256 cases** work on C++ of il2cpp's shape. Whether the C# compiler and il2cpp keep the switch in one piece is not checked.
6. **Step 4's size, build time and users.** The bytes per instruction are sums of guesses. A team may not accept the yield rule.
   Whether the hash fallback fits real update pipelines needs a user to say.
7. **The call path.** I read the case and did not count its instructions.

## Repeating it

```sh
# (b) ARM64 code of the loop: generated C++ of any register build, flags of the fork's ARM64 il2cpp build (UnityLocal, ARCH=arm64)
clang++ -std=c++17 -fno-rtti -S -O3 --target=aarch64-linux-gnu --sysroot=$CROSS_ROOT $IL2CPP_FLAGS -I$CPP $CPP/MoonSharp.Interpreter__5.cpp -o loop.s
#     then read Processor_RegisterLoop_m...: the block before "br x8" is the head; FieldCache_TryGet is in another file
# (a) calls left in the loop of an x64 build
objdump -d --no-show-raw-insn app | awk '/<Processor_RegisterLoop/,/^$/' | grep -o 'call .*<[A-Za-z_0-9]*>' | sort | uniq -c | sort -rn
```

Model (c), one function per layout, `-O3 --target=aarch64-linux-gnu -fno-exceptions`; count the lines between entry and `ret`
without the two that save and restore the frame:

```cpp
struct I { unsigned char Op; signed char N; short A, B, C; };
struct V24 { void* o; double n; int t; };  struct V16 { void* o; double n; };
template<class V> struct Arr { void* klass; void* monitor; void* bounds; unsigned long max_length; V items[1];
  V* at(unsigned long i) { if (i >= (unsigned)max_length) oob(); return items + i; } };
void add24(Arr<V24>* s, int bp, I* i) { if (!s) nullx();
  V24* l = s->at(bp + i->B); V24* r = s->at(bp + i->C); if (l->t != 3 || r->t != 3) { slow(i); return; }
  V24* d = s->at(bp + i->A); double x = l->n + r->n; if (d->o) d->o = nullptr; d->n = x; d->t = 3; }
// add16null: test l->o and r->o for null, no type store.  add16tag: compare them with a marker F, store F when it differs.
// add24known: no tests, store the number only.  addnum: the same on an array of double.
// switch: a loop over I with `switch (i->Op)` and 73 or 256 cases; look for `cmp` and `b.hi` before `br`.
```

Not done: a build of the engine, a timed run, a phone, .NET's or Mono's code for the same cases.
