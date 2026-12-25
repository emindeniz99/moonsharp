# Stack stress

Finds code that holds the array of the value stack, or a reference into it, while the stack grows. The stack is an array that is
replaced by a larger one when it is full. Code that then reads the old array sees old values, and what it writes there is lost. In earnest that
happens a few times in the life of a script, at a slot that nobody can predict.

`stress.py` changes a copy of the interpreter, so that it happens at every push that adds a slot. The old array is filled with values
that nothing else has: a read gives an error or another result. Before each instruction the last arrays are looked at: a write is reported
with the instructions around it (`STACK STRESS: a write into an old array ...`).

```sh
git worktree add --detach /tmp/stress && python3 src/DevTools/Research/StackStress/stress.py /tmp/stress
cd /tmp/stress && dotnet build -c Release src/TestRunners/DotNetCoreTestRunner
cd src/TestRunners/DotNetCoreTestRunner/bin/Release/net10.0
REGISTER_VM=1 dotnet DotNetCoreTestRunner.dll /unit     # and 0; the tests that count bytes fail, because every push allocates, and those with a memory limit do not end
```

`tools/check-devtools.py` checks that the changes still fit the interpreter and compile. Put the tests that set a `MemoryLimit` into `SKIPLIST`: each push measures
the whole heap there.

On 2026-12-25, on 121698ab with register code: 2,714 tests of 2,741 pass and nothing is reported, without the 177 tests that set a memory limit, have Memory in their name or
are an `AllocationBudget`; 20 minutes. Of the 27 that fail, 25 count bytes or look for objects in free slots. `RegisterVm_AnIntegerAndAFloatNeedNoStackCode` puts marks into free slots.
`Dap_LocalsOutOfScopeAreNotShown` stops at `x = x` at the end of a block, which has no code, so `x` counts as out of use there and the debugger shows nil. A measurement of the memory at that place
would do the same in earnest.

Random programs: build `../Lua52/msrun` and `../Lua55/programs/run` there and compare their output with that of a normal build.

It found one lost write, on 2026-12-24, in the register engine: after `global x = v` of Lua 5.5 the loop went on with the old array
(`RegisterVm_TheStackCanGrowInEveryInstruction`).

In bursts, before each instruction of register code, it also does what a checkpoint, a yield or a measurement of the memory may do there: the slots above
the count of the stack get those values, and the locals that are not in use are dropped. It found the last two of the three faults in
["Between two instructions"](../../../../docs/research/2026-12-24-register-vm-2.md#between-two-instructions) within a minute, and shows the first. It also looks for objects above
the place where the registers end, which nobody would clear (`STACK STRESS: nobody clears slot ...`); `BinaryDump_AScriptStaysUsableAfterADamagedChunk` reports some, because damaged code runs there.
Every charge of memory measures, as it can under a memory limit, and every call replaces the call stack.
Two moves are no push. The stack gives back what a message handler grew into (`ValueStack.Limit`): here it moves each time. And it goes back to its old array
when an interrupt handler has called Lua in the middle of an instruction (`MoveBack`): here it goes there and back at every count of library or string work, for short strings too.
A `...` moves the stack at any length; in earnest it does so only when it is longer than the frame has room for. An array of more than 4,096 slots does not move, which would take hours in a deep recursion;
the next push below 2,048 makes it small again, so that what comes after a stack overflow is looked at too. `../RegisterVm/open.py` has a getter in C# that calls Lua. A review had planted faults
that the tool did not see: `...` with few values, and a field read after such a getter. It reports both within 60 programs now.
