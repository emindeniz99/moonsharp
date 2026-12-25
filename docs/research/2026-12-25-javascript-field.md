# JavaScript for Unity: the whole field

On 2026-12-25, on `batch/2026-12-25-h`. The question: is there an engine to take, for iPhones and Android phones (IL2CPP, no code made at run time),
before we make or fork one in C#? It continues [js-family.md](landscape/js-family.md) of October. Marks: [C] read in the source or measured here,
[S] the makers' or another page's claim, [U] not confirmed. "No JIT" means: no machine code made at run time.

## Answer

1. **We had not looked at every alternative, and the ones we missed are the most important.** Since October three engines in pure C# have appeared
   that claim all or nearly all of test262, are faster than Jint by their own numbers, and work without a JIT:
   [Jaunt](https://github.com/AIDotNet/Jaunt), [OneEcma](https://github.com/recursive-ai-oss/oneecma-csharp) and
   [Meziantou's](https://github.com/meziantou/Meziantou.Framework). All have licences that allow a fork. An engine of our own would
   first have to pass the tests that they say they pass already.
2. **None of them runs in Unity today.** All target .NET 10. Nobody has published a run under IL2CPP [U].
3. **The bar is native, and on an iPhone it is free.** Apple's own JavaScriptCore is in every iPhone, adds nothing to the app, and without its JIT
   took 0.69 of our Lua's time here. V8 without a JIT took 0.58.
4. **What a C# engine can give that PuerTS with QuickJS does not is safety and simplicity, not speed or size.** See [the last part](#what-a-c-engine-would-give).

5. **There is a fifth way:** QuickJS compiled to WebAssembly and that translated to C# before the build. It has been done for .NET. I expect two to
   three times the time of QuickJS itself, which would still be far ahead of Jint ([below](#quickjs-by-way-of-webassembly)).
6. **Running `.ts` files is a small addition** where types are only skipped, and two of the three engines do it already
   ([below](#running-typescript-directly)).

**Advice:** before a line of our own, port Jaunt and OneEcma to `netstandard2.1` in a throw-away branch and run `games.js` as IL2CPP code. If one of
them comes near QuickJS there, fork it. If neither does, that says what a new engine must do differently. I expect days, not weeks, for each [U].

## 1. Engines in C#

GitHub's search failed all day (HTTP 502), so this list comes from NuGet's search, web search and other projects' pages. **There may be more.**
Read at the head of each repository on 2026-12-25; dates and authors from `git log`; nothing of theirs was run.

| Engine | Licence | First and last commit, authors | How it runs | test262, by its makers | Targets | Under IL2CPP |
|---|---|---|---|---|---|---|
| **[Jaunt](https://github.com/AIDotNet/Jaunt)** 1.0.8 | MIT | 2026-11-06 to 12-24, 179 commits, nearly all by one | register bytecode; a JIT only in a package of its own | 100,167 of 100,169 runs without `staging` [S] | net10.0 | [U]. NativeAOT is a gate of its CI [S]. 470 lines with `Unsafe.`, which our rules forbid [C] |
| **[OneEcma](https://github.com/recursive-ai-oss/oneecma-csharp)** 1.5.0 | MIT or Apache-2.0 | 2026-10-26 to 12-24, 739, one | stack bytecode; hot code to IL where the runtime allows it | 51,124 tests pass, 0 fail, 892 skipped [S] | net10.0 | [U]. NativeAOT supported [S]. Safe C# only, as our rules ask: its project file forbids `unsafe`, and it has no `Unsafe.` [C] |
| **[Meziantou's engine](https://github.com/meziantou/Meziantou.Framework)** 1.0.21 | MIT | 2026-10-20 to 12-25, one | bytecode; hot functions to IL where allowed | 102,576 of 102,762 runs [S] | net10.0, net11.0 | [U]. NativeAOT compatible [S]. Some `unsafe` and `Unsafe.` [C] |
| [Okojo](https://github.com/akeit0/okojo) 0.2.0-preview.2 | MIT | 2026-04-10 to 11-19, 567, one | register bytecode, no JIT | "100%" but for legacy, direct `eval` and `with` [S] | net10.0 | [U]. 540 lines with `Unsafe.` [C] |
| [Asynkron.JsEngine](https://github.com/asynkron/Asynkron.JsEngine) | MIT | 2025-11-07 to 2026-07-16, 5,611 | four ways side by side: two bytecodes, statements, and the tree as the last resort | "not claiming full" [S] | net10.0 | [U]. No commit for five months; "vibe-coded", says the zoo |
| [FenJS](https://github.com/FENBROWSER/fenbrowser), in a browser | MIT | 2026-04-16 to 12-09, one | register bytecode; an IL JIT, off by default | 52,664 of 53,751 [S] | net10.0 | [U]. No package of its own on NuGet |
| [Starling.Js](https://github.com/voltern-org/starling), in a web engine | Apache-2.0 | 2026-05-11 to 12-19, one and agents | bytecode; an IL JIT for loops | not found | net11.0 | [U] |
| [Jint](https://github.com/sebastienros/jint) 4.18.2 | BSD-2 | 2013 to 12-24, 1,849 commits in 2026, a team | walks the tree | 103,664 of 103,750 [S] | also netstandard2.0 and 2.1 | **yes**, [on a phone](2026-12-25-engines-on-a-phone.md#javascript-and-compilers-at-run-time) [C] |
| [NiL.JS](https://github.com/nilproject/NiL.JS) 2.6.1725 | BSD-3 | 2013 to 11-22, 21 commits in 2026 | walks the tree | not found | also netstandard2.1 | [U]. Six files call `Compile()` of an expression tree [C] |
| [Topaz](https://github.com/koculu/topaz) 1.4.1 | MIT | last 2024-11-14 | walks the tree, a part of the language | none | net6.0 to 9.0 | [U] |
| [YantraJS](https://github.com/yantrajs/yantra) 1.2.515 | Apache-2.0 | 2020 to 12-01, 228 commits in 2026 | compiles to IL | not found | netstandard2.0 | no: it makes code at run time |
| [Jurassic](https://github.com/paulbartrum/jurassic) 3.2.9 | MIT | last 2025-02-04 | compiles to IL, ES5 | not found | netstandard2.0 | no, as above |
| [SharpTS](https://github.com/nickna/SharpTS) 1.0.12 | MIT | 2026-01-03 to 12-24 | TypeScript: walks the tree, or compiles to IL ahead of time | not found | net10.0 | [U] |
| [JROC](https://github.com/tomacox74/js2il) 0.12.41 | Apache-2.0 | last 12-22 | compiles JavaScript to a .NET assembly | not found | net10.0 | only what is compiled before the build [U]; no code from a server |

[javascript-zoo](https://github.com/ivankra/javascript-zoo) describes 139 engines ([data](https://zoo.js.org/engines.json), read 2026-12-25). In C# it has beside these IronJS, JANET,
MuscalietJS and JScript .NET, all dead, and [Hako](https://github.com/6over3/hako), which is QuickJS in WebAssembly. It has none of the first three rows.

**Ports.** I found no port of QuickJS, Boa or goja to C# [U]. Forks of Jint: IridiumJS (last 2018), GScript (2024), js4cs (2024), and two old ones for
Unity, [unity-jint](https://github.com/splhack/unity-jint) and [thegoldenmule/jint](https://github.com/thegoldenmule/jint) (not read). MoeJS, which
Jaunt compares itself with, is written in Go.

**Speeds, all by the makers and not checked:**

- Jaunt as NativeAOT code on an Apple M4 against QuickJS 2026-06-04: QuickJS takes 1.49 times as long over 53 programs
  ([README](https://github.com/AIDotNet/Jaunt#performance), 2026-11-10). If that held under IL2CPP, it would be the engine to beat. But Jint
  takes 4.6 times our time on .NET and 9.8 times as IL2CPP code, so a good number elsewhere can halve in Unity.
- OneEcma without IL ("friendly mode") takes 0.22 to 1.09 of Jint's time on small programs. The 0.28 on large programs that it is proud of is with IL,
  which a phone does not have ([benchmarks](https://github.com/recursive-ai-oss/oneecma-csharp/blob/main/docs/benchmarks.md)).

**What stands between them and Unity.** Unity 7 brings .NET 10 to the editor and desktop players, but
[phones stay on IL2CPP](../unity7.md). A DLL may be written in new C#, so the language version is no obstacle. What Unity 2021.3 to 6 lack is in the
runtime and library: `ref` fields, `[InlineArray]`, `FrozenDictionary`, `Int128`, `SearchValues`. A search of the text finds each of these in few
places (OneEcma: no `ref` fields, one `[InlineArray]`, and `Int128` only in `Temporal` and one file for numbers, as a
[closer reading](2026-12-25-oneecma.md) showed; Jaunt: 4 matches for `ref` fields and 9 for `[InlineArray]`, not read closely) [C]; what else breaks only a build shows.
Generic virtual methods and structs as type arguments work but grow the program. OneEcma's DLL has 12.9 MB, with the locale data of `Intl`, which a
game would leave out; Jaunt's 1.8 and Jint's 2.7 [C].

**The risk is the same in all three:** weeks old, one author each, 60,000 to 120,000 lines that nobody else has read.

## 2. Native engines

test262 is the run of [test262.fyi](https://test262.fyi) of 2026-12-25, 54,111 tests, of its data file [C]. It counts `Temporal` (4,628) and `Intl` (3,436)
as failures of the engines that leave them out: over `language` alone QuickJS, QuickJS-ng, XS and Boa all have 98%.
Sizes are the arm64 library for Android from the package named, stripped, and after `gzip -9` [C]. Nothing was built for this.

| Engine | Licence | Last work | test262 | arm64 library, MB | iOS | In Unity |
|---|---|---|---:|---|---|---|
| [QuickJS](https://bellard.org/quickjs/) 2026-06-04 | MIT | 2026-12-16 | 98.8% | 1.26 / 0.51 (unity-jsb of 2022) | yes | unity-jsb, no release since 2022 |
| [QuickJS-ng](https://github.com/quickjs-ng/quickjs) 0.19.0 | MIT | 2026-12-23 | 83.4% | 0.96 / 0.45 (OneJS), 1.26 / 0.58 (ReactUnity) | yes | **PuerTS, ReactUnity**; OneJS uses "QuickJS" |
| [Hermes](https://github.com/facebook/hermes) 260318099.0.9 | MIT | 2026-12-24 | not listed | 2.62 / 1.10 | yes | none found |
| [PrimJS](https://github.com/lynx-family/primjs) 4.3.0, a QuickJS with a faster interpreter and a tracing collector | Apache-2.0 | 2026-12-25 | not listed; "ES2019" [S] | 2.51 / 0.97 | yes [S] | none found |
| [V8](https://v8.dev), `--jitless` on iOS | BSD-3 | alive | 97.7% | 13.6 / 4.7 (npm, 2023); 15.9 / 5.7 in PuerTS 2.2.2 | yes, interpreter | PuerTS, [ZenTS](https://github.com/focus-creative-games/zen-ts) (Windows only so far [S]) |
| JavaScriptCore of iOS | part of iOS | with iOS | 98.7% (current WebKit) | **0** | yes, interpreter | none found |
| JavaScriptCore for Android, [jsc-android](https://www.npmjs.com/package/jsc-android) | BSD-2 for the package; WebKit has LGPL parts [S] | **2023-02** | old | 5.8 / 2.4, with `Intl` 15.7 / 5.9 | - | none found |
| [XS](https://github.com/Moddable-OpenSource/moddable) | LGPL-3 or commercial | 2026-12-10 | 81.3% | not measured | yes [U] | none found |
| [Escargot](https://github.com/Samsung/escargot) | LGPL-2.1 | 2026-12-25 | not listed | not measured | [U] | none found |
| [JerryScript](https://github.com/jerryscript-project/jerryscript) | Apache-2.0 | 2025-10-08 | "70%" of ES2025 [S] | not measured | [U] | none found |
| [Duktape](https://duktape.org) 2.7.0 | MIT | 2026-09-05 | ES5 | not measured | yes [U] | not looked for |
| [MuJS](https://codeberg.org/ccxvii/mujs) | ISC (Ubuntu's copyright file) | moved to Codeberg, not read | ES5 | not measured | yes [U] | not looked for |
| [Boa](https://github.com/boa-dev/boa) (Rust) | MIT or Unlicense | 2026-12-22 | 95.4% | not measured | [U] | none found |
| [Kiesel](https://kiesel.dev) (Zig), [goja](https://github.com/dop251/goja) and MoeJS (Go) | goja MIT | 2026 | Kiesel 94.7% | not measured | [U] | goja and MoeJS bring Go's runtime |

LGPL code linked statically into an iOS app needs a lawyer's word before anything else.

**What an app's `JSContext` does about its compiler: it has none.** WebKit switches the JIT on for a process on iOS only with the entitlement
`dynamic-codesigning` or `com.apple.developer.cs.allow-jit`
([ExecutableAllocator.cpp](https://github.com/WebKit/WebKit/blob/main/Source/JavaScriptCore/jit/ExecutableAllocator.cpp), `isJITEnabled`, read
2026-12-25) [C]. That Apple gives neither to a game is [S]: a [measurement of 2020](https://dev.to/alastaircoote/to-jsc-or-not-to-jsc-running-javascript-on-ios-in-2020-44ba)
says the JIT is off in apps. Apple's forum answered only with an error.

**Android has no counterpart.** `jsc-android` has had no release since 2023. Google's
[`androidx.javascriptengine`](https://developer.android.com/jetpack/androidx/releases/javascriptengine) runs V8 in another process, so a script cannot
hold a C# object [S]. An app that takes JavaScriptCore on iOS therefore ships a second engine on Android, and every script must be tested on both.

**Two notes on QuickJS.**

- PuerTS ships QuickJS-ng **0.6.1**, of 2024-09-24 (`QJS_VERSION` in its `quickjs.h`, head of 2026-12-22) [C]. In November 2026 six memory faults were
  mended in QuickJS-ng, among them three uses after free and a write past the end of the heap; the first release with them is 0.19.0 of 2026-12-23
  ([issue 2051](https://github.com/quickjs-ng/quickjs/issues/2051), tags checked) [C]. Whether 0.6.1 has the same faults was not checked.
- ReactUnity's fork adds inline caches and joined instructions: Octane 1.33 times faster than its last build
  ([changelog](https://github.com/ReactUnity/core/blob/main/CHANGELOG.md)) [S]. PrimJS claims 1.56 times QuickJS, as fast as V8 without its JIT
  ([page](https://github.com/lynx-family/primjs/blob/develop/docs/benchmark.md), Apple M5 Max) [S]. So the native bar will rise.

## 3. Speed without a JIT

The nine programs of [games.js](../../src/DevTools/Research/VmLoops/games.js), nanoseconds per step, the best of five processes with 15 samples each, in turn on
one core. In brackets the ratio to our Lua 5.5. All results were right. Machine: Xeon at 2.10 GHz, Linux x64, shared, `taskset -c 3`.

| Game | ours, .NET 10 | V8 12.4, `--jitless` | JavaScriptCore 2.52.6, no JIT | QuickJS 2021-03-27 | SpiderMonkey 115, no JIT | MuJS 1.3.3 | Duktape 2.7.0 |
|---|---:|---:|---:|---:|---:|---:|---:|
| `game_entities` | 6549 | 4325 (0.66) | 3590 (0.55) | 7051 (1.08) | 16636 (2.54) | 20833 (3.18) | 18985 (2.90) |
| `game_vectors` | 817 | 266 (0.33) | 287 (0.35) | 558 (0.68) | 1248 (1.53) | 1194 (1.46) | 1517 (1.86) |
| `game_particles` | 5186 | 5875 (1.13) | 3496 (0.67) | 6447 (1.24) | 11567 (2.23) | 14603 (2.82) | 7498 (1.45) |
| `game_path` | 128006 | 69086 (0.54) | 69561 (0.54) | 127604 (1.00) | 698483 (5.46) | 373016 (2.91) | 328701 (2.57) |
| `game_events` | 621 | 349 (0.56) | 838 (1.35) | 1966 (3.17) | 1552 (2.50) | 6944 (11.19) | 5739 (9.24) |
| `game_inventory` | 7784 | 2418 (0.31) | 3546 (0.46) | 10594 (1.36) | 16527 (2.12) | 15556 (2.00) | 21003 (2.70) |
| `game_results` | 228 | 183 (0.80) | 268 (1.17) | 509 (2.23) | 951 (4.16) | 1361 (5.96) | 1153 (5.05) |
| `game_behaviour` | 484 | 272 (0.56) | 331 (0.68) | 364 (0.75) | 1087 (2.25) | 1212 (2.51) | 1418 (2.93) |
| `game_parse` | 1631 | 1228 (0.75) | 1637 (1.00) | 3968 (2.43) | 4512 (2.77) | 4688 (2.87) | 13160 (8.07) |
| **geometric mean** | **1.00** | **0.58** | **0.69** | **1.36** | **2.65** | **3.21** | **3.39** |

- Our program ran twice in every round: 1.00. V8 gave 0.53 in an earlier block, so read its column as 0.53 to 0.58.
- **Ours is .NET 10 here, not IL2CPP**, for want of Unity's tools on this machine. In the [table of the rivals](../../src/DevTools/Research/Rivals/README.md#javascript-engines-without-a-jit-2026-12-25)
  .NET takes 0.91 of our IL2CPP time, so against IL2CPP the ratios are about a tenth lower: V8 0.53, JavaScriptCore 0.63.
- There QuickJS-ng 0.19.0 takes 0.97 of our IL2CPP time and Jint 9.8 times. QuickJS here is Ubuntu's of 2021; it says how far QuickJS has come since.
- The engines are Ubuntu 24.04's packages and Node 22.24, run as `node --jitless`, `JSC_useJIT=0 jsc`, `qjs --std`, `js115 --no-jit-backend`, `mujs` and `duk`:
  [shells.sh](../../src/DevTools/Research/Rivals/shells.sh); the output of every process is in `shells.tar.xz` beside it.
  Each times itself with its own clock; our host times from C#. MuJS and Duktape got the text as ES5 from TypeScript 6.0.3, and MuJS a `Number.isNaN`.
- JavaScriptCore is WebKitGTK's on x64, not Apple's on an iPhone.

**What others measured**, all without a JIT, the geometric mean of the 17 Octane scores, higher is faster. From the zoo's data (March 2026, Bellard's QuickJS
of December 2025), my arithmetic [S]:

| | x64 | ARM64 | ARM64, QuickJS-ng = 1 |
|---|---:|---:|---:|
| V8 | 3,881 | 4,131 | 1.74 |
| JavaScriptCore | 3,099 | 3,377 | 1.43 |
| Hermes | 2,727 | 3,264 | 1.38 |
| Escargot | 2,497 | 3,223 | 1.36 |
| QuickJS | 2,220 | 2,799 | 1.18 |
| PrimJS | 1,491 | 2,412 | 1.02 |
| QuickJS-ng | 1,933 | 2,369 | 1 |
| Hako: QuickJS in WebAssembly, on Wasmtime with its JIT | 1,382 | 1,772 | 0.75 |
| Jint | 418 | 448 | 0.19 |

Boa, Kiesel, goja, NiL.JS, XS and JerryScript are at 0.18 to 0.30 there, some without all programs. **The sources disagree about Hermes:** Samsung's
[monthly comparison](https://samsung.github.io/escargot/performance/monthly/) of 2026-12-06 on ARM64 gives it 1,610 on Octane, against 1,680 for QuickJS and 2,453 for
Escargot, and it failed the other two suites. PrimJS's own page says 1.56 times QuickJS, on arm64 macOS where all its parts are on; the zoo
does not see that.

**Not measured:** Hermes, PrimJS, XS, JerryScript, Boa, QuickJS-ng on this machine, and all C# engines. This session was not allowed to build or run
software from other people's repositories and packages; the owner can allow it. Phones, memory, start and calls to the host were not measured either.

## 4. What studios want from it

**The evidence is thin.** I found no studio that says in public why it chose JavaScript in Unity, and no list of released games with PuerTS. What there is:

| Wish | Evidence |
|---|---|
| **Types** | The first reason in PuerTS's [README](https://github.com/Tencent/puerts): "static type checking significantly improves code robustness". A [comparison of ways to update a game](https://xslab.cloud/posts/design/hot-update/) (Chinese, 2026-10-10) says TypeScript is better to work with than Lua, and calls HybridCLR, which updates C#, the first choice for new projects |
| **New code without a new app** | The subject of that comparison and of most Chinese pages on PuerTS. Lua does the same |
| **React for the UI** | Two living products exist for only that: [OneJS](https://github.com/Singtaa/OneJS) (React 19 on UI Toolkit, 3.9.24 of 2026-12-25, MIT, Unity 6.3) and [ReactUnity](https://github.com/ReactUnity/core) (0.27.2, MIT) |
| **npm** | Named by PuerTS and OneJS as an advantage. I found no request from a studio |
| **Fast reload** | OneJS and ReactUnity both sell it. In OneJS's [thread](https://discussions.unity.com/t/released-onejs-typescript-react-jsx-for-unity/881758) users asked about iOS, speed under much script, and breakpoints (2022) |
| **The web** | In a browser build PuerTS uses the browser's own engine with its JIT: 165 ms where xLua takes 6,200 ([PuerTS](https://puerts.github.io/en/docs/puerts/unity/knowjs/webgl/)) [S] |

**Complaints about PuerTS**, from its issues and changelog:

- Crashes at the start on iOS with V8 10 ([2034](https://github.com/Tencent/puerts/issues/2034), [2029](https://github.com/Tencent/puerts/issues/2029), 2025, closed).
- A C# object and a JavaScript object that hold each other are never freed ([2032](https://github.com/Tencent/puerts/issues/2032), open since 2025-04).
- 3.0.3 to 3.0.5 (September to December 2026) mend at least ten leaks, crashes and hangs, and an arm64 library that Unity left out of the APK
  ([changelog](https://github.com/Tencent/puerts/blob/master/unity/changelog.md)).
- No debugger with QuickJS ([FAQ](https://github.com/Tencent/puerts/blob/master/doc/unity/en/faq.md)).

**How OneJS moved is a warning for us.** It began on Jint, whose author said it "works on mobile and AOT platforms" (2022). Version 2 used PuerTS, version 3 has a QuickJS of its own.
I did not find his reason. ReactUnity still offers Jint, as "pure C#, slower, no native binary", and recommends QuickJS.

### What a C# engine would give

| | PuerTS with QuickJS | An engine in safe C# |
|---|---|---|
| A fault in the engine | can corrupt memory; the shipped engine is two years old | an exception |
| Objects held on both sides | two collectors, cycles leak | one collector, no leak |
| Platforms | a library for each, with import settings, page sizes and Unity versions to follow | wherever Unity runs, consoles too [U] |
| Debugger, limits on time and memory | none with QuickJS; limits not looked at | ours to build, as we have for Lua |
| test262 | that of 2024 | nearly all, if we fork one of the three |
| Speed | 1.7 times our Lua's time on a phone | Jint 9.2; the new ones unknown |
| Download | +1.26 MB | Jint +4.89 MB; ours for Lua +1.38 |
| npm, React | works; OneJS and ReactUnity show it | the same, if the engine is complete |

So the case for C# rests on safety, one heap and no native parts. It falls if the engine is several times slower than QuickJS.

**Two cheaper ways to a part of this:** TypeScript for new game rules runs on our Lua engine already through TypeScriptToLua (branch
`research/typescript-to-lua`), at twice the time of hand-written Lua and without npm. And bindings to
JavaScriptCore on iOS and QuickJS-ng 0.19 on Android would be fast and small, at the price of two engines and all that is native.

## QuickJS by way of WebAssembly

QuickJS is compiled to WebAssembly on a developer's machine, a tool turns that into C#, and IL2CPP compiles it like any script. There is no native library, and
test262 is that of QuickJS. Two tools exist, both called wasm2cs:

| | [guitarrapc/wasm2cs](https://github.com/guitarrapc/wasm2cs) | [mfakane/wasm2cs](https://github.com/mfakane/wasm2cs) |
|---|---|---|
| State on 2026-12-24 | alive, MIT, spec tests pass [S] | proof of concept, a part of WebAssembly, 0BSD |
| QuickJS | translated: **7.7 MB of C#** [S] | not mentioned |
| Output | needs .NET 11, pointers, and memory reserved with `mmap` | `netstandard2.0` or 2.1; a Rust sample ran in IL2CPP on Windows, 18 cases [S] |

[WACS](https://github.com/kelnishi/WACS), an interpreter of WebAssembly in C#, supports Unity's IL2CPP and can also make a DLL before the build. Hako can run on it.

**What it would cost, a judgement from others' numbers and not measured:**

- **Speed.** On Wasmtime, whose compiler is good, QuickJS in WebAssembly keeps 0.75 of QuickJS-ng's speed. WACS's translated code reaches 64% of native in CoreMark where
  Wasmtime has 90%, and 37% with a simpler access to memory ([README](https://github.com/kelnishi/WACS#expected-runtime-performance)). Together: **2 to 3 times the time of QuickJS-ng** [U]. Jint takes ten times. Interpreted by
  WACS (6%) it would be hopeless.
- **Size.** 7.7 MB of C# with very large methods. I expect several MB of machine code, more than the 1 MB of the library [U].
- **Memory.** One array that grows and does not shrink, copied when it grows. A garbage collection of ours never looks into it, which is good.
- **C# objects** live outside: the script holds a number, a table in C# the object. So there are two heaps, and a cycle across them leaks, as in PuerTS.
  Strings are copied in both directions.
- **Faults.** An error in QuickJS can spoil its own memory but reach nothing of the game, if each access is checked. That is better than the library.
- **Our rules:** the code can be safe C# only with a check on each access.

**Worth more than QuickJS's own library on iOS?** For speed, size and work: no, the library wins. It is worth it where a native library is not wanted or not
possible, or where scripts are hostile. As a trial it is cheap, and it sets the mark that an engine of our own in C# must beat: a complete
JavaScript at perhaps a quarter of Jint's time.

## Running TypeScript directly

All of these run `.ts` without looking at the types. Checking them is the editor's and `tsc`'s work.

| | What it does |
|---|---|
| Node 24.12 and later | Writes blanks over the types, so lines and columns stay. Stable. Refuses what needs code; its flag for that was **removed in Node 26** ([docs](https://nodejs.org/api/typescript.html)) |
| Deno | Runs "the full TypeScript language", `enum` and namespaces with it ([docs](https://docs.deno.com/runtime/fundamentals/typescript/)) |
| Bun | Transpiles `.ts` and `.tsx` ([docs](https://bun.com/docs/runtime/typescript)) |
| Runtimes on QuickJS | txiki.js wants it transpiled before ([docs](https://txikijs.org/docs/typescript/)); Hako has skipping built into its QuickJS [S] |
| Jaunt | An option of its compiler that skips types; no `enum`, namespaces with values or parameter properties ([README](https://github.com/AIDotNet/Jaunt)) |
| OneEcma | `StripTypes`, as Node does. A second package runs `enum` and parameter properties too, and checks types as a preview ([docs](https://github.com/recursive-ai-oss/oneecma-csharp/blob/main/docs/typescript.md)) |

**Only to be skipped:** annotations, generics, `interface`, `type`, `as`, `satisfies`, `!`, `declare`, overloads, `implements`, `import type`, the modifiers of
members, namespaces that hold only types. Four places are harder than they look, from OneEcma's page [S]:

- `f<T>(x)` is a call in `.ts` and two comparisons in `.js`, so the file's kind must be known.
- Where a type ends a line, the next line can join: `let x = f`, then `type T = number`, then `(a)`. A semicolon must take the place of the type.
- The return type of an arrow function across lines leaves `=>` on a line where JavaScript forbids it. A parser that never writes text has neither problem.
- `import { T } from './x'` for a type, without the word `type`, is a real import. TypeScript's option `verbatimModuleSyntax` makes authors write it.

**Needs code:**

| Syntax | Work |
|---|---|
| Parameter properties, `constructor(private x)` | small: one assignment each |
| `enum` | small: an object with both directions. `const enum` from another file needs that file |
| `namespace` with values | medium: a function and an object, several blocks of one name join |
| `import x = require()`, `export =` | only with CommonJS modules; refuse |
| `<T>x`, the old cast | only skipped, but cannot live beside JSX |
| Decorators | the standard ones belong to JavaScript, not to TypeScript, and need the engine; the old ones of `experimentalDecorators` differ: refuse |
| `.tsx` | small after the parser knows JSX; React needs it |

As a step before the parser, OneEcma's skipping takes 3,200 lines; inside a parser that builds a tree it should be less [U].

**Advice:** skip types in our parser, add `enum` and parameter properties because existing code has them, refuse the rest with a message that names the
way out. TypeScript has had `erasableSyntaxOnly` [since 5.8](https://www.typescriptlang.org/tsconfig/erasableSyntaxOnly.html), which tells authors the same thing in the editor. So new code is moving to what can be skipped.

**Tests:** TypeScript's own `tests/cases/conformance`, with the JavaScript that `tsc` makes of each in its baselines. OneEcma's
[runner](https://github.com/recursive-ai-oss/oneecma-csharp/blob/main/tools/ts-conformance/README.md) shows the way: run ours and the baseline's JavaScript and compare what they print and export. Node's skipping gives a second reference.

## What I could not check

- Whether any of the C# engines compiles for `netstandard2.1` or runs under IL2CPP. **This decides the question.**
- The makers' test262 results and speeds.
- What Apple says about the JIT in apps, and Unity's bug on Jint: the pages did not load.
- Licences beyond the file in each repository, and MuJS's.
