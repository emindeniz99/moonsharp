# The garbage of text, beside the text

Date: 2026-12-25. Branch: `perf/text-garbage`, on batch/2026-12-25-e 8dc33a5a, which is "before" here. Harness:
[VmLoops](../../src/DevTools/Research/VmLoops/README.md) with `library.lua` and `strings.lua`: `GC.GetAllocatedBytesForCurrentThread` in NativeAOT code of
.NET 8, x64. The types are from the allocation events of .NET 10, one object in about 100 KB. Marks: [C] measured here, [U] an estimate.
**Not measured: IL2CPP code and Mono, whose objects have other sizes.**

## Answer

A call of a text function allocates its result and nothing else now, and a loop over `gmatch` 88 bytes less. Four of the eight programs make 10 to 23% less garbage as Lua
5.5; `text_bytes` 66% less as Lua 5.2. What is left is what the script asks for: strings, tables, and the function that `gmatch` returns [C].

## Bytes for one call

| Call | Before | After | What it was, beside the result |
|---|---:|---:|---|
| `table.concat(t, ",")`, 3 values | 136 | 32 | a `StringBuilder` and its characters |
| `s:rep(3)` | 128 | 40 | the same |
| `string.char(72, 105)` | 112 | 32 | the same |
| `string.char(65)`, Lua 5.2 | 104 | 0 | the same |
| `table.insert`, then `table.remove` | 77 | 0 | a `DynValue` for the table and one for the result |
| `string.format`, `s:upper()`, `s:gsub()` | 32 to 48 | the same | the result |
| `tostring("a")` | 40 | the same | a `DynValue` |
| `rawequal(i, 5)` | 37 | the same | a `DynValue` |
| `math.fmod`, `floor`, `sin`, `tostring(i)`, `string.char(65)` | 0 to 31 | the same | the text of the number |

## Bytes for one program

| Program | Before | After | Ratio | What is left |
|---|---:|---:|---:|---|
| `game_parse` | 768 | 680 | 0.89 | strings, a table with its entries, the iterator |
| `text_csv` | 8,430 | 7,584 | 0.90 | the rows (3,900), the cells (2,700), nine iterators |
| `text_dialogue` | 3,843 | 3,755 | 0.98 | strings and nodes |
| `text_hud` | 176 | 176 | 1.00 | the four texts |
| `text_concat` | 2,317 | 1,773 | 0.77 | strings and a list |
| `text_json` | 2,088 | 2,088 | 1.00 | objects and strings |
| `text_find_sub` | 6,543 | 6,024 | 0.92 | strings |
| `text_bytes` | 1,013, Lua 5.2 2,677 | 908 | 0.90, 0.34 | a list |

## What was done

- **The builder** of `concat`, `rep` and `char` belongs to the script (`LongText.Rent`), up to 2,048 characters. It is taken while it is in use, so the interrupt handler
  can call `concat` in the middle of a `concat`; an error loses it, and the next call makes another.
- **`gmatch`** made a function, a delegate, a state and a `DynValue`: 232 bytes. A loop in register code goes from the function to the state, so the delegate is made
  when somebody asks for it: `pcall(f)`, a coroutine, a host that reads `ClrCallback`.
- **`table.remove`** reads its table and gives its result as `concat` does.

## Times

The eight programs take 0.975 of the time as NativeAOT code, the base again 1.000: `text_concat` 0.89, `game_parse` 0.95 to 0.98, `text_csv` 0.96, the
others 0.98 to 1.01. **`text_dialogue` is 1.5 to 3% slower** in three runs, with 0.3% fewer instructions; 1% slower on .NET 10 and 2% faster on Mono [C]. Not explained;
perhaps where the code lies in memory [U]. `table.remove` takes 0.74 of the instructions, `concat` and `rep` 0.96, no call more than before [C].

## What is left

- **The iterator of `gmatch`**: the function and its state, 144 bytes. One object for both needs a second kind of `CallbackFunction`, and each question whether a value is one would cost
  more on IL2CPP [U].
- **`tostring` of a string and `rawequal`**: one `DynValue`. No program here calls them in a loop.
