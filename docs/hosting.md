# Running the same scripts on .NET, in the browser and on the JVM

`src/Hosting` lets one set of trusted Lua scripts run in three places with the
same results:

| Host | How it runs MoonSharp | Entry point |
|---|---|---|
| .NET (CLI, servers, tests) | in process | `MoonSharp.Hosting.ScriptHost`, `moonsharp-host` CLI |
| Browser | .NET WebAssembly in the page or a Web Worker | `src/Hosting/browser`, TypeScript API `moonsharp.ts` |
| Java / Spring Boot | a persistent `moonsharp-host worker` process per worker slot (default) | `src/Hosting/java`, `MoonSharpWorker`, `MoonSharpPool` |
| Java, in process (Linux x64, with limits) | CoreCLR or a NativeAOT library loaded into the JVM through JNI | `InProcessMoonSharp`, `src/Hosting/native` |

All three run the same interpreter assembly and the same `ScriptHost` class.
Only the transport differs. The shared fixtures in `src/Hosting/fixtures` prove
that the hosts agree.

Unity uses MoonSharp directly and does not need this layer. To check Unity
against the other hosts, run the fixtures through `ScriptHost` inside a player
(not done yet; see the status table below).

## Tools

Run `mise install` in the repository root before building. It installs the
versions pinned in [`mise.toml`](../mise.toml): the .NET 10 SDK,
Java 17, Maven, Node and CMake. CI installs the same versions with
`jdx/mise-action`. The NativeAOT build also needs clang and zlib, which come
from the distribution (`sudo apt-get install clang zlib1g-dev`), as in CI.

```sh
mise install
dotnet build -c Release src/Hosting/MoonSharp.Hosting.Cli
dotnet src/Hosting/MoonSharp.Hosting.Cli/bin/Release/net10.0/moonsharp-host.dll test src/Hosting/fixtures
```

`moonsharp-host run rules.lua input.json` runs one script and prints the envelope described below. It takes
`--luau`, `--lua <version>`, `--memory-limit <bytes>`, `--time-limit <ms>` and `--instruction-limit <n>`.

`test` runs the conformance corpus in `src/Hosting/fixtures` and checks the
results against `known-failures/dotnet.json`; the browser smoke test and the
Java conformance tests do the same for their hosts. The corpus format and the
known-failures rules are in [its README](../src/Hosting/fixtures/README.md).

Run the commands in a shell where mise is activated, or prefix them with
`mise exec --`.

## The contract (version 1)

Every call takes and returns JSON text. A result is an envelope:

```json
{ "ok": true,  "value": 42, "output": "printed text\n", "timing": { "runMs": 0.12 } }
{ "ok": false, "error": { "kind": "runtime", "message": "config:(34,2-14): attempt to index a nil value (field 'db')",
                          "chunk": "config", "line": 34, "column": 3, "endLine": 34, "endColumn": 15,
                          "variable": { "kind": "field", "name": "db" }, "stack": ["fail config:(34,2-14)"],
                          "frames": [{ "function": "fail", "chunk": "config", "line": 34, "column": 3, "endLine": 34, "endColumn": 15 }] }, "output": "" }
```

**The text of `message` and of `stack`, with the form `config:(34,2-14)`, may change in any version. The other members may not.** They are
those of the exception in C# ([errors as data](features.md#errors-as-data)): lines and columns count from 1, the end is behind the last
character, and what is not known is `null`.

- `variable` is what the error blames (`global`, `local`, `upvalue`, `field`, `method` or `constant`, and its name or `null`), else `null`.
- `frames` has the calls from the error outwards. `function` is `null` for the main chunk, `chunk` for a function of C#. Of more
  than 100 it has the first 50, `{ "omitted": 130972 }` and the last 50.
- `stack` is the same for people, with the frames inside the library. Of more than 100 it has the first 50, `"..."` and the last 50.

`kind` is one of:

- `syntax`: the source does not compile.
- `memory`: the script needed more than the context's memory limit; `pcall` catches it.
- `runtime`: the script raised an error. When its value is not a string
  (`error({ code = 7 })`, `error()`), `message` is what the value's `__tostring`
  gives, else "(error object is a table value)"; `chunk` and `line` say where it
  was raised. The value itself is not in the envelope. `chunk` and `line` are the
  position that the interpreter gave the error, not a reading of `message`, whose
  text is the script's: `error("other.lua:(99,1): x", 0)` and a message that a script
  caught and raises again with level 0 have `null` for both.
- `input`: the arguments are not valid for the contract (bad JSON, an integer beyond 2^53).
- `output`: the result cannot be expressed as JSON (a function, a cycle, NaN).
- `host`: an unknown module or function, or an exception from host code; `frames`, `chunk` and `line` then say which call of the script ran.
- `interrupted`: the call ran past the context's instruction or time limit (see "Limits" below).

### Operations

| Operation | Meaning |
|---|---|
| `validate(context, chunk, source)` | Compile only, with the syntax of the context. Use before publishing a script. The context keeps nothing of the source, so one context checks any number of scripts under its memory limit. |
| `load(moduleId, source)` | Run a module and keep its return value. `require(moduleId)` returns it too. Loading the same id again replaces the module and drops cached functions. A load that answers with an error leaves no module of that id, also when an older version was loaded: `invoke` then answers "module ... is not loaded". |
| `invoke(moduleId, function, argsJson)` | Call a function of a loaded module. The compiled function is cached. |
| `run(chunk, source, inputJson)` | Compile and run once. If the chunk returns a function, call it with the input. |
| `unload(moduleId)`, `dispose(context)` | Free a module or a whole context. |
| `create(context, options)` | Create a context, replacing one of that name. A call that names a context that was not created, or was disposed, is an error of the kind `host` ("script context 'c9' does not exist"). With `int64` a Lua 5.2 context has the `int64` and `uint64` modules ([int64.md](int64.md)); with Lua 5.5, also when that is only the default, the option is refused; with `luau` its scripts can use Luau's syntax ([lua-differences.md](lua-differences.md#luaus-syntax-as-an-option)); `lua` names the version of the language, `"5.5"` (the default) or `"5.2"` (see "Lua 5.5 contexts"); with `allowBytecode` its `validate`, `load` and `run` take a dump as text (see "Precompiled scripts"; never for text that other people wrote); `instructionLimit` and `timeLimitMs` limit each call, `memoryLimit` limits what the scripts hold (see "Limits"). |

A context is one `Script` (one Lua state). Globals and modules are per context.
Every transport creates it through `new ScriptHost(ScriptHostOptions)`, with
`ScriptHost.PortableModules` and, when asked, `CoreModules.Int64`. Returning an
int64 value to the host is an `output` error for now; return
`tostring(x)` or `json.serialize` it.

### Lua 5.5 and Lua 5.2 contexts

A context runs one version of the language for its whole life. Lua 5.5 is the
default on every transport; until the library's default changed it was Lua 5.2
([lua-5.2-to-5.5.md](lua-5.2-to-5.5.md)). A host whose scripts were written for
Lua 5.2 asks for it when it creates the context:

| Transport | How to ask for Lua 5.2 |
|---|---|
| .NET | `new ScriptHost(new ScriptHostOptions { LanguageVersion = LuaVersion.Lua52 })` |
| Worker (JSON lines) | `"lua": "5.2"` in the `create` request; any other text than `"5.2"` and `"5.5"` is a `host` error |
| Java | `ContextOptions.DEFAULT.withLua52(true)`; `validate(context, chunk, source)` compiles in that context's version |
| C (`moonsharp_native.h`) | `MOONSHARP_CONTEXT_LUA52` in the options of `moonsharp_context_create` |
| Browser | `runtime.createContext({ lua: "5.2" })` |
| `moonsharp-host` | `--lua 5.2` after `validate`, `compile` or `run`; a fixture suite names it in its `context` |

In a Lua 5.5 context the JSON boundary keeps integers: a JSON integer that
fits in 64 bits arrives as a Lua integer with all its digits (in a Lua 5.2
context an integer beyond 2^53 is an `input` error), and a Lua integer leaves
as a JSON integer with all its digits. A consumer that reads JSON numbers as
doubles (JavaScript) still loses digits beyond 2^53: return `tostring(x)` for
those.

A compiled chunk (`moonsharp-host compile`, `Script.Dump`) names the version
it was compiled for. A context of the other version refuses it with a
`syntax` error: "bad binary format (the chunk was compiled for Lua 5.5 and
this script runs Lua 5.2)". Chunks compiled before this change are Lua 5.2
chunks and load as before.
A context is not thread-safe: the browser has one thread per runtime, and the
Java pool gives each worker process its own contexts.

### Limits

A context can stop a call that runs too long, and [limit its memory](#memory).
All limits are off (0) unless `create` sets them. The first two apply to every
call on its own:

| Option | Stops a call after | Same on every host |
|---|---|---|
| `instructionLimit` | that many VM instructions | yes: the count does not depend on the machine |
| `timeLimitMs` | that many milliseconds | the outcome, not the moment |

The VM checks both every 10,000 instructions
(`ScriptOptions.InterruptHandler`), so a call stops at the first check past
the limit. Long work inside one library function (a pattern such as
`s:find(('a*'):rep(20) .. 'b')`, a sort, a long `string.rep`) asks too, but
adds no instructions: only the time limit bounds it, so set both. Slow C# functions
that the script calls ask too, after 10 ms in them. The call then returns an `interrupted` error that names the chunk
and line where it stopped (this example and the next leave out the columns, `variable` and `frames`):

```json
{ "ok": false, "error": { "kind": "interrupted", "message": "instruction limit of 1000000 exceeded",
                          "chunk": "rules", "line": 7, "stack": ["M.spin rules:(7,2-15)"] }, "output": "" }
```

`pcall`, `xpcall` and `coroutine.resume` cannot catch it, so a script cannot
keep running after its budget is spent, and the context stays usable for the
next call. A call is one entry into Lua: `load` runs the module body, `invoke`
the function, and `run` the chunk and then, with its own budget, the function
the chunk returns. The time limit covers the whole operation. After a stop no code of the script runs any more,
the `__close` handlers of its `<close>` variables included.

Long library calls are checked too: the pattern functions, `string.rep`,
`table.concat`, `table.sort`, `load` and `json` ask the same handler every
10,000 steps, so `string.rep('a', 2e7):gsub('a', 'b')`, which runs for 0.6–2.6 s
in one call, stops after 103 ms under a 100 ms time limit (.NET 8, measured with
the interpreter alone). An operation that goes over a string once, such as
`upper`, `..` or a table access with that string as the key, is a step for every
16 characters. These steps do not add to the instruction count, so an
instruction limit alone does not stop such a call. The time limit also stops the
conversion of a result to JSON.

The compiler asks the handler too, for each 1,024 tokens it reads and instructions
it writes, when a script calls `load`, `require` or `dynamic.eval`. These do
count as instructions, so an instruction limit stops a long `load` as well, that of
the host too. The source that the host brings with `run` or `validate` is compiled
before the call into Lua starts: the time limit stops that as well, with the same
`interrupted` error, whose `chunk` and `line` are `null`. The instruction limit does not.

A function of the host that a script called is not stopped while it runs; its time
counts when it returns. A script that calls a function that waits 30 ms a hundred
times stops after about 320 ms under a 300 ms limit. Give a function that can wait
long a timeout of its own.

Which limit to choose: an instruction limit is deterministic, so a script
that passes in tests passes in production on any machine, but the count per
statement changes when the compiler does, and the [register engine](register-code.md) counts fewer than the stack engine did, about half
in a loop. So measure your own scripts with room to spare, and measure again after an update. Library calls cost more time per
instruction than a loop. A time limit bounds latency whatever the
script does between checks, and a context can set both.

The stack guard needs no option: recursion that passes through C# code (a
`gsub` replacement function, a `table.sort` comparator, a C# callback that
calls Lua) fails with a `runtime` error "C stack overflow" after 200 nested
calls, or earlier when the thread's stack runs low, and `pcall` catches it as
in Lua 5.2. The `limits` suite in the corpus checks both on every host.

#### Memory

`memoryLimit` is the number of bytes that the values of the context may take
(`Script.MemoryLimit`; [Memory limit](#memory-limit) says what counts, what it
misses and what it costs). A script that needs more gets a `memory` error:

```json
{ "ok": false, "error": { "kind": "memory", "message": "rules:(3,15-27): not enough memory",
                          "chunk": "rules", "line": 3, "stack": ["fill (local) rules:(3,15-27)"] }, "output": "" }
```

Unlike `interrupted`, `pcall` catches it, as in Lua, so set a time or
instruction limit too.

A limit below 0 is refused on every host (`ArgumentOutOfRangeException` from
`ScriptHost`, a `host` error from the worker, no context from the native
library, an exception in Java and the browser): a budget that ran out must not
become a context without a limit.

In .NET a function that the host gave to its scripts may call the same
`ScriptHost` again (`host.Invoke` from a callback). That call has its own
output, and the limits of the outermost call go on: it gets no time of its own.
When it is interrupted, its envelope says so, and the call around it stops at
its next check.

The texts that the host makes are not values of the script, so they have limits
of their own:

- What one call prints and the JSON of its result may take as many bytes each,
  at two bytes per character of JSON, and raise the same error.
- The error of a call (message, chunk and stack) is cut there: a script chooses
  how long its function names are.
- The arguments become values of the script, which count when it is measured
  next, not while the host reads them. Their JSON text and the sources of the
  modules that the host keeps never count.
- Each text exists several times on its way out (as the reply, as UTF-8). In
  probes with `memoryLimit` at 64 MB, the worker process peaked at up to 470 MB.
  So cap the process as well: a container limit for a worker,
  `DOTNET_GCHeapHardLimit` for a worker or in process.

The limit is for the context, not for a call: globals and loaded modules count
until they are gone. The code of `run` goes when nothing holds a function of it,
and the code of a module when a new `load` replaces it. Its name stays, about
130 bytes for each `run` or `load`. `load` once and `invoke`, or create the
context again when the error appears.
`MoonSharpPool` does not do that by itself: a script that fills a global makes
the later calls on that worker fail until the pool is made again.

Without a limit, a function that builds one long text, such as `string.rep`,
raises the same error when the runtime has no memory for it. Other allocations
that fail end the call with a `host` error, or end the process: at
`DOTNET_GCHeapHardLimit` a table that grew without end ended a worker with "Out
of memory." So the cap is for the process, and `memoryLimit`, below the cap, for
the scripts.

### Value mapping

| JSON | Lua | Back to JSON |
|---|---|---|
| `true`, `false` | boolean | same |
| string | string (UTF-16, see below) | same |
| integer within ±2^53 | number | integer |
| integer beyond ±2^53 | **rejected** with kind `input` | n/a |
| other number | number (double) | shortest round-trip text, for example `0.30000000000000004` |
| object | table | object; number keys become strings |
| array | table with a marker metatable | array, including an empty input array |
| `null` in an object or as an argument | nil | omitted or `null` |
| `null` inside an array | `json.null()` | `null` |

Lua tables with keys 1..n and nothing else become arrays. An empty table becomes
`{}`. Return `json.emptyarray()` (built into MoonSharp) for `[]`. Fields set to
nil do not count, so a table emptied with `table.remove` is still an array. A table with both
`1` and `"1"` as keys is an `output` error, because an object would have the same key twice.

A string with an unpaired surrogate (half of a character outside the BMP, as
`('👋'):sub(1, 1)` gives) is an `output` error. UTF-8 cannot encode it, and
System.Text.Json cannot read its `\u` escape, so each transport would deliver
something different.

**Large integers.** In a Lua 5.2 context every number is a double, which
holds integers exactly only up to 2^53 (a Lua 5.5 context takes 64-bit integers
exactly: "Lua 5.5 and Lua 5.2 contexts"). The host refuses larger integer literals
instead of rounding them. Send 64-bit IDs as strings. The callers help keep the
text exact: the TypeScript API writes `bigint` values as exact literals, and the
Java client reads and writes numbers as `BigInteger`/`BigDecimal`. A rejected
value is better than a silently different ID.

**Strings.** MoonSharp strings are .NET strings: `#s` counts UTF-16 code units,
not UTF-8 bytes. `string.byte` returns the code unit; in a Lua 5.2 script it returns
63 (`?`) for one above 255. `string.unicode` returns the code unit in both. A script that hashes
non-ASCII text gets a different value than standard Lua, but the same value on
every MoonSharp host.

## Java: worker protocol

`moonsharp-host worker` reads one JSON request per line on stdin and writes one
reply per line on stdout, in order:

```json
{"id":1,"op":"create","context":"c1","instructionLimit":1000000,"timeLimitMs":100,"memoryLimit":67108864}
{"id":1,"result":{"ok":true,"value":true,"output":"","timing":{}}}
{"id":2,"op":"load","context":"c1","module":"offers","source":"..."}
{"id":2,"result":{"ok":true,"value":{},"output":"","timing":{"runMs":1.9}}}
{"id":3,"op":"invoke","context":"c1","module":"offers","function":"select_offers","args":[...]}
```

A context exists from its `create` to its `dispose`. A request that names any
other context is an error of the kind `host`, so a request that arrives after
`dispose`, or with a mistake in the name, does not run in a new context without
limits. A request without `context` goes to the default context, which is there
from its first use and **has no limits**, unless a `create` without `context`
made it: do not run a stranger's script there. In Java the default context is
the name `null`.

`args` may also be sent as text in `argsJson`, and `input` (for `run`) as
`inputJson`. A field that an operation does not have is an error of the kind `host`,
and so is a field that is there twice and a limit below 0.
`{"id":4,"op":"create","context":"c2","int64":true,"luau":true,"lua":"5.2","allowBytecode":true,"instructionLimit":1000000,"timeLimitMs":100,"memoryLimit":67108864}`
creates a context with options. Run several workers for parallel
calls: `MoonSharpPool` keeps a fixed set, loads every module into each of them,
and replaces a worker that dies.

The worker ends when its input ends, so it does not outlive a JVM that is killed. It first answers the requests that it
got. A call that still runs 5 seconds after the end of the input ends the process too, with exit code 1 and a message on
stderr. The worker looks every 5 seconds, so a script without a limit runs on for up to 10 seconds after the kill.

The client is not in a Maven repository. Install it from the source, and build the worker:

```sh
mvn -f src/Hosting/java/pom.xml install -DskipTests -pl client -am
dotnet build -c Release src/Hosting/MoonSharp.Hosting.Cli
```

Then depend on `org.moonsharp.hosting:moonsharp-client:0.1.0-SNAPSHOT`:

```java
try (MoonSharpWorker worker = MoonSharpWorker.startDll(".../MoonSharp.Hosting.Cli/bin/Release/net10.0/moonsharp-host.dll")) {
    // no int64, no Luau, no instruction limit, 100 ms, 64 MB
    worker.create("rules", new ContextOptions(false, false, 0, 100, 64L << 20));
    worker.load("rules", "eligibility", source).valueOrThrow();
    boolean ok = worker.invoke("rules", "eligibility", "eligible", Map.of("level", 12)).valueOrThrow().asBoolean();
}
```

`src/Hosting/java/spring-sample` is a Spring Boot application with a pool of workers.

The worker is the default. The next section describes the in-process
alternative, when to use it and why the worker stays the default.

## Java: in process

`InProcessMoonSharp` runs MoonSharp inside the JVM, without a pipe. It has the
same Java API as `MoonSharpWorker` (both implement `MoonSharpHost`), returns the
same `HostResult` envelopes and passes the same fixtures. There are two
backends:

- **CoreCLR**: `libmoonsharp_jni.so` finds `hostfxr` through `nethost`, starts
  the .NET 10 runtime from `MoonSharp.Hosting.Native.runtimeconfig.json` and binds
  the `[UnmanagedCallersOnly]` methods of `MoonSharp.Hosting.Native.dll`
  (`load_assembly_and_get_function_pointer`). This is the documented
  [native hosting](https://learn.microsoft.com/en-us/dotnet/core/tutorials/netcore-hosting) API.
- **NativeAOT**: the same managed project, published with `PublishAot`, is a
  self-contained `MoonSharp.Hosting.Native.so` that exports the same methods as C
  functions. `libmoonsharp_jni.so` loads it with `dlopen`. No .NET installation
  is needed.

```text
Java (InProcessMoonSharp, NativeBridge)
  -> JNI: libmoonsharp_jni.so (src/Hosting/native, C)
       -> hostfxr + CoreCLR -> MoonSharp.Hosting.Native.dll   or
       -> MoonSharp.Hosting.Native.so (NativeAOT)
            -> Exports.cs -> ScriptHost (the same class every other host uses)
```

Strings cross the boundary as UTF-8 byte arrays with a length. JNI's own string
functions use "modified UTF-8", which encodes characters outside the BMP
differently, so the bridge does not use them. Results are allocated by .NET and
freed by the shim after it copies them into a Java `byte[]`.

### Building

```sh
# CoreCLR component: MoonSharp.Hosting.Native.dll, its runtimeconfig.json and the MoonSharp assemblies
dotnet build -c Release src/Hosting/MoonSharp.Hosting.Native
# NativeAOT library (needs clang and zlib1g-dev); NativeAot, not PublishAot, see the csproj
dotnet publish -c Release -r linux-x64 -p:NativeAot=true src/Hosting/MoonSharp.Hosting.Native
# JNI shim; finds jni.h through JAVA_HOME and nethost in the SDK's app host pack
cmake -S src/Hosting/native -B src/Hosting/native/build -DCMAKE_BUILD_TYPE=Release
cmake --build src/Hosting/native/build
# Tests: worker, CoreCLR and NativeAOT fixtures, one JVM per test class
cd src/Hosting/java && mvn test -Dmoonsharp.inprocess.required=true
```

**ARM64 Linux needs .NET 10 for the NativeAOT library.** In .NET 8 and 9 a method there can lose a `double` when something it
calls catches an exception ([why](research/2026-12-24-nativeaot-arm64-doubles.md)). The project builds for .NET 10; do not set it back.

**Do not use the NativeAOT library on ARM64 macOS.** There a method can lose a `double` after a caught error with every .NET that we
ran, 8.0.32 and 10.0.13, and the fix waits in [dotnet/runtime 135616](https://github.com/dotnet/runtime/issues/135616). Use the
CoreCLR component, which is compiled by the JIT and not affected. Publishing the library for `osx-arm64` gives a warning.

Without `-Dmoonsharp.inprocess.required=true`, the in-process tests are skipped
when the native files are missing, so `mvn test` still works with only the
worker built.

```java
MoonSharpHost host = InProcessMoonSharp.nativeAot(
    Path.of("/opt/moonsharp/libmoonsharp_jni.so"),
    Path.of("/opt/moonsharp/MoonSharp.Hosting.Native.so"));
// or InProcessMoonSharp.coreClr(jniLib, Path.of(".../MoonSharp.Hosting.Native.dll"), null)
host.create("rules", new ContextOptions(false, false, 0, 100, 64L << 20));
host.load("rules", "eligibility", source).valueOrThrow();
HostResult r = host.invokeJson("rules", "eligibility", "eligible", "[{\"level\":12}]");
```

### What to ship

| | Worker | In process, CoreCLR | In process, NativeAOT |
|---|---|---|---|
| Files | `moonsharp-host.dll` + 2 MoonSharp DLLs + runtimeconfig | `libmoonsharp_jni.so` (81 KB) + `MoonSharp.Hosting.Native.dll`, `.runtimeconfig.json`, `.deps.json` + `MoonSharp.Hosting.dll`, `MoonSharp.Interpreter.dll` (843 KB) | `libmoonsharp_jni.so` (81 KB) + `MoonSharp.Hosting.Native.so` (5.5 MB) |
| .NET runtime on the host | yes, .NET 10 (`dotnet` on `PATH`) | yes, .NET 10, found through `DOTNET_ROOT`, the default install locations or `/etc/dotnet`; or pass `dotnetRoot` | no |
| Native dependencies | ICU (as any .NET app) | libc, libstdc++, ICU | libc, libm; ICU is loaded at run time |
| Platforms | any with .NET 10 | Linux x64 only (built and tested); macOS needs a `.dylib` build, Windows a `wchar_t` port of the shim | Linux x64 only; one `.so` per OS and architecture |

The JNI shim links `nethost` statically, so no `libnethost.so` is shipped.

They are built for .NET 10 (LTS, supported until 2028-11-14) and tested on .NET 10 and .NET 11. On a machine that has only .NET 11, set
`DOTNET_ROLL_FORWARD=Major`. CI runs the unit suite on
both (`docker-ci`); the corpus and NativeAOT were run on .NET 11.0.1 by hand on 2026-12-24.

The hosts moved from .NET 8 to .NET 10 on 2026-12-24, because .NET 8 gets no security fixes since 2026-11-10. Measured on
Linux x64 with 8.0.32 and 10.0.13, the two taking turns, twice; the tables below are older and from .NET 8:

| | .NET 8 | .NET 10 |
|---|--:|--:|
| `MoonSharp.Hosting.Native.so`, bytes | 5,418,728 | 4,996,728 |
| The same after `gzip -9`, bytes | 2,498,880 | 2,378,211 |
| Worker, start to first answer, median of 15 | 111 and 116 ms | 96 and 100 ms |
| `moonsharp-host test` on the whole corpus, median of 5 | 5.12 and 4.98 s | 4.92 and 4.86 s |

Setting `InvariantGlobalization` in the native project would drop ICU; the
fixtures already pass with invariant globalization on the CLI, but the
in-process builds measured here keep the default.

### Threads and contexts

A context is not thread-safe. Every call takes the context's lock on the .NET
side, so two Java threads using one context run one after the other, and
threads with their own contexts run in parallel. Without the lock MoonSharp
rejects the second thread ("Cannot enter the same MoonSharp processor from two
different threads"); `InProcessBehaviourTest` checks this. A call runs on the
calling Java thread and its stack. .NET attaches the thread on its first call.

One process can load only one backend, once. `close()` drops the instance's
contexts, but the .NET runtime stays loaded until the JVM exits.

### What changes when MoonSharp shares the JVM

Measured with `CrashProbe` (test sources), which runs each case in a child JVM,
on 2026-10-28 with Temurin 17.0.20.1, .NET 8.0.32 and this branch (the native
stack guard and the limits in "The contract"), after merging `next` with the
fused loop opcodes; the run before that merge gave the same outcomes. The JVM's threads have the
default 1 MB stack unless the case says otherwise.

| Case | Worker | In process, CoreCLR | In process, NativeAOT |
|---|---|---|---|
| .NET exception that is not a Lua error (`string.rep('x', 2^31)`) | `host` error envelope | same | same |
| Deep Lua recursion (`local function f(n) return 1 + f(n + 1) end`) | `runtime` error "stack overflow"; the context keeps working | same | same |
| Recursion through a CLR callback (`string.gsub(s, '.', f)` where `f` calls `gsub` again), on a 1 MB and an 8 MB Java thread | `runtime` error "C stack overflow"; the context keeps working | same | same |
| The same through a `table.sort` comparator | same | same | same |
| Script that never returns, no limits, then `Thread.interrupt()` | the thread stays blocked; `close()` kills the worker and frees it | the thread keeps running; only ending the JVM stops it | same as CoreCLR |
| The same script with a 100 ms time limit | `interrupted` error after 115 ms; the context keeps working | after 121 ms | after 126 ms |
| The same script with a 1,000,000 instruction limit | `interrupted` error after 26 ms | after 33 ms | after 22 ms |
| One long library call under a 100 ms time limit (`gsub` over 20 million characters), before `fix/vm-correctness` made library loops check the limit | returns normally after 2.6 s: the limit was checked only between VM instructions | after 2.9 s | after 3.4 s |
| Allocation without bound, no limits, .NET heap capped at 256 MB (`DOTNET_GCHeapHardLimit=10000000`) | `host` error `System.OutOfMemoryException` after 1.2 s; the context keeps working | same, after 1.5 s | same, after 1.4 s |
| The same without a heap cap | not run (the worker process grows, not the JVM) | not run | the JVM process grew to 2.6 GB in 12 s before the probe stopped it |
| SIGTERM / SIGINT to the JVM | shutdown hooks run (exit 143 / 130) | shutdown hooks run, because the shim restores the JVM's SIGTERM handler (see below) | shutdown hooks run |
| SIGQUIT (thread dump) | works | works | works |
| Java `NullPointerException`s after .NET is loaded (the JVM raises them from SIGSEGV) | work | work (CoreCLR's handler passes signals it does not own to the JVM's) | work |

`InProcessBehaviourTest` also runs the `gsub` recursion on a Java thread with a
256 KB stack: `RuntimeHelpers.EnsureSufficientExecutionStack` sees the JVM
thread's real stack bounds on both backends, and the call fails with "C stack
overflow" before the 200-level limit.

Before the stack guard (measured on this machine with Java 21 and .NET 8.0.33),
the `gsub` recursion killed the worker process (Java got a `WorkerException` and
the pool started a new worker) and ended the whole JVM in process: SIGABRT,
exit 134 with CoreCLR, SIGSEGV, exit 139 with NativeAOT, with no `hs_err` file.

`DOTNET_GCHeapHardLimit` is read as hexadecimal. CoreCLR also accepts a `0x`
prefix; NativeAOT ignores the setting with one, which is how the uncapped
NativeAOT row above was found. In a container with a memory limit, .NET caps
its heap at 75 % of that limit by default
([GC settings](https://learn.microsoft.com/en-us/dotnet/core/runtime-config/garbage-collector#heap-hard-limit)),
and in process that limit also has to hold the Java heap.

**Signals.** CoreCLR installs handlers for SIGSEGV, SIGBUS, SIGFPE, SIGILL,
SIGTRAP, SIGINT, SIGQUIT, SIGTERM and SIGRTMIN, and ignores SIGPIPE. Its SIGTERM
handler shuts the process down through .NET and does not call the previous
handler, so the JVM exited with code 143 without running its shutdown hooks
(Spring Boot's graceful shutdown would not run). The shim saves the JVM's
SIGTERM handler before starting the runtime and puts it back afterwards; .NET's
`ProcessExit` therefore does not run on SIGTERM, which nothing here uses.
NativeAOT installs handlers only for SIGSEGV and SIGFPE and ignores SIGPIPE.
`-Xcheck:jni` reports the replaced handlers and suggests `libjsig`; with
`LD_PRELOAD=$JAVA_HOME/lib/libjsig.so` everything above behaves the same, except
that a CoreCLR stack overflow ends the JVM with SIGSEGV instead of SIGABRT.

### NativeAOT and trimming

MoonSharp registers its standard library by reflection. Before `master` gained
the interpreter's embedded ILLink descriptor (`c3fb9ca`, fix(trim): keep the
standard library when an app is trimmed), NativeAOT trimmed those methods away
and `load` failed with
`require is not available: enable CoreModules.LoadMethods`, the same failure as
in the browser; rooting the whole assembly (`TrimmerRootAssembly`) fixed it.
With the descriptor no root is needed, and the library was 5.5 MB instead of 6.6.

The build reports trim and AOT warnings, all in CLR interop code that the JSON
contract never reaches: `FrameworkClrBase` reflects over arbitrary types
(IL2075, IL2026 for `Assembly.GetTypes`), `TableConversions` builds
`List<T>`/`Dictionary<K,V>` with `MakeGenericType` and `Activator` (IL2055,
IL2067, IL3050), `ExtensionMethodsRegistry` calls `MakeGenericMethod` (IL2060,
IL3050), and `ValueTypeDefaultCtorMemberDescriptor` and `PropertyTableAssigner`
create values from a `Type` (IL2072).

### The unit suite under NativeAOT

MoonSharp's unit suite also runs as a NativeAOT executable, as a stand-in for
IL2CPP until Unity CI runs: neither can generate code at run time, both have
only the generic instantiations the build saw, and both strip the class library.
The `nativeaot-unit` job in `ci.yml` runs it:

```sh
# needs clang and zlib1g-dev; builds the suite for JIT and NativeAOT and runs both
src/TestRunners/DotNetCoreTestRunner/nativeaot.sh
```

The script fails on a NativeAOT failure that
`src/TestRunners/DotNetCoreTestRunner/nativeaot-known-failures.txt` does not
list (the list is empty), on a listed test that passes, when MoonSharp does not
detect AOT, and when the NativeAOT build finds fewer tests than the JIT build.
The test assemblies are trimmer roots, because tests are found by reflection;
the interpreter is not, so it is trimmed as an app gets it. The
`TrimDescriptorTests` are skipped there: they read the embedded
`ILLink.Descriptors.xml`, which the trimmer applies and then removes.

Every test passes under NativeAOT but for those that `AOT_SKIPLIST` in the runner's
`Program.cs` skips, each with its reason. When the suite first ran this way, 58 of 761 failed. What they found, and the fixes:

| Failures | Error | Fix |
|---|---|---|
| 20 | `'MyEnum[]' is missing native code or metadata` | Enum values come from `Enum.Parse` per name, not `Enum.GetValues(Type)`, which builds an array of the enum type. |
| 18 | `No parameterless constructor defined for type 'List<string>'` (also `List<int[]>`, `Dictionary<string, int>`) | `[DynamicDependency]` on the conversions keeps the constructors of `List<>` and `Dictionary<,>`. |
| 10 | `cannot access field GetEnumerator / TryGetValue / (indexer) of userdata<List<int>>` | `[DynamicallyAccessedMembers]` on `UserData.RegisterType` and `RegisterExtensionType` keeps the members of every type a host registers. |
| 2 | `Enumerable.Sum[Int32](..., Func`2[Int32,Int32]) is missing native code` | A generic extension overload that cannot be instantiated is skipped; `Sum(IEnumerable<int>)` and `Last<int>` still resolve. |
| 1 | `obj.M == obj.M` was false again | `[DynamicallyAccessedMembers]` on `DispatchingUserDataDescriptor` keeps the methods its override check reflects over. |
| 2 | `Assert.AreEqual` on an `IEquatable` value: NUnit calls `Type.GetInterfaceMap` | Test harness only; the tests call `Equals`. |
| 3 | `TrimDescriptorTests` | Skipped, see above. |
| 2 | Found once AOT was detected: a member's exception arrived wrapped in `TargetInvocationException` | Reflection access mode rethrows the member's own exception. |
| 1 | `NewScript_AllocatesLittle`: 166 KB per `new Script()` (90 KB under JIT) | A repeated `RegisterType` of a registered type no longer builds a descriptor to discard; the io and dynamic modules do that for every `Script`. Now about 70 KB on both. |

`PlatformAutoDetector.IsRunningOnAOT` also returned false on NativeAOT, because
its probe compiles an expression tree and NativeAOT interprets one instead of
throwing; it now reads `RuntimeFeature.IsDynamicCodeSupported` first.
netstandard2.0 does not declare the trimming attributes, so the interpreter
declares `DynamicallyAccessedMembersAttribute` and `DynamicDependencyAttribute`
internally; the trimmer matches them by name.

What NativeAOT does not prove about IL2CPP: IL2CPP keeps reflection data for
every method it keeps and, from Unity 2022.1, shares generic code across value
types, so the constructor and member failures above may never occur there.
The enum, exception and allocation fixes do not depend on the runtime.
UnityLinker keeps the members that the annotations name, at every stripping
level. That, and the suite as IL2CPP code without the engine, are in
[research/2026-12-23-il2cpp-without-unity.md](research/2026-12-23-il2cpp-without-unity.md).
No Unity player has run since the Android phone of October 2026 ([comparison](comparison-xlua-ng.md)).

### Measurements

Same machine, session and code for every column: 4-core Intel Xeon 2.1 GHz
cloud VM shared with other jobs (load average up to 6.7 during these runs),
Ubuntu 24.04, OpenJDK 21.0.12, .NET 8.0.33, this branch. Same eligibility rule
and arguments as `WorkerBenchmark`. Reproduce with
`HostBenchmark <worker|coreclr|aot|none> <fixtures dir> <cold|hot|memory>` in the
client's test sources; run one variant per JVM and one benchmark at a time.
Where two values are given, they are two separate runs. An empty JVM starts in
50 ms; Jackson's first use alone took 260–475 ms in these runs, which is why the
"JVM start to first result" row is dominated by Java, not by MoonSharp.

| Measurement | Worker | In process, CoreCLR | In process, NativeAOT |
|---|---|---|---|
| Open, load module, first call (inside a started JVM; median of 5) | 223 ms | 237 ms | 38 ms |
| ...of which starting .NET (`open`) | 27–38 ms (process spawn; .NET starts during `load`) | 70–97 ms | 1.6–2.7 ms |
| JVM start to first result, including JVM start and Jackson's first use (median of 5) | 602 ms | 625 ms | 420 ms |
| Hot call, p50 / p95 / p99, pass 1 (50,000 calls after 20,000 warm-up) | 22.1 / 55.3 / 92.5 µs; 46.4 / 74.5 / 113.2 µs | 13.0 / 31.3 / 54.1 µs; 14.7 / 32.3 / 53.1 µs | 6.0 / 11.4 / 22.8 µs; 5.8 / 10.9 / 22.3 µs |
| Hot call, p50 / p95 / p99, pass 2 (the next 50,000) | 18.9 / 52.5 / 73.9 µs; 43.5 / 66.7 / 102.0 µs | 4.4 / 9.9 / 18.8 µs; 4.3 / 7.1 / 16.4 µs | 6.7 / 11.6 / 24.9 µs; 5.2 / 9.6 / 19.1 µs |
| ...inside `ScriptHost.Invoke` (parse arguments, run), p50 | 3 µs; 6 µs | 7–10 µs in pass 1, 3 µs in pass 2 | 3–4 µs |
| Throughput, 1 / 2 / 4 / 8 Java threads, one context (or worker process) per thread, calls/s, median of 3 | 17,676 / 48,322 / 107,734 / 76,071; 30,298 / 71,182 / 59,618 / 64,778 | 185,378 / 286,335 / 303,079 / 308,676; 188,901 / 197,532 / 306,259 / 371,333 | 164,481 / 295,913 / 313,860 / 368,331; 188,673 / 254,764 / 299,077 / 263,109 |
| Peak RSS, Java heap fixed at 64 MB, 1 context, 10,000 calls (empty JVM with Jackson: 69 MB) | JVM 106 MB + worker 126 MB = 232 MB | 175 MB (95 MB right after starting CoreCLR) | 148 MB (69 MB right after loading) |
| Peak RSS, same, 8 contexts | JVM 135 MB + 8 workers 1,083 MB = 1,218 MB | 273 MB | 256 MB |
| Peak RSS after the hot benchmark, default JVM heap | JVM 220 MB + 8 workers 1,435–1,441 MB | 419–424 MB | 390–395 MB |

`WorkerBenchmark` itself, re-run in the same session: start, load and first call
median 211 ms; hot call p50 45.6 µs, p95 70.4 µs, p99 104.1 µs (6.0 µs inside
`ScriptHost.Invoke`); 8 client threads on a pool of 1 / 2 / 4 workers: 27,345 /
29,959 / 25,294 calls/s. The earlier numbers in the status section are within
that noise.

An earlier full set, taken on a quieter machine (load average 1–3.6) before this
branch was rebased onto the stack-recovery and stack-growth changes in the
interpreter, agrees: pass-2 p50 44–45 µs (worker), 4.5–4.6 µs (CoreCLR),
4.9–5.0 µs (NativeAOT); 8-thread throughput 86–100 k (worker), 390–466 k
(CoreCLR) and 328–336 k (NativeAOT) calls/s; open, load and first call 247,
236 and 41 ms.

These sets used a NativeAOT library with `MoonSharp.Interpreter` rooted whole.
After merging `master` (trim descriptor, exact int64), the unrooted 5.5 MB
library measured the same within noise: pass-2 p50 5.0 µs, open, load and first
call 34–55 ms, 1-thread throughput 179 k calls/s.

**Where an in-process call spends its time** (pass 2, p50, both runs):

| Part | CoreCLR | NativeAOT |
|---|---|---|
| Whole call: `invokeJson` to `HostResult` | 4.3–4.4 µs | 5.2–6.7 µs |
| Native call with pre-encoded arguments, raw reply (no Java JSON) | 3.7–4.6 µs | 4.4–4.5 µs |
| ...of which `ScriptHost.Invoke`: argument JSON to Lua values, run the rule | 3 µs | 3–4 µs |
| ...of which the rest: result to JSON envelope, UTF-8, transition, copy | about 1 µs | about 1 µs |
| Boundary alone: echo the 64-byte argument string (JNI, transition, UTF-8 both ways, alloc and free) | 0.2 µs | 0.2 µs |
| Java JSON: encode arguments, Jackson-parse the reply into `HostResult` | 0.4 µs | 0.4–0.7 µs |

So JSON and marshalling outside Lua take about 1.5 µs of a 4.5–5 µs call
(roughly 30 %), and the JNI crossing itself 0.2 µs. A binary protocol or
Panama would shave part of that, not change the comparison. In the worker,
about 38 of 44 µs (86 %) are outside `ScriptHost.Invoke`: pipe I/O, waking two
processes and JSON on both sides.

Reading the numbers:

- The first 50,000 CoreCLR calls still run partly on tier-0 code (tiered
  compilation promotes methods after 30 calls and a 100 ms quiet period), so
  pass 1 is three times slower than pass 2. NativeAOT is compiled ahead of time
  and is at full speed from the first call; its steady state is about the same
  as CoreCLR's or slightly slower.
- The worker's latency depends on how fast the OS wakes its processes. In one
  run, with the machine busy enough that no core went idle, it dropped to
  19–22 µs; the other runs and `WorkerBenchmark` gave 43–48 µs.
- Throughput above 4 threads cannot scale: the machine has 4 cores, and other
  jobs shared it. The worker numbers vary most (repetitions differ by up to 3×).
- Memory: CoreCLR adds about 26 MB when it starts; one busy context then brings
  the JVM to 175 MB, against 232 MB for the JVM plus one worker. Every extra
  worker costs another 125–180 MB, an extra in-process context about 15 MB.

### Recommendation: in process is a supported option, the worker stays the default

In process is about 9 times faster per call once warm (4.3–5.2 µs against
43–46 µs at the median in the typical runs; CoreCLR's first 50,000 calls take
13–15 µs). Throughput is 6–10 times higher on one thread, 3–5 times higher than
one worker per thread on 4 threads, and about 10 times higher than the pooled
setup `MoonSharpPool` gives (8 client threads on 4 workers: 25–36 k calls/s).
NativeAOT starts in 38 ms against 223 ms, and in process uses less memory as
soon as more than one worker would be needed.

The two ways a script could end or hang the JVM are now closed (table above).
Recursion through a CLR callback is a Lua error on both backends, also on a
Java thread with a 256 KB stack, where it used to end the JVM. A context with a
limit returns an `interrupted` error where an endless loop used to hold the
Java thread until the JVM exited. In-process hosting is therefore a supported
option on Linux x64, no longer an experiment, under these conditions:

1. Create every context with a time limit, an instruction limit or both
   (`ContextOptions`, see "Limits"). Without a limit, a script that never
   returns still holds its Java thread for good.
2. Cap the .NET heap with `DOTNET_GCHeapHardLimit` (hexadecimal, without `0x`
   for NativeAOT), set before the JVM starts. Without a cap, a script that
   allocates without bound grows the JVM process until the OS ends it; with
   one, it gets a `host` error and the JVM lives on. The cap covers every
   context in the process. A `memoryLimit` for each context stops the script
   that used the memory before the others notice, but it does not count
   everything, so keep the cap.
3. Use a time limit for library-heavy scripts: an instruction limit does not
   count the steps inside one library call (one `gsub` over 20 million
   characters ran 2.6–3.4 s above, before library loops checked the time
   limit; the JVM transports have not been measured again since).

Prefer the NativeAOT backend there: no .NET install, 38 ms start, full speed
from the first call and the smallest memory. Prefer CoreCLR when scripts call
registered C# types: under NativeAOT, a conversion to a collection of a value
type the app never instantiates has no native code. The error says so and what
to write, and generated bindings write it.

The worker stays the default, and this branch does not change it:

- It contains the failures nobody has probed yet. A bug in the interpreter or
  the runtime that ends .NET, such as a stack overflow on a path the guard does
  not cover, costs one worker, which the pool replaces; in process it costs the
  service. After the probes above no such case is known.
- Memory stays per process. A worker can be limited and watched on its own
  (cgroups, RSS); in process one .NET heap serves every context, so one
  script's allocation can make another context's call fail.
- It runs wherever .NET 10 runs. In process is built and tested on Linux x64
  only, needs one native library per platform and, for CoreCLR, a .NET runtime
  that the JVM finds through `DOTNET_ROOT`.

For most callers 45 µs per call is already small next to the rest of a
request. Use `InProcessMoonSharp` where latency or throughput matters and the
three conditions above hold.

## Modules

Every host creates scripts with `ScriptHost.PortableModules`: all core modules
except `io`, the `os` system calls and `debug`. Those have no browser
equivalent: creating the `io` module opens stdin, which throws
`PlatformNotSupportedException` on WebAssembly. One module set everywhere keeps
a script from passing on the server and failing in the browser. A .NET host can
still pass `CoreModules.Preset_Complete` to the `ScriptHost` constructor.

## Scripts that do not trust each other

**One context for each author.** Scripts in one context share everything: a script can replace `string.format`, set a global that a later script
reads, or decide with `package.preload` and `package.searchers` what a later `load` of the same context gets, whatever source the host passed.
An option that closes one of these ways would leave the others, so there is none. Another context has its own globals, libraries, modules and limits,
and costs little: 28 µs and 35 KB in .NET 10 on x64, without the scripts. `dispose` it when its author is done.

Load what your scripts share, such as a module of your own, into each context, before the stranger's script.

## Read-only libraries

For scripts that you do not trust `Script.CreateSandboxed()` does this and sets the limits;
[safe-scripts.md](safe-scripts.md) says which attack each one stops.

A script can replace `string.format` for every script that runs after it in the
same `Script`. A .NET or Unity host prevents that with one call:

```csharp
var script = new Script(CoreModules.Preset_SoftSandbox);
script.Globals["game"] = gameApi;      // a Table with the host's functions
script.MakeLibrariesReadOnly();        // after the host has set up its globals

script.DoString("string.format = nil");  // error: attempt to modify a read-only table
```

`MakeLibrariesReadOnly` sets `Table.ReadOnly` on every table that a global
holds (`string`, `math`, `game` above), on their metatables and on the
metatable of strings, so `getmetatable("").__index` is protected too. It is
Luau's `luaL_sandbox` for these tables. A host can set the property on any
other table.

Every write to a read-only table raises the error, and `pcall` catches it: an
assignment, `rawset`, `table.insert`, `table.remove`, `table.sort`,
`setmetatable`. Writes from C# (`Set`, the indexers, `Remove`, `Clear`,
`MetaTable`) raise the same `ScriptRuntimeException`, because C# functions that
a script calls write through them. The host sets `ReadOnly` to false, writes,
and sets it back; a script has no way to do that. What stays writable:

- The tables inside a read-only table. `package.loaded` and `package.preload`
  are two of them, since `require` writes there. (`bit32` of a Lua 5.5 script,
  which is only in `package.loaded`, is read-only.)
- `script.Globals`, so that scripts can define global functions. A script can
  therefore still give the global `string` or `print` another value, and the
  next script that uses the same globals sees it.

To protect the names as well, make `Globals` read-only and give each chunk a
globals table of its own that falls back to it (Luau's `luaL_sandboxthread`):

```csharp
script.MakeLibrariesReadOnly();
script.Globals.ReadOnly = true;

Table NewGlobals()
{
    var meta = new Table(script);
    meta["__index"] = script.Globals;
    var globals = new Table(script) { MetaTable = meta };
    globals["_G"] = globals;
    return globals;
}

script.DoString(code, NewGlobals());
```

`load` compiles a chunk for `script.Globals`, not for the globals of its
caller. With `CoreModules.LoadMethods`, which the sandbox presets leave out, set
`globals["load"] = script.Globals["loadsafe"]`, which uses the caller's.

Do not give untrusted scripts the `debug` module: `debug.setupvalue` and
`debug.getregistry` change state that no read-only table protects.

When they have `load`, leave `script.Options.BinaryChunks` at its default,
`BinaryChunks.FromScriptLoader`, or set `Refused`. The code of a dump is checked
when it is loaded ([safe-scripts.md](safe-scripts.md), "Dumps are checked"), but
a script that cannot load one needs no check.

## Memory limit

`Script.MemoryLimit` bounds the memory that the values of one script take, in
bytes. It is off (0) by default.

```csharp
var script = new Script(CoreModules.Preset_SoftSandbox);
script.MemoryLimit = 64 * 1024 * 1024;
script.Options.InterruptHandler = instructions => instructions >= 10_000_000;

try { script.DoString(code); }
catch (ScriptRuntimeException e) { Log(e.DecoratedMessage); }  // rules:(12,4-20): not enough memory

long now = script.MeasureMemory();     // what it holds, for choosing a limit
```

A script that needs more gets the error "not enough memory" where it allocates,
as in Lua. `pcall` catches it, so set an instruction or time limit too: it stops
a script that catches the error and tries again.

**What counts.** Tables, strings, functions, coroutines and their stacks,
userdata (56 bytes each, not the C# object behind it) and compiled code with its
text, by their size on 64-bit .NET. A chunk counts its string
constants and names too, and one that does not compile leaves nothing behind. The lines of a source (`SourceCode.Lines`) count from the first time a
debugger or the host reads them. These sizes are constants, so a script counts
almost the same on every runtime. Compiled code counts 36 bytes per instruction
and what the instructions refer to: with its [register code](register-code.md) a chunk
`a = 1` takes 1.9 KB and a function with two loops, 150 characters of source, 4.4 KB. Memory that the script no longer refers to does not count.
When a script has allocated as much as its limit leaves, MoonSharp walks over
everything the script can reach, adds it up, and lets the script go on if that
fits. A long-running script that only makes garbage is never stopped.

**What it costs.** Without a limit, 2 to 4% more instructions for a new small
table or a short `..`, 1 to 3% for a new function and for library functions that
make a string or move elements (`string.sub`, `table.concat`, `table.sort`), and
at most 1.2% for calls, reads, writes and arithmetic. With one, the walk as
well: 0.1 to 1 ms per MB that the script holds on .NET 8, up to 2 ms on Mono
(desktop, not measured on a phone), in one piece, each time the script has
allocated the rest of its limit. A game loop needed 0 to 2% more time while it
held up to half of its limit; a loop that does nothing but make tables needed 10
to 30% more at a quarter. So set the limit to at least four times what the
script normally holds (`MeasureMemory`). The measurements are in
[research/2026-12-23-memory-limit.md](research/2026-12-23-memory-limit.md).

**What it misses:**

- C# objects behind userdata, and script values that only C# code refers to. A struct counts, by the sizes of its fields.
- Memory that is used only while a function runs, such as a text that
  `string.gsub` builds next to its result. The compiler's syntax trees do count
  while a `load` runs, with 128 bytes per token.
- Between two walks a script close to its limit can go up to a quarter over it.
- Garbage: the .NET heap holds it until the collector runs.
- **In a Unity player, plan for three times `MemoryLimit`.** The count has the sizes of .NET. With IL2CPP a script held up to 30% more, and the heap grew to
  up to 3.3 times the limit and stayed so ([measured](research/2026-12-25-memory-limit-il2cpp.md), not on a phone).

So the limit does not replace a cap on the process. It says which script used the
memory and stops that one.

A script that is over its limit cannot run new code that allocates. To go on with
the same `Script`, clear the globals that hold the memory from C#, or raise the
limit. The stacks of a deep recursion (up to 33 MB) go when the error is caught or the call from the host ends. **Without
a limit they stay** for as long as the `Script`: a script that fails so in each frame would otherwise make them anew each time. A chunk
that a script compiles counts while something holds a function of it.

## Weak tables

A cache by game object should not keep the objects alive. In Lua that is a table with `__mode`:

```lua
local cache = setmetatable({}, { __mode = "k" })   -- "k": weak keys, "v": weak values, "kv": both
```

Here such a table holds its entries like any other until somebody asks. Then those go whose key (or value) nothing else holds, neither a script nor C#:

- **The game calls `Script.CollectWeakTablesBlocking()`** where a pause does not show: at a change of level, in a menu, on a loading screen.
- **A script calls `collectgarbage()`**. In a script without weak tables that does what it always did and does not block.

```csharp
var script = new Script();   // the one of the game
int gone = script.CollectWeakTablesBlocking();   // how many entries went
```

The name says what it costs. When there is an entry to decide about, this is one full garbage collection of the whole process, which stops the thread: 10 to 30 ms on a
desktop with 500,000 objects, longer on a phone. On top come 1 to 2 microseconds for each such entry and a walk over what the script holds, as for the
memory limit. Without such an entry there is no collection. Not in every frame, and once for each `Script` that has weak tables.

What to know:

- An entry goes by the C# object, not by the userdata that Lua sees. A destroyed `GameObject` is still an object in C#: it goes when no field of the
  game and no script refers to it.
- Strings, numbers, booleans, C# functions, and objects that C# compares by value (a `Vector3`) never make an entry go: a script can make the same key again.
- A value may refer to its own key.
- On Mono and IL2CPP a few entries can stay until a later call: their collector takes any old word on the stack for a reference, and what that object
  holds stays with it. On .NET a `collectgarbage()` in a
  script can leave the last objects that it used; they go with `CollectWeakTablesBlocking()` after the script has returned. In a script with `__mode` the place on
  the stack that calls from C# used is overwritten each time that they have run 1,000 instructions, so the objects of a level that `endLevel()` drops go
  when the next call collects. In the editor (Mono) they can wait for a later collection, when a short call used one of them just before. Do not wait in
  a loop until a certain entry is gone.
- Entries that stay keep their place in `pairs`, and a loop over the table may collect.
- With a memory limit a weak table counts in full, since it holds its entries until then, and 64 bytes more than another table. While it lets go it takes about
  150 bytes for each entry to decide about, which the limit does not count.
- `collectgarbage()` in a script with weak tables counts as 100,000 instructions and what it walks over. With a `TimeLimitMs` it stops before the first
  entry goes when the time is over: 2,000,000 entries take 1.5 s on a desktop, so call `CollectWeakTablesBlocking()` for so many.
- When only C# holds a function that uses the table (a handler of an event), give the metatable its `__mode` before `setmetatable`, as above. Set later, it is not
  seen there.

## Reloading scripts

`load` with an existing id replaces the module, and the next `invoke` uses the
new code. The old code goes with the next garbage collection, unless something
still holds a function of it, such as a global. What the old version left in
globals stays. For a clean start, dispose the context and load the new version
into a fresh one. A context per published script bundle works well.

## Precompiled scripts

`moonsharp-host compile rules.lua -o rules.luac` compiles a chunk to MoonSharp's
binary format (`Script.Dump`) with source locations, so runtime errors still
name the line. Compiling at publish time moves syntax errors out of the clients
and parsing off their start-up; the bytecode is still interpreted.
`moonsharp-host run rules.luac` runs it. A .NET or Unity host loads the file
with `Script.LoadFile` or `LoadStream`.

A context created with `allowBytecode` (`new ScriptHost(new ScriptHostOptions { AllowBytecode = true })`,
`"allowBytecode": true` in the worker's `create`, `ContextOptions.withAllowBytecode(true)`
in Java, `createContext({ allowBytecode: true })` in the browser) takes a dump
as text in every operation that takes source (`validate`, `load`, `run`):
`MoonSharp_dump_b64::` followed by the file in base64, the form of
`string.dump`. Without the option, which is the default, such a text is refused
with the syntax error "attempt to load a binary chunk (mode is 't')": the hosts
exist to run text that other people wrote, and such text is source. The code
of a dump is checked when it is loaded ([safe-scripts.md](safe-scripts.md),
"Dumps are checked"); its names and line numbers are whatever the file says.

`moonsharp-host test --bytecode` runs the whole corpus this way (its contexts
set the option), so CI shows
that compiled and source chunks give the same results, error lines included.
Load only dumps you built: the format changes with the MoonSharp version, and a dump of another version is
refused. The code of a dump is checked when it is loaded ([safe-scripts.md](safe-scripts.md), "Dumps are
checked"), but the check is new and the option stays off by default. So a script in a `ScriptHost` cannot `load` a dump, with or
without the option (`Script.Options.BinaryChunks` is `Refused`, and
`FromScriptLoader` with the option); only the host can bring one, through the
operations above.

## Browser notes

- To try it, build the playground and serve it. A page that is opened as a file cannot start the runtime.

  ```sh
  cd src/Hosting/browser
  dotnet workload install wasm-tools --version 10.0.402
  npm ci && npm run build && dotnet publish -c Release
  node test/serve.mjs bin/Release/net10.0/publish/wwwroot ../fixtures   # http://127.0.0.1:8080/
  ```
- The build trims `MoonSharp.Interpreter` like any other assembly. MoonSharp
  registers its standard library through reflection; the interpreter's
  embedded `ILLink.Descriptors.xml` keeps those methods, which trimming would
  otherwise remove (`string`, `table` and `require` came back nil). The whole
  corpus passes on the trimmed build in all three browsers.
- The worker script listens with `addEventListener("message")`. The .NET runtime
  replaces `self.onmessage` inside a Web Worker, so a handler assigned to
  `onmessage` never runs.
- Pass 64-bit IDs as strings. For raw JSON text use `invoke(module, fn, { json })`
  and `runJson(chunk, source, inputJson)`.
- `runtime.createContext({ lua: "5.2", int64: true })` creates a context with the int64 and
  uint64 modules, `{ luau: true }` one with Luau's syntax, `{ lua: "5.5" }` a Lua 5.5 context, `{ allowBytecode: true }` one that takes dumps as text; `instructionLimit`, `timeLimitMs` and `memoryLimit` set the limits. A script
  on the page's main thread blocks the page until it returns, so set a limit
  there, or run it in the Web Worker (`WorkerClient.createContext(options)`).
  The playground uses a 5 s time limit and a 64 MB memory limit. Its button Run runs a script as it is, and a switch turns on
  Luau's syntax. Its editor is Monaco, which the page loads once the runtime is ready (0.8 MB brotli); the package has no part of it. `npx tsc -p tsconfig.json`
  alone builds the package and a playground with a plain text box.
  [browser-editor.md](browser-editor.md) says how to have such an editor, with completion and tests, in a page of your own.

## Two browser builds

The browser package comes in two builds with the same TypeScript API and the
same file names outside `_framework` (owner decision, ROADMAP.md, 2026-10-29):

| Build | Command (in `src/Hosting/browser`) | Published page | For |
|---|---|---|---|
| Interpreter (default) | `dotnet publish -c Release` | `bin/Release/net10.0/publish/wwwroot` | most pages: short rules and client logic, where the first load matters most |
| AOT | `dotnet publish -c Release -p:RunAOTCompilation=true` | `bin/Release-aot/net10.0/publish/wwwroot` | pages that run heavy scripts after loading and accept a slower first visit |

Run `npm ci` and `npm run build` first; both builds need the
`wasm-tools` workload ("Browser budget" below). `RunAOTCompilation` is the
SDK's own switch, so no project-specific name is needed. With it, the project
uses `bin/Release-aot` and `obj/Release-aot`, so the two builds never share
intermediate files and can be published one after the other in any order. Two
clean publishes of each gave identical files. Here the interpreter publish
takes about 30 s and the AOT publish about 75 s.

Choose by measurement: if a page's own scripts run long enough that 2.6-6x
faster Lua saves more time than the extra 1.07 MB of download costs on its
users' network, take the AOT build. On slow 4G the extra download costs about
5 s on a first visit (the cache serves later visits); on a fast connection
it is a fraction of a second.

To switch, a page points at the other build:

- serve the other `wwwroot` folder (nothing in the page changes), or
- keep the page and point the API at the other build's files:
  `createMoonSharp("<aot wwwroot>/_framework")` on the main thread, and
  `WorkerClient.start("<aot wwwroot>/js/worker.js")` for the Web Worker (the
  worker loads `../_framework` relative to its own script). Both were checked
  in Chromium with the AOT folder served under the interpreter build's page
  (`cross.mjs` in the same folder).

One page should start one runtime; loading both builds into the same page was
not tested.

Measured on 2026-12-25 at `71f1f9c8` with the repaired trimming (see "What each
shipped option does") on a 4-core cloud VM, SDK 10.0.402 with workload set
10.0.402, headless Chromium 159 (`test/budget.mjs`, median of 5 cold loads):

| | Interpreter | AOT |
|---|---|---|
| Bytes, brotli (19 files before the runtime is ready) | 1,279,137 | 2,573,125 |
| Bytes, raw | 3,990,502 | 10,821,974 |
| Desktop start | 286 ms (272-309) | 261 ms (245-311) |
| Chromium emulating slow 4G and a 4x slower CPU | 7.8 s | 13.8 s |
| Phone model (6 round trips, bytes at 1.6 Mbit/s, 4x start) | 8.1 s | 14.2 s |
| CI budget, bytes brotli (`budget.json`) | 1,330,000 | 2,680,000 |

Once its files are there, the AOT build starts about 25 ms faster on the
desktop, within the spread of the runs. On slow 4G the download dominates.

Bytes brotli per file (file names without their fingerprint):

| File | Interpreter | AOT |
|---|---|---|
| `dotnet.native.wasm` | 449,588 | 1,996,608 |
| `System.Private.CoreLib.wasm` | 381,536 | 276,182 |
| `MoonSharp.Interpreter.wasm` | 274,574 | 141,982 |
| `dotnet.runtime.js` | 47,847 | 47,847 |
| `dotnet.native.js` | 25,648 | 25,919 |
| `System.Runtime.Numerics.wasm` | 25,299 | 17,451 |
| `System.Runtime.InteropServices.JavaScript.wasm` | 15,819 | 12,519 |
| `System.Linq.wasm` | 14,699 | 14,549 |
| `dotnet.js` | 11,810 | 11,791 |
| `MoonSharp.Hosting.wasm` | 11,076 | 8,076 |
| `System.Console.wasm` | 6,451 | 5,860 |
| `MoonSharp.Hosting.Browser.wasm` | 4,035 | 3,586 |
| `System.Collections.wasm` | 3,329 | 3,329 |
| page: `index.html`, `playground.css`, `js/*.js` | 7,426 | 7,426 |
| **Total** | **1,279,137** | **2,573,125** |

Since 2026-10-29 (1,126,768 and 2,199,293 bytes) the download grew by 152 KB and 374 KB. 141 KB of the 152 are the
interpreter, 133 KB then: its IL went from 173 to 420 KB. The loop, the calls and the coroutines of the two engines are 77 KB of
that, the compiler to register code 16 KB, the check of bytecode before it runs 21 KB, and the library of Lua 5.5 about 15 KB.

The assemblies of the AOT build keep their raw size, but the SDK strips the
IL of compiled methods (`WasmStripILAfterAOT`, on by default), so they
compress better.

Script speed, the same page and harness, median of 5 runs after a warm-up, ms
(µs for the invoke). The Lua sources are the `fib_recursive`,
`string_pattern` and `table_hash_set_get` cases of
`src/DevTools/Benchmarks/LuaWorkloads.cs` with smaller counts, run through
`createContext().run()`; the invoke is the smoke test's cached
`eligibility` call with JSON arguments (`speed.mjs` in
[src/DevTools/Research/Browser](../src/DevTools/Research/Browser/README.md)):

| Workload | Chromium 153 interpreter | AOT | Firefox 155 interpreter | AOT | WebKit 26.6 interpreter | AOT |
|---|---|---|---|---|---|---|
| `fib_recursive`, 2,000 × fib(12) | 648 | 214 (3.0x) | 1,179 | 278 (4.2x) | 576 | 194 (3.0x) |
| `string_pattern`, 10,000 | 292 | 64 (4.6x) | 505 | 83 (6.1x) | 306 | 56 (5.5x) |
| `table_hash_set_get`, 100,000 | 143 | 53 (2.7x) | 196 | 74 (2.6x) | 125 | 47 (2.7x) |
| Cached `invoke` with JSON, µs per call | 27.8 | 8.6 (3.2x) | 49.6 | 11.8 (4.2x) | 26.4 | 7.9 (3.4x) |

CI (`hosting.yml`) publishes both builds, each in a job of its own, and runs the
whole corpus, the Web Worker check and the time zone check on each in Chromium,
Firefox and WebKit beside each other, then the first-load budget for each with
its own entry in `budget.json`.

## Browser budget

The owner's target: the first load takes under 5 s on a mid-range phone over
slow 4G (ROADMAP.md, decisions). On 2026-10-29 the owner accepted the load of
the day for now and asked for a native relink before measuring again.
`src/Hosting/browser/budget.json` turns the target into numbers, and
`test/budget.mjs` measures one published build in headless Chromium with an
empty cache (`node test/budget.mjs <wwwroot> ../fixtures interpreter|aot`; CI
runs it last in `hosting.yml` for both builds and writes the tables to the job
summary). Each build has its own entry in `budget.json`; going over it is a warning
in the job summary, never a failure:

- **Bytes**: every file the page fetches before the runtime is ready (19 files),
  counted as the `.br` file `dotnet publish` writes next to it, which is what a
  production server sends. Checked against the entry.
- **Desktop start**: navigation to a usable runtime (`window.moonsharp`), median
  of 5 runs. Checked against the entry.
- **Desktop first paint**: the page is drawn, and the editor usable, while the
  runtime downloads. Reported.
- **Phone model**: 6 round trips of 150 ms + bytes at 1.6 Mbit/s + 4 × desktop
  start. 150 ms, 1.6 Mbit/s and the 4× CPU factor for a mid-tier phone are what
  Lighthouse and Chrome DevTools call slow 4G
  ([Lighthouse throttling](https://github.com/GoogleChrome/lighthouse/blob/main/docs/throttling.md)).
  The round trips are DNS, TCP, TLS, `index.html`, the module graph with
  `dotnet.js` (preloaded by `index.html`), then the runtime scripts,
  `dotnet.native.wasm` and the assemblies together. Reported.
- **Slow-4G emulation**: one cold load in Chromium with DevTools network
  throttling (150 ms, 1.6 Mbit/s) and 4× CPU throttling, files sent as brotli.
  It needs no assumption about the request chain, but leaves out DNS, TCP and
  TLS (add 0.45 s). Reported.

### Measurements

Measured on 2026-10-29 in headless Chromium 153 on a 4-core VM at load
average 1–2, SDK 10.0.402 with workload set 10.0.402 (runtime 10.0.13,
Emscripten 3.1.56). Each row is a separate publish. Desktop start is the median
of 5 cold loads; it moves by about ±30 ms between runs, so differences below
that are noise.

| Build | Bytes, brotli | `dotnet.native.wasm` | Desktop start | Slow-4G emulation |
|---|---|---|---|---|
| `next` before this work, prebuilt runtime | 1,777,440 | 976,249 | 312 ms | 10.2 s |
| Relinked (`WasmBuildNative`) | 1,281,473 | 468,247 | 306 ms | 7.8 s |
| Relinked, `EmccLinkOptimizationFlag=-Oz` | 1,272,677 | 459,545 | 318 ms | 7.8 s |
| Relinked, `InvariantTimezone=true` | 1,213,982 | 417,367 | 305 ms | 7.5 s |
| Relinked, `WasmEnableSIMD=false` | 1,258,030 | 465,613 | 290 ms | 7.6 s |
| Relinked, `WasmEnableExceptionHandling=false` (turns SIMD off too) | 1,257,540 | 463,858 | 305 ms | 7.7 s |
| Relinked, `DynamicCodeSupport=false` | 1,123,477 | 460,370 | 300 ms | 7.0 s |
| Relinked, `RunAOTCompilation=true` | 2,694,066 | 2,091,079 | 301 ms | 14.9 s |
| Relinked, `DynamicCodeSupport=false`, `WasmNativeDebugSymbols=false` | 1,095,321 | 449,796 | 304 ms | 6.9 s |
| The same with the preloads in `index.html` (**shipped**) | 1,095,488 | 449,796 | 302 ms | 6.5 s |
| Shipped, `WasmEnableSIMD=false` | 1,071,847 | 446,868 | 285 ms | 6.4 s |

The shipped build against `next`: 682 KB brotli less (−38%), 10.2 s → 6.5 s
emulated, phone model 11.1 s (with the 9 round trips counted then) → 7.3 s, first paint 0.4 s emulated in both. The
desktop start did not change measurably. What is left: `dotnet.native.wasm`
450 KB, `System.Private.CoreLib` 373 KB, `MoonSharp.Interpreter` 129 KB, the
runtime scripts 86 KB (`dotnet.runtime.js` 48 KB, `dotnet.native.js` 26 KB,
`dotnet.js` 12 KB), then 6 small assemblies and the page.

What each shipped option does:

- **`WasmBuildNative`** (Release only) relinks `dotnet.native.wasm` with
  Emscripten so it keeps only what this app calls. It needs the `wasm-tools`
  workload: `dotnet workload install wasm-tools --version 10.0.402`, the
  workload set that matches the SDK in `mise.toml`, as `hosting.yml` does.
  Without the workload a Release build stops with NETSDK1147 instead of
  shipping the prebuilt runtime. A relink takes about 20 s.
- **`DynamicCodeSupport=false`** makes the interop descriptors use reflection
  (`_MOONSHARP.is_aot` is true, MIGRATING.md). The interpreter's
  `ILLink.Substitutions.xml` then lets the trimmer drop the expression-tree
  accessors, and with them `System.Linq.Expressions` (112 KB) and CoreLib's
  emit support (37 KB). Eight members pull that assembly in, and one that the
  file does not name brings it back: from 2026-12-24 to 25 three new setters
  did, 112 KB in the interpreter build, 244 KB in the AOT build and 566 KB in
  the NativeAOT library. The smoke test fails now when the assembly is in a
  build, and `TrimDescriptorTests` checks that the names in the file exist. The same switch takes 646 KB off the NativeAOT library
  for Java (4,883,480 → 4,237,864 bytes).
- **`WasmNativeDebugSymbols=false`** (Release only): the relinked
  `dotnet.native.js` keeps its comments and the wasm its name section
  otherwise, 28 KB. A native crash then shows function indexes, not names.
- **Preloads**: `index.html` lists the module graph and `dotnet.js` as
  `modulepreload`, so they load with the page instead of one after another.
  The runtime files start two round trips earlier (774 → 444 ms emulated). The
  fingerprinted runtime files cannot be listed by hand; the SDK's
  `OverrideHtmlAssetPlaceholders` preloads only `dotnet.js` and renames it,
  which breaks `createMoonSharp()` and the Web Worker, so it is not used.
- **Buttons**: the page is drawn about 0.4 s into the emulated load and the
  editor works during the download; the buttons stay disabled until the
  runtime is ready instead of throwing.

Rejected:

- **`InvariantTimezone`** (−67 KB) drops the time zone data, and `os.date`
  without `!` then returns UTC instead of the browser's local time. That
  changes what scripts see; the owner keeps it off (ROADMAP.md, 2026-10-29). The smoke test now runs in
  the Asia/Tokyo zone and fails with it on.
- **`WasmEnableSIMD=false`** (−23.5 KB, and older Safari versions would run the
  page). Chromium showed no difference, Firefox ran string-keyed table work
  4–7% slower in 3 rounds (table writes and reads with string keys: 220–228
  against 212–218 ms; string concatenation: 71–74 against 68 ms).
- **`WasmEnableExceptionHandling=false`** turns SIMD off with it, and the
  JavaScript-based exception handling it falls back to is slower.
- **`-Oz` linking** (−8.8 KB): recursive Lua calls ran about 4% slower (fib:
  671 and 676 against 640 and 656 ms).
- **Globalization**: the package already uses `InvariantGlobalization`, so no
  ICU data ships; `HybridGlobalization` and ICU subsets only apply to apps
  that load culture data. The interpreter is culture-invariant: the smoke test
  runs the corpus with a Turkish locale in all three browsers, 248/248.
- **Streaming instantiation** is already on when the server sends
  `application/wasm`, as `serve.mjs` does. Sending `application/octet-stream`
  instead, which makes the runtime fall back to an array buffer, gave the same
  times (6.59–6.67 s against 6.63–6.69 s emulated): the transfer dominates.
- **Deferring the runtime** until the first click would move the first result
  later, not earlier. The page already draws before the runtime starts.
- **Partial AOT**: the documented route is a profile (`WasmAotProfilePath`).
  Interpreting every assembly except CoreLib and MoonSharp through an internal
  SDK item still gave 2,329,849 bytes (CoreLib must be compiled), so it was
  not pursued.

### AOT: first measurement

`RunAOTCompilation=true` compiles the IL to WebAssembly ahead of time. Lua
workloads from `src/DevTools/Benchmarks/LuaWorkloads.cs` with smaller counts,
median of 5 after a warm-up, Chromium 153, ms:

| Workload | Interpreter (`next`) | Interpreter (shipped) | AOT |
|---|---|---|---|
| `fib_recursive`, 2,000 × fib(12) | 606–662 | 628–660 | 201–203 |
| `int_math`, 200,000 | 42–44 | 44 | 25 |
| `float_math`, 200,000 | 80–84 | 85 | 46 |
| `table_hash_set_get`, 100,000 | 135–143 | 139–141 | 53–54 |
| `string_concat`, 50,000 | 46–48 | 45–50 | 20 |
| `string_format`, 50,000 | 100–103 | 94–99 | 30–32 |
| `string_pattern`, 10,000 | 294–301 | 282–285 | 53 |
| `table_sort`, 200 × 256 | 108–111 | 105 | 30–32 |
| `closure_create_call`, 100,000 | 108–112 | 103–110 | 30–31 |
| Cached `invoke` with JSON, µs per call | 37–40 | 39–42 | 9.3–10.1 |

AOT ran Lua 1.7–5.6× faster and doubled the download (2.69 MB, 14.9 s
emulated against 7.8 s for the same build without AOT). That AOT build was the
relinked runtime with `RunAOTCompilation=true` and no other option; with
`DynamicCodeSupport=false` and `WasmNativeDebugSymbols=false` it is 2.20 MB.
The owner chose to ship it as a second build; the current numbers are in "Two
browser builds" above.

### The 5 s target

It stays out of reach under slow 4G. The interpreter build's download alone takes 6.2 s at
1.6 Mbit/s; within 5 s the model leaves 440 KB brotli for everything with a
0.5 s desktop start, and the relinked `dotnet.native.wasm` is 450 KB by itself.
CI warns above the measured state plus a 4% margin (1,330,000 bytes) and keeps the
desktop start reference at 1,500 ms until CI runners have a record. The levers
that remain need the owner: a faster network assumption, a
cached runtime for repeat visits, or a smaller engine for the web.

## Status

The record of 2026-10-28 and 29, on a 4-core Intel Xeon 2.1 GHz cloud VM, Ubuntu 24.04. The corpus has 464 cases since, all pass on
.NET 10 (2026-12-25), and CI runs them on every host.

| Check | Result |
|---|---|
| Conformance corpus, 245 cases in 10 suites (2026-10-28, `mise.toml` tools, branch `feat/hosting-hardening`): `dotnet`, `dotnet-bytecode`, .NET with invariant globalization and with `tr_TR`, Chromium 153, Firefox 155 and WebKit 26.6 (Playwright 1.63, main thread), Java 17 worker, CoreCLR 8.0.32 and NativeAOT in process | 245/245 on each; every known-failures file is empty |
| Conformance corpus, 248 cases (2026-10-29, branch `perf/browser-size`): Chromium 153, Firefox 155 and WebKit 26.6 with a `tr-TR` locale and the Asia/Tokyo zone, `dotnet`, `dotnet-tr-TR`, Java worker, CoreCLR and NativeAOT in process | 248/248 on each |
| Conformance corpus, .NET with `LANG=tr_TR.UTF-8` | all pass since numbers convert to text without the process culture; earlier 223/225 (`1.5 .. ''` gave `1,5`) |
| Shared fixtures, .NET 8 CLI | 24/24 under `C.UTF-8`, `tr_TR`, `de_DE` and invariant globalization |
| Shared fixtures, headless Chromium 153 (Playwright 1.63), main thread | 24/24 |
| Web Worker path, Chromium, Firefox and WebKit | pass (eligibility call, 2^53 + 1 rejected, instruction limit) |
| Conformance corpus, 248 cases (2026-10-29, branch `feat/browser-aot-build`): interpreter and AOT builds, each in Chromium 153, Firefox 155 and WebKit 26.6 with a `tr-TR` locale and the Asia/Tokyo zone, plus the Web Worker and time zone checks | 248/248 on each; both checks pass |
| Shared fixtures, Java 21 through the worker | 24/24, plus 6 worker behaviour tests |
| Shared fixtures, Java 21, in process through CoreCLR 8.0.33 (hostfxr + JNI) | 24/24, plus 10 in-process behaviour tests |
| Shared fixtures, Java 21, in process through NativeAOT (.NET 8) | 24/24, plus 10 in-process behaviour tests |
| MoonSharp unit tests compiled with NativeAOT (first run, before the fixes in "The unit suite under NativeAOT") | 680/732; 49 failures were CLR interop, 3 are descriptor tests that cannot pass when trimmed |
| Spring Boot 4.1 sample over HTTP | 4/4 |
| Fixtures on .NET (default culture and invariant globalization), Chromium, the Java worker, CoreCLR and NativeAOT in process, and the Spring Boot sample, rerun with the `mise.toml` tools (SDK 10.0.402, .NET 8.0.32, Temurin 17.0.20.1, Maven 3.10.0, Node 24.22.1, CMake 4.4.4) | all pass |
| iOS Safari, Android Chrome, desktop Safari | not run; Playwright's WebKit build on Linux stands in for Safari's engine, not for Safari on a device |
| Unity Editor, iPhone | not run (no Unity licence or devices here); an older state ran on one [Android phone](comparison-xlua-ng.md) in October 2026 |
| Windows/macOS hosts | not run |

Browser download: see "Browser budget". Cached `invoke` from JavaScript,
including JSON in both directions, 20,000 calls after 2,000 warm-up on a shared
machine: 62–88 µs in Chromium, 117–135 µs in Firefox, 54–89 µs in WebKit.

Java worker (Java 21, .NET 8 worker, eligibility rule from the fixtures):

| Measurement | Result |
|---|---|
| Start process, load module, first call | median 227 ms (min 200, max 448, n=5) |
| Hot call, one worker, sequential (n=50,000) | p50 45.5 µs, p95 71.8 µs, p99 114.4 µs |
| ...of which inside `ScriptHost.Invoke` (parse arguments, run) | p50 6.0 µs, p99 19.0 µs |
| Throughput, 8 client threads, pool of 1 / 2 / 4 workers | 16,180 / 31,941 / 40,455 calls/s |

Most of a hot call is pipe I/O and JSON, not Lua. Reproduce with
`WorkerBenchmark` in `src/Hosting/java/client/src/test`. The in-process
variants remove the pipe; their numbers, a re-run of these in the same session
and the reasons the worker stays the default are under
"Java: in process".
