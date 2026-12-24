# Review: number formatting and the standard library

Branch `batch/2026-12-24`. Reference: Lua 5.2.4 (`lua5.2`). Fork: the CLI build on .NET 8.0, x64 Linux; where
noted also the same build on the .NET 10 runtime (`DOTNET_ROLL_FORWARD=LatestMajor`). Nothing in the repository
was changed. Mono, Unity, IL2CPP, NativeAOT, ARM64, Windows and macOS were not run.

Method: about 110,000 generated calls, each in `pcall`, run on both interpreters and compared
(`string.format` 46,000, the string library 13,000, `tonumber` and coercion 1,100, table/math/basic/bit32
35,000, plus hand-written lists for basic, load, io, os and json), then the code of the places that differed.

## 1. Confirmed bugs, by severity

### 1.1 `os.time(table)` ignores the time zone (wrong value, every device that is not on UTC)

- Repro: `01-os-time-ignores-time-zone.lua`, run with `TZ=America/New_York`.
- Expected: `os.time(os.date("*t", t)) - t` is `0`; `os.time{year=2020,month=1,day=1,hour=12}` is `1577898000`;
  a time built for 08:30 prints as `08:30:00`.
- Actual: `-18000`; `1577880000`; `04:30:00`. With `TZ=Asia/Tokyo` the offset is `+32400`.
- Cause: `src/MoonSharp.Interpreter/CoreLib/OsTimeModule.cs:104` builds a `DateTime` from the fields and
  `GetUnixTime` (line 21) subtracts the UTC epoch from it. The fields are local time in Lua (`mktime`), and
  `os.date` (line 151) does convert to local time, so the two functions disagree with each other.
- Fix: in `ParseTimeTable`, treat the result as local time: `TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(d,
  DateTimeKind.Unspecified), TimeZoneInfo.Local)` (with the same catch as `os.date` has), before `GetUnixTime`.
  `isdst` in the table is also ignored today; with this fix it follows the zone's rules.
- This is upstream behaviour, not new. The ROADMAP says "`os.time` and `os.date` follow the host's clock and
  time zone by design"; `os.time` does not.

### 1.2 `os.time` returns nil for every date before 1970

- Repro: `02-os-time-before-1970-is-nil.lua`.
- Expected: `os.time{year=1965,month=6,day=1}` is `-144676800` (UTC). Actual: `nil`, which then fails later as
  "attempt to perform arithmetic on a nil value". `os.date` accepts negative times, so the pair is not symmetric.
- Cause: `OsTimeModule.cs:25`, `if (time < 0.0) return null;`. Lua 5.2 returns nil only when `mktime` gives -1.
- Fix: drop the check in the `os.time` path (keep the clamp to 0 only for `os.clock`).

### 1.3 `math.ldexp` overflows, underflows and gives nan

- Repro: `04-math-ldexp.lua`.
- Expected: `math.ldexp(math.frexp(x)) == x` for every finite `x`; `ldexp(0, 1024)` is `0`; `ldexp(0.5, 1024)`
  is `8.98846567431158e307`; `ldexp(2^60, -1100)` is `2^-1040`; `ldexp(1, 1.5)` is `2`.
- Actual: the round trip fails for every `x >= 2^1023` (result `inf`); `nan`; `inf`; `0`; `4`.
- Cause: `MathModule.cs:226` computes `d1 * Math.Pow(2, Math.Round(d2))`. `2^e` alone is `inf` from 1024 and `0`
  below -1074. The comment says Lua rounds the exponent half to even; `lua5.2` on x86-64 truncates
  (`ldexp(1, 1.5)` is 2, `ldexp(1, 3.9999)` is 8).
- Fix: truncate the exponent, clamp it to about +-2200, and scale in two or three steps
  (`d * 2^(e/2) * 2^(e - e/2)`, or loops of `* 2^1000`), so no partial factor leaves the double range.

### 1.4 `"*L"` adds a newline that is not in the file

- Repro: `05-read-L-adds-newline.lua`.
- Expected: the last line of `"one\ntwo"` read with `"*L"` is `"two"`; a line-by-line copy has 7 bytes.
- Actual: `"two\n"`; the copy has 8 bytes. `"\r\n"` also comes back as `"\n"`.
- Cause: `CoreLib/IO/FileUserDataBase.cs:145-147`: `ReadLine()`, `TrimEnd('\n', '\r')`, then `+= "\n"` always.
- Fix: read the line with its terminator in `StreamFileUserDataBase` (characters up to and including `'\n'`) and
  return it as it is; `"*l"` then removes one `'\n'` only.

### 1.5 `io.tmpfile()` cannot be read

- Repro: `07-tmpfile-is-write-only.lua`. Expected `tmp`. Actual `nil  Bad file descriptor  9`.
- Cause: `CoreLib/IoModule.cs:358` opens the file with mode `"w"`. Fix: `"w+"`. (The file is also never deleted.)

### 1.6 Lines end at a lone `"\r"`, and every trailing `"\r"` is dropped, also in binary mode

- Repro: `06-lines-split-at-carriage-return.lua`.
- Expected: `"a\r\nb\rc\r\r\n\nd\r"` is 4 lines, `"a\r"`, `"b\rc\r\r"`, `""`, `"d\r"`.
- Actual: 6 lines `a b c "" "" d`, for `"r"` and for `"rb"`. `f:seek()` after such a line reports the position
  after the `"\r"`.
- Cause: `StreamFileUserDataBase.cs:45` uses `StreamReader.ReadLine` (ends at `\r`, `\n` or `\r\n`), and
  `FileUserDataBase.cs:88,139` then trims all `\n` and `\r`. Fix: the same line reader as for 1.4. If dropping
  `"\r\n"` in text mode is wanted (Windows C does that), keep it for `"r"` only and say so in MIGRATING.md;
  `"rb"` must return the bytes.

### 1.7 `string.gsub` with a count of `math.huge` replaces nothing

- Repro: `09-gsub-count-math-huge.lua`.
- Expected: counts of `math.huge`, `2^63`, `1e100` and negative counts replace every match (the count is a
  `size_t` in Lua 5.2). Actual: 0 replacements. `2^31` to `2^62` are right, as docs/ROADMAP.md promises.
- Cause: `CoreLib/StringLib/LuaPatterns.cs:225` reads the count with `OptInt`, which is `StringRange.ToIndex`
  (`StringRange.cs:38`): anything outside the 64-bit range becomes `int.MinValue`. That rule is right for an
  index and wrong for this count.
- Fix: for the count, map a negative result, an infinity and a value of 2^63 or more to `int.MaxValue`
  (nan can stay 0). Negative counts are a judgement call (Lua 5.3 replaces nothing); `math.huge` is not.

### 1.8 Out-of-range arguments give other results on .NET 9+ and ARM64 than on .NET 8 x64

- Repro: `10-out-of-range-arguments-depend-on-runtime.lua`, run once as built and once with
  `DOTNET_ROLL_FORWARD=LatestMajor` (.NET 10.0.13 here).
- .NET 8: `pcall(select, 2^31, "a")` is false; `table.concat(t, ",", 1, 2^32)` is `""`;
  `select("#", table.unpack({10,20,30}, 2^63, 1))` is 2; `table.remove({}, 1e100)` is nil;
  `string.byte(string.char(2^53))` is 0. These match `lua5.2` on x86-64.
- .NET 10: true; error "invalid value (nil) at index 4"; 3; error "position out of bounds"; 63.
  In the grid 1,829 of about 48,000 table/select/char cases differ between the two runtimes.
- Cause: plain casts from double. `BasicModule.cs:208` (`select`), `BasicModule.cs:280` (`tonumber` base),
  `TableModule.cs:22` (`ToInt`: `(int)(long)d`, used by `unpack`, `insert`, `remove`), `TableModule.cs:346,355`
  (`concat`), `TableModule.cs:441` (`__len` result), `StringModule.cs:78` (`(char)d`), `StringModule.cs:136`,
  `TableIteratorsModule.cs:108`, `CallbackArguments.cs:338,351` (`AsInt`, `AsLong`), `OsSystemModule.cs:50`.
  `StringRange.ToIndex` exists for exactly this reason and its comment names the problem; these places were
  left out. The browser host runs on .NET 10 and phones are ARM64, so the "same on every runtime" goal is
  missed here.
- Fix: one helper next to `StringRange.ToIndex` for "Lua integer argument" (range check first, then cast), used
  by all of the above.

### 1.9 A write after a read in `"r+"` mode lands at the end of the file

- Repro: `08-update-mode-write-lands-at-end.lua`.
- Expected: `read(2)` then `write("XY")` on `"hello world"` gives `"heXYo world"`. Actual: `"hello worldXY"`.
  The same for write-then-read. `"a+"` starts reading at the end (Lua on glibc: at 0).
- Cause: `StreamFileUserDataBase` has one stream with a buffering `StreamReader` and a `StreamWriter`. The
  reader pulls the file into its buffer and moves the stream; the writer then flushes where the stream is.
  `Seek` (line 139) repositions for `"cur"`, a plain write does not.
- Fix: in `Write`, when a reader exists and has read, call `SeekToReadPosition()` and discard the reader's
  buffer first; in `ReadLine`/`ReadBuffer`/`ReadToEnd`, flush the writer first.
- Severity is low: C calls this order undefined without a seek or flush in between. With
  `f:seek("cur", 0)` between the two calls the fork is right.

### 1.10 `os.time()` has a fraction

- Repro: `03-os-time-has-a-fraction.lua`.
- Expected: whole seconds. Actual: `1798089316.681422`; `"save_" .. os.time()` contains a dot;
  `os.time() % 60` is not whole; two calls in the same second are not equal.
- Cause: `OsTimeModule.cs:21`, `TotalSeconds` is returned as it is. Fix: `Math.Floor`. Upstream behaviour;
  not in docs/MIGRATING.md or docs/lua-differences.md.

### 1.11 `math.rad` and `math.deg` differ in the last bit

- Repro: `11-math-rad-deg-last-digit.lua`. `math.rad(3)`: `0.05235987755982989` in Lua,
  `0.052359877559829883` here. 7 of 80 grid values differ.
- Cause: `MathModule.cs:135,281` compute `d * 180.0 / Math.PI` and `d * Math.PI / 180.0`; Lua computes
  `d / (PI / 180)` and `d * (PI / 180)`. Fix: use a constant `Math.PI / 180.0` the same way.

## 2. Suspicions that are not proven

- **NumberFormatting on Mono and Unity.** `NumberFormatting.ShortestPrecision`
  (`DataTypes/NumberFormatting.cs:79`) trusts `double.ToString("E14".."E16")` and `double.TryParse` to be
  correctly rounded. They are on .NET Core 3.0+. Old Mono's formatter and parser were not always (that is why
  the class exists). On .NET 8, 360,000 random doubles (all exponents, subnormals, powers of two, short
  decimals) gave: all read back, all the same through `tostring`, `..`, `%s`, `table.concat` and `load`, none
  with a shorter text. I could not run Mono. The unit test should run this property on the Mono runner too.
- **A 16-digit text that is not the correctly rounded one.** For a few doubles next to a power of two, .NET
  Core's shortest text is 16 digits while the correctly rounded 16 digits do not read back; the loop then
  returns 17 digits where .NET prints 16. The text still reads back. Not seen in the random run.
- **`os.clock`** (`OsTimeModule.cs:40`) is wall time since the class was loaded, from `DateTime.UtcNow`. A clock
  change during a run moves it; a step back gives 0. A `Stopwatch` would not. Not measured.
- **`f:lines()` on a closed file** returns an iterator and fails at the first call; Lua fails at once.
  `f:read(-1)` reads the whole file; Lua raises. `f:seek("cur", "2")` fails with a CLR conversion message.
  `f:setvbuf("bogus")` is accepted. `io.read("*z")` waits for input before it rejects the format.
  All message or edge behaviour, none checked further.

## 3. Design remarks

- **Two integer conversions in one library.** `StringRange.ToIndex` is careful and documented;
  `TableModule.ToInt` (`TableModule.cs:20`) says "as luaL_optint" and is `(int)(long)d`, which is the cast the
  other comment warns about; `concat` in the same file uses a third form, `(int)d`, and treats nan as nil
  (`IsNilOrNan`, line 346). See 1.8.
- **`json.serialize` drops keys without a word.** `JsonTableConverter.ObjectKey`
  (`Serialization/Json/JsonTableConverter.cs:118`) skips number keys that are fractional or 2^53 and above, and
  boolean keys: `json.serialize({[1.5]=1})` is `{}`. An error, or the number as text, would lose nothing.
  `json.parse("[]")` serialises back as `{}`. The parser accepts `[1 2]`, `[1,2,]`, `01`, `.5`.
- **`print` does not call the global `tostring`** (Lua 5.2 does). A script that replaces `tostring` to format
  its own values sees no effect in `print`. Not listed in docs/lua-differences.md.
- **`error(msg, 2)` from a function that `pcall` called directly** gives `"[clr]: msg"`; Lua gives `"msg"`.
  Common in argument checks (`error("bad", 2)`) under `pcall`.
- **A function call with about 100,000 or more arguments** fails with "stack overflow"
  (`f(table.unpack(t))`, `string.char(table.unpack(t))` with `#t` of 100,000 to 300,000), where Lua 5.2 takes
  up to about a million. `table.unpack` itself allows 1,000,000 results (`MaxUnpackResults`), so its own limit
  is never the one that is hit when the values go to a Lua function.
- **`#table.pack(1, nil, 3)`** is 1 here and 3 in Lua (both are legal borders; `.n` is right).
  `t[-0.0] = 1` stores the key `0`; Lua keeps `-0` as the key's text.
- **`string.format("%c", 256)`** is `"?"`, while `string.char(256)` is U+0100 and `string.byte` of it is 63. The
  ROADMAP has this as an owner question; the three functions do not agree with each other today.
- **Text mode writes UTF-8 of each UTF-16 unit.** `f:write("h\195\169llo")` in mode `"w"` writes 7 bytes, not 6.
  It follows from "strings are UTF-16", but docs/lua-differences.md shows only `#` and `string.byte`.
- **`LongText`** (`CoreLib/StringLib/LongText.cs`) turns an `OutOfMemoryException` of one large string
  operation into Lua's "not enough memory". It worked in every probe (`..`, `rep`, `gsub`, `format`,
  `table.concat`, `json.serialize` at 2^29 to 2^31 characters). Three different messages come out for the same
  condition: "resulting string too large", "string length overflow" and "not enough memory".
- **Test gaps:** no test runs `os.time` under a zone other than UTC; none reads a file whose last line has no
  newline with `"*L"`; none checks `ldexp(frexp(x))`; the differential cases have no io or os file.

## 4. What is good

- `string.format`: 46,162 calls (16 conversions, 13 flag sets, 5 widths, 8 precisions, 47 values, odd
  specifiers, `%a`, precision 99) are identical to Lua 5.2.4 except the documented number text of `%s` and
  `%q`. Also identical under `tr_TR.UTF-8` and with invariant globalization.
- `tonumber` and string-to-number coercion: 1,106 cases, no difference besides the documented ones.
- Patterns: `find`, `match`, `gmatch`, `gsub` over 120 patterns and 14 subjects (anchors, `%f`, `%b`,
  back-references, position captures, empty matches, malformed patterns, 32 and 33 captures, replacement
  strings, tables and functions): no difference in results or in error messages.
- `table.sort`: 2,460 runs with 15 comparators, valid and invalid, give the same order, the same number of
  comparator calls and the same errors as Lua.
- Number text: one formatter on every path, consistent and round-tripping (section 2), and independent of the
  culture (`tr_TR`, `de_DE`, `th_TH`, invariant).
- `bit32`: differs from Lua only for arguments of 2^53 and above, where the fork is mathematically right and
  Lua's conversion trick is not.
- `math.random`: Lua 5.4's algorithm and seeding, read against `lmathlib.c`; range checks match Lua 5.2.
- `load`: text and binary modes, env values, reader functions that return pieces, nil, `""` or non-strings.

## 5. Coverage

Looked at: `DataTypes/NumberFormatting.cs`; `CoreLib/` `MathModule`, `Xoshiro256`, `TableModule`,
`OsTimeModule`, `StringModule` (char, byte), `StringLib/LongText`, `StringLib/StringRange`, `IO/FileUserDataBase`,
parts of `IO/StreamFileUserDataBase`, `IoModule` (tmpfile), `Serialization/Json/JsonTableConverter` (writer);
by differential runs: everything listed in section 4, `select`, `raw*`, `next`, `pairs`/`ipairs` with
metamethods, `setmetatable`/`getmetatable`, `assert`, `error`, `pcall`/`xpcall`, `collectgarbage`, `tostring`
with `__tostring`, `load`, `require`/`package.preload`, `table.insert/remove/concat/unpack/pack`, io read
formats, seek, modes, lines, closed files, `os.time/date/difftime`, `json.parse` numbers.

Not done: a C# harness for `DynValue.ToString`/`ToPrintString`/`CastToString` and the CLR converters (read
only: they call the same formatter); `LuaFormatter.cs` and `LuaPatterns.cs` line by line (tested from outside
only); `LoadModule.cs`, `Int64Module`, `DebugModule`, `DynamicModule`, `CoroutineModule` code; `dofile`,
`loadfile` and `require` from real files; `os.date` in a zone with daylight saving at the change-over hours;
yields inside library callbacks; statistics of `math.random` beyond range checks; any runtime other than
.NET 8 and 10 on x64 Linux.
