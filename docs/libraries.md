# Lua libraries from LuaRocks

Does a library that a game already uses run here? 30 pure-Lua libraries were tried on 2026-12-24 and 2026-12-25, each as its source rock from
luarocks.org (two as the source archive that their rockspec names): about ten lines that use its main functions, and its own tests where the rock brings tests that run without C modules.
Both ran on this interpreter and on real Lua, as a Lua 5.5 script against Lua 5.5.1 and as a Lua 5.2 script against Lua 5.2.4, and
the output was compared line by line (the order of `pairs` set aside, which changes between two runs of Lua itself).

**With all modules, every use prints what Lua prints, in both versions.** Where a library does not load, it does not load in that
Lua either. Of the 22 test suites, 14 print the same; each line that differs in the other eight is one of the
[documented differences](lua-differences.md), named in the last column. Five differences that the libraries showed were repaired on
the way: the text of syntax errors (etlua), the level of `error` through a tail call (lunajson), the module's name in the error of `require`
(vstruct), `tostring` of a table (luassert) and `os.setlocale` (dkjson).

| Library | Rock | Licence | Use, 5.5 and 5.2 | Own tests | Soft sandbox | What to know |
|---|---|---|---|---|---|---|
| middleclass | 3.0-1 | MIT | same | same, 135 lines | runs | |
| classic | 0.1.0-1 | MIT | same | none | runs | |
| 30log | 0.8.0-1 | MIT | same | not run (telescope) | runs | |
| inspect | 3.1.1-0 | MIT | same | same, 47 lines | runs | |
| serpent | 0.21-1 | MIT | same | stop in Lua too | needs `debug`, `io` | Its test calls `loadstring`, which Lua 5.5 and a plain Lua 5.2.4 lack. A list with holes is written by another border of `#t`, and `io.stdin` has no name |
| dkjson | 2.11-1 | MIT/X11 | same | same, 9 lines | runs | Uses lpeg when it is there; without it, as here, its own parser |
| lua-messagepack | 0.5.4-1 | MIT/X11 | same | not run (Test.More) | runs | |
| penlight | 1.15.0-1 | MIT/X11 | same | not run | needs `package.config` | `pl.path`, `pl.dir` and what uses them need LuaFileSystem, a C module, in Lua too; `pl.List`, `pl.tablex`, `pl.stringx`, `pl.pretty`, `pl.class`, `pl.seq`, `pl.OrderedMap` were used |
| luaunit | 3.4-1 | BSD | same | 5.5: same, 204 of 206 pass there and here; 5.2: 7 of 206 differ | needs `os.getenv` | The seven ask `_VERSION` whether `-0` and `1.0` are as in Lua 5.2; with `_VERSION = "Lua 5.2"` set first all 206 pass. From its source archive: 3.4 has no source rock |
| tableshape | 2.8.0-1 | MIT | same | not run (MoonScript) | runs | |
| date | 2.2.1-2 | MIT | same | same, 47 lines | runs | |
| etlua | 1.3.0-1 | MIT | same | not run (MoonScript) | needs `load` | Compiles templates with `load` |
| lustache | 1.3-1 | MIT | same | same, 77 lines | runs | |
| ftcsv | 1.5.0-1 | MIT | same | same, 405 lines | needs `load` | Reads files with `io` |
| i18n | 0.9-2 | MIT | same | same, 14 lines | runs | |
| basexx | 0.4.1-1 | MIT | same | 1 test differs | runs, hard too | The test encodes text outside ASCII: a string holds characters here, bytes in Lua |
| binser | 0.0-8 | MIT | same | 1 test differs | 5.5: needs `load` | A template with a nil value counts on Lua's border of `#t` |
| lunajson | 1.2.4-1 | MIT/X11 | same | not run | needs `io` | |
| say | 1.4.1-3 | MIT | same | same, 9 lines | runs | |
| luassert | 1.9.0-1 | MIT | same | 5.5: same, 210 lines; 5.2: 1 test differs | needs `io` | The test asks `_VERSION < "Lua 5.3"`, and `_VERSION` of a Lua 5.2 script is `MoonSharp ...` |
| ansicolors | 1.0.2-3 | MIT | same | same, 14 lines | runs | |
| argparse | 0.7.2-1 | MIT | same | 18 of 192 tests differ | runs | Those tests start a script with `io.popen`, which is not there |
| sha1 | 0.5-1 | MIT | same | same, 5 lines | runs | |
| lua-lru | 1.0-1 | MIT | same | same, 16 lines | runs | Two tests tagged `#slow` copy 100 GB of strings and were left out |
| bint | 0.7.1-1 | MIT | 5.5: same | 5.5: same | runs | Needs the integers of Lua 5.3: does not load in Lua 5.2.4 or in a Lua 5.2 script |
| xml2lua | 1.7-0 | MIT | same | same, 68 lines | runs | |
| vstruct | 2.1.1-1 | MIT | 5.2: same | 5.2: 1 test differs | 5.2: needs `package.preload` | Assigns to a loop variable, which Lua 5.5 refuses: does not load there or in a Lua 5.5 script. The test expects an error from `string.char(256)` |
| base64 | 1.5-3 | MIT or public domain | same | stop at the first text outside ASCII | 5.5: needs `load`; 5.2: runs, hard too | As basexx: characters, not bytes. For bytes use `string.char` escapes, not letters in the source |
| mediator_lua | 1.1.2-0 | MIT | same | same, 27 lines | runs | busted needs it. From its source archive |
| busted | 2.2.0-1 | MIT | same | - | needs `io` (Penlight) | Its core, see below |

**Test frameworks.** luaunit runs as it is: a suite with a passing, a failing, a skipped and an erroring test prints the same in its
text, TAP and JUnit output, with the lines of the test in the stack that it shows. busted's command line needs C modules (luasystem,
LuaFileSystem, lua-term), so its use here is its core as its runner drives it (`busted.core`, the blocks, `busted.execute`) with
luassert, spies, stubs, mocks, `insulate`, `finally`, `pending`, and three of its output handlers (TAP, plain terminal, JSON): the same
output as in Lua, with a table that stands in for luasystem's clock and for LuaFileSystem. Both need `debug.getinfo` and
`debug.traceback`, neither needs `debug.getlocal` or hooks. One thing was missing and is repaired: the `source` of a file had no `@`
in front, so busted took its own frames for the test's and gave line 149 of its `core.lua` for every failure
([MIGRATING](MIGRATING.md#debuggetinfo-gives-the-source-of-a-file-with-its-)). What stays different is in the
[differences](lua-differences.md): `_VERSION` in a Lua 5.2 script, and the words of `debug.traceback` in a Lua 5.5 script.

**Sandboxes.** `CoreModules.Preset_SoftSandbox` has no `require`, `load`, `io` and `debug`. The run gives the script a `require` written
in C# that reads the library's files and keeps `package.loaded`, as a game would that ships a library with its scripts; "runs" means
the use then prints the same. `Preset_HardSandbox` has no `setmetatable` and no `pcall` either, and only basexx needs neither (base64
in a Lua 5.2 script too): add `CoreModules.Metatables` and `CoreModules.ErrorHandling` for a library.

**Not in the list.** lume, moses, luafun and tween have no source rock on luarocks.org (their rockspecs fetch from other hosts, which
this run does not do); lua-parser needs lpeglabel, compat53 and md5 1.2 have C parts. busted's runner needs C modules, so the specs of the libraries ran
with a stand-in of about 60 lines (`describe`, `it`, the hooks, luassert): a suite that passes here and in Lua says so for those calls.

**Again:** `python3 src/DevTools/Libraries/run.py` downloads the rocks and the two Lua versions into `~/.cache/moonsharp-libraries`
(each checked against its SHA-256 in `libraries.txt` and in the script), builds Lua with `cc`, runs everything and fails when a result
is not the one in `expected.txt`. It needs `cc`, `python3` and the .NET SDK, about ten minutes, and no code of a library is in this
repository.
