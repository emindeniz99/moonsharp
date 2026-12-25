# What the machine instructions of a field read are for

Date: 2026-12-25. `t.x` that reads a number into a register that held a number, and `t.x = n`, as IL2CPP code for ARM64 (Unity 6000.0, clang 18,
register engine, read from the instructions that ran in `game_entities`). Base: `batch/2026-12-25-c` (5f6ab241).

## Line by line

"Needs" is what any safe engine with these tables has to do, "adds" what comes from C#, il2cpp or clang.

| Group | Read | Write | Who |
|---|---:|---:|---|
| Fetch the next instruction, count it, jump | 26 | 26 | needs about 16; adds loads from the native stack and bounds checks |
| Place of the register of the table | 9 | 10 | needs 2; adds a bounds check and a multiplication by 24 |
| Place of the other register | 7 | 12 | the same; a write also asks whether it is a constant |
| Is it a table; is the value nil | 3 | 5 | needs |
| Fetch the cache of this instruction | 13 | 12 | needs 1 or 2; adds two null checks, a bounds check, a test whether it exists |
| Cast of `object` to `Table` | 8 | 8 | adds; C# without `Unsafe` cannot leave it out |
| Pass arguments, look at the answer | 5 | 7 | adds, because the lookup is a method |
| Save and restore registers in called methods | 12 | 15 | **adds: only for calls that this path does not make** |
| Is the entry there, is it live, is it this key | 14 | 13 | needs about 8 |
| Read-only, floats only, owner of the value | 0 | 12 | needs 2; **adds: the owner of a number is asked in a method** |
| Place of the entry again | 2 | 2 | adds |
| Compare the reference, copy the value | 15 | 21 | needs 6; the comparison saves a write barrier |
| **All** | **114** | **143** | |

The numbers of the last four rows are read off the listing and can be off by one or two between them. The sums are counted.

## The two changes

1. **A read makes its calls last** (`Table.ReadEntry`), so clang saves no registers for them.
2. **A number over a number asks for no owner** and calls nothing (`Table.TrySetEntry`).

| Hit path, machine instructions | Before | After |
|---|---:|---:|
| read, a number | 114 | 108 |
| read, another reference | 144 | 142 |
| write, a number | 143 | 119 |

| Time, IL2CPP x64, 160 pairs over four link orders, median | |
|---|---:|
| `field_set` | 0.79 |
| `global_rw` | 0.81 |
| `field_add` | 0.86 |
| `field_get` | 0.92 |
| nine games | **1.00** (instructions on ARM64: 0.996, `game_entities` 0.979) |
| the old build against itself | 1.00 |

On .NET 10 `field_set` takes 0.70 and the games 0.99, on Mono 0.84 and 1.01.

**The games gain nothing that can be measured.** Fields are 11% of their machine instructions, and this takes about a twentieth of that.

## Tried, not kept

- The array of caches in a local variable of the loop: one instruction less, no time.
- Sending every key that is another object to the full lookup: `game_parse` ran 2% more instructions. Its tables have keys that it cut out of a text,
  so each table has key objects of its own, as tables from JSON have. The text is compared first now, in a method of its own.

## What is left

Of the 108 about 54 are needed. The cast (8), the fetch of the cache (13) and the places of registers (16) come from the rules for safe C#
and from arrays of 24-byte values. They will not go without another layout of the instruction or of the value.
