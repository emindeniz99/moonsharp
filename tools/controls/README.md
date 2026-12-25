# Standing controls: planted faults

A test suite that passes says nothing about the faults it would miss. The patches
in [`faults/`](faults) break the engine on purpose, one place each, and `check.py`
fails when the test that guards the place does not notice. They are for the moments
when a guard can get lost in silence: a test that is rewritten, a check that moves
to another method, a new fast path that skips it.

The survey they come from, with every fault that was planted and what it found, is
[docs/research/2026-12-24-planted-faults.md](../../docs/research/2026-12-24-planted-faults.md).

## Running

It needs Python 3.8, git and the .NET SDK of [mise.toml](../../mise.toml):

```sh
mise exec -- python3 tools/controls/check.py              # every fault
mise exec -- python3 tools/controls/check.py dump limit   # those with a word in their file name
```

The script copies the working tree to a temporary folder, with your uncommitted
changes, builds it there and never touches the repository. The named tests have to
pass in the copy first. Then it plants the faults, up to three at once and each in a copy
of its own (`--jobs`), builds the project a fault is in and runs the tests that the
patch names. It goes through all of them, lists at the end what went wrong, and exits
with 1 when

- a test does not notice its fault (`NOT NOTICED`),
- a patch no longer applies (`STALE`) or does not compile,
- the lines of a patch are in more than one place (`AMBIGUOUS`): git would take the nearest, so give it more with
  `git diff -U10`,
- a named test does not exist, or fails without a fault.

A test that hangs or ends the process has noticed the fault too: some of these
faults are endless loops and native stack overflows.

## Adding a fault

1. Break one line in your working tree, in a way that a programmer could: a check
   that is gone, a boundary off by one, a case that is forgotten.
2. Find or write the test that has to fail, and see it fail.
3. Save the difference with a few lines before it, then undo the change:

   ```sh
   { echo "Fault: pcall catches the interruption, so a script never ends"
     echo "Test: unit InterruptTests.Interrupt_IsNotCaughtByScriptErrorHandlers"
     echo; git diff; } > tools/controls/faults/limit-pcall.patch
   git restore src
   ```

   `Fault:` says what is broken and what that lets happen. Each `Test:` line names
   one test that has to fail, either `unit Fixture.Name` of the unit suite or
   `corpus file.suite.json` of `src/Hosting/fixtures`. Environment variables for the
   run can follow the name:

   | Variable | For a fault in |
   |---|---|
   | `REGISTER_VM=1` | register code, the default engine: the `register-*.patch` |
   | `REGISTER_VM=0` | code that only the stack engine runs. Such a fault is not noticed otherwise |
   | `MOONSHARP_TEST_LUA=5.2` | code that both Lua versions run: a second `Test:` line, unless the test itself runs both |
4. Run `check.py` with the name of the file.

Keep the set small, at one or two faults per guard that matters. When a patch goes
stale because the code moved, plant the same fault in the new place. Remove one only
when the guard itself is gone.
