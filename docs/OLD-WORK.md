# Old work

This branch, `archive/old-work`, is `next` of 2026-12-25 with 37 finished branches merged by `git merge -s ours`: their commits are in the history, and no file
of the library changed. (`fix/chunk-code-limit` has no merge of its own, because `feat/registers-every-function` holds it.) So their names could go from the branch list, and nothing is lost. The commits are found by their number, as the research notes cite them:

```sh
git fetch origin archive/old-work
git log --merges --grep 'keep .* in the history' origin/archive/old-work   # each branch, with what became of it
git switch -c again 3384f790                                               # one of them, as it was
```

**Do not merge this branch into `next` or `master`.** Git would then take the changes of all these branches for merged, and a later merge of one would bring
nothing. To take something from here, use `git cherry-pick -x COMMIT` on a branch from `next`.

What is still worth taking is in [ROADMAP.md](ROADMAP.md) of `docs/lua-shapes`, under "Not merged, and kept".

| Branch | Last commit | What it was | What became of it |
|---|---|---|---|
| `spike/register-vm` | `1cfec819` | The first prototype of an engine with registers, October 2026: loops, arithmetic and calls | Its numbers are in docs/research/register-vm-spike.md. The engine in `next` was written anew |
| `spike/register-vm-unity` | `7916c098` | The same prototype with tests that Unity compiles | As `spike/register-vm` |
| `spike/register-vm-2` | `49a0ec4c` | The second prototype: all of Lua as register code, and two patches for the stack engine (`struct-code.patch`, `struct-instructions.patch`) | Measured in docs/research/2026-12-24-register-vm-2.md; the engine in `next` grew out of it. The two patches are only here |
| `spike/table-order` | `97def547` | An array part and a hash of structs for tables, with three orders of `pairs` to compare | Insertion order was chosen and built anew (docs/research/table-order.md). `src/DevTools/Research/TableOrder` measures this branch |
| `spike/userdata-identity-cache` | `9779c759` | The same userdata for the same C# object | Decided against on 2026-12-22, with numbers (docs/research/2026-12-22-userdata-identity-cache.md). Its repair of `debug.setuservalue` is in `next` |
| `fix/mono-fuzzy` | `758efe09` | Tests that left changed descriptors behind for the tests after them on Mono | `next` repaired the same another way: the test sets the default policy |
| `batch/2026-12-24-x` | `ad4db2d7` | A batch: the register engine, still off, with the rest of batch 23 | All of it is in `next` |
| `ci/arm64-dispatch` | `8c32bfed` | The ARM64 workflow alone, for `master`, because GitHub starts a workflow by hand only from there | In `next` and `master`, in a newer form |
| `ci/shorter-run` | `0fe3f8af` | A merge of `next` into the shorter CI run | No change of its own; the workflows are in `next` |
| `test/charge-faults` | `ad0004c4` | A merge of `next` into the planted faults for the memory limit | No change of its own; the faults are in `next` |
| `fix/pattern-limits` | `001cf834` | A merge of batch 2026-12-25-d into the limits for patterns | No change of its own; the limits are in `next` |
| `feat/base-interface-members` | `879d2fca` | Members of the interfaces that an interface extends, inherited private setters, enums in Hardwire | In `next` as f766a44a, 36ac84e1 and a18ceb57 |
| `feat/register-vm-default` | `52b3635f` | The register engine by default, and `REGISTER_VM` for the test runners | In `next` as bf63ab97 and 38b474cb |
| `feat/registers-every-function` | `4a2c8171` | Register code for every shape of a function | `refactor/one-engine` does it another way. Left: functions of more than 32,767 instructions (3384f790), and one value before a named field in Lua 5.5 (076a9810). Both are in the ROADMAP |
| `fix/chunk-code-limit` | `d4a9d8b4` | Planted faults, made to fit the code again | In `next` as 8dd4f842, for newer code |
| `fix/register-top` | `6eb948d7` | A test with two cases that NativeAOT counted as one | In `next`, word for word |
| `fix/utf8-charpattern-il2cpp` | `a48bdee8` | `utf8.charpattern` without its surrogates in IL2CPP players | `next` repaired the same with a `char[]`, and `Il2cppInstructions` looks for such strings |
| `test/libraries-register` | `c93568df` | 28 libraries and the official tests with both engines, and `debug.getinfo` past a tail call | In `next` in another form: the traceback keeps the line and marks it `(tail call)` (docs/MIGRATING.md) |
| `tmp/checked-register-code-on-c` | `5953b940` | A trial merge, with the check of a join of several `..` in a dump | The check is in `next` as 15bd464b |
| `research/debugger-registers` | `c27421b6` | The proof that a breakpoint can be a trap in register code | Built anew for good, and in `next` (docs/research/2026-12-24-debugger-registers.md) |
| `perf/loop-start-a` | `dc88aeff` | A loop with step 1 starts inside the register loop | In `next` |
| `perf/loop-start-c` | `23b7125a` | The same, and mixed integers and floats inside the loop on IL2CPP | The first half is in `next`; the second was a candidate that was not taken |
| `perf/list-access-a` | `28e6eeb7` | Integer keys without a way over a float, and a short way to append | In `next`, as part of candidate C (cf5d575d) |
| `perf/list-access-b` | `51f833e1` | A, and the read of an array inside the loop | In `next`, as part of candidate C (cf5d575d) |
| `perf/list-access-d` | `6b21238a` | A list that starts and grows in the short way | Measured and left out: appended numbers took 1.08 of the time. `perf/list-access-f` is in `next` instead |
| `perf/list-numbers` | `33be1479` | The read of a list of numbers inside the loop | Measured and left out: 0.998 of the time |
| `perf/list-access` | `38369e93` | The research note on lists, and repairs of the stack stress | Taken over on `docs/list-access` |
| `perf/number-text` | `96f6320e` | One command that proves the texts of numbers | Taken over on `test/number-text-check` |
| `perf/register-calls` | `283195fc` | A shorter way for the usual call of a Lua function | Measured and not built: 2.6% over nine games (ROADMAP) |
| `perf/register-paths` | `6c2e5c09` | `self.pos.x` as one instruction | Measured and not built: less than 3% on x64; to be read again on a phone (ROADMAP) |
| `perf/caught-errors` | `e50b6288` | Numbers of caught errors on top of the kept names | Taken over on `docs/lua-shapes` |
| `research/lua-shapes` | `10eb514e` | Why the JavaScript core is faster than our Lua, and seven proposals | Taken over on `docs/lua-shapes` |
| `research/typescript-to-lua` | `ca1eee3e` | A trial of TypeScript by way of TypeScriptToLua | Not taken. The note and the harness are only here (ROADMAP) |
| `feat/typescript-definitions` | `b92084f7` | Declarations for TypeScriptToLua from the LuaCATS generator, with a page for users | Not taken: a day of work, because the generator has changed (ROADMAP). Its two repairs of the generator are in `next` |
| `test/await-engines` | `06c5e46c` | Both engines compared where a script waits for C# | In `next` |
| `test/await-harness` | `e4d267e4` | The harness that compares waits with plain calls | In `next` as 7bf573bf |
| `test/javascript-speed-clean` | `23ba4b0c` | The nine games against JavaScript engines without a JIT | In `next` as a6903a52 |
## Names that held nothing of their own

Every commit of these is in the history of `next` itself:

- `chore/devtools-benchmarks`, `d212945d`
- `docs/fork-baseline`, `e007dd5e`
- `docs/roadmap`, `88b0c90a`
- `feat/conformance-corpus`, `761d3db5`
- `feat/dump-source-locations`, `76656aaa`
- `feat/exact-int64`, `72969efb`
- `feat/hosting-contract`, `246b341d`
- `feat/jvm-in-process`, `e5c30cfc`
- `feat/luacats-generator`, `4431575f`
- `fix/culture-invariant`, `55a4619c`
- `fix/platform-robustness`, `d86ddc04`
- `fix/vm-stack-recovery`, `e0cd40f2`
- `perf/interop-group-a`, `6c1135e9`
- `perf/table-group-a`, `63c42b99`
