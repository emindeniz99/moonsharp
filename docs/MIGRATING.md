# Migrating

**Coming from MoonSharp 2.0.0? Read [upgrading.md](upgrading.md) and not this page**: one page of what a game meets, with the symptom and
the remedy of each. Come here for the details of one change.

This page has every change of the fork that a script or a host can observe. Each entry says what changed, what it was
before and who is affected. The one that every host meets comes first; the others are in the order in which they were
made, so a later entry can change what an earlier one says.

## Index by topic

A script sorts the entries by the words in their headings. If you do not find one here, search the page.

<!-- index: python3 tools/check-docs.py --index -->
<details><summary><b>Unity, IL2CPP and other platforms</b> (28)</summary>

- [The Unity package requires Unity 2021.3](#the-unity-package-requires-unity-20213)
- [NativeAOT counts as an AOT platform](#nativeaot-counts-as-an-aot-platform)
- [The browser package runs without dynamic code](#the-browser-package-runs-without-dynamic-code)
- [Generic extension overloads that AOT cannot instantiate are skipped](#generic-extension-overloads-that-aot-cannot-instantiate-are-skipped)
- [Trimmed apps keep the members of registered types](#trimmed-apps-keep-the-members-of-registered-types)
- [Delegates compiled from expression trees work on AOT runtimes](#delegates-compiled-from-expression-trees-work-on-aot-runtimes)
- [The browser package has an AOT build in its own folder](#the-browser-package-has-an-aot-build-in-its-own-folder)
- [`UnityAssetsScriptLoader` finds `util.lua` under the asset name `util`](#unityassetsscriptloader-finds-utillua-under-the-asset-name-util)
- [The Unity package imports `.lua` files](#the-unity-package-imports-lua-files)
- [`UnityAssetsScriptLoader` loads every script when two have one name](#unityassetsscriptloader-loads-every-script-when-two-have-one-name)
- [The platform name is the same under a Turkish or Azerbaijani culture](#the-platform-name-is-the-same-under-a-turkish-or-azerbaijani-culture)
- [`require` finds scripts in Unity without setup](#require-finds-scripts-in-unity-without-setup)
- [The Unity package calls Unity's API itself](#the-unity-package-calls-unitys-api-itself)
- [Unity's Medium and High stripping keep the standard library](#unitys-medium-and-high-stripping-keep-the-standard-library)
- [No debug server in release builds of Unity](#no-debug-server-in-release-builds-of-unity)
- [Arrays, large whole numbers, events and private setters on IL2CPP](#arrays-large-whole-numbers-events-and-private-setters-on-il2cpp)
- [`print` writes to the Unity console](#print-writes-to-the-unity-console)
- [`UnityAssetsScriptLoader` reads again in every play session](#unityassetsscriptloader-reads-again-in-every-play-session)
- [Unity: a warning for types bound by reflection](#unity-a-warning-for-types-bound-by-reflection)
- [Unity is recognised by the names of assemblies](#unity-is-recognised-by-the-names-of-assemblies)
- [IL2CPP before Unity 6: errors in place of wrong values and exceptions of the runtime](#il2cpp-before-unity-6-errors-in-place-of-wrong-values-and-exceptions-of-the-runtime)
- [The hosts run on .NET 10](#the-hosts-run-on-net-10)
- [Numbers as `decimal` on .NET 11](#numbers-as-decimal-on-net-11)
- [What of the public API of MoonSharp 2.0.0 is gone or different](#what-of-the-public-api-of-moonsharp-200-is-gone-or-different)
- [The public API before the first release: members that go](#the-public-api-before-the-first-release-members-that-go)
- [Scripts do not see what Unity's classes call by name](#scripts-do-not-see-what-unitys-classes-call-by-name)
- [`new Script()` has no files and no system functions, on .NET as in Unity](#new-script-has-no-files-and-no-system-functions-on-net-as-in-unity)
- [What the original changed between 2.0.0 and the base of this fork](#what-the-original-changed-between-200-and-the-base-of-this-fork)

</details>
<details><summary><b>JSON hosts, command line, browser and Java</b> (21)</summary>

- [Host JSON output skips fields set to nil](#host-json-output-skips-fields-set-to-nil)
- [Host JSON output rejects unpaired surrogates](#host-json-output-rejects-unpaired-surrogates)
- [Host contexts can be created with the int64 modules](#host-contexts-can-be-created-with-the-int64-modules)
- [Host contexts can limit each call](#host-contexts-can-limit-each-call)
- [`moonsharp-host test` checks known failures](#moonsharp-host-test-checks-known-failures)
- [Hosts choose the version of a context, and a dump names its version](#hosts-choose-the-version-of-a-context-and-a-dump-names-its-version)
- [A `load` of the hosts that fails leaves no module](#a-load-of-the-hosts-that-fails-leaves-no-module)
- [The hosts refuse a negative limit, an unknown option bit and a repeated field](#the-hosts-refuse-a-negative-limit-an-unknown-option-bit-and-a-repeated-field)
- [The worker and `InProcessMoonSharp` have a context only after `create`](#the-worker-and-inprocessmoonsharp-have-a-context-only-after-create)
- [`chunk` and `line` of a host's error come from the interpreter](#chunk-and-line-of-a-hosts-error-come-from-the-interpreter)
- [`validate` of a host keeps nothing](#validate-of-a-host-keeps-nothing)
- [A `ScriptHost` takes a dump only with `allowBytecode`](#a-scripthost-takes-a-dump-only-with-allowbytecode)
- [The `moonsharp` command line tool ends with an error code](#the-moonsharp-command-line-tool-ends-with-an-error-code)
- [JSON hosts: stricter input, UTF-8 and lost workers](#json-hosts-stricter-input-utf-8-and-lost-workers)
- [Host contexts can limit their memory](#host-contexts-can-limit-their-memory)
- [Hosts refuse options they do not know](#hosts-refuse-options-they-do-not-know)
- [The command line gives a script its arguments](#the-command-line-gives-a-script-its-arguments)
- [The shell prints values as `print` does and names its version](#the-shell-prints-values-as-print-does-and-names-its-version)
- [A Lua 5.5 host context refuses `int64`](#a-lua-55-host-context-refuses-int64)
- [`ScriptHost.ContractVersion` and `PortableModules` are fields, not constants](#scripthostcontractversion-and-portablemodules-are-fields-not-constants)
- [The time limit of the hosts covers compiling](#the-time-limit-of-the-hosts-covers-compiling)

</details>
<details><summary><b>Bytecode and register code</b> (13)</summary>

- [Dumps have one format, and a dump of another version is refused](#dumps-have-one-format-and-a-dump-of-another-version-is-refused)
- [The code of a dump is checked when it is loaded](#the-code-of-a-dump-is-checked-when-it-is-loaded)
- [Fused instructions: dump format, instruction counts, debugger stops](#fused-instructions-dump-format-instruction-counts-debugger-stops)
- [`load` of a damaged binary chunk returns nil and a message](#load-of-a-damaged-binary-chunk-returns-nil-and-a-message)
- [A host can refuse the dumps that its scripts load](#a-host-can-refuse-the-dumps-that-its-scripts-load)
- [A text from the host is a dump only where dumps are allowed](#a-text-from-the-host-is-a-dump-only-where-dumps-are-allowed)
- [A function with an unpaired surrogate in a string cannot be dumped](#a-function-with-an-unpaired-surrogate-in-a-string-cannot-be-dumped)
- [Dumps with a wrong instruction count, and streams that cannot seek](#dumps-with-a-wrong-instruction-count-and-streams-that-cannot-seek)
- [Scripts run as register code](#scripts-run-as-register-code)
- [A generic `for` keeps three values on the stack; dump format 0x15E](#a-generic-for-keeps-three-values-on-the-stack-dump-format-0x15e)
- [`BinaryChunks.Refused` holds for the host too](#binarychunksrefused-holds-for-the-host-too)
- [A load makes register code alone, and a dump holds nothing else](#a-load-makes-register-code-alone-and-a-dump-holds-nothing-else)
- [The stack engine is gone](#the-stack-engine-is-gone)

</details>
<details><summary><b>Debuggers</b> (5)</summary>

- [Debugger: stops, steps and what a debugger is sent](#debugger-stops-steps-and-what-a-debugger-is-sent)
- [Debugger: files and large values](#debugger-files-and-large-values)
- [A debugger hears of C# exceptions](#a-debugger-hears-of-c-exceptions)
- [A debugger is asked for a pause less often](#a-debugger-is-asked-for-a-pause-less-often)
- [The Flash debugger is gone](#the-flash-debugger-is-gone)

</details>
<details><summary><b>Limits, memory and threads</b> (41)</summary>

- [Native recursion is limited to 200 levels and fails with an error](#native-recursion-is-limited-to-200-levels-and-fails-with-an-error)
- [Metamethods nest 200 levels deep and return one value](#metamethods-nest-200-levels-deep-and-return-one-value)
- [Long library calls can be interrupted](#long-library-calls-can-be-interrupted)
- [Library functions that call each other are limited to 200 levels too](#library-functions-that-call-each-other-are-limited-to-200-levels-too)
- [A thread with a small stack stops earlier on Mono](#a-thread-with-a-small-stack-stops-earlier-on-mono)
- [The interrupt handler runs during more library work](#the-interrupt-handler-runs-during-more-library-work)
- [The interrupt handler runs during a long `#t` and a long plain find](#the-interrupt-handler-runs-during-a-long-t-and-a-long-plain-find)
- [Tables charge less memory for integer keys in a row](#tables-charge-less-memory-for-integer-keys-in-a-row)
- ["not enough memory" is a Lua error](#not-enough-memory-is-a-lua-error)
- [Overloaded methods are safe to call from several threads](#overloaded-methods-are-safe-to-call-from-several-threads)
- [`Script.WarmUp` prepares the whole library](#scriptwarmup-prepares-the-whole-library)
- [Custom converters can change while scripts run on other threads](#custom-converters-can-change-while-scripts-run-on-other-threads)
- [`pcall` and `xpcall` nest up to 200 levels](#pcall-and-xpcall-nest-up-to-200-levels)
- [`dofile` and `require` nest up to 200 levels](#dofile-and-require-nest-up-to-200-levels)
- [Tables can be read-only](#tables-can-be-read-only)
- [A script can have a memory limit](#a-script-can-have-a-memory-limit)
- [One thread at a time in a `Script`, in all of its coroutines](#one-thread-at-a-time-in-a-script-in-all-of-its-coroutines)
- [An interrupt handler that calls Lua](#an-interrupt-handler-that-calls-lua)
- [`select` over `...` counts less work](#select-over--counts-less-work)
- [`pcall` of a C# function catches the memory limit of its result](#pcall-of-a-c-function-catches-the-memory-limit-of-its-result)
- [The limits hold while a chunk is compiled](#the-limits-hold-while-a-chunk-is-compiled)
- [Compiled code counts as the memory it holds](#compiled-code-counts-as-the-memory-it-holds)
- [When the interrupt handler runs during pattern matching](#when-the-interrupt-handler-runs-during-pattern-matching)
- [A few more or fewer instructions counted at a field access](#a-few-more-or-fewer-instructions-counted-at-a-field-access)
- [The memory limit counts a string once](#the-memory-limit-counts-a-string-once)
- [The memory limit counts the text of a chunk once](#the-memory-limit-counts-the-text-of-a-chunk-once)
- [A load that fails leaves no source behind](#a-load-that-fails-leaves-no-source-behind)
- [The memory limit counts source lines when they are read](#the-memory-limit-counts-source-lines-when-they-are-read)
- [The memory limit counts functions and userdata from C#](#the-memory-limit-counts-functions-and-userdata-from-c)
- [Long string keys count as work in more places](#long-string-keys-count-as-work-in-more-places)
- [The memory limit counts all strings from C# and what a chunk keeps](#the-memory-limit-counts-all-strings-from-c-and-what-a-chunk-keeps)
- [Failed loads, empty matches and long JSON strings count as work](#failed-loads-empty-matches-and-long-json-strings-count-as-work)
- [`json.serialize` asks the interrupt handler between values](#jsonserialize-asks-the-interrupt-handler-between-values)
- [Tables take less memory, and the memory limit counts less for them](#tables-take-less-memory-and-the-memory-limit-counts-less-for-them)
- [Library calls that worked for seconds now ask the limits](#library-calls-that-worked-for-seconds-now-ask-the-limits)
- [Two threads that load into one `Script` at the same time are refused](#two-threads-that-load-into-one-script-at-the-same-time-are-refused)
- [`Table.CollectDeadKeys` needs no memory and gives some back](#tablecollectdeadkeys-needs-no-memory-and-gives-some-back)
- [A message handler that runs out of memory leaves the error as it was](#a-message-handler-that-runs-out-of-memory-leaves-the-error-as-it-was)
- [A pattern counts towards the memory limit](#a-pattern-counts-towards-the-memory-limit)
- [The limits see the time in C# functions](#the-limits-see-the-time-in-c-functions)
- [A script can go on after a recursion that ran out of memory](#a-script-can-go-on-after-a-recursion-that-ran-out-of-memory)

</details>
<details><summary><b>Modules: load and require</b> (10)</summary>

- [`require` is a C# function](#require-is-a-c-function)
- [`require` follows Lua 5.2: `package.preload`, `package.path` and `package.searchers`](#require-follows-lua-52-packagepreload-packagepath-and-packagesearchers)
- [`load` readers, `mode` and `env`, and `package`](#load-readers-mode-and-env-and-package)
- [`loadfile` takes any value as `env`](#loadfile-takes-any-value-as-env)
- [`loadfile` checks `mode`](#loadfile-checks-mode)
- [`load` names its call when the reader gives no string](#load-names-its-call-when-the-reader-gives-no-string)
- [`package.path` that is not a string](#packagepath-that-is-not-a-string)
- [`require` of a file that cannot be read is a Lua error](#require-of-a-file-that-cannot-be-read-is-a-lua-error)
- [A wrong argument of `require` is reported at its caller](#a-wrong-argument-of-require-is-reported-at-its-caller)
- [`require` names the module that does not compile](#require-names-the-module-that-does-not-compile)

</details>
<details><summary><b>C# API: Script, DynValue, Table, exceptions</b> (35)</summary>

- [string.format: the C sprintf port is gone from LuaBase](#stringformat-the-c-sprintf-port-is-gone-from-luabase)
- [Script.Call finishes a tail call returned by a C# function](#scriptcall-finishes-a-tail-call-returned-by-a-c-function)
- [Exceptions from C# methods called through reflection](#exceptions-from-c-methods-called-through-reflection)
- [Comparison and `not` results are read-only](#comparison-and-not-results-are-read-only)
- [`InterpreterException.CallStack` keeps the innermost frames](#interpreterexceptioncallstack-keeps-the-innermost-frames)
- [Values from the VM are read-only copies](#values-from-the-vm-are-read-only-copies)
- [Keys set to nil are gone for hosts, and every one of them is forgotten](#keys-set-to-nil-are-gone-for-hosts-and-every-one-of-them-is-forgotten)
- [`Table.Set` with a null value, multi-key errors and `TablePair.Value`](#tableset-with-a-null-value-multi-key-errors-and-tablepairvalue)
- [LuaBase, CharPtr and LuaLBuffer are gone](#luabase-charptr-and-lualbuffer-are-gone)
- [Typed calls from C# to Lua](#typed-calls-from-c-to-lua)
- [Tail calls from C# functions keep their continuation](#tail-calls-from-c-functions-keep-their-continuation)
- [Tables keep values, not `DynValue` objects](#tables-keep-values-not-dynvalue-objects)
- [C# function calls reuse their argument object; host callbacks get their own context](#c-function-calls-reuse-their-argument-object-host-callbacks-get-their-own-context)
- [C# functions can read arguments and return numbers without a DynValue](#c-functions-can-read-arguments-and-return-numbers-without-a-dynvalue)
- [Tail call optimization keeps the frame C# called](#tail-call-optimization-keeps-the-frame-c-called)
- [C# functions called by `pcall` or `ScriptExecutionContext.Call` get their own context](#c-functions-called-by-pcall-or-scriptexecutioncontextcall-get-their-own-context)
- [New scripts take the colon behaviour of the default options](#new-scripts-take-the-colon-behaviour-of-the-default-options)
- [`ScriptExecutionContext.Call` passes the called value to `__call`](#scriptexecutioncontextcall-passes-the-called-value-to-__call)
- [The C# stack trace of a script error starts in the instruction loop](#the-c-stack-trace-of-a-script-error-starts-in-the-instruction-loop)
- [`Serialize` of a prime table that holds itself](#serialize-of-a-prime-table-that-holds-itself)
- [`debug.setupvalue` and `debug.upvaluejoin` leave the functions of another `Script` alone](#debugsetupvalue-and-debugupvaluejoin-leave-the-functions-of-another-script-alone)
- [`DynValue.NewString(null)` is the empty string](#dynvaluenewstringnull-is-the-empty-string)
- [`Closure.GetDelegate<T>` takes the first result](#closuregetdelegatet-takes-the-first-result)
- [`ObjectToJson` of an object that leads back to itself is an error](#objecttojson-of-an-object-that-leads-back-to-itself-is-an-error)
- [A Lua function is refused in every script but its own](#a-lua-function-is-refused-in-every-script-but-its-own)
- [An exception's stack trace has the calls of the script](#an-exceptions-stack-trace-has-the-calls-of-the-script)
- [`pcall` catches a tail call of a value that is no function](#pcall-catches-a-tail-call-of-a-value-that-is-no-function)
- [`Script.Call` with up to four arguments is generic](#scriptcall-with-up-to-four-arguments-is-generic)
- [Several results through `ScriptExecutionContext.Return`](#several-results-through-scriptexecutioncontextreturn)
- [A continuation or an error handler of a tail call cannot yield](#a-continuation-or-an-error-handler-of-a-tail-call-cannot-yield)
- [`DecoratedMessage` is never null, and a foreign function is named](#decoratedmessage-is-never-null-and-a-foreign-function-is-named)
- [A metatable of another script is refused](#a-metatable-of-another-script-is-refused)
- [`Table`, `Closure`, `Coroutine` and `UserData` are sealed](#table-closure-coroutine-and-userdata-are-sealed)
- [The continuation of a tail call can end in a tail call](#the-continuation-of-a-tail-call-can-end-in-a-tail-call)
- [An exception keeps 200 calls of a deep stack](#an-exception-keeps-200-calls-of-a-deep-stack)

</details>
<details><summary><b>Coroutines and tasks</b> (15)</summary>

- [Userdata and coroutines no longer share one hash code](#userdata-and-coroutines-no-longer-share-one-hash-code)
- [Coroutines can run C# functions](#coroutines-can-run-c-functions)
- [`coroutine.wrap` functions keep their coroutine in the delegate](#coroutinewrap-functions-keep-their-coroutine-in-the-delegate)
- [Errors of coroutines have their position](#errors-of-coroutines-have-their-position)
- [Compile errors inside a coroutine or a message handler are script errors](#compile-errors-inside-a-coroutine-or-a-message-handler-are-script-errors)
- [`coroutine.yield` outside a coroutine raises every time](#coroutineyield-outside-a-coroutine-raises-every-time)
- [A metamethod that is `coroutine.yield`](#a-metamethod-that-is-coroutineyield)
- [A refused `coroutine.resume` leaves the coroutine as it was](#a-refused-coroutineresume-leaves-the-coroutine-as-it-was)
- [A script that resumes a coroutine does not see `AutoYieldCounter`](#a-script-that-resumes-a-coroutine-does-not-see-autoyieldcounter)
- [A script cannot resume a coroutine of another `Script`](#a-script-cannot-resume-a-coroutine-of-another-script)
- [A coroutine that an error ended keeps its stack](#a-coroutine-that-an-error-ended-keeps-its-stack)
- [A script waits for a C# method that returns a task](#a-script-waits-for-a-c-method-that-returns-a-task)
- [Async calls with a token and no arguments have overloads of their own](#async-calls-with-a-token-and-no-arguments-have-overloads-of-their-own)
- [`coroutine.wrap` passes an error that is a number on as the number, in a Lua 5.5 script](#coroutinewrap-passes-an-error-that-is-a-number-on-as-the-number-in-a-lua-55-script)
- [`Script.RecycleCoroutine` is obsolete](#scriptrecyclecoroutine-is-obsolete)

</details>
<details><summary><b>C# types in scripts: members, overloads, conversions</b> (66)</summary>

- [One descriptor per CLR type resolved through interfaces](#one-descriptor-per-clr-type-resolved-through-interfaces)
- [Overloaded methods called with many userdata signatures](#overloaded-methods-called-with-many-userdata-signatures)
- [Methods on structs mutate the userdata in every access mode](#methods-on-structs-mutate-the-userdata-in-every-access-mode)
- [Reading a method from a userdata returns the same callback](#reading-a-method-from-a-userdata-returns-the-same-callback)
- [Named enum values pushed from the CLR share one userdata](#named-enum-values-pushed-from-the-clr-share-one-userdata)
- [Flags functions return enum values](#flags-functions-return-enum-values)
- [Objects with script event handlers can be collected](#objects-with-script-event-handlers-can-be-collected)
- [Background optimization no longer ends the process](#background-optimization-no-longer-ends-the-process)
- [Custom converter lookups accept every DataType](#custom-converter-lookups-accept-every-datatype)
- [Extension methods from every registered class are found](#extension-methods-from-every-registered-class-are-found)
- [Types that hide inherited members with `new` can be registered](#types-that-hide-inherited-members-with-new-can-be-registered)
- [Delegates compiled at run time can be passed to scripts](#delegates-compiled-at-run-time-can-be-passed-to-scripts)
- [A CLR callback that returns null gives the script nil](#a-clr-callback-that-returns-null-gives-the-script-nil)
- [A fractional number picks a floating-point overload](#a-fractional-number-picks-a-floating-point-overload)
- [An exact type match beats a custom converter](#an-exact-type-match-beats-a-custom-converter)
- [Static members of base classes are visible through derived types](#static-members-of-base-classes-are-visible-through-derived-types)
- [Lists and dictionaries become tables under automatic registration](#lists-and-dictionaries-become-tables-under-automatic-registration)
- [Lua functions convert to delegate parameters](#lua-functions-convert-to-delegate-parameters)
- [Overload choices follow custom converters added later](#overload-choices-follow-custom-converters-added-later)
- [Hardwired array constructors take a length](#hardwired-array-constructors-take-a-length)
- [A wrong index of a C# array, and a comparison with another type](#a-wrong-index-of-a-c-array-and-a-comparison-with-another-type)
- [A property override with one accessor keeps the other](#a-property-override-with-one-accessor-keeps-the-other)
- [A property, field or event that hides an inherited method with `new`, and the reverse](#a-property-field-or-event-that-hides-an-inherited-method-with-new-and-the-reverse)
- [Overrides of a hidden property stay hidden](#overrides-of-a-hidden-property-stay-hidden)
- [The source generator accepts more types](#the-source-generator-accepts-more-types)
- [Numbers convert to enums wherever C# takes one](#numbers-convert-to-enums-wherever-c-takes-one)
- [`char?` takes the values that `char` takes](#char-takes-the-values-that-char-takes)
- [Omitted arguments get the default that C# passes](#omitted-arguments-get-the-default-that-c-passes)
- [An array marked `[Out]` is an argument](#an-array-marked-out-is-an-argument)
- [Overload choices are remembered for the same kind of call](#overload-choices-are-remembered-for-the-same-kind-of-call)
- [A delegate factory registered after a call counts for the next](#a-delegate-factory-registered-after-a-call-counts-for-the-next)
- [Overloads count the arguments that a script passes](#overloads-count-the-arguments-that-a-script-passes)
- [Types with a property that returns a reference can be registered](#types-with-a-property-that-returns-a-reference-can-be-registered)
- [Two table keys that convert to one dictionary key](#two-table-keys-that-convert-to-one-dictionary-key)
- [Generic extension methods that cannot apply are skipped](#generic-extension-methods-that-cannot-apply-are-skipped)
- [A custom converter set to null is removed](#a-custom-converter-set-to-null-is-removed)
- [A second loop over a C# iterator method ends](#a-second-loop-over-a-c-iterator-method-ends)
- [`CompareTo` results count by their sign](#compareto-results-count-by-their-sign)
- [A delegate with several targets calls them all](#a-delegate-with-several-targets-calls-them-all)
- [Event handlers get the event's own arguments](#event-handlers-get-the-events-own-arguments)
- [An event accessor that throws](#an-event-accessor-that-throws)
- [`PropertyTableAssigner` errors](#propertytableassigner-errors)
- [Hardwired methods get the default values](#hardwired-methods-get-the-default-values)
- [A C# list or dictionary that contains itself](#a-c-list-or-dictionary-that-contains-itself)
- [The source generator leaves inherited private setters alone](#the-source-generator-leaves-inherited-private-setters-alone)
- [Hardwired code registers enums](#hardwired-code-registers-enums)
- [A registered interface has the members of the interfaces it extends](#a-registered-interface-has-the-members-of-the-interfaces-it-extends)
- [An extension method registered late keeps its calls](#an-extension-method-registered-late-keeps-its-calls)
- [Overloads: `double` beats `decimal`](#overloads-double-beats-decimal)
- [Hardwired code calls the override the script chose](#hardwired-code-calls-the-override-the-script-chose)
- [Errors of C# interop say what to do](#errors-of-c-interop-say-what-to-do)
- [A number is not converted to a `char`](#a-number-is-not-converted-to-a-char)
- [A static field of a type whose static constructor throws](#a-static-field-of-a-type-whose-static-constructor-throws)
- [Generated descriptors have a class of their own](#generated-descriptors-have-a-class-of-their-own)
- [The delegate on an event holds the script's handlers](#the-delegate-on-an-event-holds-the-scripts-handlers)
- [The NuGet package brings the source generator](#the-nuget-package-brings-the-source-generator)
- [C# and the integers of Lua 5.5](#c-and-the-integers-of-lua-55)
- [Events with numbers, enums and structs](#events-with-numbers-enums-and-structs)
- [Script handlers are on the event like C# handlers](#script-handlers-are-on-the-event-like-c-handlers)
- [An overload that drops arguments comes last](#an-overload-that-drops-arguments-comes-last)
- [An argument that a C# method cannot take names its parameter](#an-argument-that-a-c-method-cannot-take-names-its-parameter)
- [A struct of C# as a table key is found by its value, and the table keeps a copy](#a-struct-of-c-as-a-table-key-is-found-by-its-value-and-the-table-keeps-a-copy)
- [A property of a userdata is one value](#a-property-of-a-userdata-is-one-value)
- [The accessors of a hidden property are hidden too](#the-accessors-of-a-hidden-property-are-hidden-too)
- [Extension methods have the visibility of other methods](#extension-methods-have-the-visibility-of-other-methods)
- [Automatic registration leaves reflection out](#automatic-registration-leaves-reflection-out)

</details>
<details><summary><b>Files, os and io</b> (25)</summary>

- [Standard streams set after a script is created are used](#standard-streams-set-after-a-script-is-created-are-used)
- [`io.write` to the standard streams is not buffered](#iowrite-to-the-standard-streams-is-not-buffered)
- [`io.lines` and `file:lines` return functions that read as they go](#iolines-and-filelines-return-functions-that-read-as-they-go)
- [`io.open` modes follow C's `fopen`](#ioopen-modes-follow-cs-fopen)
- [`file:seek()` gives the script's position](#fileseek-gives-the-scripts-position)
- [`os.date` gives the same text on every device, as in Lua](#osdate-gives-the-same-text-on-every-device-as-in-lua)
- [`file:read("*n")` reads the numbers that Lua 5.2 reads](#filereadn-reads-the-numbers-that-lua-52-reads)
- [`file:read` with several formats ends at the first that fails](#fileread-with-several-formats-ends-at-the-first-that-fails)
- [`os.date` with a wrong conversion](#osdate-with-a-wrong-conversion)
- [File functions take the file as the first argument](#file-functions-take-the-file-as-the-first-argument)
- [Files: lines, binary mode, append mode and `io.tmpfile`](#files-lines-binary-mode-append-mode-and-iotmpfile)
- [`os.rename`, `os.remove`, `os.execute` and `os.exit` follow Lua 5.2](#osrename-osremove-osexecute-and-osexit-follow-lua-52)
- [Arguments of `file:seek`](#arguments-of-fileseek)
- [`file:setvbuf` refuses an unknown mode](#filesetvbuf-refuses-an-unknown-mode)
- [`file:read` refuses a wrong format at the end of the file](#fileread-refuses-a-wrong-format-at-the-end-of-the-file)
- [`io.close(nil)` is an error](#ioclosenil-is-an-error)
- [A closed file is refused at once](#a-closed-file-is-refused-at-once)
- [`os.rename` names no file in its message](#osrename-names-no-file-in-its-message)
- [`io.open` takes one `b` in its mode](#ioopen-takes-one-b-in-its-mode)
- [`os.time` reads a date table as local time](#ostime-reads-a-date-table-as-local-time)
- [`assert`, `select` and `io.type` check their arguments as Lua 5.2 does](#assert-select-and-iotype-check-their-arguments-as-lua-52-does)
- [`os.date` reaches the first and the last day that .NET has](#osdate-reaches-the-first-and-the-last-day-that-net-has)
- [`debug.getinfo` gives the source of a file with its `@`](#debuggetinfo-gives-the-source-of-a-file-with-its-)
- [A file may start with a line that starts with `#`](#a-file-may-start-with-a-line-that-starts-with-)
- [`os.setlocale` answers "C" or nil](#ossetlocale-answers-c-or-nil)

</details>
<details><summary><b>Strings, patterns, numbers and JSON</b> (47)</summary>

- [Numbers print the same text on every runtime](#numbers-print-the-same-text-on-every-runtime)
- [`json.parse` reads nested arrays](#jsonparse-reads-nested-arrays)
- [`tonumber` reads Lua numerals](#tonumber-reads-lua-numerals)
- [`json.parse` reads JSON string escapes](#jsonparse-reads-json-string-escapes)
- [`json.serialize` escapes all control characters](#jsonserialize-escapes-all-control-characters)
- [`json.serialize` writes mixed tables as objects](#jsonserialize-writes-mixed-tables-as-objects)
- [`%` follows Lua 5.2 for negative divisors](#-follows-lua-52-for-negative-divisors)
- [A script keeps patterns, and a chain of `..` makes one string](#a-script-keeps-patterns-and-a-chain-of--makes-one-string)
- [Lua patterns follow Lua 5.2](#lua-patterns-follow-lua-52)
- [`string.rep` keeps the separators of an empty string](#stringrep-keeps-the-separators-of-an-empty-string)
- [`string.format` follows Lua 5.2 and C's printf](#stringformat-follows-lua-52-and-cs-printf)
- [`math.fmod` and `math.modf` follow C](#mathfmod-and-mathmodf-follow-c)
- [`bit32` follows Lua 5.2](#bit32-follows-lua-52)
- [`loadstring`, `table.maxn` and `math.log10` exist](#loadstring-tablemaxn-and-mathlog10-exist)
- [`math` edge cases follow Lua 5.2](#math-edge-cases-follow-lua-52)
- [`string.sub` requires its start index](#stringsub-requires-its-start-index)
- [Numbers of 2^31 or more as string positions](#numbers-of-231-or-more-as-string-positions)
- [`math.huge` is infinity, and infinities print as `inf`](#mathhuge-is-infinity-and-infinities-print-as-inf)
- [`tostring` returns what `__tostring` returned](#tostring-returns-what-__tostring-returned)
- [`bad argument` messages use Lua 5.2's names and numbers](#bad-argument-messages-use-lua-52s-names-and-numbers)
- [`gsub` tables use `__index`, and `math.log` divides](#gsub-tables-use-__index-and-mathlog-divides)
- [A sign after an exponent's digits ends the number](#a-sign-after-an-exponents-digits-ends-the-number)
- [`math.random` gives the same numbers on every runtime](#mathrandom-gives-the-same-numbers-on-every-runtime)
- [`string.format` in a `__tostring`](#stringformat-in-a-__tostring)
- [A failed `__tostring` in `pcall` no longer changes the values before it](#a-failed-__tostring-in-pcall-no-longer-changes-the-values-before-it)
- [A `\u{...}` escape without a code point](#a-u-escape-without-a-code-point)
- [`\z` skips the whitespace right after it only](#z-skips-the-whitespace-right-after-it-only)
- [`..` of strings that are too long](#-of-strings-that-are-too-long)
- [`string.startsWith`, `string.endsWith` and long strings compare characters](#stringstartswith-stringendswith-and-long-strings-compare-characters)
- [A number past the integer range means the same on every runtime](#a-number-past-the-integer-range-means-the-same-on-every-runtime)
- [Long numerals with a large exponent](#long-numerals-with-a-large-exponent)
- [Hexadecimal numerals below 2^-1022](#hexadecimal-numerals-below-2-1022)
- [`tonumber(s, base)` and Unicode spaces](#tonumbers-base-and-unicode-spaces)
- [Spaces after `\z` and another escape](#spaces-after-z-and-another-escape)
- [NUL characters in long strings and comments](#nul-characters-in-long-strings-and-comments)
- [`math.ldexp` cuts its exponent](#mathldexp-cuts-its-exponent)
- [`string.gsub` with a count of `math.huge`](#stringgsub-with-a-count-of-mathhuge)
- [Numbers with an exponent have a small e](#numbers-with-an-exponent-have-a-small-e)
- [`string.byte` refuses a million results](#stringbyte-refuses-a-million-results)
- [A string that ends inside an escape names the escape](#a-string-that-ends-inside-an-escape-names-the-escape)
- [`tostring` writes an address with `0x`](#tostring-writes-an-address-with-0x)
- [The number in `table: 0x0000001a` is counted by each script](#the-number-in-table-0x0000001a-is-counted-by-each-script)
- [`string.byte` and `string.char` of a Lua 5.5 script work with UTF-16 units](#stringbyte-and-stringchar-of-a-lua-55-script-work-with-utf-16-units)
- [Text that is no bytes is an error in `string.unpack` and in a binary file](#text-that-is-no-bytes-is-an-error-in-stringunpack-and-in-a-binary-file)
- [A Lua 5.2 script writes a number with 14 digits, as Lua 5.2 does](#a-lua-52-script-writes-a-number-with-14-digits-as-lua-52-does)
- [On Mono a number has the digits that .NET writes](#on-mono-a-number-has-the-digits-that-net-writes)
- [On Mono a numeral is the nearest number](#on-mono-a-numeral-is-the-nearest-number)

</details>
<details><summary><b>Tables, pairs and sort</b> (22)</summary>

- [`table.remove` on an empty table follows Lua 5.2](#tableremove-on-an-empty-table-follows-lua-52)
- [`debug.getmetatable` returns nil for values without a metatable](#debuggetmetatable-returns-nil-for-values-without-a-metatable)
- [Tables have an array part](#tables-have-an-array-part)
- [A read stops after 100 `__index` tables the first time too](#a-read-stops-after-100-__index-tables-the-first-time-too)
- [`__eq` runs for two metatables with the same handler](#__eq-runs-for-two-metatables-with-the-same-handler)
- [`table.unpack`, `table.insert` and `table.remove` follow Lua 5.2's argument rules](#tableunpack-tableinsert-and-tableremove-follow-lua-52s-argument-rules)
- [`next` returns one nil at the end](#next-returns-one-nil-at-the-end)
- [`pairs` returns three values and checks its argument](#pairs-returns-three-values-and-checks-its-argument)
- [`table.sort`, `table.insert` and `print` follow Lua 5.2](#tablesort-tableinsert-and-print-follow-lua-52)
- [`pairs` and `ipairs` return the same iterator every time](#pairs-and-ipairs-return-the-same-iterator-every-time)
- [`debug.setuservalue` stores the table](#debugsetuservalue-stores-the-table)
- [`#t` of a table built with nils follows Lua 5.2](#t-of-a-table-built-with-nils-follows-lua-52)
- [A table constructor calls its functions in the order they are written](#a-table-constructor-calls-its-functions-in-the-order-they-are-written)
- [`__len` and `__unm` get their operand twice](#__len-and-__unm-get-their-operand-twice)
- [`UseLuaErrorLocations`: the line of a table field and of a `..` chain](#useluaerrorlocations-the-line-of-a-table-field-and-of-a--chain)
- [Positions of `table.concat` beyond 32 bits](#positions-of-tableconcat-beyond-32-bits)
- [`table.insert(t, v)` with a negative `__len`](#tableinsertt-v-with-a-negative-__len)
- [Missing arguments of `rawequal`, `rawget`, `rawset`, `getmetatable` and `setmetatable`](#missing-arguments-of-rawequal-rawget-rawset-getmetatable-and-setmetatable)
- [Tables with four or eight fields take less room](#tables-with-four-or-eight-fields-take-less-room)
- [`setmetatable` runs without a call frame](#setmetatable-runs-without-a-call-frame)
- [Weak tables](#weak-tables)
- [A table that becomes a list the build has no code for is an error of the script](#a-table-that-becomes-a-list-the-build-has-no-code-for-is-an-error-of-the-script)

</details>
<details><summary><b>Errors, messages and the debug library</b> (28)</summary>

- [`xpcall` message handlers only see errors that reach them](#xpcall-message-handlers-only-see-errors-that-reach-them)
- [`pcall` catches compile errors raised while a script runs](#pcall-catches-compile-errors-raised-while-a-script-runs)
- [Stack overflow as a chunk starts has a position](#stack-overflow-as-a-chunk-starts-has-a-position)
- [Library calls raise Lua errors instead of ending the host](#library-calls-raise-lua-errors-instead-of-ending-the-host)
- [`pcall` and `xpcall` of a Lua function return the shared `true`](#pcall-and-xpcall-of-a-lua-function-return-the-shared-true)
- [`xpcall` with a nil handler returns "error in error handling"](#xpcall-with-a-nil-handler-returns-error-in-error-handling)
- [An `xpcall` handler that raises an error gives "error in error handling"](#an-xpcall-handler-that-raises-an-error-gives-error-in-error-handling)
- [`error` raises any value](#error-raises-any-value)
- [`xpcall` passes values through and takes any handler](#xpcall-passes-values-through-and-takes-any-handler)
- [Runtime errors name the variable, as Lua 5.2 does](#runtime-errors-name-the-variable-as-lua-52-does)
- [`debug.getinfo` exists](#debuggetinfo-exists)
- [`ScriptOptions.UseLuaErrorLocations` gives Lua's positions](#scriptoptionsuseluaerrorlocations-gives-luas-positions)
- [`debug.traceback` writes Lua 5.2's text](#debugtraceback-writes-lua-52s-text)
- [A `__call` that leads back to itself is an error](#a-__call-that-leads-back-to-itself-is-an-error)
- [Two error messages](#two-error-messages)
- [`debug.debug` ends with its input](#debugdebug-ends-with-its-input)
- [`UseLuaErrorLocations`: errors that have no position in Lua](#useluaerrorlocations-errors-that-have-no-position-in-lua)
- [A call through a `__call` that is no function blames the value the script calls](#a-call-through-a-__call-that-is-no-function-blames-the-value-the-script-calls)
- [`error` cuts the fraction of its level](#error-cuts-the-fraction-of-its-level)
- [Upvalues have the order of Lua, and `debug.upvaluejoin` changes its first function](#upvalues-have-the-order-of-lua-and-debugupvaluejoin-changes-its-first-function)
- [`pcall` of a library function names its library in a wrong argument](#pcall-of-a-library-function-names-its-library-in-a-wrong-argument)
- [Syntax errors name what is missing, as Lua does](#syntax-errors-name-what-is-missing-as-lua-does)
- [The levels of `error` do not count a function that ended in a tail call](#the-levels-of-error-do-not-count-a-function-that-ended-in-a-tail-call)
- [`debug.getinfo` does not count a function that ended in a tail call](#debuggetinfo-does-not-count-a-function-that-ended-in-a-tail-call)
- [`debug.getlocal` and `debug.setlocal` refuse a negative level](#debuggetlocal-and-debugsetlocal-refuse-a-negative-level)
- [`debug.getlocal` and `debug.setlocal` exist](#debuggetlocal-and-debugsetlocal-exist)
- [Errors have fields for what tools read from the text](#errors-have-fields-for-what-tools-read-from-the-text)
- [An error that a script catches has no list of its calls](#an-error-that-a-script-catches-has-no-list-of-its-calls)

</details>
<details><summary><b>The language</b> (40)</summary>

- [Lua 5.5 is the default](#lua-55-is-the-default)
- [No name has a meaning for the interpreter](#no-name-has-a-meaning-for-the-interpreter)
- [`>` and `>=` follow Lua 5.2](#-and--follow-lua-52)
- [Variables given no value hold nil](#variables-given-no-value-hold-nil)
- [Parameters and `...` receive what Lua 5.2 passes](#parameters-and--receive-what-lua-52-passes)
- [Some library functions run without a call frame](#some-library-functions-run-without-a-call-frame)
- [`goto` out of a `for` loop](#goto-out-of-a-for-loop)
- [Empty result lists are no values](#empty-result-lists-are-no-values)
- [`and` and `or` give one value](#and-and-or-give-one-value)
- [`^` binds tighter than a unary operator inside an expression](#-binds-tighter-than-a-unary-operator-inside-an-expression)
- [Multiple assignment evaluates every target first](#multiple-assignment-evaluates-every-target-first)
- [`goto` may jump to a label at the end of a block](#goto-may-jump-to-a-label-at-the-end-of-a-block)
- [`collectgarbage` follows Lua 5.2's options and results](#collectgarbage-follows-lua-52s-options-and-results)
- [A call of a call takes the first value](#a-call-of-a-call-takes-the-first-value)
- [Dynamic expressions compute `^`](#dynamic-expressions-compute-)
- [`function t.f() end` inside a loop](#function-tf-end-inside-a-loop)
- [Closures in a loop made with `goto` have their own locals](#closures-in-a-loop-made-with-goto-have-their-own-locals)
- [A numeric `for` evaluates its start, limit and step in that order](#a-numeric-for-evaluates-its-start-limit-and-step-in-that-order)
- [The value before a call that returns nothing](#the-value-before-a-call-that-returns-nothing)
- [`{ [f()] = v }` uses the first value of `f()`](#-f--v--uses-the-first-value-of-f)
- [Metamethods that cannot be called](#metamethods-that-cannot-be-called)
- [A text is never bytecode unless the host says so](#a-text-is-never-bytecode-unless-the-host-says-so)
- [A dynamic expression is a whole expression](#a-dynamic-expression-is-a-whole-expression)
- [LazyOptimized compiles a member when it is used often](#lazyoptimized-compiles-a-member-when-it-is-used-often)
- [A comment that starts with `--=[` ends with its line](#a-comment-that-starts-with----ends-with-its-line)
- [Luau's syntax can be turned on](#luaus-syntax-can-be-turned-on)
- [A carriage return alone is a line break in source code](#a-carriage-return-alone-is-a-line-break-in-source-code)
- [A script can run Lua 5.5](#a-script-can-run-lua-55)
- [A chunk goes with its last function](#a-chunk-goes-with-its-last-function)
- [A call over several lines has the line of Lua 5.5 in a Lua 5.5 script](#a-call-over-several-lines-has-the-line-of-lua-55-in-a-lua-55-script)
- [A wrong argument is named as Lua names it: `FILE*` and `__name`](#a-wrong-argument-is-named-as-lua-names-it-file-and-__name)
- [Four more things of a Lua 5.5 script that the official tests found](#four-more-things-of-a-lua-55-script-that-the-official-tests-found)
- [Seven small things of a Lua 5.5 script that the official tests found](#seven-small-things-of-a-lua-55-script-that-the-official-tests-found)
- [`Script.VERSION` and `Script.LUA_VERSION` are fields, not constants](#scriptversion-and-scriptlua_version-are-fields-not-constants)
- [A stop holds until the host's call has returned](#a-stop-holds-until-the-hosts-call-has-returned)
- [The parser takes three texts as Lua does](#the-parser-takes-three-texts-as-lua-does)
- [A single assignment evaluates its target first](#a-single-assignment-evaluates-its-target-first)
- [Build symbols that are gone](#build-symbols-that-are-gone)
- [A named field after a call or `...` cuts it to one value in Lua 5.5](#a-named-field-after-a-call-or--cuts-it-to-one-value-in-lua-55)
- [In Play mode a script is loaded so that it can change](#in-play-mode-a-script-is-loaded-so-that-it-can-change)

</details>
<!-- end of the index -->

## Lua 5.5 is the default

`new Script()` runs Lua 5.5: numbers are 64-bit integers or floats, `10 / 2`
prints `5.0`, `unpack`, `loadstring`, `math.pow` and `bit32` are gone, and the
`|x| x + 1` lambda is a syntax error. Before, every script ran Lua 5.2.

A host whose scripts were written for Lua 5.2 keeps them as they are with one
line, before it creates its first script:

`Script.DefaultOptions.LanguageVersion = LuaVersion.Lua52;`

or per script with `new Script(LuaVersion.Lua52)`,
and `moonsharp --lua 5.2` on the command line. Bytecode from `Script.Dump` loads
only in the version that compiled it. [lua-5.2-to-5.5.md](lua-5.2-to-5.5.md)
has the table of what an old script and a C# host see and what to write
instead. Affected: every host and every script, until the line above is there.

The hosting contract follows: `new ScriptHost()`, a worker's `create` without
`"lua"`, `moonsharp_context_create` without a version bit, Java's
`ContextOptions.DEFAULT`, the browser's `createContext()` and `moonsharp-host`
all make Lua 5.5 contexts. Each can ask for Lua 5.2
([hosting.md](hosting.md#lua-55-and-lua-52-contexts)). Each transport has one option, and it
asks for Lua 5.2: `MOONSHARP_CONTEXT_LUA52` in C, `withLua52(true)` in Java,
`lua: "5.2"` in the worker and the browser. The options that asked for Lua 5.5
while that was the choice were never in a release and are gone. What a
host notices first: an integer beyond 2^53 in the JSON of a call is no longer
an `input` error but arrives exactly, and numbers that a script computed with
`/` leave as JSON floats (`5.0`).

What C# reads about the version follows it:

- `Script.LUA_VERSION` is `"5.5"`, the default, where it was `"5.2"`. A script's own version is
  `script.Options.LanguageVersion`, and `_MOONSHARP.luacompat` for the script itself, which was `"5.2"` always.
- `_VERSION` is `Lua 5.5` in a Lua 5.5 script, where libraries look for it; in a Lua 5.2 script it stays
  `MoonSharp` and the version.
- `DynValue.CastToString()` and `ToPrintString()`, which know no script, write a float as the default version
  does: `5.0` where they wrote `5`. With `Script.DefaultOptions.LanguageVersion = LuaVersion.Lua52` they write
  what they wrote. `CastToString(script)` and `ToPrintString(script)` follow that script.
- `script.Options.LanguageVersion = ...` on a script that exists throws `InvalidOperationException`, and the
  text names the two ways above.
- The number in "script interrupted by the host after N instructions" of a call that is interrupted after an
  earlier interrupted call counts that call alone; it started with what the first had left over.

## One descriptor per CLR type resolved through interfaces

A CLR object whose type is not registered, but whose interfaces are, gets a
descriptor that combines the interface descriptors. MoonSharp used to build a
new combined descriptor on every push, so two pushes of the same object were
different values to `DynValue.Equals`, and therefore different table keys.
The combined descriptor is now built once per type and reused.

```lua
-- x and y are the same C# object, pushed twice
local t = {}
t[x] = 1
print(t[y])   -- before: nil   now: 1
```

`x == y` was already true and does not change. Affected: hosts that push
objects of unregistered types implementing registered interfaces and use
them as table keys, or compare `UserData.Descriptor` references.

## Userdata and coroutines no longer share one hash code

`DynValue.GetHashCode` returned 999 for every userdata (other than int64 and
uint64) and every coroutine, so a table keyed by many of them searched all
keys on every lookup. Now:

- a userdata whose CLR type compares by reference (does not override
  `Equals`) hashes by object identity;
- any other userdata hashes by its descriptor, so a key whose `Equals`
  follows state that changes is still found after it changes;
- a coroutine hashes by identity.

Equality is unchanged, and `pairs` order does not depend on hashes.
Affected: hosts that stored `DynValue.GetHashCode()` values.

## Overloaded methods called with many userdata signatures

The overload resolver keeps the last five argument signatures of a method.
When it reused a slot it kept the previous signature's userdata types, so a
later call could match the wrong slot and run the wrong overload or fail
with "cannot convert". It now clears the slot. Affected: scripts calling an
overloaded method with more than five different userdata argument types.

## Methods on structs mutate the userdata in every access mode

A method on a struct called from a script, for example `v:Increment()`,
changed the boxed struct inside the userdata under
`InteropAccessMode.Reflection`, but only a copy of it under
`LazyOptimized`, `Preoptimized` and `BackgroundOptimized`, so the change
was lost. The compiled adapters now call the method on the struct inside
its box, so every mode changes the userdata.

```lua
v:Increment()
print(v.Count)   -- before: 0 in the optimized modes, 1 with Reflection   now: 1
```

Affected: hosts exposing structs with mutating methods. Hardwired
descriptors are generated code that casts the receiver to a copy; they keep
the old behaviour.

## Reading a method from a userdata returns the same callback

Each read of a method from a userdata, which includes every
`obj:Method()` call, built a new callback bound to that userdata. The
userdata now keeps its last two bound callbacks and returns them again, so:

```lua
print(obj.Method == obj.Method)          -- before: false   now: true
print(rawequal(obj.Method, obj.Method))  -- before: false   now: true
print(obj.Method == other.Method)        -- before: false   now: false
```

The kept callback is read-only and is dropped when the descriptor's members
change (`AddMember`, `RemoveMember`, a new extension method found by
name). Overloads and extension methods are still resolved at each call.
Affected: scripts that compared method values, and hosts that set
`CallbackFunction.AdditionalData` on a callback read from a userdata
(the object is now shared by later reads).

`obj:Method()` on a userdata reads no bound callback: one callback serves
the method for every object. A C# method that takes the
`ScriptExecutionContext` still gets a callback of its own there, so
`AdditionalData` it sets is gone at the next `obj:Method()`, as it was when
each read built a callback.

## Named enum values pushed from the CLR share one userdata

A CLR enum value with a name in a registered enum, returned by a method or
pushed with `UserData.Create` or `DynValue.FromObject`, now reuses the
read-only value the enum descriptor holds for that name, as `MyEnum.A` in a
script already did, instead of a new userdata each time. Equality,
`tostring` and table keys are unchanged. Affected: hosts that call
`Assign` on such a value (it is read-only, like `DynValue.Nil`), or that
attach a `UserValue` (`debug.setuservalue`) to one enum value and expect
other pushes of the same value not to see it.

## Flags functions return enum values

`flagsAnd`, `flagsOr`, `flagsXor` and `flagsNot` on a registered `[Flags]`
enum returned a userdata wrapping the bare underlying number (a boxed
`int`, `ushort`, ...), not a value of the enum type. So it printed as a
number and never compared equal to the enum's members:

```lua
print(MyFlags.flagsOr(MyFlags.A, MyFlags.B))                  -- before: 3      now: AB
print(MyFlags.flagsOr(MyFlags.A, MyFlags.B) == MyFlags.AB)    -- before: false  now: true
```

They now return values of the enum type. Affected: scripts that printed or
compared these results, and hosts that received them as `object`.

## Objects with script event handlers can be collected

An event descriptor is shared by every script and lives as long as the
type's registration. It kept each object that had a script handler, the
handler closures and so their scripts, in plain dictionaries, so none of
them were ever collected unless the script removed every handler. It now
holds the object weakly: while the object lives its handlers live and
fire as before; once the host drops the object, the object, its handlers
and a script referenced only by them can be collected. Affected: hosts
that relied on a script staying alive only because one of its functions
handled an event of an object nobody else referenced (such an event could
never fire again anyway).

## Background optimization no longer ends the process

With `InteropAccessMode.BackgroundOptimized`, the thread-pool work item
that compiles adapters walked a type's overload list while the first
script call sorted it. The resulting exception was unhandled on a pool
thread, which ends the process. The work item now walks copies of the
lists and ignores a failure: members it did not optimize keep running
through reflection, as they do before it finishes. Affected: hosts using
`BackgroundOptimized` with overloaded methods.

## `table.remove` on an empty table follows Lua 5.2

With `#t == 0`, `table.remove(t)` stored nil under an internal key 0 that
script key 0 cannot reach. Once that entry came first in the table,
`pairs(t)` failed with "invalid key to 'next'". It now does what Lua 5.2
does: it returns `t[0]` and sets `t[0]` to nil, and a position below 1
other than `#t` is an error.

```lua
local t = {}
table.remove(t); t[1] = 'a'
for k, v in pairs(t) do end   -- before: error "invalid key to 'next'"   now: works

local u = { [0] = 'x' }
print(table.remove(u), u[0])  -- before: nil  x   now: x  nil

table.remove({}, -2)          -- before: returned nil   now: error "position out of bounds"
```

Affected: scripts that call `table.remove` on tables that may be empty
(stacks, queues). `Table.Pairs` no longer returns a `0 = nil` entry to
hosts after such a call.

## string.format: the C sprintf port is gone from LuaBase

`string.format` no longer runs the KopiLua port of C's `sprintf` (a regular expression and
`String.Format` per specifier). A one-pass formatter replaced it. Its output, errors and exceptions
are the same as before for every input, quirks included (for example `%5.1d` ignores the precision,
`%0-5d` prints the specifier literally, `%c` ignores the width).

What a host can notice is the removal of members of the public `LuaBase` class
(`MoonSharp.Interpreter.Interop.LuaStateInterop`) that only `string.format` used:

| Removed | Use instead |
|---|---|
| `public static void sprintf(CharPtr, CharPtr, params object[])` | `string.Format` or your own formatting |
| protected `strchr`, `strcpy`, `strncpy`, `strlen`, `isdigit(int)` | `string`/`char` methods; `isdigit(char)` remains |
| protected `LuaLAddString`, `LuaLCheckNumber`, `LuaGetTop`, `LUA_INTFRMLEN` | `LuaLAddLString`, `ArgAsType(L, pos, DataType.Number)`, `L.Count` |

Affected: hosts that subclass `LuaBase` to port C library code and call these helpers. Scripts are
not affected.

## Script.Call finishes a tail call returned by a C# function

`Script.Call` on a C# function that ends with a plain tail call (`dofile`, and now `require`) returned
the internal tail-call request (`DataType.TailCallRequest`) to the host instead of running it.

- Before: `script.Call(script.Globals.Get("dofile"), "a.lua")` returned a `TailCallRequest` value.
- Now: it runs the chunk and returns its result. Tail calls with a continuation or error handler
  (such as `pcall`'s) are returned as before.
- Later (branch `fix/host-tail-calls-and-math`): tail calls with a continuation or an error handler run
  too. `script.Call(pcall, f, x)` returns `pcall`'s results, `script.Call(tostring, x)` runs
  `__tostring`, and `ScriptExecutionContext.Call` runs them instead of raising "the function passed
  cannot be called directly". They run through a small Lua function compiled on first use
  (`libfunc_tailcall`), so a chunk loaded afterwards gets a `chunk_<n>` name one higher than before,
  and an error raised by the continuation itself (`tostring` of a `__tostring` that returns a
  table) carries that function's position.

Affected: hosts that call `dofile` (or other tail-calling C# functions) through `Script.Call`, and
hosts that checked for a `TailCallRequest` result.

## `require` is a C# function

`require` was a Lua function compiled into every new `Script`. It is now a C# function that compiles
the same Lua code on its first call and then tail-calls it, so loading, caching in `package.loaded`,
yielding while a module loads, error messages and their positions (`libfunc_require:(12,1-44): ...`),
tracebacks below `require`, and chunk numbering (`libfunc_require` is still source 0, so the first
chunk is still `chunk_1`) are unchanged. What differs is how `require` itself appears:

| | Before | Now |
|---|---|---|
| `type(require)` | `function` | `function` |
| Value type seen by the host | `DataType.Function` | `DataType.ClrFunction` |
| `string.dump(require)` | a dump of a Lua function | an error, as for any C# function |
| `coroutine.create(require)` | a Lua coroutine | a C# coroutine, which `coroutine.resume` cannot run (as for any C# function) |

The same applies to any module member written in Lua (a `[MoonSharpModuleMethod]` string field) in a
host's own module types. A syntax error in such a field now surfaces on the first call instead of at
registration.

Affected: hosts that inspect `require` as a Lua function. A debugger attached before the first
`require` call receives the bytecode of `libfunc_require` when it is compiled.

## Host JSON output skips fields set to nil

`ScriptHost` wrote a table's fields set to nil as `null`, because the C#
`Table.Pairs` still lists them, and counted them when deciding between an
array and an object. A table shortened with `table.remove` therefore left
the host as an object:

```lua
local t = { 1, 2, 3, 4 }
table.remove(t)
return t   -- before: {"1":1,"2":2,"3":3,"4":null}   now: [1,2,3]
```

Fields set to nil are now skipped, as Lua's `pairs` skips them. Affected:
hosts (CLI, browser, Java) that read such results.

## Host JSON output rejects unpaired surrogates

A string holding half of a character outside the BMP, such as
`('👋'):sub(1, 1)`, reached each host differently: the browser got the
lone code unit, the Java worker and the in-process builds got U+FFFD from
the UTF-8 encoder, and a .NET caller parsing the envelope with
System.Text.Json got an exception. It is now an `output` error on every
host ("a string with an unpaired surrogate at code unit 1 has no JSON
representation"). Affected: scripts that return such strings to a host;
return whole characters, or the code units from `string.unicode`.

## Host contexts can be created with the int64 modules

Every transport can now create a context with `CoreModules.Int64`:
`new ScriptHost(new ScriptHostOptions { Int64 = true })`, the worker's `create` request, `create(context,
int64)` on the Java `MoonSharpHost`, and `createContext({ int64: true })`
in TypeScript. Two signatures changed for it:

- C: `moonsharp_context_create(void)` is now
  `moonsharp_context_create(int32_t options)`; pass 0 for the old
  behaviour or `MOONSHARP_CONTEXT_INT64`.
- Java: `MoonSharpHost` has a new `create` method, so a class outside this
  repository that implements the interface must add it.

The browser export `CreateContext` takes a boolean; `createContext()` in
TypeScript keeps working without arguments.

## Host contexts can limit each call

`create` takes an instruction limit and a time limit for each call; a call
past either returns an error of the new kind `interrupted` (docs/hosting.md,
"Limits"). Contexts created without them behave as before. Signatures that
changed:

- C: `moonsharp_context_create(int32_t options)` is now
  `moonsharp_context_create(int32_t options, int64_t instruction_limit,
  int32_t time_limit_ms)`; pass 0, 0 for no limits.
- Java: `MoonSharpHost.create(String, ContextOptions)` is the method to
  implement; `create(String, boolean)` is now a default method calling it.
- Browser: the export `CreateContext` takes two more numbers;
  `createContext(options)` in TypeScript keeps working as before.

Code that switches over error kinds should expect `interrupted`.

## `moonsharp-host test` checks known failures

`moonsharp-host test` takes suite files or directories and compares the
results with `known-failures/<host>.json` next to the suites. It exits 1
on a new failure, a changed failure, a listed failure that passes and a
listed case that does not exist, and prints one line per case (`pass`,
`known`, `FAIL`, `CHANGED`, `FIXED`, `STALE`) and a count line. Before,
it exited 1 on any failure and printed `pass` or `FAIL`.

## Custom converter lookups accept every DataType

`CustomConvertersCollection.GetScriptToClrCustomConversion` threw
`IndexOutOfRangeException` for `DataType.TailCallRequest` and
`DataType.YieldRequest`; it now returns null, as for any type without a
converter. `SetScriptToClrCustomConversion` throws `ArgumentException` for
them instead of `IndexOutOfRangeException`. Affected: code that looped over
every `DataType`.

## Numbers print the same text on every runtime

`tostring`, concatenation (`..`), `string.format('%s')`, JSON output and conversions to CLR strings now
share one formatter that reproduces .NET Core's output on every runtime: the fewest significant digits
that read back as the same number, in the invariant culture. Output on .NET is unchanged.

- On Mono and Unity (Mono and IL2CPP), numbers that need more than 15 digits used to lose digits:
  `2^53` printed `9.00719925474099E+15`. It now prints `9007199254740992`, as on .NET.
- Concatenation and `%s` used the process culture: `1.5 .. ''` gave `1,5` under a decimal-comma culture.
  They now always give `1.5`.
- Negative zero prints `-0` everywhere (Mono printed `0`).

Who is affected: scripts and hosts that compare printed numbers as text, mostly on Unity.

Since then a Lua 5.2 script writes a number that is not whole with 14 digits, as Lua 5.2 does
([below](#a-lua-52-script-writes-a-number-with-14-digits-as-lua-52-does)); JSON and `DynValue.ToString` keep the digits that read back.

## Exceptions from C# methods called through reflection

A C# method that threw, called from Lua through reflection, reached the
host as a `TargetInvocationException` wrapping the real exception; through
the compiled path it reached the host as itself. Reflection is what
`InteropAccessMode.Reflection` uses, what every call uses on AOT platforms
(IL2CPP, iOS), and what a `BackgroundOptimized` method uses until it is
compiled. The original exception is now rethrown on every path, with its
stack trace. Affected: hosts on IL2CPP or iOS, or using `Reflection`, that
caught `TargetInvocationException` and read `InnerException`.

The same holds for property getters and setters. An `ArgumentException` or
`InvalidCastException` that a setter throws itself also reaches the host as
it is, in every access mode; the compiled setter reported it as a type
mismatch (`ScriptRuntimeException`). A value the property cannot take is
still a type mismatch.

## The Unity package requires Unity 2021.3

`package.json` of `org.moonsharp.moonsharp` and
`org.moonsharp.debugger.vscode` declares `"unity": "2021.3"` (it was
`2020.3`). The fork targets Unity 2021.3 LTS, 2022.3 LTS and Unity 6 LTS,
which `.github/workflows/unity.yml` tests; 2020.3 is out of support and was
never tested. Nothing in the package needed the lower number. Affected:
projects on Unity 2020.3.

## NativeAOT counts as an AOT platform

`Script.GlobalOptions.Platform.IsRunningOnAOT()` returned false on .NET
NativeAOT: its probe compiles an expression tree, which NativeAOT interprets
instead of refusing. It now reads `RuntimeFeature.IsDynamicCodeSupported`
where the runtime has it, and returns true on NativeAOT. There, as on IL2CPP,
every descriptor uses `InteropAccessMode.Reflection` whatever mode was asked
for, `_MOONSHARP.is_aot` is true and the platform name ends in `.aot`.
An IL2CPP player has no code for the other modes any more, so there it is `Reflection` also when an
`IPlatformAccessor` of the host says that the platform is not AOT.
Affected: hosts published with NativeAOT that checked these values or
counted adapter compilations.

## The browser package runs without dynamic code

`src/Hosting/browser` now sets `DynamicCodeSupport=false`, so the browser
counts as an AOT platform: `_MOONSHARP.is_aot` is true, the platform name
changes from `core.dotnet.clr4.netcore` to `core.dotnet.clr4.netcore.aot`, and
CLR interop descriptors use `InteropAccessMode.Reflection` instead of compiled
expression trees (which the browser interpreted anyway). With the interpreter's
new `ILLink.Substitutions.xml`, the trimmer then drops `System.Linq.Expressions`
from the download (docs/hosting.md, "Browser budget"). The same substitutions
apply to any trimmed app that turns dynamic code off, NativeAOT included; such
apps already ran with `IsRunningOnAOT()` true, so only their size changes.

A Release build of the browser package also needs the `wasm-tools` workload
(`dotnet workload install wasm-tools --version 10.0.402`); without it the
build stops with NETSDK1147 instead of shipping the 976 KB prebuilt runtime.
Affected: browser hosts that read `is_aot` or the platform name, and anyone who
builds the browser package.

## Generic extension overloads that AOT cannot instantiate are skipped

When a script calls an extension method by name, MoonSharp instantiates each
generic candidate for the userdata's type. On NativeAOT an instantiation the
app never compiled threw `NotSupportedException` and ended the lookup, so
`list:Sum()` failed although `Sum(IEnumerable<int>)` existed. Such a
candidate is now skipped like one whose arguments do not fit; when no
candidate is left, the member is missing, as for any unknown name.
Affected: hosts on NativeAOT that registered extension types.

## Trimmed apps keep the members of registered types

`UserData.RegisterType<T>()`, `RegisterType(Type, ...)` and
`RegisterExtensionType(Type)` carry trimming annotations
(`DynamicallyAccessedMembers`). An app trimmed by the .NET SDK or published
with NativeAOT now keeps every member of a type it registers with a
`typeof` or a type argument, without a descriptor file, and grows by those
members. A `Type` computed at run time gets a trim warning in the host's
build, as other reflection does. Unity's linker is not known to read these
annotations; keep using `link.xml` or `[Preserve]` there.

## Extension methods from every registered class are found

A userdata looked for extension methods only when an extension class had
been registered since its previous lookup. After a script used one
extension method of a type, the others stayed invisible ("cannot access
field") until another extension class was registered. Every registered
extension method is now found. Affected: hosts that register extension
methods for one type from several static classes
([upstream #102](https://github.com/moonsharp-devs/moonsharp/issues/102)).

## Types that hide inherited members with `new` can be registered

Registering a type that hides an inherited property, field or event with
`new` (for example a command type whose `Connection` property returns a
more derived connection) threw "Multiple members named ... are being
added". The type now registers and scripts see the member that C# code
sees through that type: the most derived visible one. Affected: hosts
that worked around the exception with wrapper types
([upstream #286](https://github.com/moonsharp-devs/moonsharp/issues/286)).

## Delegates compiled at run time can be passed to scripts

A delegate built with `Expression.Compile()` or a `DynamicMethod` threw
`NullReferenceException` when converted for a script, because its method
has no declaring type. Such delegates are now called through their
`Invoke` method. Affected: hosts that wrapped them in a lambda to work
around the exception
([upstream #291](https://github.com/moonsharp-devs/moonsharp/issues/291)).

## A CLR callback that returns null gives the script nil

A `CallbackFunction` whose function returned `null` instead of a
`DynValue` made the VM throw `NullReferenceException`. Scripts now
receive `nil`. Affected: hosts that relied on the exception to detect
such callbacks
([upstream #307](https://github.com/moonsharp-devs/moonsharp/issues/307)).

## Hosts choose the version of a context, and a dump names its version

A context runs Lua 5.5 unless the host asks for Lua 5.2 (the first entry of
this file; [hosting.md](hosting.md), "Lua 5.5 and Lua 5.2 contexts"). What
can be noticed besides the default:

- Java: the record `ContextOptions` has a seventh component, `lua52`. The
  constructors with five and six arguments stay; code that deconstructs the
  record in a pattern needs the seventh component.
- C: `moonsharp_context_create` takes `MOONSHARP_CONTEXT_LUA52` (8) in its
  options.
- Browser: the export `CreateContext` takes a seventh argument. The package's
  own `moonsharp.js` passes it; only code that called the export directly is
  affected.
- A chunk dumped by a Lua 5.5 script says so in its header (a flag; see
  "Dumps have one format, and a dump of another version is refused").
  Loading a chunk of the other version fails with `SyntaxErrorException`,
  "bad binary format (the chunk was compiled for Lua 5.5 and this script
  runs Lua 5.2)".
- The command line tools take the version: `moonsharp --lua 5.5 ...` and
  `moonsharp-host run|validate|compile --lua 5.5 ...`.

## Dumps have one format, and a dump of another version is refused

`Script.Dump` and `string.dump` write one format, number 0x172, and after the
number one byte of flags that says what the dump holds: 1 source locations,
2 an instruction that only Luau's syntax compiles to, 4 a Lua 5.5 script,
8 register code, which every dump has. Before, each combination had a number of its
own (0x15D to 0x164), and the formats of earlier versions (0x151, 0x152,
0x155 to 0x158) still loaded unless they held a generic `for`.

- **A dump made by any other version does not load:** `SyntaxErrorException`,
  "bad binary format (the chunk was made by another version of MoonSharp:
  make this bytecode again with this version)". A dump belongs to the version of the library that wrote
  it; ship bytecode with the library that loads it, or ship source
  ([game-start.md](game-start.md)). Earlier versions refuse the new format
  with "Invalid version".
- After the flags comes `Script.VERSION`. A dump loads only into the release that wrote it, also when two releases have
  the same format number. `Script.CanLoadDump(stream)` asks for this and for the version of Lua without an exception: a
  host that keeps dumps compiles its source again when it is false.
- [A dump holds register code alone](#a-load-makes-register-code-alone-and-a-dump-holds-nothing-else); one without does not load.
- A flag that this version does not know is "bad binary format (Invalid
  flags)".
- Source locations take less than half of the bytes they took: with them a dump is about 14% smaller.
- Who is affected: a host that stored dumps and loads them with a newer
  library. Compile them again; the source is the only thing that lasts.
- The code that read the old formats is gone, with the two instructions that
  only they used; the library is 512 bytes smaller.

## No name has a meaning for the interpreter

The call of a generic `for`'s iterator was a call instruction with the name
"for..in", and `...` was the local with the name "...". The fusion pass, the
short way to `next`, the debugger and the check of dumps knew both by those
names. Source cannot write either name, but a dump can, and so can whatever
else builds symbols. Now the call is an instruction of its own (`IterCall`)
and the `...` of a function has a mark on its symbol (in a dump, the high bit
of the symbol's type). Names are for messages and the debugger only.

- **The message of a `for ... in` over a value that cannot be called** lost
  its tail. Before: "attempt to call a nil value near 'for..in'". After:
  "attempt to call a nil value", which is the text of Lua 5.2. The position
  in front and the traceback ("in function 'for iterator'") are the same.
- **A dump of a function with a parameter after `...`** (`function(..., a)`,
  which Lua 5.2 mode accepts and where `...` is then one value) loads. The
  check of dumps refused it by the name of that parameter.
- Dumps: part of the one new format (see below); nothing else to do.

## The code of a dump is checked when it is loaded

Every dump is checked before any of it runs, by `load`, `LoadStream`,
`LoadFile` and the hosts alike
([research/2026-12-24-checked-bytecode.md](research/2026-12-24-checked-bytecode.md)).
Before, only the header and the counts were read with care, and a dump that
somebody had changed could fail with any .NET exception, end the process or
write into the locals of its caller. What can be noticed:

- A dump that `Script.Dump` or `string.dump` wrote loads and runs as before.
  The check costs about half of a load (193 files, 500 KB of dumps, .NET 10 on
  x64: 6.6 ms without it, 12.5 ms with it, 22.8 ms from source).
- A dump that was changed, or written by another tool, is refused with
  `SyntaxErrorException`, "bad binary format (...)", when the compiler could
  not have written it: a jump out of its function, a local, upvalue or
  constant that does not exist, a value stack of two depths at one
  instruction, an instruction of another format, a chunk without `_ENV`. The
  message names the instruction. Nothing is repaired.
- Dumps of the older formats are not read any more (the next section).
- `ScriptOptions.BinaryChunks` and the hosts' `allowBytecode` are unchanged,
  with the same defaults.
- With a memory limit, the values that wait to be closed (`local x <close>`)
  and the lists of upvalues of a closure count. A limit that a script met by
  a few bytes can refuse it now.
- Lua 5.5: a named vararg table (`...t`) whose `n` cannot be read is the
  error "vararg table has no proper 'n'" in every case; a dump could make it a
  `NullReferenceException`.
- A dump with Luau's instructions (the flag in its header: `//`, `{}` in a
  string, or any `for ... in` loop compiled with `GeneralizedIteration`) loads
  only in a `Script` that has `LuauFeatures` set. Before, any `Script` loaded
  it, also one that refuses the same source. Set the option where the dump is
  loaded, or compile without it.
- A string or a file is one dump: bytes after its end are "bad binary format
  (Bytes after the end of the chunk)". Before, they were ignored. A stream that
  the host passes to `LoadStream` is read up to the end of the dump and can
  hold more behind it, as before.
- A text that starts with `MoonSharp_dump_b64::` is a dump: under mode `t` (and
  for `LoadString` and `DoString` where `BinaryChunks` is not `Allowed`) it is
  "attempt to load a binary chunk", and when its base64 holds no dump it is
  "bad binary format (Not a MoonSharp chunk)". Before, source text in that
  wrapping was compiled as source.
- What the check needs while it runs counts against `MemoryLimit` and is given
  back when the load ends: about 13 bytes for an instruction, more for code
  with deep expressions. A dump whose check needs more than a few times its
  own length is refused ("the dump takes too much to check").
- A script that loads a long dump with `load` can be stopped by
  `InterruptHandler` during the check.

## `debug.getmetatable` returns nil for values without a metatable

For a table without a metatable, or a type without a type metatable,
`debug.getmetatable` returned a table value wrapping nothing: it was not
`nil`, and using it threw `NullReferenceException`. It now returns `nil`,
as `getmetatable` and Lua do. Affected: scripts that used the debug
library to inspect metatables
([upstream PR #173](https://github.com/moonsharp-devs/moonsharp/pull/173)).

## `json.parse` reads nested arrays

`json.parse` used the Lua lexer, which reads `[[` as the start of a long
string, so JSON such as `[[1,2],[3,4]]` failed with "Unexpected token".
It now reads `[[` as two array openings. Affected: hosts that inserted
spaces between brackets as a workaround
([upstream #219](https://github.com/moonsharp-devs/moonsharp/issues/219)).

## `tonumber` reads Lua numerals

`tonumber(s)` used .NET number parsing. It returned `nil` for
hexadecimal numerals such as `"0x23"`, and returned numbers for strings
that Lua rejects, such as `"1,000"` (1000) and `"(5)"` (-5). It now
follows Lua 5.2: decimal or hexadecimal numerals (with an optional
fraction and `p` exponent), an optional sign and surrounding whitespace.

```lua
print(tonumber("0x23"), tonumber("1,000"))   -- before: nil 1000   now: 35 nil
```

A numeral that is too large is infinity on every runtime, as a literal too. Unity,
Mono and .NET Framework gave `nil` for `tonumber("1e999")` and a syntax error for
the literal `1e999`. **Affected:** a script that reads numbers from outside and
relied on `nil` for one that is too large should compare it with `math.huge`.

Three more numerals changed with it:

- A hexadecimal literal of more than 64 bits, such as `0x10000000000000000`, is a
  number, as `tonumber` read it already. It was a syntax error.
- A literal with a huge binary exponent, such as `0x1p99999999999`, is infinity (or 0
  with a negative one). It raised an `OverflowException` in the host, also through
  `load` and `pcall`.
- `tonumber("-0")` is -0 on Unity, Mono and .NET Framework too. It was 0 there.

Strings that arithmetic and the library functions turn into numbers
(`DynValue.CastToNumber`) follow the same rules: `"0x10" + 1` is 17,
and `"1,000" + 1` is an error where it was 1001. Affected: scripts that
passed formatted numbers to `tonumber` or used them in arithmetic
([upstream #229](https://github.com/moonsharp-devs/moonsharp/issues/229)).

## Standard streams set after a script is created are used

`Script.Options.Stdin`, `Stdout` and `Stderr` were read only while the
`Script` was constructed; setting them later had no effect and `io`
kept using the process console. The `io` module now switches to the
stream the options name when it next uses a standard file. A file value
a script already holds (`local out = io.stdout`) keeps its old stream.
Affected: hosts that set these options after creating a script
([upstream #70](https://github.com/moonsharp-devs/moonsharp/issues/70)).

## `json.parse` reads JSON string escapes

`json.parse` unescaped strings with Lua's rules: `é` failed with
"'{' expected near '\u'", while Lua-only escapes such as `\x41`, `\65`
and `\u{41}` were accepted. Strings now use JSON's escapes (`\"`, `\\`,
`\/`, `\b`, `\f`, `\n`, `\r`, `\t`, `\uXXXX`, with surrogate pairs kept
as two UTF-16 units), and other escapes are a parse error. Affected:
hosts that pre-processed JSON to avoid `\u` escapes, and input that
relied on Lua escapes.

## `json.serialize` escapes all control characters

`json.serialize` and `TableToJson` wrote a control character without a short
escape (`\0`, `\1`, `\v`, `\27`, ...) as it is, which JSON does not allow. It is
now written as `\u0001`. Affected: code that compares such output byte by byte.

## `json.serialize` writes mixed tables as objects

A table with keys 1..n was written as a JSON array even when it had other
keys, which were dropped: `{ 10, name = "x" }` became `[10]`. Such a
table is now an object, with integer keys written as strings
(`{"1":10,"name":"x"}`), as the host's JSON writer already did. A table
whose keys are exactly 1..n is still an array, and a table with only
integer keys that are not 1..n (`{ [3] = "c" }`) is now an object
instead of `{}`. Affected: scripts that relied on the dropped keys being
left out.

## `io.write` to the standard streams is not buffered

`io.write` and `io.stdout:write` kept text in a `StreamWriter` buffer
until `io.flush()`. Nothing flushed it when a script finished, so output
appeared late or never (each `Script` has its own writer). The standard
output and error files now write through. A script that writes much
small output can ask for buffering with `io.stdout:setvbuf("full")` and
flush itself. Affected: hosts that read the output stream and saw
partial text before
([upstream #161](https://github.com/moonsharp-devs/moonsharp/issues/161)).

## Delegates compiled from expression trees work on AOT runtimes

On NativeAOT and IL2CPP an expression-tree delegate is interpreted, and reading its `Method` throws.
Passing such a delegate to a script used to fail there; it is now called through its `Invoke` method.
Passing a delegate whose type is not `Func<ScriptExecutionContext, CallbackArguments, DynValue>` but has
the same signature used to throw `InvalidCastException`; it is now converted like any other delegate.
In a player of Unity 2021.3 a compiled expression over value types throws when it is called, also from C#
([unity-setup.md](unity-setup.md#il2cpp-of-unity-20213-and-20223)).

## `>` and `>=` follow Lua 5.2

**Before:** `a > b` ran as `not (a <= b)` and `a >= b` as `not (a < b)`.

**After:** `a > b` runs as `b < a` and `a >= b` as `b <= a`, as the Lua 5.2 manual defines them
([3.4.3](https://www.lua.org/manual/5.2/manual.html#3.4.3)). Operands are still evaluated left to right.

| Expression | Before | After (and Lua 5.2) |
|---|---|---|
| `(0/0) > 1`, `(0/0) >= 1`, `1 > (0/0)` | `true` | `false` |
| `x > y` with `__lt` and `__le` | `not __le(x, y)` | `__lt(y, x)` |
| `x >= y` with `__le` | `not __lt(x, y)` (an error without `__lt`) | `__le(y, x)` |
| `x > y` with only `__le` | `not __le(x, y)` | error: attempt to compare two table values |

`x >= y` with only `__lt` gives the same result as before (`not __lt(x, y)`). Errors for comparisons
of unrelated types name the operands of the comparison that runs, as Lua 5.2 does: `1 > 'x'` now
reports "attempt to compare string with number" (it said "number with string").

**Affected:** scripts that compare NaN with `>`/`>=`, and types whose `__le` is not the complement of
`__lt` (for example partial orders). Code compiled by an older version and loaded with `load` from a
`string.dump` keeps the old behaviour until it is recompiled.

## Comparison and `not` results are read-only

**Before:** `==`, `<`, `<=`, `>`, `>=` and `not` produced a new writable boolean each time.

**After:** they produce the shared read-only `DynValue.True` and `DynValue.False`, as the literals
`true` and `false` already did. This removes an allocation per comparison.

**Affected:** hosts that call `DynValue.Assign` on a boolean they received from a script. That now
throws `ScriptRuntimeException` ("Assigning on r-value") instead of changing the value; create a new
value with `DynValue.NewBoolean` instead. `DynValue.NewBoolean` still returns a writable value.

## `%` follows Lua 5.2 for negative divisors

**Before:** `a % b` was `IEEERemainder(a, b)`, plus `b` when that was negative. That is right for a
positive divisor and wrong for a negative one.

**After:** `a % b` is `a - math.floor(a/b)*b`, the Lua 5.2 definition
([3.4.1](https://www.lua.org/manual/5.2/manual.html#3.4.1)), in scripts and in dynamic expressions.
The result has the sign of the divisor.

| Expression | Before | After (and Lua 5.2) |
|---|---|---|
| `5 % -3` | `-4` | `-1` |
| `-5 % -3` | `1` | `-2` |
| `5.5 % -2` | `-2.5` | `-0.5` |
| `5 % (1/0)` | `5` | `nan` |
| `-5 % (1/0)` | `inf` | `nan` |

Positive divisors give the same results as before, except where the two formulas round differently
in the last bit for fractional operands.

**Affected:** scripts that use `%` with a negative or infinite divisor.

## Native recursion is limited to 200 levels and fails with an error

**Before:** recursion that runs through C# (a Lua function passed to `string.gsub` or `table.sort`
that calls them again, a C# callback that calls back into Lua, `coroutine.wrap` inside a coroutine),
source nested tens of thousands of levels deep, and deeply nested or cyclic data in `json.parse` and
`json.serialize` overflowed the native stack. The runtime then ended the whole process; no `catch` or
`pcall` could stop it.

**After:** the same limit as Lua 5.2 (`LUAI_MAXCCALLS`, 200) applies everywhere, as a count, so every
host stops at the same depth:

| What | Error |
|---|---|
| More than 200 nested entries into the VM from C# on one thread (`Script.Call`, callbacks, `coroutine.resume`) | `ScriptRuntimeException` "C stack overflow" (Lua 5.2's text); `pcall` catches it |
| Source with more than 200 nested expressions and blocks (`load`, `Script.LoadString`) | `SyntaxErrorException` "chunk has too many syntax levels" |
| `json.parse` input or `json.serialize` tables more than 200 levels deep, or cyclic tables | `json nesting exceeds 200 levels` (a `ScriptRuntimeException` from Lua) |

Chains of any length, such as a generated `1+1+...+1` with a million terms or `a.b.b.b...`, now
compile without recursion, as in Lua; they used to overflow the stack too. A stack probe
(`RuntimeHelpers.EnsureSufficientExecutionStack`) stays behind the VM count for threads with a small
stack.

**Affected:** code nested deeper than Lua 5.2 allows, which MoonSharp used to accept as long as the
stack held. The stack probe does not work on Mono here (a test on Mono 6 overflowed inside it) and is
unverified on IL2CPP; the counts work everywhere.

## `xpcall` message handlers only see errors that reach them

**Before:** an error raised below an `xpcall` ran its message handler even when an inner `pcall`
caught the error first, and an error crossing several C# callbacks could run a handler once per
callback level.

**After:** the handler runs once, for errors that reach its `xpcall`, as in Lua.

**Affected:** scripts whose message handlers have side effects (logging, counters).

## `InterpreterException.CallStack` keeps the innermost frames

**Before:** when an error crossed C# callbacks (for example a Lua function called from `string.gsub`),
each level overwrote `CallStack`, and the host saw only the outermost frames.

**After:** `CallStack` is filled once, where the error is first caught, and lists every frame from
the error outwards.

**Affected:** hosts that print `CallStack`; the list is longer and starts where the error happened.

## `pcall` catches compile errors raised while a script runs

**Before:** a `SyntaxErrorException` raised from running code, for example `require` of a module
with a syntax error or a C# function that loads source, went past `pcall` and `xpcall` to the host.

**After:** `pcall` and `xpcall` catch it like any other error and return `false` and the message, as
in Lua. Without a `pcall` the host still receives the `SyntaxErrorException`.

**Affected:** scripts that call `require` or loader functions inside `pcall`.

## Coroutines can run C# functions

**Before:** `coroutine.create(f)` with a C# function `f` (`select`, `string.upper`, `pcall`, a host
callback) produced a coroutine that `coroutine.resume` and `Coroutine.Resume(args)` refused with an
`InvalidOperationException`; only `Coroutine.Resume(context, args)` ran it, and only once.

**After:** it is an ordinary coroutine, as in Lua: resuming it calls the function; a tail call it
returns (as `pcall` does) runs inside the coroutine and may yield; `coroutine.create(coroutine.yield)`
yields its arguments and returns the next resume's arguments. `Coroutine.Type` is `Coroutine` for it;
`CoroutineType.ClrCallback` and `ClrCallbackDead` are no longer produced.

**Affected:** hosts that checked `Coroutine.Type == CoroutineType.ClrCallback`.

## Variables given no value hold nil

**Before:** `local x` with no value could pick up a value left on the stack (inside a `for ... in`
loop it read the iterator's state), and `local v = f()` where `f` returns nothing stored "no value",
so `type(v)` failed with "bad argument #1 to 'type' (value expected)".

**After:** both hold `nil`, as in Lua. A call with no results passed straight as an argument,
`type(f())`, still passes no value, as Lua does
([upstream #263](https://github.com/moonsharp-devs/moonsharp/issues/263),
[#258](https://github.com/moonsharp-devs/moonsharp/issues/258)).

**Affected:** scripts that read a variable declared without a value and got the leftover value.

## Parameters and `...` receive what Lua 5.2 passes

**Before:** a parameter that received a call with no results, `g(f())` where `f` returns nothing,
held "no value", so `type(a)` in `g` failed with "bad argument #1 to 'type' (value expected)". And
`...` that received no values held one nil: in `function v(a, ...)` called as `v(1)`,
`select('#', ...)` was 1 and `f(...)` passed `f` a nil.

**After:** the parameter holds nil, and `...` holds no values (`select('#', ...)` is 0), as in Lua.

**Affected:** scripts that relied on `select('#', ...)` being 1 for an empty `...`, or on the error.

## Values from the VM are read-only copies

The VM keeps values as internal structs on its stack, in locals and in upvalues, and creates a
`DynValue` only where a value leaves it: arguments of C# functions, values a script stores in a
table, results of `Script.Call`, debugger views.

**Before:** a C# function could receive the very `DynValue` a script local held (usually a read-only
clone), arithmetic results were writable, and `Closure.GetUpvalue(i)` returned the upvalue's own
cell, documented as the way to change it (`GetUpvalue(i).Assign(v)`). Every `DynValue` took a
`ReferenceID` from a counter when created.

**After:**

- Every `DynValue` the VM creates is read-only; `Assign` on one throws `ScriptRuntimeException`
  ("Assigning on r-value"). Values the host creates with `DynValue.New*` stay writable.
- Nil, booleans and the integers -256..4095 come from shared instances, so two results can be the
  same object (`ReferenceEquals`); compare with `Equals` or by value.
- `Closure.GetUpvalue(i)` returns a read-only copy of the value. Use the new
  `Closure.SetUpvalue(i, value)` to change the variable; every closure that shares it sees the change,
  as with `debug.setupvalue`.
- `ReferenceID` is assigned when first read, so the numbers are sparse; they are still unique per
  thread. `DynValue` no longer caches its hash code.

**Affected:** hosts that call `Assign` on values received from scripts, that change upvalues through
`GetUpvalue(i).Assign`, or that compare values by reference.

## Keys set to nil are gone for hosts, and every one of them is forgotten

Two dead-key bugs are fixed:

- `Table.Pairs`, `Table.Keys` and `Table.Values` returned keys whose value
  had been set to nil, as pairs with a nil value. Hosts that convert tables
  saw fields the script had removed: `json.serialize` wrote `null` for
  them, and `Dictionary` conversion and the Lua-source serializer kept
  them. (The host JSON writer already skipped them, see "Host JSON output
  skips fields set to nil".)
- A key set to nil is forgotten when the next new key is stored, so it goes
  to the end of the `pairs` order when it gets a value again. Only the first
  such key was forgotten; the others kept their old place. Now every one is.

```lua
local o = { a = 1, b = 2 }; o.b = nil
print(json.serialize(o))   -- before: {"a":1,"b":null}   now: {"a":1}

local u = {}
u.a = 1; u.b = 2; u.c = 3
u.a = nil; u.b = nil
u.d = 4                    -- forgets a and b (before: only a)
u.b = 5; u.a = 6
for k in pairs(u) do io.write(k, ' ') end
-- before: b c d a   now: c d b a
```

`pairs` in a script never returned the nil keys and still does not. Affected:
hosts that enumerate tables (`Table.Pairs`, `Keys`, `Values`,
`json.serialize`, `Dictionary` conversion, the Lua-source serializer) and
scripts or snapshot tests that depend on the `pairs` order after clearing
more than one key.

## Tables have an array part

Tables now keep integer keys 1..n in an array and every other key in one
hash part, instead of a linked list indexed by three dictionaries. Values,
`#t` and the `pairs` order stay as they were (insertion order, with the
dead-key rule above). What a host can see:

- Integer keys below 1 stored with `Table.Set(int, ...)` are the same keys
  a script uses. They used to live in an index that `t[0]` and `t[-1]` never
  reached, so a host's `t.Set(0, v)` was invisible to the script, and a
  later `pairs(t)` failed with "invalid key to 'next'".
- `Table.Remove(key)` returns false for a key whose value was set to nil.
  It returned true while the dead key was still stored.
- `Table.Pairs`, `Keys` and `Values` follow the rules of `next`: clearing
  fields while enumerating is allowed; whether a key added during the
  enumeration is visited is not defined.

## `Table.Set` with a null value, multi-key errors and `TablePair.Value`

`Table.Set(key, null)` threw `NullReferenceException`; a null value now
means nil, as `t[k] = nil` in a script. The error of a multi-key
`Table.Get`/`Set` whose path breaks now names the key ("Key 'settings'
did not point to anything") instead of printing "Key '{0}' ...".
Setting `TablePair.Value` recursed until the process
ended with a stack overflow; it now sets the pair's value (a copy: the
table does not change). Affected: hosts that caught those exceptions.

## A fractional number picks a floating-point overload

**Before:** a Lua number weighed the same for every integer parameter and for
`float`, so with overloads `F(int)` and `F(float)`, `F(1.5)` called `F(int)`
when that overload sorted first, and the fraction was lost.

**After:** a number with a fractional part (or NaN) weighs less for an
integer parameter than for `float`, `double` or `decimal`, so `F(1.5)` calls
`F(float)`. A whole number such as `F(2)` picks the same overload as before,
and a fractional number still converts to an integer parameter when no
floating-point overload exists. The overload cache records whether each
number argument is whole, so a cached choice for `F(2)` is not reused for
`F(1.5)`
([upstream #293](https://github.com/moonsharp-devs/moonsharp/issues/293)).

**Affected:** hosts with integer and `float` overloads of one method whose
scripts pass fractional numbers.

## An exact type match beats a custom converter

**Before:** an argument that a custom converter
(`Script.GlobalOptions.CustomConverters.SetScriptToClrCustomConversion`) could
convert weighed the same as an argument whose type matched the parameter
exactly, so the overload that sorted first won. With a string-to-`Tag`
converter and overloads `Describe(Tag)` and `Describe(string)`,
`Describe("x")` called `Describe(Tag)`.

**After:** the exact match wins: `Describe("x")` calls `Describe(string)`. A
converter still beats every other conversion (number to `int`, number to
string, table to list), so arguments that only the converter can take reach
the converter's overload as before
([upstream #294](https://github.com/moonsharp-devs/moonsharp/issues/294)).

**Affected:** hosts with custom converters and overloads that take both the
converter's target type and the argument's own type, for example a
number-to-`int` converter on a method with `F(int)` and `F(double)`, where a
number now calls `F(double)`.

## Static members of base classes are visible through derived types

**Before:** a registered type exposed only the static members it declared
itself. `Square.Make()` failed with "cannot access field Make" when `Make`
was a static method of `Square`'s base class, although C# code can call it
that way.

**After:** a type also exposes the static methods, properties, fields and
events of its base classes, as C# does. A static member that the derived
type hides with `new` stays hidden, and same-named static methods of the
derived and base types become overloads of one member. Static members
declared in the core library (`object.ReferenceEquals`,
`object.Equals(a, b)`, the statics of `Enum`, `EventArgs`, `Exception` and
other framework base types) stay out, so member lists, Hardwire output and
LuaCATS definitions do not fill up with them
([upstream #175](https://github.com/moonsharp-devs/moonsharp/issues/175),
[PR #336](https://github.com/moonsharp-devs/moonsharp/pull/336)).

**Affected:** hosts that list a descriptor's members, scripts that relied
on such a member being missing, and Hardwire and LuaCATS output for types
whose base classes declare public statics: the new members appear on the
derived type too. For example, a registered Unity component now also exposes
the public static methods of `UnityEngine.Object`, such as `Destroy` and
`Instantiate`. (Those of an engine's classes are [hidden again](#scripts-do-not-see-what-unitys-classes-call-by-name).)

## Lists and dictionaries become tables under automatic registration

**Before:** with `UserData.RegistrationPolicy = InteropRegistrationPolicy.Automatic`,
a `List<T>`, an array or a `Dictionary<K,V>` passed to a script was
registered on the spot and became userdata, so `#list`, `ipairs` and
`pairs` did not work on it and indexing started at 0. The default policy
already gave tables.

**After:** lists (`IList`, arrays included) and dictionaries (`IDictionary`)
become tables under every policy, as documented: a copy with Lua indices
from 1. A type the host registers explicitly, or that a registered base
type or interface covers, is still userdata. Other enumerables and other
types are registered automatically as before
([upstream #274](https://github.com/moonsharp-devs/moonsharp/issues/274)).

**Affected:** hosts using automatic registration whose scripts call list or
dictionary methods (`list.Add`, `dict.ContainsKey`) or change the C#
collection through it. Register the collection type with
`UserData.RegisterType` to keep the userdata.

## Some library functions run without a call frame

`math.abs`, `ceil`, `floor`, `sqrt`, `sin`, `cos`, `exp`, `max` and `min`,
`string.len`, `sub` and `byte`, `type`, `select('#', ...)` and
`table.insert(t, v)` on a table without a metatable run inside the VM when
their arguments have exactly the types they expect: numbers for `math`, a
string and numbers for `string`, one value for `type`. They used to push a C#
call frame and create an execution context and an argument list on every
call. Any other call (a string where a number is expected, a missing argument,
a call result as the last argument, a `string.byte` range that is not one
character) takes the ordinary path, so results and error messages do not
change.

Such a call does not appear in a call stack while it runs. These functions
call no script code on the fast path, so no traceback, debugger stop or hook
can see the difference; the one error they can raise there, `table.insert`
storing a value owned by another `Script`, has no `insert` frame in its stack. The fast path follows the
function object, not its name: a script that assigns `math.floor = f` calls
`f`, and a local copy of the library function keeps the fast path.

Register code ([register-code.md](register-code.md)) runs `string.find`, `match`, a range of `byte`, a step of `gmatch` in a `for` and
`tonumber(x)` in the same way. A pattern with a mistake takes the ordinary path, so its error has the text, the position and the call
stack it had. When the interrupt handler stops a script in the middle of a long match, the call stack of the exception begins at the Lua
function and has no `find` above it.

## A script keeps patterns, and a chain of `..` makes one string

**Before:** each call read the text of its pattern again; `a .. b .. c .. d` made three strings, the memory limit counted all three.

**After:** a script keeps the last 32 patterns of up to 128 characters in a form that is faster to match, 0.5 to 1.5 KB each as a rule. The memory
limit counts one when it is made, and a measurement (`Script.MeasureMemory`, or a limit that is close) lets go of all of them. A longer
pattern is counted while a call uses it. Register code joins up to eight values of a chain at once and the limit counts one string; the
number of instructions that the interrupt handler gets is the same as before. Results, metamethods and errors do not change.

**Affected:** hosts that compare exact memory numbers, and nobody else.

## Fused instructions: dump format, instruction counts, debugger stops

The compiler emits fewer, larger instructions. Results do not change; what a
host can see:

- **Binary dumps** (`Script.Dump`, `string.dump`) are format 0x156, or
  0x155 without source locations. Older MoonSharp versions reject them with
  "Invalid version". Dumps in the formats 0x152 and 0x151 still load. Dumps in
  0x154 and 0x153, which only development builds of this fork wrote, do not:
  compile the script again. A dump holds no fused instructions any more; they
  are found when it is loaded.
- **Instruction counts** are lower, so `AutoYieldCounter` yields and
  `ScriptOptions.InterruptHandler` calls come after more script work than
  before. A numeric `for` iteration with an empty body was 5 instructions and
  is now 1; the condition `if i < n then` with locals `i` and `n` was 5 and
  is now 1, and so are `x = x + 1`, `if x then`, `x = t.y`, `t.y = x`, the
  step of a `pairs` or `ipairs` loop and a field of a constructor whose value is
  a local or a constant (`{ x = v, y = 1 }`). While a debugger is attached,
  every instruction runs unfused, so it sees the same instructions
  and stops as before. `-3` and `60 * 60 * 24` are one constant in the
  bytecode, with or without a debugger: the compiler computes `+`, `-`, `*`,
  `/` and unary minus on number literals. Results and errors do not change.
- **Debugger stops in a numeric `for`.** The `for` line is a stop when the
  loop starts; each later iteration stops on the `end` line only. Stepping
  through `for i = 1, 2 do x = x + i end` written on lines 2 to 4 went
  2, 3, 4, 2, 3, 4, 2, 4; it now goes 2, 3, 4, 3, 4. A breakpoint on the `for`
  line is hit once per loop, not once per iteration.

## `goto` out of a `for` loop

A `goto` that left a numeric or generic `for` loop left the loop's control
values on the value stack, so an enclosing `for` loop then read them as its
own: it skipped or repeated iterations. The jump now removes them, as `break`
does. Affected: scripts that `goto` a label outside a `for` loop (a
`continue` label inside the same loop body was not affected).

## `require` follows Lua 5.2: `package.preload`, `package.path` and `package.searchers`

**Before:** `require` looked in `package.loaded`, then asked the script
loader, which read only the `LUA_PATH` global and `ModulePaths`. `package`
had only `loaded` and `config`
([upstream #285](https://github.com/moonsharp-devs/moonsharp/issues/285),
[upstream #332](https://github.com/moonsharp-devs/moonsharp/issues/332)).

**After:** `require` works as in Lua 5.2 (manual §6.3):

- `package.preload[name]` is the loader of module `name`, tried before any
  file. Hosts can put C# functions there.
- `package.path` is a string, empty at first. Loaders derived from
  `ScriptLoaderBase` search its templates first, then the `LUA_PATH` global
  or `ModulePaths` as before, skipping templates already tried. It starts
  empty because hosts often set `ModulePaths`, or a new loader, after
  creating the `Script`; those paths keep working, and a script cannot
  remove them. `IgnoreLuaPathGlobal` now ignores `package.path` as well.
  Loaders that do not derive from `ScriptLoaderBase` ignore `package.path`.
- `package.searchers` lists the functions `require` asks for a loader:
  `package.preload`, then the script loader. Scripts can add their own.
  `package.loaders`, the Lua 5.1 name that Lua 5.2 keeps, is the same table.
- The loader receives the module name and an extra value (the file name
  for a file); before, only the name.
- A module that stores its value in `package.loaded[name]` and returns
  nothing gets that value from `require`; before, `require` replaced it
  with `true`. `false` in `package.loaded` no longer counts as loaded.
- When nothing is found, the error lists what was tried, at the position
  of `require`'s caller:

  ```text
  before: libfunc_require:(12,1-44): module 'util' not found
  now:    main:(3,0-28): module 'util' not found:
          	no field package.preload['util']
          	no file 'scripts/util.lua'
  ```

  Called from C# (`pcall(require, 'util')`, `Script.Call`), the message has
  no position. A loader not derived from `ScriptLoaderBase` is named instead
  of the files: `no module 'util' in InMemoryScriptLoader`.

`require` is still compiled from Lua on first use, so loading still yields
inside coroutines, works under `pcall` and from `Script.Call`, and chunk
names do not change. The internal global `__require_clr_impl` now returns
the module or its loader; scripts should call `require`.

**Affected:** hosts or tests that match the text of the "not found" error;
scripts that tested `package.path` or `package.preload` for nil; modules that
fill `package.loaded` themselves and relied on `require` returning `true`.

## Lua patterns follow Lua 5.2

`string.find`, `match`, `gmatch` and `gsub` no longer run KopiLua's port of the Lua 5.1 matcher.
A port of Lua 5.2.4's `lstrlib.c` over string indices replaced it: it gives the same results as
`lua5.2` on 219,075 generated ASCII cases. A pattern item still matches one UTF-16 code unit.
What a script can notice:

| Case | Before | Now |
|---|---|---|
| `('  ' .. long .. '  '):match('^%s*(.-)%s*$')` on a string of more than a few dozen characters ([#318](https://github.com/moonsharp-devs/moonsharp/issues/318)) | error "pattern too complex" | the trimmed string; the limit is 200 nested items, as in Lua |
| A code unit above 255 in the subject or the pattern ([#187](https://github.com/moonsharp-devs/moonsharp/issues/187)) | compared by its low byte: `'\n'` matched `上` (U+4E0A), `%s` matched it too | compared whole; it belongs to no class (`%a`, `%s`, `%p`...), so only `.`, itself, a range such as `[一-龥]` or a complement (`%A`, `[^x]`) matches it |
| `%p` ([#134](https://github.com/moonsharp-devs/moonsharp/issues/134)) | .NET `IsPunctuation`: missed `$`, `+`, `<`, `=`, `>`, `^`, `` ` ``, `\|` and `~` | C's `ispunct`: every printable ASCII character that is not a letter, digit or space; below 256 also symbols such as `¢ © ° ×` |
| `'\0'` in a pattern | rewritten to `%z`, so `[\0-\31]` matched only `'\0'`, `'-'` and `'\31'` | an ordinary character; `%z` still works |
| `s:find(p, init)` or `s:match(p, init)` with `init` past `#s + 1` | moved back to the end: `('abc'):find('', 10)` gave `4 3` | `nil`, as in Lua 5.2 |
| `%b` without its two characters | error "unbalanced pattern" | error "malformed pattern (missing arguments to '%b')" |
| A back reference to a missing capture, `('a'):find('(a)%2')` | error "invalid capture index 2" | error "invalid capture index %2" |
| A `gmatch` iterator called through `pcall` or another C# function | `NullReferenceException` | works |

Unchanged: classification below 256 other than `%p` (`é` is still a letter), `gsub` with a table
reading it without `__index`, and `gsub` with a negative count replacing nothing (Lua 5.2 replaces
everything there; Lua 5.3 and later replace nothing). A `gsub` that matches nothing now returns the
subject string itself.

Affected: scripts that relied on any "Before" column. The old matcher is kept in the tests
(`KopiLuaPatternOracle`); `StringPatternTests` compares the two over 228,000 generated cases and
allows only the differences above.

## LuaBase, CharPtr and LuaLBuffer are gone

The public classes `LuaBase`, `CharPtr` and `LuaLBuffer` in
`MoonSharp.Interpreter.Interop.LuaStateInterop` were helpers for porting C library code: a C-string
pointer emulation, `ctype.h` functions and `lua_*`/`luaL_*` look-alikes. MoonSharp's own ports used
them (`string.format` and the pattern functions); neither does any more, so they left the
interpreter (7 KB of the DLL). `LuaState` and `ScriptExecutionContext.EmulateClassicCall` stay.

Affected: hosts that subclass `LuaBase` or use `CharPtr`. Copy the three files from MoonSharp 2.0
([LuaStateInterop](https://github.com/moonsharp-devs/moonsharp/tree/fbd03678d5c0f731d731d099211c7f4a3a1ae8b7/src/MoonSharp.Interpreter/Interop/LuaStateInterop))
into your project; they need only the public API. Scripts are not affected.

## Typed calls from C# to Lua

New, nothing changes for existing calls. `Closure.Call<TResult>()` up to
`Closure.Call<T1, T2, T3, T4, TResult>(...)` call a Lua function with typed
arguments and return its first result as `TResult`:

```csharp
Closure area = script.DoString("return function(w, h) return w * h end").Function;
double a = area.Call<double, double, double>(3, 4.5);
```

Arguments convert as `Call(params object[])` converts them (custom
converters, `ExactInt64Interop`, ownership checks and errors included), and
the result as `DynValue.ToObject<T>()` converts it. Numbers, booleans,
strings, tables, functions and `DynValue`s go to the function without boxing,
without an argument array and without a `DynValue` each; a `double`,
`float`, `int`, `long`, `bool`, `string`, `Table` or `Closure` result comes
back without a `DynValue`. A call with three numbers and a number result
allocates nothing (224 bytes through `Script.Call`). With `DynValue` as
`TResult` all results come back, as `Call()` returns them; use it when the
result does not matter.

## Lua functions convert to delegate parameters

**Before:** a Lua function passed to a C# parameter of type `Action`,
`Func<...>` or any other delegate type failed with "cannot convert" (or
"function call doesn't match any overload"); only `Closure`,
`ScriptFunctionDelegate`, `object` and `DynValue` parameters took one
([upstream #186](https://github.com/moonsharp-devs/moonsharp/issues/186)).

**After:** the function converts to the delegate when its `Invoke` has up to
four parameters, none by reference; the delegate converts its arguments and
result as the typed calls above. `Closure.ToDelegate<TDelegate>()` does the
same from C#. A function returns the same delegate for a type every time, so
a handler added with `+=` can be removed with `-=`. The delegate keeps the
function and its script alive. Overloads still prefer `Closure`,
`ScriptFunctionDelegate`, `object` and `DynValue` parameters; a delegate
parameter weighs less, so only calls that failed before change.

On AOT platforms the delegate for a type with value-type parameters or
result needs code compiled ahead of time: the source generator writes it for
delegate types its generated members take and for delegate types listed with
`[assembly: MoonSharpUserDataTypes]` (`GeneratedUserData.RegisterAll()` or
`RegisterDelegateTypes()` registers them), or register one with
`UserData.RegisterDelegateType<TDelegate>(factory)`. Without one, the
conversion fails with an error that names the type and these fixes.

**Affected:** hosts whose scripts relied on such calls failing; the source
generator no longer registers a listed delegate type as a userdata type by
reflection (it warned MSUD002 for it before), it writes the factory instead.

## Overload choices follow custom converters added later

**Before:** the overload resolver remembered its choice for the last five
argument signatures of a method, and kept it after a custom converter was
set or removed. With `G(int)` and `G(string)`, `o:G(2)` called `G(int)`;
after a number-to-`string` converter it still called `G(int)`, although the
converter weighs more than the number downcast.

**After:** setting, removing or clearing a script-to-CLR converter makes
every method resolve its overloads again. Overloaded calls whose arguments
are nil, booleans, numbers, strings or functions now look the overload up in
a table keyed by the argument kinds (and whether each number has a fraction),
filled from the same weights; the table is skipped while any custom
converter is registered or an extension method of the same name applies.

**Affected:** hosts that register custom converters after scripts have
called overloaded methods.

## Empty result lists are no values

**Before:** a C# function that returned no values (`DynValue.NewTuple()`
with no arguments, and so `table.unpack({})`, `string.byte('')`,
`coroutine.yield()` resumed with nothing) gave one nil:
`select('#', table.unpack({}))` was 1, `f(1, table.unpack({}))` passed `f`
two values, `pcall(table.unpack, {})` returned `true, nil`, and a coroutine
resumed with no values saw one nil from `coroutine.yield()`
([upstream #287](https://github.com/moonsharp-devs/moonsharp/issues/287),
[#198](https://github.com/moonsharp-devs/moonsharp/issues/198)). A Lua
function that returned nothing gave no values already, but `(f())` kept "no
value" instead of nil, and `return 1, f()` returned two values.

**After:** as in Lua 5.2. `DynValue.NewTuple()` with no values returns
`DynValue.Void`, the value a function that returns nothing gives; argument
lists, `return` lists, `pcall`, `coroutine.resume` and `coroutine.yield`
add no value for it, and parentheses turn it into nil.

**Affected:** hosts that test `DynValue.NewTuple()` or a call's result for
`DataType.Nil`: test `IsNil()`, which is true for both. Scripts that counted
the extra nil.

## Tail calls from C# functions keep their continuation

**Before:** a C# function can return a tail call request
(`DynValue.NewTailCallReq`) with a continuation, a C# function that receives
the callee's results. The VM ran it when the callee was a Lua function and
dropped it when the callee was a C# function. Because of that `pcall`
refused such functions: `pcall(tostring, x)` for an `x` with a `__tostring`
metamethod failed with "the function passed to pcall cannot be called
directly by pcall", and so did `pcall(coroutine.yield, ...)`.

**After:** the continuation runs for every callee, also after a C# callee
yields, and errors before it runs reach the caller's `pcall`. `pcall` and
`xpcall` take any C# function: `pcall(tostring, x)` returns `true` and the
text, and `pcall(coroutine.yield, v)` yields `v` and returns `true` and the
resume values, as in Lua 5.2. A C# `__tostring` now goes through `tostring`'s
check like a Lua one: a number becomes its text (Lua 5.2 accepts numbers;
MoonSharp rejected them from Lua functions too before), a table or a boolean
is the error "'tostring' must return a string".

**Affected:** C# `__tostring` functions that return values other than
strings, numbers and nil.

## Metamethods nest 200 levels deep and return one value

**Before:** a metamethod written in Lua that triggers itself, such as
`__index = function(t, k) return t[k] end`, ran forever: once 65,536 frames
were on the stack, the tail call optimisation reused them. A metamethod's
results were not adjusted, so `select('#', t.x)` was 0 when `__index`
returned nothing and 2 when it returned two values.

**After:** as in Lua 5.2, metamethod calls (`__index`, `__newindex`,
arithmetic, comparison, `__concat`, `__len`, `__unm`) nested 200 deep raise
"C stack overflow" at the expression that triggered the last one; `pcall`
catches it and the `Script` stays usable. `__call` is not counted, as in Lua.
A metamethod's result is one value: nil when it returns nothing.

**Affected:** scripts with metamethod recursion deeper than 200 levels, which
Lua 5.2 rejects too.

## A read stops after 100 `__index` tables the first time too

A read such as `t.k` through 100 or more tables linked by `__index` raises
"loop in gettable", as in Lua 5.2. The first read of an instruction used to
follow up to four tables more than later ones, so it could return a value where
the second read failed. A script with such a chain is affected; no other is.

## Stack overflow as a chunk starts has a position

**Before:** an error in the instructions a chunk starts with, the value stack
overflowing when a module's chunk starts during a cyclic `require`, was
reported as `bytecode:<n>: stack overflow`.

**After:** it is reported at the chunk's first statement
(`mod:(1,0-19): stack overflow`).

**Affected:** nobody, unless a host parsed the `bytecode:` text.

## Long library calls can be interrupted

**Before:** `ScriptOptions.InterruptHandler` (and the hosting time limit) ran
only between VM instructions, so one long library call could not be stopped:
`string.rep('a', 2e7):gsub('a', 'b')` ran 2.6 s under a 100 ms time limit.

**After:** the pattern functions (`find`, `match`, `gmatch`, `gsub`),
`string.rep`, `table.concat` and `table.sort` call the handler every 10,000
steps too (match attempts and backtracking steps, repetitions, elements,
comparisons). The instruction count the handler receives does not change, so
an instruction limit stays deterministic and does not stop such a call; a
time limit or a cancellation does. An interruption inside a `table.sort`
comparator now stops the script; `table.sort` used to drop it and return a
half-sorted table.

**Affected:** hosts whose interrupt handler counts its own calls.

## Library calls raise Lua errors instead of ending the host

**Before:** some library calls threw a CLR exception that `pcall` could not
catch, so a script could end the host process: `pcall()`,
`pcall(coroutine.wrap(f))` when `f` failed or was dead, `dofile` and
`loadfile` of a missing file (or of `""`), `io.input`, `io.output` and
`io.lines` of a file that does not open, `file:seek` before the start of the
file, `file:read` with a negative count, reading a file opened only for
writing (and writing one opened only for reading), calling an exhausted
`io.lines` iterator, `string.rep` with 2^31 copies or a result longer than a
CLR string, `os.time` with a field out of range (`month = 13`, `day = 0`),
and `os.date` with a time `DateTime` cannot hold or NaN.

**After:** each is a Lua error or a Lua result, with Lua 5.2's text where
Lua 5.2 has one:

| Call | Result |
|---|---|
| `pcall()` | error "bad argument #1 to 'pcall' (value expected)" |
| `pcall(nil)` | `false, "attempt to call a nil value"` (was "attempt to pcall a non-function") |
| `pcall(coroutine.wrap(f))` | `false` and `f`'s error, or "cannot resume dead coroutine" |
| `dofile(name)`, `loadfile(name)` of a missing file | error, or `nil` and the message: "cannot open name: No such file or directory" |
| `io.input(name)`, `io.output(name)`, `io.lines(name)` | error "cannot open file 'name' (No such file or directory)" |
| `f:seek("set", -1)` | `nil, "Invalid argument", 22` |
| `f:read(-1)` | the rest of the file (Lua 5.2 tries to allocate (size_t)-1 bytes and fails) |
| `f:read()` on a write-only file, `f:write(s)` on a read-only one | `nil, "Bad file descriptor", 9` |
| `string.rep("x", 2^31)` | error "resulting string too large" |
| `os.time{year = 2020, month = 13, day = 1}` | January 2021, as C's `mktime` normalises; `nil` for a date `DateTime` cannot hold |
| `os.date("%Y", 2^53)`, `os.date("%Y", 0/0)` | `nil` (Lua 5.2 on Linux gives year 285428751 for 2^53) |

The message of a loader that fails is the loader's: `FileSystemScriptLoader`
gives "No such file or directory", the Unity loader its own text.

**Affected:** scripts that relied on these calls failing in another way.
Hosts that caught `FileNotFoundException` from `dofile` or `loadfile` now see
a `ScriptRuntimeException` (or `loadfile`'s `nil` result).

## `io.lines` and `file:lines` return functions that read as they go

**Before:** they read the whole file up front and returned an enumerator
userdata; calling it after the end threw `NotSupportedException`, and
`f:lines("*a")`, whose result never ends, filled the memory.

**After:** as in Lua 5.2 they return a function that reads one item per call
with the given formats and returns nothing at the end of the file.
`io.lines(name)` closes the file there, so a further call raises "file is
already closed"; `io.lines()` without a name reads the default input.

**Affected:** scripts that checked `type(io.lines(name))` (now `"function"`).

## `io.open` modes follow C's `fopen`

**Before:** `"w+"` failed on a file that did not exist, `"a"` and `"a+"`
always failed ("Append access can be requested only in write-only mode"),
`"r+"` created a missing file, and `"rw"`, `"rt"` and other strings made of
`rwab+t` were accepted.

**After:** `"r"` and `"r+"` need the file, `"w"` and `"w+"` create or truncate
it, `"a"` and `"a+"` create it and write at its end (`"a+"` reads too). A mode
other than one of `r`, `w`, `a`, an optional `+` and then only `b`s raises
"bad argument #2 to 'open' (invalid mode)", as in Lua 5.2, so `"rt"` is now
an error.

**Affected:** scripts that pass `"t"` in a mode; drop it.

## `string.rep` keeps the separators of an empty string

`string.rep("", 3, ".")` was `""`; it is `".."`, as in Lua 5.2.

## `string.format` follows Lua 5.2 and C's printf

**Before:** `string.format` reproduced a port of C's `sprintf` byte for byte,
with its quirks: .NET number formats (`1.000000e+004`), the precision of
`%d` ignored, the width of `%c` ignored, `%a` unknown, `%s` refusing `nil`,
booleans and tables, `%d` and `%x` wrapping out-of-range numbers (and, for
negative numbers, giving 0 on .NET 9 and later), and several inputs ending
the host (`%.10s` of a shorter string, `%c` outside 0..65535, zero padding
with `+` or `#` to a width of 0 or 1, items over 512 characters).

**After:** the output is that of Lua 5.2.4 with glibc's printf, checked
against `lua5.2` on 709,800 generated cases and a golden file recorded from
it (`Lua52Differential/gen_format_golden.py`):

```lua
string.format("%e", 12345.678)   -- before: 1.234568e+004   now: 1.234568e+04
string.format("%.3d", 7)         -- before: 7               now: 007
string.format("%s %s", nil, true)-- before: error          now: nil true (and __tostring)
string.format("%x", -1)          -- before: ffffffffffffffff (0 on .NET 9+)   now: error "not a non-negative number in proper range"
string.format("%d", 2^63)        -- before: -9223372036854775808   now: error "not a number in proper range"
string.format("%a", 1)           -- before: error           now: 0x1p+0
string.format("%q", "\r")        -- before: "\r"            now: "\13"
string.format("[%5c]", 65)       -- before: [A]             now: [    A]
```

Floating-point conversions use the exact value of the double, rounded half
to even, so the text is the same on every runtime: before, .NET Framework,
Mono and Unity printed `%.2f` of 1.005 as `1.01` and `%.0f` of 2.5 as `3`,
where Lua and .NET Core print `1.00` and `2`.

Kept on purpose: `%s` and `%q` of a number use MoonSharp's `tostring` text
(Lua's 14 digits since [the section below](#a-lua-52-script-writes-a-number-with-14-digits-as-lua-52-does)); `%c` of 256 to 65535
gives that UTF-16 character, where Lua gives the low byte (other values give
the low byte, as in Lua: `%c` of -1 is `"\255"`); `%#g` keeps its zeros
after a rounding carry ("1.00000e+06" for 999999.5), as C specifies, where
glibc drops them.

**Affected:** scripts and hosts that compare `string.format` output with
`%e`, `%E`, `%g` or `%G` exponents, `%d` precisions, `%q` of control
characters, or that format negative or huge numbers with `%x`, `%o`, `%u`,
`%d`.

## `and` and `or` give one value

**Before:** a call or `...` as an operand of `and`/`or` passed all its
results on: `print(nil or f())` printed every result of `f`,
`table.insert(t, x or f())` passed extra arguments, and `select('#', nil or
g())` was 0 when `g` returned nothing.

**After:** as in Lua 5.2 (3.4, "In all other contexts, Lua adjusts the result
list to one element") each operand is cut to one value, nil when a call
returns nothing.

**Affected:** scripts that relied on the extra values, which Lua drops.

## `^` binds tighter than a unary operator inside an expression

**Before:** `local x = 3; print(1 + -x^2)` printed 10: after a binary
operator, `-x` was closed before `^` joined, so it computed `(-x)^2`. `-x^2`
at the start of an expression was already right.

**After:** `1 + -x^2` is `1 + -(x^2)`, -8, as in Lua 5.2; so are
`2 * -x^2`, `true and -2^2` and `2^-x^2`.

**Affected:** arithmetic written with a unary minus after an operator and
before `^`, which gave the wrong sign.

## Multiple assignment evaluates every target first

**Before:** in `i, a[i] = i + 1, 20` the key of `a[i]` was read after `i`
had been assigned, so `a[2]` was set, and `t, t.x = {}, 1` wrote into the new
table. Targets were stored left to right.

**After:** as Lua 5.2 3.3.3 says ("The assignment statement first evaluates
all its expressions and only then are the assignments performed"), the tables
and keys of all targets are evaluated, left to right, before the values;
then the stores run from the last target to the first, as in reference Lua.
So `a[1]` is set, `a, a = 1, 2` leaves 1, and `__newindex` sees `T.B` before
`T.A` in `T.A, T.B = 1, 2`. For a single one see [below](#a-single-assignment-evaluates-its-target-first).

**Affected:** scripts whose multiple assignments read a variable they also
assign, or whose `__newindex` depends on the order of the stores.

## `goto` may jump to a label at the end of a block

**Before:** `do goto e; local x = 1; ::e:: end`, and so `goto continue` past
a `local` to `::continue::` at the end of a loop body, raised "jumps into the
scope of local 'x'".

**After:** as in Lua 5.2 (3.5: a local's scope lasts until the last non-void
statement of its block), a label followed only by labels and `;` up to the
end of its block is outside the block's locals. Before `until` it is not,
because the condition still sees them; there the error stays, as in Lua.

## `__eq` runs for two metatables with the same handler

**Before:** two tables compared with `==` called `__eq` only when they had
the same metatable.

**After:** as in Lua 5.2, `__eq` also runs when the two metatables are
different but their `__eq` fields are the same function. Userdata keep
MoonSharp's rule (`__eq` whenever either side is a userdata).

**Affected:** class hierarchies that copy `__eq` into each class: instances
of different classes now compare with it.

## `math.fmod` and `math.modf` follow C

**Before:** `math.fmod` rounded the quotient (`math.fmod(7, 4)` was -1) and
`math.modf` floored (`math.modf(-3.7)` was -4, 0.3; `math.modf(1/0)` gave
NaN as the fraction).

**After:** C's `fmod` and `modf`, as Lua 5.2: `math.fmod(7, 4)` is 3,
`math.fmod(-7, 4)` is -3, `math.modf(-3.7)` is -3, -0.7, `math.modf(1/0)` is
inf, 0.

## `bit32` follows Lua 5.2

**Before:** arguments went through a cast of the double to `uint`, which
.NET 9 and later and ARM64 saturate, so `bit32.band(-1)` was 0 there
(4294967295 on .NET 8 x64); fractions were truncated (`band(1.5)` was 1);
shifts by 32 or more wrapped (`lshift(1, 33)` was 2); `arshift` returned
negative numbers; `extract` and `replace` refused fields ending at bit 31,
and `replace` did not shift its value into place; `band()`, `bor()`,
`bxor()` and `btest()` needed an argument.

**After:** as Lua 5.2's lbitlib on every runtime: arguments rounded to the
nearest integer (halves to even) and reduced modulo 2^32, shifts of 32 or
more give 0, `arshift(-1, 1)` is 4294967295, `extract(x, 28, 4)` and
`replace(0, 1, 2)` (4) work, and `band()` is 4294967295, `bor()` and `bxor()`
0, `btest()` true. The public helper `Bit32Module.Bitwise` is gone.

**Affected:** scripts that used `bit32` with negative numbers, fractions,
shifts of 32 or more, or relied on the old `replace`; hosts that called
`Bit32Module.Bitwise`.

## `load` readers, `mode` and `env`, and `package`

**Before:** `load` with a reader treated `""` (the end of the chunk) as an
error, let an error raised in the reader propagate, ignored `mode`, accepted
only a table as `env` (an explicit `nil` meant the global table), and
refused a number as the chunk. `package.loaded` had no `_G` and no `package`
entry, and `package.cpath`, `package.loadlib` and `package.searchpath` did
not exist.

**After:** as in Lua 5.2: `nil`, nothing or `""` from the reader ends the
chunk, a reader's error is returned as `nil` and the message, `mode` `"t"`
or `"b"` refuses the other kind of chunk ("attempt to load a binary chunk
(mode is 't')"; MoonSharp's binary chunks are `string.dump` text), any value
given as `env` becomes the chunk's `_ENV`, `nil` included, and a number is
loaded as its text. `package.loaded._G` and `package.loaded.package` are set,
`package.cpath` is `""`, `package.loadlib` returns `nil`, "dynamic libraries
not enabled; check your Lua installation", "absent", and
`package.searchpath(name, path)` tries each template through the script
loader and returns the first file found, or `nil` and the files tried.

**Affected:** scripts that called `load(s, name, mode, nil)` expecting the
global table, and hosts that list the fields of `package` (the globals
snapshot gained three).

## `coroutine.wrap` functions keep their coroutine in the delegate

The function `coroutine.wrap` returns no longer stores its coroutine in
`CallbackFunction.AdditionalData` (`pcall` runs a C# function with its own
context, where that data was not found). Hosts that read the coroutine from
there should keep their own reference.

## Tables keep values, not `DynValue` objects

Tables store keys and values in the VM's own value struct, so a script that
stores a number into a table allocates nothing.

**Before:** a table kept the `DynValue` object it was given, and `Get`
returned that object. A host that stored a writable `DynValue` and later
called `Assign` on it changed the table, and every read of a field returned
the same object.

**After:**

- `Set` copies the value. Changing the `DynValue` afterwards does not change
  the table.
- `Get`, `RawGet`, `Pairs`, `Keys`, `Values` and `NextKey` return a read-only
  `DynValue` made for that read, keys included. Nil, booleans and the
  integers -256..4095 come from shared instances; any other value is a new
  object on every read, so compare values with `Equals` or by value, not by
  reference, and expect a different `ReferenceID` from each read.
- `RawGet(i)` of an array key that a script set to nil returns null, as for
  any absent key. It returned `DynValue.Nil`.

**Memory:** a slot of the array part takes 24 bytes and an entry of the hash
part 56 bytes. Before, a slot took 8 bytes and an entry 24, plus a 40-byte
`DynValue` for each key and each value that was not a shared instance. Tables
of fractional numbers, strings or tables are smaller than before; tables of
small integers are larger (a 16-item integer array: 295 to 551 bytes).

**Affected:** hosts that change a stored `DynValue` with `Assign`, that compare
values read from tables by reference, or that test `RawGet` against
`DynValue.Nil`.

## `table.unpack`, `table.insert` and `table.remove` follow Lua 5.2's argument rules

**Before:**

- `table.unpack(t, i, j)` with `i > j + 1`, such as `table.unpack({}, 2)`, ended
  the process with `OverflowException`; `pcall` could not catch it. Any count
  of results was accepted: `table.unpack({}, 1, 1e7)` returned ten million nils.
- `table.remove(t, #t + 1)` raised "position out of bounds", so did
  `table.remove(q, 1)` on an empty queue, and a third argument raised "wrong
  number of arguments".
- `table.insert(t, pos, nil)` took the nil for the two-argument form and
  appended `pos`; `table.insert(t)` was accepted.

**After:**

- `table.unpack` returns no values when `i > j`, and raises "too many results
  to unpack" for a million results or more (Lua 5.2's stack limit). Positions
  are read as `luaL_optint` reads them: `table.unpack({}, 1, 2^40)` returns no
  values, as in Lua 5.2.
- `table.remove` accepts positions 1 to `#t + 1` (and `#t`), returns `t[pos]`
  and ignores extra arguments.
- `table.insert` picks its form by the number of arguments: three inserts at
  `pos` even when the value is nil, two appends, anything else raises "wrong
  number of arguments to 'insert'".

`table.insert` returned the table then; it returns nothing since the change in
"`table.sort`, `table.insert` and `print` follow Lua 5.2" below.

**Affected:** scripts that relied on the old errors or on `table.insert(t, pos, nil)`
appending.

## C# function calls reuse their argument object; host callbacks get their own context

**Before:** every call from Lua to a C# function created a new
`ScriptExecutionContext` and a new `CallbackArguments`; outside the standard
library it also copied the arguments into a new `DynValue[]`.

**After:** the processor keeps one `ScriptExecutionContext` per call depth and
lends it only to C# functions that never hand it to host code:

- standard library functions and MoonSharp's own callbacks: the iterators of
  `pairs`, `ipairs`, `string.gmatch`, `io.lines` and CLR enumerables,
  `coroutine.wrap`'s function, `package.searchers`, the comparison and length
  operators of userdata, enum flag helpers, int64 constructors and event
  `add`/`remove`;
- userdata methods (reflection, hardwired and source-generated descriptors),
  extension methods and delegates converted by MoonSharp, when the CLR method
  takes neither a `ScriptExecutionContext` nor a `CallbackArguments`
  parameter.

Every other C# function gets a new context on every call and may keep it:
host callbacks (`DynValue.NewCallback`, `new CallbackFunction(...)`, with or
without `UsesArgumentsOnlyDuringCall`), CLR methods with a
`ScriptExecutionContext` or `CallbackArguments` parameter,
`ObjectCallbackMemberDescriptor` members, and descriptor classes of your own
derived from `FunctionMemberDescriptorBase` or `MethodMemberDescriptor`. A
context kept after its call reports that call's `CallingLocation` and
`AdditionalData`, as in MoonSharp 2.0.

Standard library functions, userdata methods and delegates converted by
MoonSharp also get a reused `CallbackArguments` that reads the arguments in
place on the value stack. A CLR method with a `CallbackArguments` parameter
gets a copy, which it may keep.

Host callbacks still get a `CallbackArguments` of their own, which they may
keep. A host callback that does not keep it can say so:

```csharp
script.Globals["add"] = new CallbackFunction(
    (ctx, args) => DynValue.NewNumber(args[0].Number + args[1].Number))
    { UsesArgumentsOnlyDuringCall = true };
```

Such a callback must not read its `CallbackArguments` after it returns; it
reads the value stack, which later calls overwrite. The flag is about the
arguments only: the callback still gets a context of its own.

Bytes per call (`AllocationBudgetTests`): `string.format` 216 to 120, a host
callback with one argument 192 (128 with `UsesArgumentsOnlyDuringCall`), a
userdata method call and a property read through reflection 424 to 256,
`coroutine.wrap` plus `coroutine.yield` 248 to 72.

A descriptor class of your own derived from `FunctionMemberDescriptorBase`
can set the protected `ExecuteKeepsNoContext` when its `Execute` hands the
context only to a `ScriptExecutionContext` parameter of the member; its calls
then share the reused context too. Generated descriptors set it.

An indexer (`obj[i]`, `obj[i] = x`) is called the same way: its
`CallbackArguments` are used again for the next indexer call. This matters only
to a descriptor class of your own that keeps the arguments after `Execute`
returns. A C# indexer with a `CallbackArguments` parameter still gets a copy
that it may keep.

**Affected:** no behaviour changes for host code: every context it can
receive is its own, as in MoonSharp 2.0. Host callbacks allocate that context
again on every call.

## C# functions can read arguments and return numbers without a DynValue

New, opt-in API for callbacks that run often:

- `CallbackArguments.TypeAt(i)`, `NumberAt(i)`, `BooleanAt(i)`, `StringAt(i)`,
  `TableAt(i)`, `FunctionAt(i)` and `UserDataAt(i)` read an argument without
  creating a `DynValue`. `TypeAt` is the type of
  `RawGet(i, false) ?? DynValue.Void`: `Void` for a missing argument and for a
  call that returned nothing.
- `ScriptExecutionContext.Return(double)` and `Return(string)` give the
  callback's result to the VM without a `DynValue` when Lua called the
  callback. Use them only as the return value of the callback the context was
  passed to (`return ctx.Return(x);`): the `DynValue` they return is a
  placeholder for the value, which the coroutine keeps until the callback
  returns and the next `Return` replaces. Called from C# (for example
  through `Script.Call` or `CallbackFunction.Invoke`), the callback's result is
  an ordinary `DynValue`.

```csharp
script.Globals["add"] = new CallbackFunction(
    (ctx, args) => ctx.Return(args.NumberAt(0) + args.NumberAt(1)))
    { UsesArgumentsOnlyDuringCall = true };
```

This callback allocates only its own context per call (48 bytes; see above);
written with `args[0].Number` and `DynValue.NewNumber` it allocates 240 bytes
per call with two large numbers on `next` before this change, 240 now (168
with `UsesArgumentsOnlyDuringCall`).

**Affected:** nobody; existing callbacks behave as before.

## Tail call optimization keeps the frame C# called

**Before:** past `ScriptOptions.TailCallOptimizationThreshold` (65,536 by
default, counted in call frames or in value stack slots) a tail call in the
function that C# called (the chunk of `DoString`, a function run by
`Script.Call`) removed that function's frame. A tail-called C# function then
failed with `IndexOutOfRangeException` (`return tostring(1)` with the threshold
at 1), and an error in a tail-called Lua function unwound past the frame into
the frames of the C# caller's own Lua code.

**After:** that frame never takes part in the optimization; every other tail
call does as before.

**Affected:** scripts that ran with a low threshold or a value stack deeper
than the threshold.

## C# functions called by `pcall` or `ScriptExecutionContext.Call` get their own context

**Before:** `pcall(f)` with a C# function `f`, and `context.Call(f)` from a
C# function, ran `f` with the caller's `ScriptExecutionContext`, so
`context.AdditionalData` in `f` was the caller's (`pcall`'s: null).

**After:** `f` gets a context with its own `AdditionalData`; the processor,
calling location and everything else are the caller's, as before. Error texts
do not change.

**Affected:** host callbacks that read `AdditionalData` and are called through
`pcall`, `xpcall` or `ScriptExecutionContext.Call`.

## The browser package has an AOT build in its own folder

`src/Hosting/browser` now ships a second, ahead-of-time compiled build next to
the default interpreter build (docs/hosting.md, "Two browser builds"). The
default is unchanged: `dotnet publish -c Release` still writes the page to
`bin/Release/net10.0/publish/wwwroot`. A publish with
`-p:RunAOTCompilation=true` used to write to the same folder and now writes to
`bin/Release-aot/net10.0/publish/wwwroot` (and `obj/Release-aot`). Affected:
scripts that published the package with that switch and read the result from
the old folder.

## `collectgarbage` follows Lua 5.2's options and results

**Before:** `collectgarbage` returned nothing for every option and accepted
any option, so `collectgarbage("count")` was `nil` and `collectgarbage("cont")`
went unnoticed. `collectgarbage()`, `"collect"` and `"restart"` forced a
blocking collection of every generation.

**After:** Lua 5.2's options, results and errors. The CLR collector cannot be
stopped or tuned from a script, so the options that would do that do nothing:

| Option | Result | Lua 5.2 |
|---|---|---|
| `"collect"`, or none | 0. Asks for an optimized, non-blocking collection of every generation (`GC.Collect(GC.MaxGeneration, GCCollectionMode.Optimized, false)`); the runtime decides whether to run one | 0, after a full collection |
| `"count"` | The managed heap of the whole process (`GC.GetTotalMemory(false)`) in KB as a float, and the bytes past the last whole KB | The same two results for the Lua state |
| `"step"` | `true`, without doing anything | `true` when the step ended a cycle |
| `"isrunning"` | `true` | `false` after `"stop"` |
| `"stop"`, `"restart"`, `"generational"`, `"incremental"` | 0, without doing anything | 0 |
| `"setpause"`, `"setstepmul"`, `"setmajorinc"` | 200, Lua's default, without storing the argument | The previous value |

An option outside the list is an error ("bad argument #1 to 'collectgarbage'
(invalid option 'x')"), and so is a second argument that is not a number, for
every option, as in Lua 5.2.

`"count"` measures the process, not the `Script`: every script and the host
share one managed heap, so the number grows with what any of them allocates.
What `"collect"` does depends on the runtime: .NET 8 skipped the collection
in a test with 77 MB on the heap, almost all of it garbage, while Mono 6.8
and the Unity Mono 6.13 build the CI uses (Boehm and SGen) ran a full
blocking one. IL2CPP was not measured.

**Affected:** scripts that call `collectgarbage()` to free memory before
measuring it (on .NET the collection may not happen); scripts that pass an
option Lua 5.2 does not have, which now fail; scripts that wait for
`collectgarbage("isrunning")` to become `false` after `"stop"`.

## `loadstring`, `table.maxn` and `math.log10` exist

**Before:** these Lua 5.1 functions were `nil`.

**After:** they exist where Lua 5.2's default build (`LUA_COMPAT_ALL`) has
them: `loadstring` with `load` (`CoreModules.LoadMethods`, so the sandbox
presets without `load` do not get it either), `table.maxn` with `table`,
`math.log10` with `math`. `loadstring` is `load` under another name, as in Lua
5.2: it also takes a reader function, `mode` and `env`, but `loadstring ==
load` is false (Lua 5.2: true). `table.maxn` returns the largest positive
numeric key, fractional ones included, reading the table raw. `module` and
`package.seeall` are still absent.

**Affected:** scripts that test for these names to detect Lua 5.1
(`if loadstring then`), and hosts that list the globals of a preset.

## `pcall` and `xpcall` of a Lua function return the shared `true`

**Before:** every `pcall` and `xpcall` went through a tail call request of the library function, and its
continuation built the result with a new writable `true`.

**After:** the VM calls a Lua function for `pcall` and `xpcall` itself, and the status of a successful call is
the shared read-only `DynValue.True`, as other booleans from the VM are. Results and error
messages, with their positions, are the same: the function ran in a frame of its own before,
without a frame for `pcall` below it, and still does. `pcall`
and `xpcall` of a C# function or of a value with `__call` work as before.

**Affected:** hosts that call `DynValue.Assign` on the first value of a `pcall` or `xpcall` result they got
from a script. That now throws `ScriptRuntimeException` ("Assigning on r-value"); create a new
value with `DynValue.NewBoolean` instead.

## `math` edge cases follow Lua 5.2

Conformance entry 23 ([research/lua52-conformance.md](research/lua52-conformance.md)). `math.huge` has
[its own section](#mathhuge-is-infinity-and-infinities-print-as-inf).

- `math.frexp(-0.0)` returns `-0, 0` (was `0, 0`); `math.frexp` of an infinity or nan returns it
  with exponent 0 (was a mantissa of magnitude 0.5-0.75 and exponent 1025).
- `math.ldexp` rounds its exponent to an integer, and an infinite or nan exponent counts as 0:
  `math.ldexp(7, 0.5)` is 7 (was 9.899...), `math.ldexp(2, 1/0)` is 2 (was inf).
  Later changed: [the fraction is cut](#mathldexp-cuts-its-exponent).
- `math.max` and `math.min` keep a value only when `>` or `<` picks it, as Lua 5.2 does:
  `math.max(1, 0/0, 3)` is 3 (was nan); a nan first argument still gives nan.
- `math.random` raises "bad argument #1 to 'random' (interval is empty)" for `m < 1`, the same for
  argument #2 when `m > n`, and "wrong number of arguments" for more than two arguments. It used to
  swap the bounds, return numbers below 1 and ignore extra arguments.

**Affected:** scripts that relied on the old results. The numbers changed later:
[`math.random` gives the same numbers on every runtime](#mathrandom-gives-the-same-numbers-on-every-runtime).

## `string.sub` requires its start index

**Before:** a nil or missing start index counted as 1: `string.sub("abc", nil)`
returned `"abc"` and `string.sub("abc", nil, 2)` returned `"ab"`.

**After:** both raise "bad argument #2 to 'sub' (number expected, got nil)",
and `string.sub("abc")` raises "... (number expected, got no value)", as Lua
5.2 does (manual 6.4: only `j` is optional). The end index is still optional,
and a start given as a numeric string (`("abc"):sub("2")`) still works.

**Affected:** scripts that pass a variable that may be nil as the start, such
as `s:sub(from)` where `from` comes from a failed `string.find`. Write
`s:sub(from or 1)`.

## `next` returns one nil at the end

**Before:** `next(t, lastKey)` and `next({})` returned two values, nil and nil.

**After:** they return one nil, as Lua 5.2 does (manual 6.1: "When called with
the last index, or with nil in an empty table, next returns nil").

```lua
print(select('#', next({})))        -- before: 2   now: 1
local r = { next({}) }              -- the same empty table before and now
```

**Affected:** scripts that count the results of `next` with `select('#', ...)`
or pass them on as trailing arguments (`f(next(t, k))` gives `f` one argument
at the end, not two). Loops with `pairs` or `next`, and `next(t) == nil`, behave
as before.

## Numbers of 2^31 or more as string positions

**Before:** `string.sub`, `string.byte`, `string.find`, `string.match` and the
count of `string.gsub` cut their numbers to 32 bits, so on .NET 8 2^31 became
-2^31, a position counted from the end.

**After:** a number of 2^31 or more is a position past the end of the string,
as in Lua 5.2 (manual 6.4).

```lua
print(("abc"):sub(1, 2^31))            -- before: ""      now: "abc"
print(("abc"):sub(2^31))               -- before: "abc"   now: ""
print(("abc"):find("b", 2^31))         -- before: 2 2     now: nil
print(("abc"):gsub("b", "x", 2^31))    -- before: abc 0   now: axc 1
```

A number outside the 64-bit integers (`1/0`, `math.huge`) reads as the most
negative integer, as `lua5.2` does on x86-64: `("abc"):sub(1/0)` is "abc", as
it was on .NET 8.

**Affected:** scripts that pass a very large number for "to the end", such as
`s:sub(i, 2^31)` or `s:sub(i, 1e10)`; they now get the rest of the string.
Positions inside the `int` range behave as before.

## `xpcall` with a nil handler returns "error in error handling"

**Before:** `xpcall(f, nil)` worked as `pcall(f)`: when `f` failed it returned
false and the error's message.

**After:** it returns false and "error in error handling", as Lua 5.2 does: an
error under `xpcall` goes to the handler, and nil cannot be called (manual 4.8:
"LUA_ERRERR: error while running the message handler"). When `f` does not
fail, the results are the same as before.

**Affected:** scripts that pass a handler variable that may be nil. Use
`pcall(f)` when there is no handler, or pass `function(m) return m end`.

## An `xpcall` handler that raises an error gives "error in error handling"

**Before:** when the message handler of `xpcall` raised an error, `xpcall`
returned false and the handler's message, a line break and the original
message: `xpcall(function() error("a") end, function(m) error("b") end)` gave
"b" and, on the next line, the position and "a".

**After:** it returns false and "error in error handling", as Lua 5.2 does
(manual 4.8: "LUA_ERRERR: error while running the message handler"). Neither
message reaches the caller. A handler that returns gets the original message
and gives the result, as before.

**Affected:** scripts that read the second result of `xpcall` to find an
error raised by their handler. Catch errors inside the handler with `pcall`
and return a message from it.

## `loadfile` takes any value as `env`

**Before:** the third argument of `loadfile` had to be a table or nil, and nil
meant the globals: `loadfile(name, "t", nil)` loaded the chunk with `_G`.

**After:** as with `load` and in Lua 5.2 (manual 6.1), a given `env` is the
chunk's `_ENV` whatever its type. `loadfile(name, "t", nil)` loads a chunk
whose `_ENV` is nil, so its first global access raises "attempt to index upvalue
'_ENV' (a nil value)". A table, or no third argument, does what it did. `loadfilesafe` reads
`env` the same way.

**Affected:** scripts that pass nil as the third argument to mean "the default
environment". Leave the argument out.

## New scripts take the colon behaviour of the default options

**Before:** `new Script()` ignored
`Script.DefaultOptions.ColonOperatorClrCallbackBehaviour` and started with
`TreatAsDot`.

**After:** it copies the value, as it does the other default options.

**Affected:** hosts that set that default and whose C# callbacks count on the
old behaviour. Set the option on the script.

## `math.huge` is infinity, and infinities print as `inf`

| Script | Before | After (as Lua 5.2) |
|---|---|---|
| `math.huge == 1/0` | `false` | `true` |
| `tostring(math.huge)` | `1.7976931348623157E+308` | `inf` |
| `tostring(1/0)`, `tostring(-1/0)` | `Infinity`, `-Infinity` | `inf`, `-inf` |
| `tostring(0/0)` | `NaN` | `nan` |

The same text comes out of `..`, `string.format("%s")`, `DynValue.ToString`, `DynValue.CastToString`
and a number passed to a C# `string` parameter. Lua 5.2 on x86-64 Linux prints `-nan` for `0/0`,
because the C library shows the sign bit; MoonSharp prints `nan` on every processor. Finite numbers
kept their shortest round-trip digits then; a Lua 5.2 script now writes 14 digits
([below](#a-lua-52-script-writes-a-number-with-14-digits-as-lua-52-does)), and a Lua 5.5 script `%.15g`, or `%.17g` when
that does not read back.

The serializers write text that reads back, or valid JSON: `Table.Serialize` writes `1/0`, `-1/0` and
`0/0` (it wrote `Infinity` and `NaN`, which Lua reads as nil globals), and `json.serialize` writes
`null` (it wrote `Infinity` and `NaN`, which no JSON parser accepts). A JSON result of a host in
`src/Hosting` still raises an `output` error for these values, and now for `math.huge` too.

**Affected:** scripts and hosts that compare with the texts `Infinity` or `NaN`, that parse them with
`double.Parse`, or that serialize `math.huge` as a finite number. Use `1.7976931348623157e308` where
you need the largest finite number.

## `error` raises any value

**Before:** `error` took a string or a number. `error(t)` with a table, `error()`
and `error(nil)` raised "bad argument #1 to 'error' (string expected, got
table)", and that text is what `pcall` returned. `error(42, 0)` gave the string
"42".

**After:** as in Lua 5.2 (manual 6.1), the value is the error. `pcall`,
`coroutine.resume` and `load` with a failing reader function return the same
object, `xpcall`'s message handler gets it, and it passes through
`coroutine.wrap` and through C# functions that call back into Lua. `error()` is
an error with the value nil. Only strings get a position, and numbers with a
level above 0, which become strings; `error(42, 0)` gives the number 42.

A host that catches `ScriptRuntimeException` reads the value from the new
`ErrorValue` property (on `InterpreterException`): the table, nil or number, or for
a string the message with its position, which is what `pcall` returns. `Message`
and `DecoratedMessage` of an error whose value is not a string are what its
`__tostring` metamethod gives, else "(error object is a table value)" (the text
of Lua 5.3's `lua.c`). `__tostring` runs once, when the error leaves the host's
outermost call into the `Script`; a C# function that catches an error inside a
running script sees the second text. The JSON contract reports the same message,
with the chunk and line where the error was raised.

**Affected:** scripts that treat the second result of `pcall` as a string
without checking its type, when they or their libraries raise tables or nil.
Hosts see "(error object is a nil value)" where they saw "bad argument #1 to
'error'". Errors with a string value are as before.

## `xpcall` passes values through and takes any handler

**Before:** the result of the message handler became a string: a handler
that returned a table gave its address, one that returned nothing gave "void", one
that returned nil "nil", and two results were joined with a tab. A handler that was neither nil
nor a function raised "bad argument #2 to 'xpcall'". `xpcall(nil, h)` returned
the error without calling `h`.

**After:** as in Lua 5.2, `xpcall` returns the handler's first result as it is,
nil when there is none. Any value is accepted as the handler; if it is not a
function, a failing call returns false and "error in error handling". A table with
`__call` counts as not a function, as in 5.2. `xpcall(nil, h)` calls `h` with
"attempt to call a nil value". A missing handler raises "bad argument #2 to
'xpcall' (value expected)".

**Affected:** scripts whose handler returns something other than one string.
C# code that calls `ScriptExecutionContext.PerformMessageDecorationBeforeUnwind`
finds the handler's result in the exception's `ErrorValue`; `DecoratedMessage`
is its text.

## `pairs` returns three values and checks its argument

**Before:** `pairs(t)` returned two values and passed on every value a `__pairs`
metamethod returned. `pairs(5)` and `ipairs(nil)` returned, and the loop then
failed inside `next` or `!!next_i!!`.

**Now:** as in Lua 5.2, `pairs(t)` returns `next`, `t` and nil, the results of
`__pairs` are cut or filled to three, and both functions raise "bad argument #1
to 'pairs' (table expected, got number)" at the call.

**Affected:** code that counts the results of `pairs`, or matches the old error text.

## `tostring` returns what `__tostring` returned

**Before:** a `__tostring` that returned a table or a boolean raised
"'tostring' must return a string".

**Now:** `tostring` returns the first result of `__tostring`, whatever it is, as
Lua 5.2.4 does. `print` still raises the error for a result that is neither a
string nor a number. In a Lua 5.5 script `tostring` raises it too, as Lua 5.5 does
([seven small things](#seven-small-things-of-a-lua-55-script-that-the-official-tests-found)).

**Affected:** code that assumes `type(tostring(x)) == "string"` for objects with
such a `__tostring`.

## `bad argument` messages use Lua 5.2's names and numbers

| Call | Before | Now |
|---|---|---|
| `("x"):rep("y")` | bad argument #2 to 'rep' (...) | bad argument #1 to 'rep' (...) |
| `table.insert(1, 2)` | ... to 'table.insert' ... | ... to 'insert' ... |
| `setmetatable({}, 1)` | nil or table expected, got number | nil or table expected |
| an optional argument of a wrong type | nil or number expected, got table | number expected, got table |
| `string.dump(print)` | function expected, got function | unable to dump given function |

A method call does not count its `self`, as in Lua 5.2: `("x"):rep("y")` is wrong
in its first argument.

**Affected:** tests and tools that match the text of these errors.

## `loadfile` checks `mode`

**Before:** `loadfile(name, "b")` compiled a text file and `loadfile(name, "t")`
loaded a dumped one.

**Now:** they return nil and "attempt to load a text chunk (mode is 'b')", or
"a binary chunk (mode is 't')", as `load` does and Lua 5.2 does.

**Affected:** calls with a `mode` that does not fit the file.

## `file:seek()` gives the script's position

**Before:** after a read, `file:seek()` and `file:seek("cur", n)` counted from the
end of the reader's buffer, often the end of the file. `file:read("*n")` read
"12 34" as 1234.

**Now:** they count from the first byte the script has not read, and `"*n"` stops at
the white space after a number. `io.open` returns an error number as its third value:
2 (no such file), 13 (permission denied) or 5 (anything else).

A file with invalid UTF-8 opened in text mode still gives a wrong position. Open it
with "rb".

## `table.sort`, `table.insert` and `print` follow Lua 5.2

**Before:** `table.insert` and `table.sort` returned the table and `print` returned
nil. `table.sort` called its comparator twice per comparison, ordered equal elements
differently from Lua 5.2, and left the table as it was when the comparator raised an
error.

**Now:** the three return no value. `table.sort` runs Lua 5.2's algorithm on the table
itself: the comparator gets the same calls in the same order, equal elements end where
Lua 5.2 leaves them, and an error leaves the table partly sorted. "invalid order
function for sorting" comes up for the inputs that raise it in Lua 5.2, so
`table.sort({3, 1, 2}, function() return true end)` sorts. Like Lua 5.2's, the
algorithm needs quadratic time for an input built against it; set an interrupt handler
if the data is not yours. `table.insert(t, "2", v)` takes the text as a number.

**Affected:** code that uses the result of `table.insert` or `table.sort`
(`return table.sort(t)`), depends on the order of equal elements, or passes
`f(print(x))`.

## `gsub` tables use `__index`, and `math.log` divides

`string.gsub(s, p, t)` reads `t` with its `__index` metamethod; it read the table raw.
`math.log(x, b)` is `log(x) / log(b)`, and `log10(x)` for base 10, so
`math.log(2, 1/0)` is 0 (it was nan). Both are as in Lua 5.2.

## A sign after an exponent's digits ends the number

`1e15+0.5` was "malformed number near '1e15+0'". It is now a sum, as in Lua 5.2.

## `pairs` and `ipairs` return the same iterator every time

**Before:** each call of `pairs(t)` or `ipairs(t)` without a metamethod
returned a new iterator function, so `pairs(a) == pairs(b)` was false.

**After:** every call returns the same function, one for `pairs` and one for
`ipairs`, as in Lua 5.2. It is shared by all `Script`s of the process, and its
`DynValue` is read-only. A generic `for` over `pairs`, `ipairs` or `next` reads
the table without calling the function; the loop's values and error messages
are the same.

**Affected:** scripts that use the iterator as a table key or compare it, and
hosts that set `CallbackFunction.AdditionalData` on it or call
`DynValue.Assign` on the value `pairs` returned to them.

## Runtime errors name the variable, as Lua 5.2 does

**Before:** an error about a value of the wrong type gave only its type:
"attempt to index a nil value".

**After:** it names the variable that held the value, with the text of Lua
5.2.4 (`luaG_typeerror` in `ldebug.c`): the operation, the kind of variable, its
name, and the type in parentheses.

| Script | Before | Now |
|---|---|---|
| `foo()` | `attempt to call a nil value` | `attempt to call global 'foo' (a nil value)` |
| `local x; x.y = 1` | `attempt to index a nil value` | `attempt to index local 'x' (a nil value)` |
| `t.a.b` with no `t.a` | `attempt to index a nil value` | `attempt to index field 'a' (a nil value)` |
| `t:m()` with no `t.m` | `attempt to call a nil value` | `attempt to call method 'm' (a nil value)` |
| `u + 1`, `u` a local of an outer function | `attempt to perform arithmetic on a nil value` | `attempt to perform arithmetic on upvalue 'u' (a nil value)` |
| `s .. t.x` | `attempt to concatenate a nil value` | `attempt to concatenate field 'x' (a nil value)` |
| `#n` | `attempt to get length of a number value` | `attempt to get length of local 'n' (a number value)` |
| `t[i].x` | `attempt to index a nil value` | `attempt to index field '?' (a nil value)` |

The old text stays where no single variable gave the value (`f()()`,
`(a or b)()`, a value that came from a metatable) and for the iterator of a
generic `for` ("attempt to call a nil value near 'for..in'"). Comparison errors
name no variable in Lua either. The position in front of the message is the
same.

Arithmetic now blames the operand Lua blames, the first one that does not
convert to a number: `"abc" + {}` names the string, where it named the table.

**Affected:** hosts and scripts that match on the message. The words "attempt to
index a nil value" no longer follow each other when the variable is known. Match
on `attempt to index` and on `a nil value` instead; both are in the old and the
new text:

```lua
if m:find("attempt to index", 1, true) and m:find("a nil value", 1, true) then
```

Tools that group errors by message now get one group per variable name.

## A call of a call takes the first value

**Before:** `f()()` raised "attempt to call a internal&lt;tuple&gt; value" when `f`
returned two values or more, and "attempt to call a no value value" when it
returned none.

**After:** it calls the first value `f` returned, as Lua does (manual 3.4: a call
inside a larger expression gives one value); with none it raises "attempt to
call a nil value".

**Affected:** no script that worked.

## `debug.getinfo` exists

**Before:** `debug.getinfo` was nil.

**After:** `debug.getinfo([thread,] f [, what])` returns the table of Lua 5.2
(manual 6.10) for a level or a function: `source`, `short_src`, `what`,
`linedefined`, `lastlinedefined`, `currentline`, `name`, `namewhat`, `nups`,
`nparams`, `isvararg`, `istailcall` and `func`. It is part of the `debug` module,
which only `CoreModules.Preset_Complete` includes.

Where an answer differs from Lua 5.2:

- `source` is the name the host or `load` gave the chunk, without the `@` Lua puts
  in front of a file name. `short_src` is the same name without a leading `=` or
  `@`, not cut to 60 characters.
- Option `L` is accepted and adds no `activelines`.
- `nups` counts `_ENV` for every function, as `debug.getupvalue` does (its last upvalue, when the function uses no global).
- A function that ended in a tail call is no level and the function it called says
  `istailcall`, as in Lua ("`debug.getinfo` does not count a function that ended in a
  tail call", below).
- `currentline` is the line where the statement starts, also for a call inside a
  table constructor over several lines. With `ScriptOptions.UseLuaErrorLocations`
  it is Lua's line.
- The level of `pcall`, `xpcall` or another C# function that waits for the
  function it asked the VM to call has no `func`. A C# function that another C#
  function calls directly has no level: `pcall(debug.getinfo, 1)` describes the
  caller of `pcall`.
- A suspended coroutine has no level for `coroutine.yield`, and one that died of an
  error has no levels.

**Affected:** scripts that test `debug.getinfo` before they use it now take that
path under `Preset_Complete`.

## Hardwired array constructors take a length

**Before:** in code that the hardwire generator wrote, `Ints.__new(4)` returned an
array of one element that held 4, and `Grid.__new(2, 3)` for `int[,]` returned an
`int[]` that held 2 and 3. Reflection returned arrays of the sizes asked for.

**After:** both return arrays of the sizes asked for.

**Affected:** hosts with hardwired array types. Generate the code again to get the
fix; code generated before keeps the old result.

## `debug.setuservalue` stores the table

**Before:** each call with a userdata failed with "bad argument #1 to
'setuservalue' (table expected, got userdata)".

**After:** the call stores the table, or removes it for nil, and returns the
userdata.

**Affected:** scripts that caught that error under `CoreModules.Preset_Complete`.

## Errors of coroutines have their position

**Before:** `coroutine.resume` returned the message of an error without its
position, and so did `pcall` of a C# function that ran Lua code: a function made by
`coroutine.wrap`, `table.sort`, `string.gsub`.

**After:** both return the message with its position. A `wrap`
function adds the position of its own call in front of the message, as Lua 5.2
does (`auxwrap` in `lcorolib.c`), so the text has two positions:

```lua
local co = coroutine.create(function() error("x") end)
print(coroutine.resume(co))   -- before: false  x    now: false  main:(1,44-49): x

local f = coroutine.wrap(function() error("x") end)
print(pcall(function() f() end))
-- before: false  x    now: false  main:(5,24-26): main:(4,41-46): x
```

An error value that is not a string stays the same object. A number becomes a
string with the position in front, as in Lua. An error that no Lua code raised
(`coroutine.create(error)`) has no position. `pcall(error, "x", 2)` gives the
position of the call of `pcall`; it had none.

**Affected:** scripts and hosts that compare the message of a coroutine's error
with `==`, or show it with a position they add. Match with `find` or raise with
level 0 (`error("x", 0)`), or raise a table.

## Compile errors inside a coroutine or a message handler are script errors

**Before:** a compile error raised while a script runs, `require` of a module
that does not parse, went through `coroutine.resume`, a `wrap` function and an
`xpcall` message handler to the host as a `SyntaxErrorException`. `dofile` gave the
message without the position of the mistake.

**After:** `coroutine.resume` returns false and the message, a `wrap` function
raises it with its position in front, and `xpcall` returns "error in error
handling" when its handler raises one. `dofile` raises the compiler's message with
its position.

**Affected:** hosts that waited for the `SyntaxErrorException` outside. A
`ScriptInterruptedException` and exceptions of the host's own code pass through as
before.

## `coroutine.yield` outside a coroutine raises every time

**Before:** after a library function had called a Lua function
(`table.sort(t, f)`), `coroutine.yield()` in the main script ended the host's call
without an error.

**After:** it raises "attempt to yield from outside a coroutine", as it did
before such a call.

**Affected:** no script that worked.

## `load` names its call when the reader gives no string

`load(function() return {} end)` returned nil and "reader function must return a
string"; the message now starts with the position of the call of `load`, as in
Lua.

## `ScriptOptions.UseLuaErrorLocations` gives Lua's positions

The default format stays: `main.lua:(3,5-9): message`. The option existed and
wrote `main.lua:3: message`; with it on, positions now equal those of Lua 5.2.4:

| With the option on | Before | Now |
|---|---|---|
| chunk named `=main` or `@main.lua` | `=main:1:`, `@main.lua:1:` | `main:1:`, `main.lua:1:` |
| `load("error('x')")` without a name | `=(load):1:` | `[string "error('x')"]:1:` |
| `load(s, "name")` | `name:1:` | `[string "name"]:1:` |
| an error on line 3 of a statement that starts on line 1 | `main.lua:1:` | `main.lua:3:` |
| syntax error in a string or comment over several lines | its first line | its last line |
| `error("x", 2)` in a function that C# called | `[clr]: x` | `x` |
| `coroutine.yield()` outside a coroutine | with a position | without one |

A name that the host gives to `DoString`, `LoadString` or `DoFile` and that does
not start with `=` or `@` is shown as it is, where Lua's C API writes
`[string "name"]`. Set the option before you load code: the compiler records the
line of each operator, call and index then.

Where the option still differs from Lua: a comparison has the line of its
operator, and the range or the iterator of a `for` the line of `for`, where Lua
names the last line it had read. An index at the end of a line (`t.x` before `or`, `,` or `)` on the next) has the line
of the index, where Lua names that of the next token. A `goto` without its label and a `break` outside a
loop have their own line, where Lua names the end of the block. Names are not cut
to 60 characters.

**Affected:** hosts that turned the option on and match on these texts. Nothing
changes with the option off.

## `debug.traceback` writes Lua 5.2's text

**Before:** functions had the compiler's debug names, library functions were at
"[clr]", the text ended with a line break, and every frame of a deep stack was
listed.

**After:** the text is that of `luaL_traceback`; positions stay in the format of
error messages.

```
before                                            now
stack traceback:                                  stack traceback:
  xp:(75,29-54): in function '<xp:75>'              xp:(75,29-54): in function <xp:75>
  [clr]: in function 'error'                        [C]: in function 'error'
  xp:(74,31-40): in function 'failing (local)'      xp:(74,31-40): in function <xp:74>
  [clr]: in function 'xpcall'                       [C]: in function 'xpcall'
  xp:(75,4-60): in function '<xp:2>'                xp:(75,4-60): in function <xp:2>
```

A function has the name it was called by, else the place that defines it. A stack
of more than 23 levels gives its top and its last 11 levels with "..." between
them. A line ends with `\n` on Windows too.

In an `xpcall` message handler, the function that a failing operator stopped has
its position ("[clr]" before), and `debug.getinfo` gives its `currentline` (-1
before). As the handler itself, `debug.traceback` starts at the function that
raised the error, as in Lua.

What differs from Lua 5.2 is the levels: those listed under
[`debug.getinfo` exists](#debuggetinfo-exists).

**Affected:** tools that parse the text. A host that wants the frames reads
`InterpreterException.CallStack`, which did not change, or
`Coroutine.GetStackTrace`, which now uses its `entrySourceRef` argument in the main
script too.

## `math.random` gives the same numbers on every runtime

**Before:** `math.random` drew from `System.Random`, whose sequence for a seed is not promised to stay the
same between .NET versions or class libraries. Seeds and bounds went through a cast to a 32-bit integer.

**After:** MoonSharp has its own generator, xoshiro256** as Lua 5.4 uses it. After `math.randomseed(n)` a
script gets the same numbers on every runtime. For whole seeds in the 64-bit range and whole bounds within
+-2^53 they are the numbers of Lua 5.4.

```lua
math.randomseed(42)
print(math.random(1, 100), math.random(1, 100), math.random(1, 100))   -- 50 76 86
```

- **Every seed gives other numbers than before.** A script without `math.randomseed` still gets a different
  sequence in each `Script`.
- Every seed has a defined sequence. A whole number from -2^63 up to, but not including, 2^63 is used as that
  integer. Any other number (a fraction, an infinity, nan, a larger number) is used by its bits, so 0.5 and
  0.25 are two seeds. Before, a fraction was cut off, and on x64 with .NET 8 every seed past 2^31, nan and the
  infinities were one seed.
- Bounds past 2^31 work. `math.random(1, 2^40)` returned negative numbers on x64 with .NET 8.
- A range of more than 2^53 gives every second, fourth, ... number, evenly spread. A range with an infinite
  bound gives that bound, the lower one first.
- A lower bound with a fraction counts from there, as in Lua 5.2: `math.random(1.5, 3.5)` is 1.5, 2.5 or 3.5
  (was 1, 2 or 3). A result is never above the upper bound; Lua 5.2 can go past one with a fraction.
- A nan bound raises "interval is empty", as in Lua 5.2. It used to give a number.
- A nil argument raises "number expected, got nil", as in Lua 5.2. `math.random(nil)` counted as `math.random()`,
  `math.random(5, nil)` as `math.random(5)`, and `math.random(nil, 5)` gave a number from 0 to 5.
- `math.randomseed` returns no value, as in Lua 5.2. It returned nil.

**Affected:** scripts and tests that expect certain numbers after a seed; saved games or replays that store a
seed and draw from it again; scripts that pass a lower bound with a fraction and use the result as an index
(write `math.random(math.floor(a), b)`).

## `UnityAssetsScriptLoader` finds `util.lua` under the asset name `util`

Unity names an asset after its file without the last extension: `util.lua.txt` is
`util.lua`, and `util.txt`, or `util.lua` imported by the Unity package, is `util`.

**Before:** the loader compared the name of the script only with the whole asset
name, so `script.DoFile("util.lua")`, or `require 'util'` with the module path
`?.lua`, did not find `util`.

**After:** when no asset has the exact name, a name that ends with `.lua` is looked
up again without it. A project that renames `util.lua.txt` to `util.lua` keeps its
script names and module paths. The error for a missing script says ".lua or .txt
files" instead of ".txt files".

**Affected:** hosts that rely on `ScriptFileExists("util.lua")` being false, or
`dofile "util.lua"` failing, while an asset named `util` exists.

## The Unity package imports `.lua` files

**Before:** Unity did not know `.lua` files, so scripts were saved as `.txt`.

**After:** `org.moonsharp.moonsharp` has an editor assembly, `MoonSharp.UnityImporter`,
that imports every `.lua` file of the project and its packages as a `TextAsset`
([unity-setup.md](unity-setup.md#lua-files-as-assets)). Nothing of it is in a player build. What
to expect in a project that already has `.lua` files, from Unity's documentation and
source, not from a run in an editor:

- Unity imports them again and writes the importer into their `.meta` files; the GUIDs
  stay.
- `.lua` files in a `Resources` folder become part of the player, as `.txt` files are.
- If another package or the project imports `.lua` too, Unity rejects both importers.
  Define `MOONSHARP_NO_LUA_IMPORTER` to keep the other one.

**Affected:** Unity projects with `.lua` files.

## `UnityAssetsScriptLoader` loads every script when two have one name

**Before:** when the Resources folder held two scripts with one name (`a/init.txt`
and `b/init.txt`, or `util.txt` and an imported `util.lua`), the loader wrote an
error to the console output and left out every script after the second one.

**After:** it loads all names. For a name that two assets have it keeps the last one
that `Resources.LoadAll` returns, and Unity does not document that order.

**Affected:** projects with two scripts of one name, such as a `.txt` copy next to
each `.lua` file. Delete the copy.

## Debugger: stops, steps and what a debugger is sent

This changes nothing for a script without a debugger. With one attached, through
the debug server or a host's own `IDebugger`:

- **Each message of the server has its number, `seq`,** as the protocol asks. It was left out.
- **Stops follow statements.** A debugger with `HasLineBasedBreakpoints` stops
  when a line starts, as Lua's line hook does: once per execution of the line, and
  again when a loop on one line starts over. Before, a line with a call in it
  stopped again after the call, "step over" went into coroutines and functions
  written on one line, and "step in" stopped on the function's own line before its
  parameters had values. After an inner `if` or `while` the step went back to the line of the
  block around it; it now goes to the `end`. A `goto` is a statement to stop at.
- **A breakpoint on the line of a function** stops at the first statement of each
  call. Two statements on one line are one breakpoint; they raised "same key".
- **Conditions** follow Lua: every value but `nil` and `false` is true. A condition
  that fails stops the script. Before, it raised an error in the script.
- **Errors are signalled once**, where they are raised.
  `SignalRuntimeException` was called again for each C# function that the error
  passed. `DebugService.IsErrorCaught()` tells whether a `pcall`, `xpcall` or
  `coroutine.resume` catches it.
- **`SetSourceCode` and `SetByteCode`** are called only when `GetDebuggerCaps()`
  has `CanDebugSourceCode` or `CanDebugByteCode` (upstream #261). They were always
  called, and each load wrote the whole bytecode out as text.
- **`Script.DebuggerEnabled`** works: while it is false, no stop and no error reaches
  the debugger. The VM ignored it, and attaching a debugger set it to false, so
  `SignalExecutionEnded` was never called. Attaching sets it to true now.
- **`SignalExecutionEnded`** is called when a call from the host returns, with or
  without an error, and when a coroutine that the host resumes is dead. A yield, a
  callback or the end of a coroutine that Lua resumed is not the end.
- **The locals of a frame** list a function's parameters in the order they are written. The last
  one came first.

In `MoonSharp.VsCodeDebugger`:

- A client stops on errors that nothing catches; before, on every error. It can ask
  for all of them.
- A script that has not run a statement since it was attached stops at its first
  one, after the client's breakpoints are set. `"stopOnEntry": false` turns that off.
- `ProtocolServer.ProcessLoop` takes one stream, and `VariablesScopeState` is no
  longer public. Call `Connect` with the client's stream before `ProcessLoop`:
  without it, no answer is sent.
- `DebugSession.SetVariable` is a new abstract method, for the request `setVariable`.
  A class that derives from `DebugSession` does not compile without it.
- A client that reads nothing for 10 seconds is dropped. Before, a script that sent it
  a message waited until the client went on.

**Affected:** hosts with their own `IDebugger`, above all one that relied on
`SetByteCode` without `CanDebugByteCode` in its caps; hosts that derive from
`DebugSession` or `ProtocolServer`.

## `os.date` gives the same text on every device, as in Lua

**Before:** `os.date` used the language and calendar of the device. `os.date("%Y-%m-%d")` gave the
year 2543 on a Thai phone and 1420 on a Saudi one, for a day in 2000. Only `os.date("*t")` was right.

**After:** the text is Lua 5.2's, with English names and the Gregorian calendar. Only the time and
the time zone come from the device. For midnight UTC on 1 January 2021:

| Format | Before, on an English device | Now |
|---|---|---|
| `%c`, and `os.date()` | `Friday, 01 January 2021 00:00` | `Fri Jan  1 00:00:00 2021` |
| `%x` | `01/01/2021` | `01/01/21` |
| `%r` at 05:05:06 | `5:05:06 AM` | `05:05:06 AM` |
| `%U`, `%W`, `%V` (week numbers) | `??` | `00`, `00`, `53` |
| `%G`, `%g` (the year of the ISO week) | `2021`, `21` | `2020`, `20` |
| `%z` | `+00:00` | `+0000` |
| `%Z` with `!` | `+00:00` | `GMT` |

`%Z` without `!` gives the offset, such as `+0300`, where Lua gives a name such as `EET`: .NET does
not have these names.

**Affected:** scripts that show `os.date` text to players in the language of the device, scripts that
read back `%c`, `%x`, `%r`, `%z` or `%Z`, and saved keys built from a date on a device with another
calendar. For text in the player's language, format the date in C#.

## `#t` of a table built with nils follows Lua 5.2

`#t` stopped at the first nil. A constructor that lists a nil now gives the
length that Lua 5.2 gives for up to 16 values: all the values when the last
one is not nil, else a border found by binary search. From 17 values on Lua
5.2 rounds the size of the array up, so it can give another border
(`#{nil, nil, ..., 17}` with 17 values is 0 there and 17 here); the rule here
stays the same for every size. So a table built from the results of a call
keeps the error message:

```lua
local r = { io.open("missing.txt") }   -- nil, "missing.txt: ...", 2
print(#r)                              -- before: 0         now: 3
print(table.unpack(r))                 -- before: nothing   now: all three
print(#{ 1, nil, 3 })                  -- before: 1         now: 3
```

Tables without a nil in the constructor do not change, and storing nil later
(`t[2] = nil`) still cuts the length at that key. `ipairs` still stops at the
first nil.

Affected:

- `table.sort` and `table.concat` on such a table raise Lua's error for the
  nil. They used to work on the values before it.
- A C# method or `ToObject` that takes the table as an array or a list gets
  the values after the nil too: `{ 1, nil, 3 }` as a `List<string>` has three
  elements, the second one null. An element type without null, such as
  `int[]`, raises "cannot convert a nil to a clr type System.Int32", where
  the values from the nil on were lost without an error.
- `Table.Length` in C#: `Get(i)` can be nil for an `i` below it.

`json.serialize` writes such a table as an object, as before.

## `file:read("*n")` reads the numbers that Lua 5.2 reads

**Before:** `file:read("*n")` and `io.read("*n")` knew only digits, one `-`, one `.` and one `e`.
They read digits of other scripts, such as `٥`, and then returned nil.

**After:** they read what Lua 5.2 reads with C's `scanf`, and stop at the same character:

| Text in the file | Before | Now |
|---|---|---|
| `+5` | nil, `+5` is left | 5 |
| `1e-2` | nil, `-2` is left | 0.01 |
| `0x1F` | 0, `x1F` is left | 31 |
| `1e` | nil | 1 |
| `1-2` | 1, `-2` is left | the same |

As in Lua, characters that begin a number stay read when no number follows: after `-x`, `x` is left.

Two differences from Lua 5.2 stay on purpose. `inf`, `nan` and other words that begin with `i` or `n`
give nil and stay unread, as before; `scanf` reads infinity, nan or the first letters of the word.
`tonumber` refuses them too, and Lua 5.3 and later do not read them. And `0x.` without a digit gives
nil, as `tonumber` does, where Lua 5.2 on Linux gives 0.

**Affected:** scripts that read files with such numbers.

## `file:read` with several formats ends at the first that fails

**Before:** `file:read`, `io.read`, `file:lines` and `io.lines` went on after a format that failed,
and a count at the end of the file dropped the values read before it.

**After:** as in Lua 5.2, they return the values before the failure and one nil, and read no more:

```lua
-- a file with the one line "x"
f:read("*l", 5)    -- before: nil        now: "x", nil
f:read("*n", "*l") -- before: nil, "x"   now: nil, and "x" is still in the file
```

**Affected:** scripts that give several formats and use a value after a nil, or count the results.

## Dynamic expressions compute `^`

`dynamic.eval("2 ^ 3")`, `Script.CreateDynamicExpression` and the watches and
conditions of a debugger raised "Unsupported operator Power". They now give the
number, as the operator does in a script. **Affected:** nobody who did not catch
that error.

## The platform name is the same under a Turkish or Azerbaijani culture

**Before:** in Unity on a device set to one of these languages, a capital I in the
platform's name became a dotless ı: `_MOONSHARP.platform` and
`GetPlatformName()` said `unity.ıos` for iOS and `unity.wın` for Windows.

**After:** they say `unity.ios` and `unity.win` everywhere.

**Affected:** hosts and scripts that worked around the other spelling.

## `require` finds scripts in Unity without setup

**Before:** `UnityAssetsScriptLoader`, the default loader in Unity, had no search paths.
`require 'util'` failed with "module 'util' not found" until the host set `ModulePaths`, the
`LUA_PATH` global or `package.path`.

**After:** its `ModulePaths` starts as `?.lua` and `?`, so `require 'util'` finds `util.lua` and
`util.txt` in the Resources folder. Paths that the host sets replace these.

**Affected:** scripts that expect `require` of an existing script to fail, and hosts that test
whether the loader's `ModulePaths` is null.

## `function t.f() end` inside a loop

**Before:** the statement left a value on the VM's stack. A `for` loop around it ended after one round or
raised "stack overflow", and so did a long `while` loop:

```lua
for i = 1, 3 do function t.f() end print(i) end   -- before: 1    now: 1 2 3
```

**After:** the loop runs as in Lua. `t.f = function() end` always worked.

**Affected:** scripts with `function t.f() end` or `function t:m() end` in a loop, which now runs all its rounds.

## Closures in a loop made with `goto` have their own locals

```lua
local n, fs = 0, {}
::top::
n = n + 1
local z = n * 2
fs[n] = function() return z end
if n < 3 then goto top end
print(fs[1](), fs[2](), fs[3]())   -- before: 6 6 6    now: 2 4 6
```

**Affected:** scripts that jump back to a label and capture a local declared after it. `for`, `while` and `repeat`
loops always gave each round its own locals.

## A table constructor calls its functions in the order they are written

**Before:** all `name = value` and `[key] = value` fields were evaluated before the positional ones, so in
`{ read(), size = read() }` the second `read()` ran first.

**After:** the calls run as they are written, as in Lua. The order that `pairs` gives does not change: named fields
first, then the positional ones. A constructor that needs this order and has more than 2,000 values stores them in parts of that
size, each with its named fields first.

**Affected:** scripts that mix both kinds of fields in one constructor and call functions with side effects in
them, such as a reader of a stream or a counter.

## A numeric `for` evaluates its start, limit and step in that order

**Before:** `for i = f(), g(), h() do` called `g`, `h` and then `f`.

**After:** `f`, `g`, `h`, as in Lua.

**Affected:** loops with calls in two of the values, or a call and a variable the call changes:
`for i = next_id(), last_id do`.

## The value before a call that returns nothing

With `none()` returning nothing and `two()` returning 5 and 6:

| Script | Before | Now, as in Lua |
|---|---|---|
| `select("#", none(), none())` | 0 | 1 |
| `select("#", two(), none())` | 2 | 1 |
| `return two(), none()` | `5, 6` | `5` |
| `return none(), ...` with an empty `...` | nothing | `nil` |

**Affected:** calls and `return` lists that end with a call without a result, after another call.

## `{ [f()] = v }` uses the first value of `f()`

**Before:** when `f` returned two or more values, the key was an internal value that no script can write, so the
field could not be read and `next` failed on the table.

**After:** the key is the first value, as in Lua and as in `t[f()] = v`.

**Affected:** scripts that write such a field. They could not read it before.

## A `__call` that leads back to itself is an error

**Before:** `setmetatable(a, { __call = a }) a()` ended the host process with a stack overflow in C#.

**After:** it raises "attempt to call a table value", as in Lua. A `__call` that is a table with a `__call` of its
own still works when a function is at the end; Lua 5.2 does not allow that.

## `ScriptExecutionContext.Call` passes the called value to `__call`

**Before:** when a C# function called a table or userdata with a `__call` metamethod, the metamethod did not get
that value as its first argument. A value without `__call` raised a `NullReferenceException`.

**After:** the value comes first, then the arguments, as in a call from Lua and in `Script.Call`. A value that
cannot be called raises "attempt to call a number value" as a `ScriptRuntimeException`.

**Affected:** hosts whose C# functions call script values with `ScriptExecutionContext.Call`, and scripts whose
`__tostring` is a table with `__call`: a `__call` written for the old arguments sees them one place later.

## Two error messages

- With `UseLuaErrorLocations`, `error("", 2)` in a function that C# called (also through `pcall`) keeps the empty
  message, as in Lua. It was a position alone, `"t:1: "`.
- `a, (b) = 1` and `(a) = 1` report `unexpected symbol near '=' - not a l-value`. The message had the debug text of
  the token: `near 'Op_Assignment     - 1:7-1:8    - '=''`.

## The C# stack trace of a script error starts in the instruction loop

**Before:** an error that a script or an instruction raised (`error`, `assert`, an index of nil) was thrown as a C#
exception where it was found. `InterpreterException.StackTrace` listed those methods of the interpreter, and a
first-chance exception handler saw every error that a `pcall` caught.

**After:** the interpreter goes to the `pcall` without an exception. Only an error that leaves the script is thrown, so
`StackTrace` starts at the loop that threw it. Exceptions from C# functions keep their trace. Messages, positions,
`CallStack` and `ErrorValue` are as before.

**Affected:** hosts that log `StackTrace` or count first-chance exceptions.

## `string.format` in a `__tostring`

**Before:** `string.format("%s: %s", name, t)`, where `t`'s `__tostring` calls `string.format` itself, lost the text
before `t`.

**After:** the whole text, as in Lua.

**Affected:** scripts that got the cut text.

## A failed `__tostring` in `pcall` no longer changes the values before it

**Before:** `f(1, 2, pcall(tostring, t))`, where `t`'s `__tostring` is nothing that can be called, passed two tables
instead of 1 and 2. The same happened with `pairs` and `ipairs` and a wrong `__pairs` or `__ipairs`.

**After:** 1, 2, `false` and the message.

**Affected:** scripts that got wrong values.

## `load` of a damaged binary chunk returns nil and a message

**Before:** text that starts with `MoonSharp_dump_b64::` and is not a dump raised a `FormatException`,
`ArgumentException`, `EndOfStreamException` or others, which `pcall` does not catch. So did `Script.LoadString` and
`Script.LoadStream`.

**After:** a `SyntaxErrorException` "bad binary format (...)", which `load` returns as `nil` and the message, as it
does for source with an error. (Until 2026-12-24 a wrong value in the byte that says whether the chunk has upvalues was still
a `NullReferenceException`.) MoonSharp still does not verify the code of a dump that it can read
([hosting.md](hosting.md)).

**Affected:** hosts that catch the old exceptions, "Invalid version" for example.

## Library functions that call each other are limited to 200 levels too

**Before:** the limit of 200 native levels counted calls into Lua code only. C# functions that call each other
without Lua code between them recursed until the process ended: `tostring(t)` or `print(t)` with
`__tostring = tostring`, `table.unpack(t)` with `__len = table.unpack`, `a()` with `__call = pcall`,
`pcall(pcall, pcall, ...)` with 20,000 arguments, `package.searchers = { require }`.

**After:** they raise "C stack overflow", or give it as the result of the innermost `pcall`, as in Lua 5.2. A `pcall`
of a C# function that calls back into Lua counts as two levels, as in Lua 5.2, so
`local function f(s) return pcall(string.gsub, s, ".", f) end` stops after 100 calls of `f`, not 200.

**Affected:** scripts and hosts that nest more than 200 such calls. They were close to the end of the stack.

## Metamethods that cannot be called

**Before:** `__len`, `__lt`, `__tostring` and `__iterator` with a value that cannot be called, used by a function of
the `table` library, by `print` or by a generic `for`, raised an `ArgumentException` for the host. An `__iterator`
that returned one value, the iterator, raised a `NullReferenceException`. So did `package.searchers = { dofile }`.
`dynamic.eval` of `...` and of a function definition raised an `InvalidOperationException` and an
`InternalErrorException`, and of a global where `_ENV` is not a table an `InvalidOperationException`.

**After:** each is a Lua error that `pcall` catches ("attempt to call a number value"), and an `__iterator` can return
the iterator alone.

**Affected:** hosts that caught these exceptions.

## A thread with a small stack stops earlier on Mono

**Before:** Mono's stack check checks nothing. 200 levels of `string.gsub` calling itself take about 1 MB there, so
on a thread with 1 MB or less the host got a `StackOverflowException`, or the process ended.

**After:** from the eighth level on, MoonSharp makes sure that about 100 KB are left and raises "C stack overflow" when
they are not: after about 120 levels on a thread with 1 MB, 55 with 512 KB. The compiler ("chunk has too many
syntax levels") and `json` ("json nesting exceeds 200 levels") ask the same question on .NET and Mono. IL2CPP is as
before.

On Mono for ARM64 the size of the thread's stack decides, because Mono 6.8 on Linux ends the process instead of raising an exception there: 123 levels
with 1 MB, 50 with 512 KB, 13 with 256 KB. Threads of 2 MB, the size that Mono gives by default, keep all 200. A thread that native code
started counts as one of 512 KB.

**Affected:** nobody who did not come near the end of the stack.

## A `\u{...}` escape without a code point

**Before:** `"\u{}"`, `"\u{zz}"`, `"\u{110000}"` and `"\u{d800}"` raised a `FormatException` or an
`ArgumentOutOfRangeException`, also in `load`, and `"\u{41"` without the brace was the character with the decimal
number 41.

**After:** syntax errors, except the surrogates `\u{d800}` to `\u{dfff}`, which give that UTF-16 character as in
`json.parse`.

**Affected:** nobody whose script compiled, apart from a string that ended inside such an escape.

## `\z` skips the whitespace right after it only

**Before:** the blanks after a later escape were lost too: `"a\z  \n   b"` gave `a`, a line break and `b`, without the
three spaces.

**After:** as in Lua 5.2, `\z` skips the whitespace that follows it, up to the next character that is none.

**Affected:** a script whose string has `\z`, then an escape such as `\n` or `\t`, then blanks.

## A wrong index of a C# array, and a comparison with another type

**Before:** `array[99]` on a C# array of 3 raised an `IndexOutOfRangeException`, a wrong number of indices an
`ArgumentException`, and so did `date < 1` for an object whose `CompareTo` takes only its own type. `pcall` does not
catch these, so a script could end a host that did not expect them.

**After:** Lua errors: "array index out of range (99)", "wrong number of indices for an array (2 expected, got 1)",
"attempt to compare userdata with number". An exception that a member of the host's own object raises, such as
`List<T>` for a wrong index, reaches the host as itself, as before.

**Affected:** hosts that caught the CLR exceptions.

## `Serialize` of a prime table that holds itself

**Before:** `Table.Serialize` of a table without an owner that holds itself (`local t = ${ } t.x = t`) recursed until
the process ended.

**After:** a `ScriptRuntimeException`, "table nesting exceeds 200 levels", also for a table that is nested that deep.

**Affected:** hosts that serialize prime tables deeper than 200 levels.

## The interrupt handler runs during more library work

**Before:** `ScriptOptions.InterruptHandler`, and with it the time limit of the hosts, ran every 10,000 instructions
and during the longest library loops. An operation on a long string or table counted as one instruction:
`while true do s:upper() end` with a million characters ran for more than two seconds after its time was over, and
`load` of a reader that never ends or `json.serialize` of a table that holds itself twice at 60 levels (2^60 values)
could not be stopped at all.

**After:** what an operation goes over counts too: 16 characters of a string that is copied or hashed, a token that
`load` or `json.parse` reads, a table that `json.serialize` writes, an argument of a call with 64 or more, a
value of a list of 64 or more that `{ ... }`, `{ f() }` or an indexer of C# (`object[...]`) takes, an
element that `table.insert` or `table.remove` moves. An error counts as 1,000, and a frame in its stack trace as one. `collectgarbage()` always
asks. A comparison of two strings counts by the shorter one, and `next` by the places of removed keys that it goes
over. The hosts also stop writing a result when the time is over (error kind `interrupted`). The instruction count that the handler
receives does not change, so an instruction limit stops at the same place as before or, when such work comes
first, earlier in the same way on every host.

**Affected:** hosts whose handler counts its own calls.

## The interrupt handler runs during a long `#t` and a long plain find

**Before:** a store next to a hole of an array (`t[k] = v` where `t[k + 1]` has a value) followed the values after
it at once, as one instruction, however many there were. `string.find(s, p, 1, true)`, and `find` with a pattern
without special characters, was one call of `String.IndexOf`.

**After:** the store does not look further; `#t`, `table.insert(t, v)` and the other readers of the length follow
the values when they ask, and 64 or more of them count as work, so the handler can run there. A plain find
that could take more than 2^24 steps (places times pattern length) runs in pieces with the handler between
them. The values of `#t` and of `Table.Length` are the same as before, the first border; the instruction
count that the handler receives does not change.

**Affected:** hosts whose handler counts its own calls.

## Tables charge less memory for integer keys in a row

**Before:** an integer key of the array part that was not stored as 1, 2, 3, ... from an empty table had an entry in
the hash part for its place in the order of `pairs`: every key of `{ n = 0 }` filled from 1, or of a table filled
from 0. A table filled from 2 kept all its keys in the hash part.

**After:** keys stored one after the other share one entry, and a table filled from 2 uses the array part. The
order of `pairs` and `next` is the same. Under `Script.MemoryLimit` such a table is charged about 16 bytes
for a key where it was charged about 60, so a script that stopped at the limit while it filled one gets further.

**Affected:** hosts that compare `Script.MeasureMemory()` or the place of a "not enough memory" error across versions.

## `..` of strings that are too long

**Before:** a result of more than 1,073,741,791 characters raised an `OutOfMemoryException`.

**After:** "string length overflow", Lua 5.2's message.

**Affected:** nobody.

## A metamethod that is `coroutine.yield`

**Before:** `__add`, `__concat`, `__unm` and the other arithmetic events with `coroutine.yield`, or a C# function that
returns a yield request, raised "attempt to perform arithmetic on a table value", and `__lt` and `__le` "attempt to
compare two table values". `__len` and `__eq` damaged the
stack of the VM, and an `IndexOutOfRangeException` reached the host.

**After:** they yield, as in Lua 5.2, and the value of the next `resume` is the result of the operation.

**Affected:** scripts that got the error.

## A host can refuse the dumps that its scripts load

**Before:** a script could `load` what `string.dump` gave, also after it had changed the bytes. MoonSharp does not check
the code of a dump, so such a script could end the process.

**After:** `script.Options.BinaryChunks` limits the dumps that `load`, `loadstring`, `loadsafe`,
`loadfile`, `loadfilesafe`, `dofile` and `require` take: `Allowed`, `FromScriptLoader` (only the files that the script
loader returns) or `Refused`. A refused dump gives the error of `load`'s mode argument, "attempt to load a binary
chunk (mode is 't')". What the host loads itself with `LoadStream` and `LoadFile` is limited by `Refused` only (see
"`BinaryChunks.Refused` holds for the host too"). The default is `FromScriptLoader` (see "A text is never bytecode
unless the host says so").

`ScriptHost` uses `Refused`, and `FromScriptLoader` when the context was created with `allowBytecode` (see "A
`ScriptHost` takes a dump only with `allowBytecode`").

**Affected:** scripts in a `ScriptHost` that call `load` with a dump. A host that wants it back sets
`host.Script.Options.BinaryChunks = BinaryChunks.Allowed`.

## A text is never bytecode unless the host says so

**Before:** `Options.BinaryChunks` was `Allowed` in a new `Script`: `load(string.dump(f))` gave the function back, and
`DoString`, `LoadString` and `Script.RunString` ran a text that started with `MoonSharp_dump_b64::` as a dump. A host that
never thought of bytecode ran a player's bytecode, which nothing checks, when it gave the player's text to `DoString` or
its scripts a `load`.

**After:** the default is `FromScriptLoader`. A dump loads from where the host keeps its files: `require`, `dofile` and
`loadfile` of a script, and the host's `DoFile`, `LoadFile`, `DoStream`, `LoadStream` and `RequireModule`, as bytes or as
the text `MoonSharp_dump_b64::...`. It does not load from a text:

| Call | Before | After |
|---|---|---|
| `load(string.dump(f))`, `loadstring`, `loadsafe`, with a string or a reader function | the function | `nil, "attempt to load a binary chunk (mode is 't')"` |
| `load(dump, name, 'b')` and `'bt'` | the function | `nil, "attempt to load a binary chunk (mode is '')"`, and `(mode is 't')` for `'bt'` |
| `load('return 1', name, 'b')` | `nil, "attempt to load a text chunk (mode is 'b')"` | `nil, "attempt to load a text chunk (mode is '')"` |
| `script.DoString(dumpAsText)`, `LoadString`, `Script.RunString`, their `Async` forms | runs the dump | `SyntaxErrorException`, "attempt to load a binary chunk (mode is 't')" |
| `script.DoStream(new MemoryStream(dump))`, `DoFile`, `LoadFile`, `require` of a dump | runs | runs |
| `string.dump(f)`, `script.Dump` | the dump | the dump |

`script.Options.BinaryChunks = BinaryChunks.Allowed` brings the old behaviour back for one `Script`, and
`Script.DefaultOptions.BinaryChunks = BinaryChunks.Allowed` for every `Script` that is made after that line.

**Affected:** scripts that copy a function with `load(string.dump(f))` or keep dumps in strings, and hosts that give
their own dump as text to `DoString` or `LoadString`: use `DoStream` or `LoadStream` for it, or set `Allowed` when every
text is yours. Hosts that ship bytecode in files or assets change nothing. `ScriptHost` and the hosts on it set the
option themselves, as before.

## `debug.setupvalue` and `debug.upvaluejoin` leave the functions of another `Script` alone

**Before:** a script that got a function of another `Script` from a C# function of the host could set its upvalues
or join them with its own. The other script then held a value of this one, or shared a variable with it.

**After:** both raise "attempt to change an upvalue of a function owned by another script", as a call of such a
function is refused. `debug.getupvalue` still reads.

**Affected:** hosts that pass functions between scripts and give those scripts the `debug` module.

## `DynValue.NewString(null)` is the empty string

**Before:** `DynValue.NewString((string)null)` gave a value of type string whose `String` was null. A script that
used it as a table key (`{[k] = 1}`, `t[k] = 1`, `rawset`), took its length or passed it to most of the library
ended with a `NullReferenceException` in the host; `k == ''` was false.

**After:** it is the empty string: `String` is `""`, `k == ''` is true, and every use works. A null that should be
nil in the script is `DynValue.Nil`, or `DynValue.FromObject`, which gives nil for a null reference.

**Affected:** hosts that read `String` back from such a value and compare it with null.

## A text from the host is a dump only where dumps are allowed

**Before:** `Script.LoadString` and `DoString` (and `LoadStringAsync`, `DoStringAsync`) ran a compiled chunk when the
text started with `MoonSharp_dump_b64::`, whatever `Options.BinaryChunks` said. A host that gave a player's text to
`DoString` ran the player's bytecode, which nothing checks.

**After:** with `BinaryChunks.Allowed` the same. With `FromScriptLoader`, the default, or `Refused` such a text is
refused with the error of `load`, a `SyntaxErrorException` "attempt to load a binary chunk (mode is 't')". Source is
compiled as before. Unless the value is `Refused`, `LoadStream`, `DoStream`, `LoadFile` and `DoFile` take every dump, as
bytes or as text: they are the way for a dump the host made itself.

```csharp
script.Options.BinaryChunks = BinaryChunks.FromScriptLoader;
script.DoString(textFromAPlayer);                 // source only
script.DoStream(new MemoryStream(myOwnDump));     // the host's dump
```

## A `load` of the hosts that fails leaves no module

**Before:** when `load` of a host (`ScriptHost.Load`, the worker, the browser, Java) answered with an error, the
source stayed registered under the id. The next `invoke` or a `require` of another script ran it again: a module
whose load was interrupted by the time limit, or whose list of functions could not be written as JSON, answered
calls although the host had been told that the load failed, and a module that raises an error ran once more with
every `invoke`.

**After:** the id is not loaded: `invoke` answers with the `host` error "module '...' is not loaded" and `require`
does not find it. As before, the older version of that id is gone too.

**Affected:** hosts that call `invoke` after a failed `load` and read the module's own error from it.

## The hosts refuse a negative limit, an unknown option bit and a repeated field

**Before:** `InstructionLimit`, `TimeLimitMs` and `MemoryLimit` of a `ScriptHost` below 0 meant no limit, as 0
does, in .NET, in the worker's `create`, in `moonsharp_context_create` and in the browser's `createContext`; Java's
`ContextOptions` refused them. `moonsharp_context_create` ignored option bits it does not know. The worker read
the last of two fields with the same name in a request.

**After:** a negative limit is an `ArgumentOutOfRangeException` in .NET and the browser, a `host` error from the
worker, and no context (0) from the native library, which also returns 0 for an unknown option bit. The worker
answers a request with a repeated field with a `host` error.

**Affected:** hosts that passed -1 for "no limit": pass 0.

## The worker and `InProcessMoonSharp` have a context only after `create`

**Before:** a request of the worker, or a call of `InProcessMoonSharp`, that named a context nobody had created
made one, with the default options and no limits. So did a request that came after `dispose`, and one with a
mistake in the name: it ran without the limits that the host had given the context it meant. A request without
`context` used a context with the name `default`. `MoonSharpHost.validate(chunk, source)` used one with the name
`__validate`.

**After:** such a request gets an error of the kind `host`: "script context 'c9' does not exist". A request without
`context`, in Java the name `null`, goes to the default context, which is made at its first use, without limits,
or by a `create` without a name; it has no name, so `"context":"default"` is a context like any other.
`validate(chunk, source)` uses the default context. `unload` of a context that does not exist is `false` in Java.

**Affected:** clients that never called `create`: call it once for each context, or name none.

## `chunk` and `line` of a host's error come from the interpreter

**Before:** the hosts read `chunk` and `line` of an error envelope from the text of the message, up to the first
`:(line,`. A script writes that text: `error("other.lua:(99,1): x", 0)` gave `"chunk":"other.lua","line":99`, and so
did a chunk name of that form. An error that left `coroutine.wrap` had the line of the call of the wrapped
function.

**After:** they are the position that the interpreter put in front of the message
(`InterpreterException.ChunkName` and `Line`, new). An error with level 0 has `null` for both, also a message
with a position that a script caught and raises again with `error(m, 0)`; the message is unchanged. An error in
a wrapped coroutine has the line where it was raised.

**Affected:** hosts that show `line` for errors that scripts raise again with level 0: the position is still in
`message`.

## `validate` of a host keeps nothing

**Before:** a `Script` kept every chunk that it loaded, and `validate` loaded one. A source of 24 KB counted 1.6 MB
of the memory limit for good, so a context with 8 MB answered the sixth `validate` of it with the `runtime` error
"not enough memory", and every call after it too.

**After:** `validate` compiles with `Script.CheckString` or `Script.CheckStream` (new), which take back the
source, the code and what they counted. The chunk names of later chunks without a name (`chunk_3`) count on from
where they were.

**Affected:** nobody who did not rely on the limit being reached.

## A `ScriptHost` takes a dump only with `allowBytecode`

**Before:** `validate`, `load` and `run` of every host (the .NET `ScriptHost`, the worker, the browser package, the
Java client) took a dump as text, `MoonSharp_dump_b64::...`, wherever they took source. A host that passed on a
text from somebody else ran that person's bytecode, which nothing checks.

**After:** they refuse it with the syntax error "attempt to load a binary chunk (mode is 't')", unless the context
was created with the new option: `new ScriptHost(new ScriptHostOptions { AllowBytecode = true })`,
`"allowBytecode": true` in the worker's `create`, `ContextOptions.withAllowBytecode(true)` in Java (the record has a
third component; the constructor with five arguments still exists), `createContext({ allowBytecode: true })` in the
browser, option bit 4 of `moonsharp_context_create`. The browser's `CreateContext` export has a third parameter.
`moonsharp-host run file.luac` and `moonsharp-host test --bytecode` set the option themselves.

**Affected:** hosts that load precompiled scripts through a `ScriptHost`: set the option on those contexts, and
give them only your own files.

**Affected:** hosts that set `BinaryChunks` and pass their own dump as text to `LoadString` or `DoString`. Use
`LoadStream` or `LoadFile`.

## "not enough memory" is a Lua error

**Before:** a text that the runtime had no memory for raised an `OutOfMemoryException`, which `pcall` does not catch.
So did `f:read(2^31 - 1)`, for any file.

**After:** Lua's error "not enough memory" from `string.rep`, `upper`, `lower`, `reverse`, `sub`, `format`, `gsub`,
`match` and `find`, `table.concat`, `json.serialize`, `file:read("*a")`, the pieces of `load`, and `..`. `f:read(n)`
reads what the file has. Other allocations that fail, a table that grows for example, still raise an
`OutOfMemoryException`: MoonSharp catches it only where a function builds one text and has changed nothing yet.

**Affected:** hosts that catch the `OutOfMemoryException` of these functions.

## `os.date` with a wrong conversion

**Before:** `os.date("%")`, `"%E"` and `"%O"` gave an empty string, and `%E` and `%O` were skipped in front of every
conversion. The message of a wrong conversion named the whole format.

**After:** as in Lua 5.2: "bad argument #1 to 'date' (invalid conversion specifier '%E')". `%E` goes with `cCxXyY`, `%O`
with `deHImMSuUVwWy`, and the message starts at the `%`.

**Affected:** scripts with such a format.

## `string.startsWith`, `string.endsWith` and long strings compare characters

**Before:** they compared by the rules of the device's culture, which skips some characters: `("abc"):startsWith("\0")`
was true, and a long string `[[...]]` that begins with a soft hyphen and a newline lost the soft hyphen.

**After:** character by character, on every device.

**Affected:** scripts that relied on it, for example to find "e" followed by an accent with "é".

## File functions take the file as the first argument

**Before:** `f.read(f)`, `f.write(f, "x")`, `f.lines(f)`, `f.seek(f)` and `f.setvbuf(f, "no")` failed, and
`f.close(g)` closed `f`.

**After:** as in Lua, a file in front of the other arguments is the one they use. `f.read()` without it still reads
from `f`.

**Affected:** nobody whose scripts ran, apart from a `f.close(g)` that was meant to close `f`.

## `package.path` that is not a string

**Before:** `require` ignored it and looked only in the paths of the host.

**After:** the error of Lua 5.2, "'package.path' must be a string", when the script loader reads `package.path`. A number
is a path.

**Affected:** scripts that set `package.path = nil`.

## A dynamic expression is a whole expression

**Before:** `dynamic.eval`, `dynamic.prepare`, `Script.CreateDynamicExpression` and the watches, conditions and new
values of the debugger stopped reading at the end of the first expression. `dynamic.eval("a = 5")` gave `a`, and a
breakpoint with the condition `a = 5` stopped whenever `a` was not nil or false.

**After:** text after the expression is a syntax error, "<eof> expected near '='".

**Affected:** code that evaluates text such as `"a; b"` or `"a, b"` and wants only `a`.

## Debugger: files and large values

This changes nothing for a script without a debugger.

- **A file with a lambda** (`|x| x + 1`) can have breakpoints. The client got an error, and when it had set them
  before the file was loaded, the host's call that loaded it raised a `NullReferenceException`.
- **A chunk from a dump** can have breakpoints too: it has the line numbers of its source.
- **A chunk named `@file`**, the way Lua names one, is the file without the `@`.
- **A pause** stops at the start of a statement. It could stop in the middle of one, where the statement had read its
  variables: a value that the user changed there was lost.
- **Large values are cut** in `MoonSharp.VsCodeDebugger`: a client gets the first 10,000 characters of a value, 1,000
  when it is a field of an opened table, and the first 10,000 fields. Before, a string of 20 MB went to the client at
  every stop. `#t` and `t[15000]` in a watch still see all of it.
- **`stackTrace`** gives all frames for a large `levels`. It gave none when `startFrame` was not 0.
- **Messages leave out** the fields that have no value. They were `null`, which the protocol does not allow.
- **A connection that is not the debug protocol** ends after 4,096 bytes without a header. The server kept reading, and
  the time for it grew with the square of the size.

## A property override with one accessor keeps the other

**Before:** `override int Size { get { ... } }` of a property with a getter and a setter could not be written by a
script ("cannot be assigned to"). `InteropAccessMode.Preoptimized` threw `ArgumentException` when it registered a
class that overrides a setter alone.

**After:** the accessor that the override leaves out is the one of the base class, as in C#.

## A property, field or event that hides an inherited method with `new`, and the reverse

Registering such a type threw "Multiple members named ... are being added to type ...". Scripts now see the member
that the most derived class declares, as they already did when both were properties, fields or events.

A static method of a base class is hidden only by a derived one with the same parameters. `Kind(char)` of the base
class disappeared next to a derived `Kind(int)`.

## Overrides of a hidden property stay hidden

**Before:** `[MoonSharpHidden]` on a virtual property did not apply to an override without the attribute, so scripts
saw the property of the derived class. An override of a hidden method was hidden. An override with
`[MoonSharpVisible(true)]` of a hidden method threw `InvalidOperationException` when the type was registered.

**After:** an override without either attribute has the visibility of what it overrides, for methods, properties and
events, and an attribute on the override decides for itself. The same goes for `[MoonSharpVisible(true)]` on a
property that is not public.

**Affected:** scripts that used such a property. Put `[MoonSharpVisible(true)]` on the override to keep it.

## The source generator accepts more types

These stopped the build or made `GeneratedUserData.RegisterAll()` throw, although the types work through
reflection: a member that hides an inherited one with `new`, members with `[Obsolete("...", true)]`, `dynamic`
members, a generic `partial` struct listed for several type arguments, a constructor of a type with `required`
members, and checked conversion operators. They work now. In addition:

- Records marked with `[MoonSharpUserData]` get a descriptor; they were skipped without a message.
- `F(int)` overridden next to `F(long)` calls the override when MoonSharp chose it. C#'s own overload rules made the
  generated call run `F(long)`.
- A `[Conditional("X")]` method runs when a script calls it, as through reflection. The C# compiler left the call out
  of the generated code.

## Numbers convert to enums wherever C# takes one

**Before:** a number converted to an enum parameter only. For `Color?`, `params Color[]`, `ref Color`, a list or
dictionary of enums, a field or property of type `Color?` and `ToObject(typeof(Color))` the conversion gave a boxed
`int`, and the host got an `InvalidCastException` or `ArgumentException` that `pcall` does not catch. The same
happened with a number that the enum's underlying type cannot hold.

**After:** the conversion gives a value of the enum in every position. A number that does not fit is a script error,
"cannot convert a number to a clr type Color".

**Affected:** hosts that read the boxed `int` from `DynValue.ToObject(typeof(SomeEnum))`.

## `char?` takes the values that `char` takes

A string could not be passed for a `char?` parameter, field or property ("cannot convert a string to a clr type
System.Char"). Its first character is taken now, as for `char`.

## Omitted arguments get the default that C# passes

**Before:** leaving out an argument whose parameter is a nullable enum with a default (`Color? c = Color.Red`) threw
`ArgumentException`, because reflection gives such a default as a number. An `[Optional]` parameter without a
default got `Type.Missing`, which a struct or class parameter refused with an `ArgumentException` too.

**After:** the parameter gets the enum value, and `default(T)` for `[Optional]`, in every binding mode. Both also
show in `ParameterDescriptor.DefaultValue`.

## An array marked `[Out]` is an argument

`[Out]` on a parameter that is not by reference, as in `Read([In, Out] byte[] buffer, int index, int count)`, only
matters to native calls. MoonSharp took it for an `out` parameter: the method got null for the array, and the
script's arguments moved one place to the left. The array is an ordinary argument now.

## Overload choices are remembered for the same kind of call

**Before:** the choice between overloads is remembered by the types of the arguments, and three differences were
not part of it: whether the call had a colon, whether it had an object, and the class of an object whose registered
descriptor is a base class's. With `Feed(Cat)` and `Feed(Dog)` and only `Animal` registered, `o:Feed(cat)` followed
by `o:Feed(dog)` failed with "cannot convert a userdata to a clr type Cat". `o:Pair(b)` after `T.Pair(o, b)` could
call the static method.

**After:** each of them makes a different entry, and a call gets the same overload whatever was called before it.

## A delegate factory registered after a call counts for the next

**Before:** a method with overloads that a script had called with a Lua function kept its choice when
`UserData.RegisterDelegateType` added a factory for the delegate that another overload takes.

**After:** the next call chooses again, as after a new custom converter.

**Affected:** a host on an AOT platform that registers factories after its first scripts ran.

## Overloads count the arguments that a script passes

**Before:** an overload lost points for arguments it has no parameter for, but the object of an extension method,
`out` parameters and `Script` or `ScriptExecutionContext` parameters were counted as if the script passed them. So
`o:Greet(3)` could call the extension method `Greet(this T o)` and drop the 3, although `Greet(this T o, int n)`
exists.

**After:** only the parameters that take an argument count.

**Affected:** scripts that call such an overload set with more arguments than the chosen overload took.

## Overloaded methods are safe to call from several threads

**Before:** scripts on different threads share the descriptor of a type, and calls of overloaded methods changed
its list of overloads and its cache in place. A call could run a wrong overload, fail with "function call doesn't
match any overload" or "cannot convert ...", or throw `ArgumentOutOfRangeException`. In a stress test with six
threads, 356 of 848 rounds showed one of them.

**After:** the shared data is replaced instead of changed. Each `Script` still belongs to one thread at a time.

Overloads with equal scores are now chosen in the same order under every culture. The order was that of the current
culture, so `null` for `Open(Chest)` and `Open(Crate)` chose another method under a Czech culture.

## `Script.WarmUp` prepares the whole library

**Before:** it made a `Script` with the basic module and compiled `return 1`.

**After:** it runs the static constructors of the library, makes a `Script` with every module and runs a script that uses what is cached
on first use. Call it once, on Unity's main thread, before threads of your own run scripts.

**Affected:** hosts that call it. It takes longer, about 110 ms instead of 25 on .NET 8, x64 (11 ms as IL2CPP code on x64, stripping High); the first `Script` after it is faster. It registers only the types of the `io` and `dynamic` modules,
as every `Script` with these modules does.

## Custom converters can change while scripts run on other threads

**Before:** `Script.GlobalOptions.CustomConverters` changed dictionaries that a script on another thread might be reading, which .NET does
not allow: such a read can fail or miss an entry.

**After:** a change makes a copy and replaces the old one. A call that is running uses the old converters or the new ones.

**Affected:** no script. Setting many converters copies the ones set so far each time; set them once, at the start.

## Types with a property that returns a reference can be registered

`ref T Prop { get; }` made `Preoptimized` fail to register its type, and `LazyOptimized`, the default, threw
`ArgumentException` when a script read it. It is read by reflection in every mode now. Mono's reflection cannot call
it and throws `NotSupportedException`.

## LazyOptimized compiles a member when it is used often

**Before:** `InteropAccessMode.LazyOptimized`, the default, compiled a method, property or field at its first use. On Mono, in the editor for
example, the first script that used five members of a new type waited 55 ms.

**After:** reflection serves the first 31 uses of each member, and the next one compiles it. The same script waits 8 ms. A use through reflection
takes up to a few microseconds, and the results are the same.

**Affected:** a program that measures the first uses, or that counts `PerformanceCounter.AdaptersCompilation`. `Preoptimized` compiles at the registration,
as before. IL2CPP and NativeAOT compile nothing in any mode.

## Two table keys that convert to one dictionary key

A table such as `{ [1] = 'a', [1.2] = 'b' }` for a `Dictionary<int, string>` threw a raw `ArgumentException` to the
host. It is a `ScriptRuntimeException` now, "two keys of the table convert to the same Int32, 1", which `pcall`
catches.

## Generic extension methods that cannot apply are skipped

After registering a class with a method like `First<T>(this T[] array)` or `Has<T>(this Player p)`, looking up that
name on any userdata threw `InvalidOperationException`. A method whose constraints the type does not meet (`where T
: struct` for a `List<string>`) threw `ArgumentException`. All of them are skipped now, and the script gets the usual
error for a name the type does not have.

## A custom converter set to null is removed

`SetClrToScriptCustomConversion<T>(null)`, and the obsolete overloads without a `Script`, stored a converter that
threw `NullReferenceException` when it was used. They remove the converter, as documented.

## A second loop over a C# iterator method ends

Looping twice over the same enumerator from a C# method with `yield` threw `NotSupportedException` to the host. The
second loop ends at once. Enumerators that can start again still do.

## `CompareTo` results count by their sign

When the object was on the right side (`5 > obj`), a `CompareTo` that returned `int.MinValue` was read as greater,
because -int.MinValue is int.MinValue. `IComparable` promises only the sign, and only the sign is used now.

## A delegate with several targets calls them all

`DynValue.FromObject` and `CallbackFunction.FromDelegate` of a combined delegate (`a += b`) called only the last
target on .NET and failed on Mono. A script call runs every target now, and gets the result of the last one, as in C#.

## `Closure.GetDelegate<T>` takes the first result

When the Lua function returned several values, the delegate threw "cannot convert a tuple to a clr type ...". It
converts the first one, as the typed calls do. With `DynValue` or `object` as `T` it still gives all of them.

## Event handlers get the event's own arguments

**Before:** a Lua handler was always called with 16 arguments, nils after those of the event, so `select('#', ...)`
was 16.

**After:** it gets as many arguments as the event's delegate has parameters.

**Affected:** handlers that count `...`.

## An event accessor that throws

**Before:** what the `add` or `remove` of a custom event threw reached the host inside a
`TargetInvocationException`. The handler stayed registered in MoonSharp after a failed `add`, so the next `add`
of the same function did not call the event's `add` again; after a failed `remove` it was forgotten although the
event still held it.

**After:** the host gets the exception itself, as from methods and properties. After a failed `add` the handler is
not registered; after a failed `remove` it still is.

**Affected:** hosts that catch `TargetInvocationException` around code that adds or removes event handlers.

## `PropertyTableAssigner` errors

- What a property setter throws reaches the host as it is, not inside a `TargetInvocationException`.
- A `[MoonSharpProperty]` without a setter is a `ScriptRuntimeException`, "property 'T.P' cannot be written to.",
  when the table has a value for it. It was a `NullReferenceException`.
- `SetSubassignerForType(type, null)` removes the subassigner, as its documentation says. The next table for such a
  property raised a `NullReferenceException`.

## Hardwired methods get the default values

**Before:** the generated code did not know the values of optional parameters. Leaving one out in the middle
(`o:F(1, nil, 3)`) threw `InvalidCastException`, and with other overloads the call without the last arguments was
ambiguous, was another overload, or did not compile next to an `out` parameter. The code for conversion operators,
`++`, `--`, `true` and `false` operators did not compile either, nor for methods with `Span` parameters.

**After:** the dump has the default values and the generated code passes them; operators compile; methods with a ref
struct parameter or result are left out with a message.

**Affected:** nobody until the code is generated again. Dumps written before still work, as they did.

## A C# list or dictionary that contains itself

**Before:** converting one to a table ended the process with a stack overflow.

**After:** a `ScriptRuntimeException`, "collection nesting exceeds 200 levels", also for lists nested that deep.

**Affected:** hosts that pass lists or dictionaries of unregistered types, nested deeper than 200 levels.

## The source generator leaves inherited private setters alone

A protected property with `[MoonSharpVisible(true)]` and a private setter could be written through a derived class when
the descriptor was generated. It is read-only there now, as with reflection.

## Hardwired code registers enums

**Before:** registered enums were not in the dump. After `Initialize()` the values of an enum nested in a hardwired type
were numbers for a script, and `Player.Weapon` was missing.

**After:** the generated code registers every enum that was registered when the dump was written.

**Affected:** nobody until the code is generated again. Then a host need not register these enums itself, and scripts
that compared such a value with a number need the enum's value.

## The Unity package calls Unity's API itself

**Before:** the package tested the define `UNITY_5`, which Unity 2017 and later do not set, so it looked up
`Resources.LoadAll` by name at run time. Managed code stripping removes that method unless the game calls it too,
and IL2CPP players always strip Unity's assemblies. The default loader then had no scripts: `DoFile` and `require`
raised "Cannot load script". The reason went to `Console.WriteLine`, which Unity does not show.

**After:** the package tests `UNITY_5_3_OR_NEWER` and calls `Resources.LoadAll` directly.

- When reading the scripts fails, the Unity console shows it. One cause is `new Script()` in a field of a
  `MonoBehaviour` or on another thread, where Unity does not allow `Resources.LoadAll`. It failed without a word before.
- `Script.GlobalOptions.Platform.GetPlatformName()` and `_MOONSHARP.platform` name the device and the runtime, for example
  `limited.unity.android.il2cpp.clr4.aot`. They said `limited.unity.dll.mono` or `limited.unity.dll.unknown` there.
  `PlatformAutoDetector.IsUnityNative` is true, and `IsUnityIL2CPP` is true on IL2CPP.
- MoonSharp no longer reads the names of all types of all assemblies once to find out that it runs in Unity.

**Affected:** Unity projects that use the package. A project that uses `MoonSharp.Interpreter.dll` still goes through
reflection. On IL2CPP it needs its own `link.xml` with `UnityEngine.Resources` and `UnityEngine.TextAsset` of the
assembly `UnityEngine.CoreModule`.

## Unity's Medium and High stripping keep the standard library

**Before:** an IL2CPP player built with Managed Stripping Level Medium or High had empty `string`, `table`, `math` and
the other library tables, unless the project had its own `link.xml` for MoonSharp. The one in the package was never
read: Unity looks for `link.xml` under `Assets` only. The default level, Minimal, does not strip the package.

**After:** editor code in the package gives its `link.xml` to every build. The VS Code debugger package needs none: its messages are not
read by reflection any more.

**Affected:** projects that build at Medium or High. The player grows by what was missing.

## No debug server in release builds of Unity

**Before:** a Unity player with the package `org.moonsharp.debugger.vscode` had the whole debug server in every build, and code that started it
opened its port on players' devices.

**After:** in a build that is no development build, the members of `MoonSharpVsCodeDebugServer` do nothing, no port is opened, `Port` is 0 and
`Start` writes one line to the log. The scripting define `MOONSHARP_DEBUG_SERVER` brings the server back ([debugging.md](debugging.md#in-unity)).

**Affected:** a game that debugs release builds. The editor, development builds, .NET and the DLL are as before.

## Arrays, large whole numbers, events and private setters on IL2CPP

**Before:** in an IL2CPP player,

- `array:Get(i)`, `array:Set(i, v)` and `array:Address(i)` of a registered array type ended the player;
- odd whole numbers from 2^52 to 2^53 reached `long` and `ulong` parameters as the number next to them, and 2^63 did not
  raise an error for a `long`;
- `obj.Event.add(f)` raised `MissingMethodException` when the player was built with Managed Stripping Level High;
- a script could set `[MoonSharpVisible(true)] int P { get; private set; }` through a class derived from the one that
  declares it.

**After:** as on .NET and Mono.

**Affected:** Unity projects that build for IL2CPP. .NET and Mono do what they did.

## `pcall` and `xpcall` nest up to 200 levels

**Before:** a function that called itself through `pcall` or `xpcall` went on to the end of the stack, 65,000 levels.
Each level then caught an error and copied a result one value longer than the level below, or its call stack, so
`local function f() return pcall(f) end f()` did not end in a time that anybody waits for.

**After:** Lua 5.2's limit: the 200th nested call is the error "C stack overflow", which the innermost `pcall` returns.
Calls of metamethods count towards the same 200, as they do in Lua.

**Affected:** scripts that recurse through `pcall` more than about 190 levels deep. They fail in Lua 5.2 too.
`pcall` around a deep recursion of plain calls is as before.

## `dofile` and `require` nest up to 200 levels

**Before:** a file that ends in `return dofile(itself)` ran until the memory was gone, because each round leaves its source
behind. Modules that require each other loaded their files 15,000 times and more before "stack overflow".

**After:** Lua 5.2's limit, shared with `pcall` and the metamethods: "C stack overflow" after 200 levels.

**Affected:** a program that restarts itself with `return dofile(...)` more than 200 times. A loop around `dofile` works, in
Lua as well.

## `require` of a file that cannot be read is a Lua error

**Before:** an exception of the script loader in `require` (a locked file, a lost connection) went through `pcall` to the
host. `dofile` and `loadfile` turned the same exception into a Lua error.

**After:** `error loading module 'x' from file 'x.lua':` and the reason, as in Lua.

**Affected:** hosts that catch the exceptions of their own `IScriptLoader` around a script. They get a
`ScriptRuntimeException`.

## `debug.debug` ends with its input

**Before:** `debug.debug()` asked for the next line for ever. In Unity, where `ScriptOptions.DebugInput` gives null at
once, that froze the game. It also printed the interrupt of `InterruptHandler` as an error and went on.

**After:** null from `DebugInput` ends it, and so does the line `cont`, as in Lua. An interrupt ends the script.

**Affected:** nobody that reads from a console, except for a script variable called `cont`: `= cont` still prints it.

## The `moonsharp` command line tool ends with an error code

**Before:** `moonsharp script.lua` ended with an unhandled .NET exception when the script failed, `!run missing.lua` ended
the prompt, unknown arguments did nothing with exit code 0, and `-W` had exit code 0 when it failed. `!hardwire`
asked its questions for ever at the end of the input.

**After:** the message goes to standard error and the exit code is 1. The prompt prints the error and goes on.

**Affected:** build scripts that go on after a failure they did not see.

## `__len` and `__unm` get their operand twice

**Before:** the metamethods of `#t` and `-t` got one argument.

**After:** two, both the operand, as in Lua 5.2. This holds for C# functions as well, and for the `__len` that
`table.concat`, `table.sort` and the other table functions call.

**Affected:** metamethods that count their arguments (`...`, `CallbackArguments.Count`) or give a second parameter a
meaning of its own: `__len = function(t, raw)` saw nil and now sees the table.

## `UseLuaErrorLocations`: errors that have no position in Lua

With the option, these have no position now, as in Lua 5.2. Without it nothing changes.

- What the VM reports while a library function runs: `invalid key to 'next'`, `table index is nil` of `rawset`, a
  comparison in `table.sort`, a `__tostring`, `__pairs`, `__ipairs` or `__len` that cannot be called, a wrong
  `__index` in `string.gsub`, and "C stack overflow" in a library function.
- An error of a C# function that another C# function called: `string.gsub("a", "a", math.sin)`, or a host callback
  that calls a second one with `ScriptExecutionContext.Call`.
- `dofile` of a file that cannot be opened.

`assert(false, "m")` keeps its position: `c:1: m` is what Lua 5.2 gives. The plain "m" came with Lua 5.3.

**Affected:** hosts that set the option and read the line out of such a message.

## A wrong argument of `require` is reported at its caller

**Before:** `require({})` failed with a position inside MoonSharp: `libfunc_require:(3,31-55): bad argument #1 ...`.

**After:** the position of the call, with and without `UseLuaErrorLocations`. `pcall(require, {})` has none.

## `UseLuaErrorLocations`: the line of a table field and of a `..` chain

With the option, `table index is nil` (or NaN) of a constructor had the line where the statement starts. It has the line of
the field now, as in Lua 5.2. An error in a chain of `..` over several lines had the line of the first operator, and has
that of the last. Without the option nothing changes.

**Affected:** hosts that set the option and read the line out of such a message.

## A comment that starts with `--=[` ends with its line

**Before:** `--=[ section ]=--` was taken for the start of a long comment, and the script failed to load with "unfinished
long comment", or lost the lines up to the next `]=]`.

**After:** a line comment, as in Lua 5.2. Only `--[`, any number of `=` and `[` start a long comment.

**Affected:** no script that Lua 5.2 loads.

## A call through a `__call` that is no function blames the value the script calls

**Before:** after `a = setmetatable({}, {__call = 5})`, `a()` failed with "attempt to call a number value". With
`UseLuaErrorLocations` the message had no position.

**After:** "attempt to call local 'a' (a table value)" at the call, as in Lua 5.2. A `__call` that is a table with a
`__call` function of its own still works.

**Affected:** scripts that match on the text.

## A debugger hears of C# exceptions

**Before:** an exception of a C# function that is not a `ScriptRuntimeException` passed an attached debugger by.

**After:** `IDebugger.SignalRuntimeException` gets it, once, as the `InnerException` of a `ScriptRuntimeException` with
the type and the message, while the script's frames are still there. The VS Code debugger stops at the calling line
when "Uncaught errors" or "All errors" is on; no `pcall` catches such an exception, so it is always an uncaught one. The
exception then goes on to the host as before: the same object, with its own stack trace. Without a debugger nothing
changes.

**Affected:** hosts with an `IDebugger` of their own.

## Tables can be read-only

`Table.ReadOnly` and `Script.MakeLibrariesReadOnly()` are new ([hosting.md](hosting.md#read-only-libraries)). Both
are off unless a host uses them, and a `Script` that does not behaves as before.

**After a host sets it:** every write to the table, from a script or from C#, raises "attempt to modify a read-only
table" as a `ScriptRuntimeException`. That includes `table.sort` of a table that is sorted already, and
`debug.setmetatable` of a type whose metatable is read-only.

## A script can have a memory limit

`Script.MemoryLimit` and `Script.MeasureMemory()` are new ([hosting.md](hosting.md#memory-limit)). The limit is off (0)
unless a host sets it.

**After a host sets it:** an allocation that does not fit raises "not enough memory" as a `ScriptRuntimeException`,
also in C# code that fills one of the script's tables. The memory that is measured counts as instructions for
`ScriptOptions.InterruptHandler`, one for each table, string or function. A prime table that the script creates
(`${ }`) belongs to that `Script`, so another one cannot use it.

## A registered interface has the members of the interfaces it extends

**Before:** a type registered as `interface IBag : INamed` showed only what `IBag` declares itself. `Count` was missing
from a registered `IList<int>`, because `ICollection<int>` declares it.

**After:** the members of the extended interfaces are there too, by reflection and with the source generator. A property
or event is left out when two extended interfaces have the name and neither extends the other, as C# cannot tell
them apart either.

**Affected:** hosts that registered an interface to hide the members of its base interfaces, `Dispose` for example. Put
`[MoonSharpHideMember("Dispose")]` on the interface to keep one hidden.

## `print` writes to the Unity console

**Before:** in a Unity project that compiles the package, `print` and the output of `debug.debug` went to
`System.Diagnostics.Debug`, which shows them nowhere, until the host set `ScriptOptions.DebugPrint`.

**After:** they go to `UnityEngine.Debug.Log`. A `DebugPrint` that the host sets wins, as before.

**Affected:** games whose scripts print often. `Debug.Log` collects a stack trace for each line, also in a release
player. Set `script.Options.DebugPrint = s => { }`, or give the lines to a log of your own.

## `ObjectToJson` of an object that leads back to itself is an error

**Before:** `JsonTableConverter.ObjectToJson` and `ObjectValueConverter.SerializeObjectToDynValue` ended the process with a
stack overflow for an object that holds itself, and for a type with a property of its own type that makes a new value,
such as Unity's `Vector3.normalized`. A write-only property or an indexer gave a `NullReferenceException` or a
`TargetParameterCountException`.

**After:** a `ScriptRuntimeException`, "object nesting exceeds 200 levels". Write-only properties and indexers are left out.

**Affected:** nobody whose program worked, unless it relied on more than 200 levels.

## Files: lines, binary mode, append mode and `io.tmpfile`

| | Before | After, as in Lua |
|---|---|---|
| `f:read("*L")` of a last line without a line end | a line end was added | the line as it is |
| `"\r"` inside a line | ended the line and was lost | part of the line |
| `"\r\n"` in a file opened with `"rb"` | `"*l"` and `"*L"` lost the `"\r"` | kept |
| A `"rb"` file that begins with the bytes FF FE, FE FF or EF BB BF | read as UTF-16, or without them | the bytes of the file |
| A write after `f:seek("set")` in mode `"a"` or `"a+"` | `"a"`: the seek failed; `"a+"`: wrote over the text there | goes to the end |
| `f:read` of a file just opened with `"a+"` | nil: it started at the end | starts at the beginning, as C does on Linux |
| `f:write` after `f:read` in mode `"r+"` or `"w+"` | at the end of what was read ahead, mostly the end of the file | where the read ended |
| `f:read` after `f:write` | the text that was there before | what follows the written text |
| Two handles that append to one file | the second wrote over the text of the first | both at the end |
| `io.tmpfile()` | could not be read | opened with `"w+"` |
| `f:flush`, `f:seek`, `f:setvbuf` or `f:read` when the device fails, a full disk for example | the exception went through `pcall` to the host | nil, the message and C's error number: `nil, "No space left on device", 28`; `f:lines()` raises it |
| `os.tmpname()` when no file can be made | the exception went through `pcall` to the host | error "unable to generate a unique filename" |
| `f:close()` of a file whose last text does not fit | nil and a message; the file stayed open | nil, the message and the number; the file is closed |
| `f:lines()` of a file opened with `"w"` | an empty loop | error "Bad file descriptor" |

In text mode `"\r\n"` still reads as a line end on every platform. Lua does that on Windows only.

A file that a script writes and does not close stayed empty or short, since its last text waited in memory. Now it is
closed when the garbage collector finds it, when the process ends normally, or when the host calls
`IoModule.CloseFiles(script)`. A server or a game that is done with a script should call it, so that the file is complete
at once.

**Affected:** scripts that read files whose lines end in `"\r"` alone, and scripts that rely on the added line end of
`"*L"`. A host with its own `IPlatformAccessor` keeps the append mode of the stream it returns.

## `os.rename`, `os.remove`, `os.execute` and `os.exit` follow Lua 5.2

| | Before | After |
|---|---|---|
| `os.rename(old, new)` when `new` exists | nil and a message | replaces the file, as Lua does on Linux and macOS |
| A missing file in `os.rename` and `os.remove` | `"x: No such file or directory."`, -1 | `"x: No such file or directory"`, 2 ([`os.rename` without the name](#osrename-names-no-file-in-its-message)) |
| `os.execute(command)` with exit code 0 | nil, `"exit"`, 0 | true, `"exit"`, 0 |
| `os.exit(true)`, `os.exit(false)` | error | exit codes 0 and 1 |

**Affected:** scripts that rely on `os.rename` to refuse a file that exists, and scripts that test the first result of
`os.execute`: it was nil always.

## JSON hosts: stricter input, UTF-8 and lost workers

These concern the hosts in `src/Hosting` ([hosting.md](hosting.md)).

- The worker reads and writes UTF-8 under every locale. **Before,** it used the encoding of the locale (or of the
  Windows console), so text outside ASCII arrived changed under `LC_ALL=en_US.ISO-8859-1`.
- The worker takes arguments up to the contract's 128 levels. **Before,** `args` with 63 levels or more were answered
  without the request's id, and the Java pool replaced the worker.
- A call that still runs 5 to 10 seconds after the end of the worker's input ends the process, with exit code 1. **Before,**
  the worker saw the end of its input after the call, so an endless script without a limit kept a processor busy after
  its JVM was killed. A program that writes its requests, closes the pipe and then waits longer than that for one
  answer has to keep the pipe open until it has the answer.
- `moonsharp-host run` writes its JSON in UTF-8 too. A file that is not there gives a message and exit code 2, not an
  unhandled exception.
- `args` deeper than the 128 levels are an `input` error with the request's id, and reading a request takes one pass.
  **Before,** the time grew with the square of the depth.
- `error.stack` has at most 101 entries: the first 50 frames, `"..."` and the last 50. **Before,** an endless recursion
  gave 65,000.
- `01`, `1.` and `"\u 41 "` in the arguments are `input` errors, as in every other JSON reader.
- A result with the keys `1` and `"1"` in one table is an `output` error. **Before,** the object had the key twice, and
  the reader kept one of the values.
- The TypeScript API sends a `bigint` as a number, as documented. **Before,** Lua got the string
  `"\0bigint:123"`.
- `WorkerClient` rejects the calls that wait when the worker is terminated or its script does not load, and every later
  call. **Before,** those promises never settled.
- `MoonSharpPool.load` replaces a dead worker and still reaches the others. **Before,** it threw a `WorkerException`
  and left the other workers with the old module.
- After `MoonSharpPool.close()`, calls throw a `WorkerException`. **Before,** a call that was running, or a later one,
  started a new worker process that nobody ended.
- `MoonSharpWorker.invoke` with a value that JSON cannot hold throws an `IllegalArgumentException`, as
  `InProcessMoonSharp` does. A `WorkerException` now always means that the worker is lost.
- The Java clients read a string of more than 20 million characters in a result. **Before,** Jackson refused it, and
  the pool replaced the worker.

**Affected:** callers that sent such JSON, or that caught the old exceptions.

## A Lua function is refused in every script but its own

A Lua function belongs to the `Script` that compiled it. `Script.Call`, `Table.Set` and `Script.Globals` already
refused one of another script. A function that reached another script as the result of a C# function, as a userdata
member or inside a table of its own script is now refused where it would be started: a call, a metamethod, an iterator
of `for`, `pcall` and `xpcall` (function and message handler), `table.sort`, `string.gsub`, `load`, `coroutine.create`
and `wrap`, `string.dump` and `debug.getinfo`. The error is a script error, `attempt to call a function owned by
another script`, that `pcall` catches.

**Before,** the script ran the code at that function's address in its own code: another function of its own, without
an error, or an `IndexOutOfRangeException` or `NullReferenceException` that no `pcall` caught.

**Affected:** hosts that hand Lua functions of one `Script` to another. They never worked. Call the function through
its own script (`Closure.Call`, or a C# function that calls it), or load the code in the script that uses it.

## A refused `coroutine.resume` leaves the coroutine as it was

`coroutine.resume` of a coroutine that runs, or that waits for a coroutine it resumed, answers
`false, "cannot resume non-suspended coroutine"`, as before. The coroutine keeps its state: `coroutine.status` goes on
to say `running` or `normal`, `coroutine.running()` still says that the main coroutine is the main one, and
`Coroutine.State` in C# is what it was.

**Before,** the refused resume marked the coroutine dead while it went on running. A scheduler that asked for the
status dropped it, a second resume said `cannot resume dead coroutine`, and `Script.RecycleCoroutine` accepted the
running coroutine and cleared its stacks, which ended in an `IndexOutOfRangeException` in the host.

**Affected:** nobody whose program relied on the status. A program that resumed the running coroutine by mistake now
sees the same answer every time.

## A script that resumes a coroutine does not see `AutoYieldCounter`

`Coroutine.AutoYieldCounter` makes a coroutine stop after a number of instructions, so that the host that drives it
with `Coroutine.Resume` gets control back. When a script resumes such a coroutine with `coroutine.resume` or through
`coroutine.wrap`, there is no host to hand the forced yield to: the coroutine goes on until it yields or ends, and the
script gets the same results as without a counter. A coroutine that the host left in a forced yield and a script then
resumes goes on from where it stopped; the values of that `coroutine.resume` are dropped, because the coroutine is not
inside a call of `coroutine.yield`. The host's own `Resume` slices as before.

**Before,** `coroutine.resume` returned `true` and an internal value of type `YieldRequest`. Using it raised
`Unexpected LuaType YieldRequest`; returning it from a coroutine of the host marked that one as force-suspended, and
its next `Resume` threw `IndexOutOfRangeException`; `coroutine.resume(co, value)` on the coroutine threw an
`ArgumentException` that `pcall` did not catch.

**Affected:** hosts that set `AutoYieldCounter` on coroutines that scripts resume. The counter does not limit those
runs; `ScriptOptions.InterruptHandler` does, for every coroutine.

**With an `AutoYieldCounter` below 10,000 the `InterruptHandler` is not called for that coroutine**, in Lua 5.2 and
in Lua 5.5 scripts: the handler is asked every 10,000 instructions of one run, and the forced yield ends each run
before that. A host that slices a coroutine this finely checks its own deadline between two calls of `Resume`.

## One thread at a time in a `Script`, in all of its coroutines

With `ScriptOptions.CheckThreadAccess` (the default), a thread that enters a `Script` while another thread is inside
gets an `InvalidOperationException`. The thread of the outermost call owns the script until that call returns,
whatever runs in between, and the check covers every way in: `Script.Call`, `DoString`, the typed calls of `Closure`
and `Coroutine.Resume` of any coroutine of the script.

**Before,** the check was per coroutine, so a second thread could resume a coroutine, or call the script while the
first thread ran a coroutine. It was also switched off by the first nested call that returned (a C# function that
calls Lua, `coroutine.resume`, `coroutine.wrap`): two threads then ran on one stack without an error. And every
refused entry cost that thread one of its 200 levels of nesting into the VM for good: after 200 refusals every
`Script` on the thread, new ones too, failed with `C stack overflow`. Two threads that entered at the same moment
could both get in.

Loading code is covered too: `LoadString`, `LoadStream`, `LoadFile`, `LoadFunction` and the compile step of
`DoString` on a second thread are refused while another thread is inside. **Before,** `DoString` compiled its text
into the script first and was refused at the call, so the thread inside could fail with a
`NullReferenceException`. While no call runs, any thread may load, and a callback may load on the thread of its
call.

**Affected:** hosts that use one `Script` from two threads at the same time. That was never safe; they now get the
exception every time. A thread may still use a script after another thread has left it.

## An extension method registered late keeps its calls

`UserData.RegisterExtensionType` after a method of the same name was called: the calls that the extension method
matches best go to it from then on, as when the extension type is registered first.

**Before,** it won the first such call. Every later call with the same argument types went back to the overload chosen
before the registration, in every `Script` of the process.

**Affected:** hosts that register extension types after scripts ran. Calls that reached the old overload by accident
now reach the extension method.

## A number past the integer range means the same on every runtime

**Before:** where a library function wants an integer, a number outside the range of an `int` (or infinity, or nan)
went through a C# cast, and that cast differs: x64 gave the lowest integer up to .NET 8 and on Mono, while .NET 9
and later saturate, as ARM64 always did. On .NET 10, which Unity 7 uses, `select(2^31, ...)` returned nothing instead
of failing, `string.char(2^31)` gave another character, `table.unpack(t, 1/0, 3)` returned one more `nil`, and
`table.concat(t, ",", 2^31, 3)` returned `""` instead of failing.

**After:** every runtime gives what x64 gave on .NET 8: such a number counts as the lowest integer. This covers
`select`, `string.char`, `string.byte` and `string.sub` positions, `table.unpack`, `table.concat`, `table.insert`,
`table.remove`, the base of `tonumber`, the level of `error`, `debug.traceback` and `debug.getinfo`, upvalue numbers,
`os.exit`, and `CallbackArguments.AsInt` and `AsLong`. It also covers the iterator of `ipairs` when a script calls
it with a number of its own (`f(t, 0/0)`, `for i, v in f, t, 2^31 do`), and the numbers given to the flag functions of
an enum (`flagsOr`, `hasAll` and the others). There a negative number stands for its bits in an unsigned enum, so `-1`
is every flag, where .NET 9 and later and ARM64 read no flag at all; 2^64 and above, and nan, are no flag.

**Affected:** scripts that pass such numbers on ARM64 (phones, Apple Silicon) or on .NET 9 and later. Nothing changes
on x64 with Mono or .NET 8.

## `UnityAssetsScriptLoader` reads again in every play session

**Before:** a loader read `Resources` once, when it was created. The loader of `Script.DefaultOptions` is in a
static field, so in an editor that keeps static fields when play mode starts (Domain Reload turned off; always in
Unity 7) a changed script ran with its old text until the code was compiled again.

**After:** a loader made from a path reads `Resources` again the first time it is used in a later play session. A
loader made from a dictionary keeps its dictionary. In a player, and in an editor that reloads the domain, a
loader lives through one session only and nothing changes. The package does this with
`[RuntimeInitializeOnLoadMethod(SubsystemRegistration)]`; a prebuilt `MoonSharp.Interpreter.dll` has no reference to
Unity and behaves as before.

**Affected:** editor code that kept a loader across play sessions and counted on the old text. Not checked in an
editor: the check runs against a stub of Unity's API (`src/TestRunners/UnityImporterCheck`).

## `error` cuts the fraction of its level

**Before:** a level between 0 and 1 counted as 1, and `pcall(error, "m", 5e-324)` ended the host with an
`IndexOutOfRangeException`.

**After:** as in Lua 5.2, `error("m", 0.5)` is `error("m", 0)`: no position, and a number stays a number. A level
that no integer holds (`1/0`) is 0 too.

**Affected:** hosts that run untrusted scripts; scripts that pass a level with a fraction.

## Long numerals with a large exponent

**Before:** a numeral with an exponent beyond 1000 was 0 or infinity, also when its digits bring it back:
`tonumber("1" .. ("0"):rep(2000) .. "e-2000")` was 0. Beyond 9999 it could be a wrong number.

**After:** 1, as in Lua 5.2. The same for literals, arithmetic on strings and `file:read("*n")`.

**Affected:** scripts that read numerals with hundreds of digits.

## Hexadecimal numerals below 2^-1022

**Before:** a hexadecimal numeral of more than 13 digits below 2^-1022 could be one unit in the last place off.

**After:** the nearest double, as in Lua 5.2.

**Affected:** scripts that write such numbers.

## `tonumber(s, base)` and Unicode spaces

**Before:** `tonumber("7\160", 10)` was 7: every Unicode space around the digits was skipped.

**After:** nil, as `tonumber("7\160")` was already. Only space, `\t`, `\n`, `\v`, `\f` and `\r` are skipped, as in Lua.

**Affected:** scripts that pass text with a no-break space, for example copied from a web page.

## Spaces after `\z` and another escape

**Before:** `"\z\n  b"` was a line end and `b`: the spaces after `\n` were lost, because `\z` still skipped.

**After:** they stay, as in Lua. `\z` skips only the spaces that come right after it.

**Affected:** scripts with `\z` before `\b`, `\f`, `\n`, `\r`, `\t` or `\v` and then a space.

## NUL characters in long strings and comments

**Before:** `load("return [[a\0b]]")` failed with "unfinished long string near 'a'".

**After:** a string of three characters, as in Lua and as with `"a\0b"`.

**Affected:** scripts that generate code with binary data in it.

## `math.ldexp` cuts its exponent

**Before:** `math.ldexp(1, 2.9)` was 8: the exponent was rounded. `math.ldexp(0, 1731)` was nan and
`math.ldexp(2^1000, -1080)` was 0, because `2^exponent` was computed first.

**After:** 4, 0 and `8.27e-25`, as in Lua 5.2.4. The fraction of the exponent is cut, and the result is infinite or 0
only when the number itself is.

**Affected:** scripts that pass an exponent with a fraction of .5 or more, or far beyond 1000.

## Positions of `table.concat` beyond 32 bits

**Before:** `table.concat(t, ",", 1e16)` failed with "invalid value (nil) at index -2147483648", and a nan position
counted as a missing one. On ARM64 and .NET 9 the result could be another one.

**After:** as `table.insert`, `remove` and `unpack`, and as Lua 5.2 on x86-64: the low 32 bits of the number count,
and an infinity or nan is 0. The same for the length that `__len` returns.

**Affected:** scripts that pass such a number.

## `table.insert(t, v)` with a negative `__len`

**Before:** "bad argument #2 to 'insert' (position out of bounds)", although the script gave no position.

**After:** `v` is stored at `#t + 1`, as in Lua 5.2. `table.insert(t, pos, v)` still checks `pos`.

**Affected:** tables whose `__len` gives a number below 0.

## `string.gsub` with a count of `math.huge`

**Before:** `("aaa"):gsub("a", "b", math.huge)` replaced nothing, as any count from 2^63 on.

**After:** it replaces every match, as in Lua 5.2. A negative count still replaces nothing.

**Affected:** scripts that write `math.huge` for "no limit".

## Missing arguments of `rawequal`, `rawget`, `rawset`, `getmetatable` and `setmetatable`

**Before:** a missing argument was nil: `rawequal(1)` was false and `setmetatable(t)` removed the metatable.

**After:** Lua 5.2's errors: "bad argument #2 to 'rawequal' (value expected)", and "(nil or table expected)" for
`setmetatable`. A nil that the script passes is still allowed. This holds for `debug.setmetatable` too.

**Affected:** scripts that leave out such an argument. `setmetatable(t, f())` passes none when `f` returns nothing.

## Luau's syntax can be turned on

`ScriptOptions.LuauFeatures` is new ([lua-differences.md](lua-differences.md#luaus-syntax-as-an-option)): compound
assignment, `continue`, string interpolation, if expressions, `//`, binary literals, digit separators, type annotations and
`for k, v in t do`. It is
`None` unless a host sets it, and then the same code loads, with the same errors and the same bytecode as before.

**After a host sets it:** some texts that were syntax errors are code. Code of Lua 5.2 keeps its meaning. A dump of code with
`//` or an interpolated string that has an expression is format 0x158, or 0x157 without source locations; versions
without the feature reject it with "Invalid version". Every other dump stays 0x156 or 0x155.

`for v in t do` over a table gives the values of the table without the flag `GeneralizedIteration`, and with it the
keys and values, as in Luau: a script that relies on the first needs `for _, v in t do`. A dump of code with a generic
`for` has the new format too then.

**In the hosts** the option is `luau`, off by default; the version of the contract stays 1. Signatures that changed:

- .NET: `new ScriptHost(new ScriptHostOptions { Int64 = true, Luau = true })`.
- C: `moonsharp_context_create` takes `MOONSHARP_CONTEXT_LUAU` (2) in its options.
- Java: the record `ContextOptions` has the component `luau` after `int64`. `MoonSharpHost` has
  `validate(context, chunk, source)`, which a class outside this repository that implements the interface must add;
  `validate(chunk, source)` is a default method that calls it. `MoonSharpPool.validate` compiles with the options of the pool.
- Browser: the export `CreateContext` takes one more boolean; `createContext(options)` in TypeScript keeps working as before.
- A host that passes `luau` to an older worker gets a context without it, and syntax errors.

**Affected:** nobody who does not set the option, except for those signatures. The command line has `--luau`.


## An interrupt handler that calls Lua

**Before:** when `ScriptOptions.InterruptHandler` called a function of the same `Script`, a call that was just giving 64
results or more could lose them: the caller got another value, for example the function it had called.

When its call grew the value stack, the instruction that it interrupted could also give a wrong value or end in a
`NullReferenceException`: `big + 1` gave `big`, `t[k]` gave nil, and a `pairs` loop had no value for a key. It happened with a
string of 1,024 characters or more in the instruction, or a table with many removed keys.

**After:** the results arrive, and the interrupted instruction goes on with its own values.

**Affected:** hosts whose interrupt handler runs Lua code.

## Host contexts can limit their memory

`create` takes a `memoryLimit` in bytes ([hosting.md](hosting.md#memory)). Contexts created without it behave as
before. The playground of the browser host sets 64 MB. Signatures that changed:

- C: `moonsharp_context_create` has a fourth parameter, `int64_t memory_limit`; pass 0 for no limit.
- Java: the record `ContextOptions` has the component `memoryLimit` at its end. Code that calls its constructor must pass
  it; `ContextOptions.DEFAULT.with...` keeps working.
- Browser: the export `CreateContext` takes one more number; `createContext(options)` in TypeScript keeps working.

## Overloads: `double` beats `decimal`

**Before:** a number weighed the same for a `decimal` parameter as for `double`, and the overload that sorts first won,
which is `decimal`. With `System.Math` registered, `Math.Abs(1e300)` failed ("cannot convert a number to a clr type
System.Decimal") and `Math.Max(0.1 + 0.2, 0)` gave 0.3: a `decimal` holds 15 digits of a `double`.

**After:** `double` wins, which holds every number as it is, and as in C#. `decimal` still wins over `float`, the
integer types, enums and `string`. It no longer wins over `object` and `DynValue`, which take the number as it is.
In a call with more arguments than any overload takes, `F()` now wins over `F(decimal)`, as it does over `F(int)`.

**Affected:** hosts with overloads for `decimal` and for one of `double`, `object` and `DynValue`. The `double` overload also gets
NaN and the infinities, which no `decimal` holds: `Math.Sign(0/0)` was the script error "cannot convert" and raises
.NET's `ArithmeticException` now, which goes to the host like every exception of a host's function.

## Hardwired code calls the override the script chose

**Before:** for a class with an override of `F(int)` and a method `F(long)` of its own, the code that the hardwire
generator wrote ran `F(long)` where the script had called `F(int)`: C# leaves overrides out when another method of the
class fits the arguments.

**After:** generated code calls an override through the class that first declared the method, as the source generator's
code does.

**Affected:** hosts with hardwired types of that shape. Generate the code again to get the fix.

## Arguments of `file:seek`

**Before:** `f:seek("set", "2")` failed with "cannot convert a string to a clr type", and `f:seek("set", 1.5)` went to 2.

**After:** text that is a number counts, and a fraction is an error, "not an integer in proper range", as in Lua 5.2.

**Affected:** scripts that compute an offset with a division and do not round it.

## `file:setvbuf` refuses an unknown mode

**Before:** `f:setvbuf("bad")` and `f:setvbuf()` returned true and buffered everything.

**After:** errors, as in Lua: the mode is `"no"`, `"full"` or `"line"`.

**Affected:** scripts with a wrong mode.

## `file:read` refuses a wrong format at the end of the file

**Before:** `f:read("l")` and `f:read("a")`, which need Lua 5.3, were nil at the end of a file and an error before it.

**After:** always an error, as in Lua 5.2: "invalid option" without the `*`, "invalid format" for an unknown letter.

**Affected:** scripts that read an empty file with such a format.

## `io.close(nil)` is an error

**Before:** it closed the default output, as `io.close()` does.

**After:** "bad argument #1 to 'close'", as in Lua. `io.close()` closes the default output as before.

**Affected:** scripts that close a file that did not open.

## A closed file is refused at once

**Before:** `io.output(f)` and `io.input(f)` took a closed file, and `f:lines()` of one failed in the loop only.

**After:** "attempt to use a closed file" from the call itself, as in Lua. `io.write`, `io.flush` and `io.read` say
"standard output file is closed" and "standard input file is closed" when the default file is.

**Affected:** scripts that compare these messages.

## `os.rename` names no file in its message

**Before:** `nil, "x: No such file or directory", 2`.

**After:** `nil, "No such file or directory", 2`, as in Lua 5.2, because either file can be the cause. `os.remove` names it.

**Affected:** scripts that show or compare the message.

## `io.open` takes one `b` in its mode

**Before:** `io.open(name, "rbb")` opened the file.

**After:** "bad argument #2 to 'open' (invalid mode)", as in Lua 5.2.4.

**Affected:** scripts with such a mode.

## `select` over `...` counts less work

**Before:** `select(i, ...)` copied the arguments, and with 64 or more of them counted that for
`ScriptOptions.InterruptHandler`.

**After:** it copies nothing and counts as one call, so the same script reports a lower count.

**Affected:** hosts that compare exact instruction counts.

## Errors of C# interop say what to do

**Before and after:** the old text stays at the start, except where the table shows another one.

| Mistake | Before | Now |
|---|---|---|
| An object of a type that is not registered | cannot convert clr type Player | cannot convert clr type Player: it is not registered, call UserData.RegisterType for it first |
| The same, when the type has `[MoonSharpUserData]` | the same | cannot convert clr type Player: it has [MoonSharpUserData] but is not registered, call MoonSharp.Generated.GeneratedUserData.RegisterAll() once at the start, or UserData.RegisterType for it |
| `typeof(Player)` of such a type | cannot convert clr type System.RuntimeType | the same as for an object |
| A C# function that returns a task | cannot convert clr type System.Runtime.CompilerServices.AsyncTaskMethodBuilder... | cannot convert clr type System.Threading.Tasks.Task: a script cannot wait for an async function, return the result instead of the task |
| A missing argument | cannot convert a void to a clr type System.Int32 | cannot convert a void to a clr type System.Int32 (is an argument missing?) |
| A private or unknown member | cannot access field secret of userdata\<Player> | cannot access field secret of userdata\<Player>: it has no public member of that name |
| Wrong arguments for a method with overloads | function call doesn't match any overload | function call doesn't match any overload of Add |

Wrong arguments for a method without overloads gave the last error too, in the first call after
`UserData.RegisterExtensionType`. They give the one about the argument now, as in every other call.

The missing argument has another text since: [an argument names its parameter](#an-argument-that-a-c-method-cannot-take-names-its-parameter).

**Affected:** scripts and hosts that compare the whole text.

## An exception's stack trace has the calls of the script

**Before:** `StackTrace` of an `InterpreterException` had the methods of the interpreter only. `ToString()`, which .NET prints
for an exception that nothing catches, and Unity's console, which prints `Message` and `StackTrace`, did not say where in the
script the error was.

**After:** `StackTrace` starts with the calls of the script, one a line, and `Message` stays as it was:

```text
ScriptRuntimeException: attempt to index local 't' (a nil value)
  at update () (at main.lua:12)
  at main chunk () (at main.lua:20)
   at MoonSharp.Interpreter.Execution.VM.Processor...
```

- Unity makes a link of the part in the last parentheses. It opens the script when the name of the chunk is its path in the
  project, `Assets/Scripts/main.lua`, which `DoString(text, null, path)` can give. Read in Unity's published source, not
  tried in an editor.
- `ToString()` starts with the type and `DecoratedMessage`, and ends with that stack trace.
- Of more than 100 calls it has the first and the last 50.
- An exception that a C# function threw reaches the host unchanged. Its `Data` has the calls of the script as text, under
  `InterpreterException.ScriptStackTraceKey`. An exception object that is thrown a second time keeps those of the first.

Three more texts are longer: `require` without any path to search says so, a second thread in a `Script` is told to use
its own or a lock, and `Script.Call` names the type of a value that is not a function (it was "function is not a
function").

**Affected:** hosts that compare these texts, read `StackTrace`, or log `DecoratedMessage` next to `ToString()`.

## Hosts refuse options they do not know

**Before:** the worker ignored a field that it did not know. `{"op":"create","memorylimit":1000000}` answered `"ok":true`
and made a context without a limit; `load` without `module` failed with "table index is nil". In the browser
`createContext({ memorylimit: 1000000 })` in JavaScript did the same, and `moonsharp-host run a.lua --luua` looked for an
input file of that name.

**After:** each is an error that names the option and lists the known ones: kind `host` from the worker, a `TypeError` in
the browser, exit code 2 on the command line. A worker that is older than its client now refuses an option that it does
not have, where it made a context without it.

`moonsharp-host run` has `--memory-limit`, `--time-limit` and `--instruction-limit`, and `moonsharp-host --help` ends with 0.
`MoonSharpWorker.startDll` fails at once when the file does not exist, not in the first call.

**Affected:** programs that send extra fields to the worker, and files of input whose name starts with `--`.

## The command line gives a script its arguments

**Before:** `moonsharp script.lua a` failed with "Wrong syntax", and `--luau` could stand anywhere.

**After:** what follows the script is in `...` and in the table `arg`, whose field 0 is the script, as for `lua`. `--luau` and
the new `--memory-limit`, `--time-limit` and `--instruction-limit` stand before the script (or `-X`, `-W`). After it they are
arguments of the script, with a warning on the error stream.

**Affected:** calls such as `moonsharp script.lua --luau`.

## `pcall` catches a tail call of a value that is no function

A C# function that returns `DynValue.NewTailCallReq(value)` or the result of `GetMetamethodTailCall` asks the VM to
call `value`. When `value` cannot be called and the C# function was called by `pcall` or `xpcall`, that `pcall` now
answers `false, "attempt to call a nil value"`, and the message handler of `xpcall` runs.

**Before,** the error passed this `pcall`: an outer one caught it, a coroutine died of it, and without either the host
got a `ScriptRuntimeException`.

**Affected:** hosts whose callbacks return tail calls to values that scripts supply.

## `os.time` reads a date table as local time

`os.time{year = 2020, month = 1, day = 1, hour = 12}` is noon of that day in the time zone of the device, as in Lua 5.2
and as `os.date("*t")` and `os.date("%H")` print it. So `os.time(os.date("*t", t))` is `t` again, in every zone and on
the days the clock changes: in the hour that repeats when daylight saving ends, the `isdst` field that `os.date` wrote
says which of the two is meant, and without it the later one (standard time) is. A time in the hour the clock skips
counts on from the hour before. Other than that, `isdst` is not read.

Two more things follow C's `time_t`: `os.time()` and `os.time(table)` are whole seconds, and a date before 1970 gives
a negative number.

**Before,** the fields were read as UTC. In New York, `os.time{year = 2020, month = 1, day = 1, hour = 12}` was
`1577880000` (now `1577898000`, as in Lua), `os.time(os.date("*t", t)) - t` was `-18000`, and a time made with
`os.time` printed five hours early. `os.time()` had a fraction (`1798089316.681422`), and a date before 1970 gave `nil`.

**Affected:** scripts that call `os.time` with a table on a device that is not on UTC: the number moves by the UTC
offset of that date. Numbers saved earlier from `os.time(table)` (a deadline, a daily reset) still mean the old, shifted
moment; compare them with care or build them again. `os.time()` without a table was the right moment before and still
is, without its fraction: a script that used the fraction for a unique name or a seed no longer gets one. A script that
tested `os.time(t) == nil` to refuse dates before 1970 must compare with 0.

## A number is not converted to a `char`

A script that passes a number where C# takes a `char` (a parameter, a field, a property) gets an error: "cannot
convert a number to a clr type System.Char", or "function call doesn't match any overload" for a method. Pass a
one-character string, such as `string.char(65)`. An overload that takes a number is chosen as before.

**Before,** the number was written as text and its first character was passed: `65` arrived as `'6'`, `-1` as `'-'`,
`0.5` as `'0'`. Nothing reported it.

**Affected:** scripts that pass a single digit `0` to `9` as a number for a `char` and relied on getting that digit's
character. Every other number was already wrong data.

## A carriage return alone is a line break in source code

The lexer takes `\n`, `\r`, `\r\n` and `\n\r` each as one line break, as Lua's does. For a source with carriage
returns alone (the line ending of classic Mac OS, or a string built by a tool): a `--` comment ends at the `\r`; a long
string `[[a\rb]]` is `a\nb`; a backslash before the `\r` in a quoted string is a `\n`; and error positions count the
line. Sources with `\n` or `\r\n` read as before.

**Before,** the `\r` was dropped: the code after a line comment was part of the comment, without an error, so
`local a = 1 -- note\rreturn a` returned nothing; `[[a\rb]]` was `ab`; `'\` followed by `\r` failed with "unfinished
string"; and every line after the first was reported as line 1.

**Affected:** sources with lone carriage returns. A long string that held a `\n\r` pair is unchanged (one `\n`); one
that held `\r\r\n` now has two line breaks where it had one.

## A function with an unpaired surrogate in a string cannot be dumped

`string.dump(f)` raises "unable to dump a string with an unpaired surrogate (U+D800)" and `Script.Dump` throws
`ArgumentException` with that message, when a string constant or a name of the function holds half of a surrogate
pair, as `"\u{D800}"` writes one. Whole pairs (`"\u{1F44B}"`) dump as before. The dump format is unchanged, and so
is loading.

**Before,** the dump was written with U+FFFD in the place of the half: `"a\u{D800}b"` came back as `"a\u{FFFD}b"`,
and a table constructor with the keys `"k\u{D800}"` and `"k\u{D801}"` had one key when run from the dump.

**Affected:** builds that ship bytecode of scripts with such literals: the dump step fails where it wrote changed
data. Build the string at run time (`string.char(0xD800)`) or ship that script as source.

## `pcall` of a C# function catches the memory limit of its result

**Before:** when the result of `pcall(string.gsub, ...)` did not fit in `Script.MemoryLimit`, "not enough memory" was raised
by `pcall` itself and went on to the next one.

**After:** that `pcall` returns false and the message.

Two more things changed with it, since the VM runs the C# function in the frame of `pcall`:

- A `pcall` or `xpcall` of a C# function is one instruction less. A host that gives a script an exact number of
  instructions (`InterruptHandler` with `n => n >= limit`) sees such a script get a little further.
- Several results of the function are written on the value stack above the arguments before they move down. A
  script at the very edge of the value stack can get "stack overflow" from such a `pcall` where the results fitted
  before.

The first argument and a single string result of the function count as work for the interrupt handler, as in a call
without `pcall` (they did not while the VM ran it; a loop over `pcall(string.upper, long)` kept the handler waiting
twelve times as long).

**Affected:** scripts under a memory limit; hosts with exact instruction budgets.

## A static field of a type whose static constructor throws

**Before:** reading or writing such a field threw `TargetInvocationException` in
`Reflection` mode, and in every mode for a write.

**After:** `TypeInitializationException` with the exception of the constructor
inside, in every binding mode, as C# throws it.

**Affected:** hosts that catch the exception around a script and look at its type.

## The limits hold while a chunk is compiled

**Before:** `Script.MemoryLimit` counted the instructions of a chunk after it was compiled, and never its syntax tree. Under a limit of
64 MB one `load` of 9 million characters took 2.4 GB for 7 seconds. `ScriptOptions.InterruptHandler` ran while the text was read, not
while its instructions were written, and got no higher count.

**After:** both are counted in steps of 1,024. The syntax tree counts until the load ends. Inside a call, each token and each
instruction of a `load` counts as an executed instruction. A load that fails leaves neither instructions nor positions behind.

**Affected:** scripts that call `load` under an instruction limit or a memory limit that only just sufficed, and hosts that compare exact
instruction counts.

## Compiled code counts as the memory it holds

**Before:** `Script.MemoryLimit` and `Script.MeasureMemory` counted 116 bytes for each instruction, 70 to 99% of what the code held.

**After:** code holds about half of that memory, and its arrays are counted by their size: 36 bytes per instruction, 88 for each access with
a constant key (its inline cache included, which it gets when it runs), and the constants, names, locals and source positions. A chunk of
172 functions counts 490 KB where it counted 806 KB, besides its text.

**Affected:** nobody whose limit held before. `MeasureMemory` returns less, and a script fits more code under its limit.

## Dumps with a wrong instruction count, and streams that cannot seek

**Before:** a damaged dump whose number of instructions was too small, zero or negative loaded, and the call of the function or `Script.Dump`
raised `IndexOutOfRangeException`. `Script.LoadStream` raised `NotSupportedException` for a stream that cannot seek.

**After:** the dump is refused with "bad binary format (Invalid instruction count)". A stream that cannot seek is read to its end and loaded.

**Affected:** nobody who loads whole dumps from files or memory.

`BinDumpBinaryReader` seals the methods that it overrides, now also those for bytes, booleans, long integers and doubles: a class that derives
from it cannot override them.

## When the interrupt handler runs during pattern matching

**Before:** the steps of a match that were not reported yet went to the next match on the same thread, in any `Script`. So when
`ScriptOptions.InterruptHandler` ran depended on what other scripts had matched.

**After:** they stay with their `Script`, and the same script calls the handler at the same places every time.

**Affected:** hosts that compare where the handler was called. Instruction counts do not change.

## A few more or fewer instructions counted at a field access

**Before:** a field access such as `t.x` had two inline caches, one for its fused form and one for the plain instruction it falls back to.

**After:** it has one. An access that meets different kinds of objects finds its field in the cache at other moments, and each time
it does not, one more instruction counts. 18 of 5,000 random programs count differently, by 1 in 25,572 and 9 in 323,628 in two of them.

**Affected:** hosts that expect an exact number from `ScriptOptions.InterruptHandler`, or a forced yield (`AutoYieldCounter`) at an exact
instruction. An instruction limit moves by as little.

## A script cannot resume a coroutine of another `Script`

`coroutine.resume(co)` returns `false, "attempt to resume a coroutine owned by another script"` and a function from
`coroutine.wrap` raises that error, when the coroutine was made by another `Script` (a C# function handed it over; a
table of the other script already refuses such a value). The coroutine is left as it was. This is the rule for
functions of another script ("A Lua function is refused in every script but its own", above), applied to coroutines.

**Before,** the coroutine was resumed: its function ran on the stacks of its own script inside the call of the other
one, and its errors and yields crossed both.

**Affected:** hosts that pass coroutines between scripts for the scripts to resume. Resume them from C#
(`Coroutine.Resume`), which is unchanged, or keep each coroutine in the script that made it.

## The memory limit counts a string once

**Before:** under `Script.MemoryLimit` a string that a library or C# function returned counted as new, also one that the script held
already: with 2.4 of 4 MB held in one string, `rawget`, `tostring(s)`, `s:sub(1)` or `s .. ''` raised "not enough memory". Some new
strings did not count: those inside the tables of `json.parse`, the text of an error that `pcall` or `xpcall` caught, and the `short_src` of
`debug.getinfo`. A script could keep any number of them.

**After:** a string that the script can reach costs nothing, and every new one counts. When the text of a caught error does not fit, `pcall`
and `xpcall` return "not enough memory" as the message. The name of a chunk counts with its text.

**Affected:** scripts under a memory limit that handle long strings.

## Unity: a warning for types bound by reflection

**Before:** `UserData.RegisterType<T>()` without a generated descriptor said nothing.

**After:** in a development build with IL2CPP, and in play mode of a project that builds with IL2CPP, the first such type gives one
warning in the Console, with what to add: in an IL2CPP player generated bindings are about three times faster, up to five
([source-generator.md](source-generator.md)). Release builds and projects that build with Mono say nothing.

**Affected:** Unity projects that register types by reflection. The scripting define `MOONSHARP_NO_REFLECTION_WARNING` turns the
warning off.

## Unity is recognised by the names of assemblies

**Before:** a program that uses the DLL of the interpreter ran as in Unity (`PlatformAutoDetector.IsRunningOnUnity`,
`_MOONSHARP.is_unity`, the loader of `Resources`) when any loaded assembly had a type `UnityEngine.X`. To find out, the first `Script`
read the names of all types.

**After:** it does when an assembly named `UnityEngine` or `UnityEngine.X` is loaded. The first `new Script` of a NativeAOT program takes
less than half the time.

**Affected:** programs with such a type in an assembly of another name, a stub of Unity for example. Set
`Script.GlobalOptions.Platform` and `Script.DefaultOptions.ScriptLoader` there. The Unity package is compiled for Unity and does not look.

## The memory limit counts the text of a chunk once

**Before:** a `Script` kept the text of each chunk twice, as a string and as an array of lines, and `Script.MemoryLimit` counted both.

**After:** the lines are made when `SourceCode.Lines` or `GetCodeSnippet` is called for the first time, on any thread, and the limit counts
the text once. A script under a limit can load more text. A text of ASCII characters is held as bytes, one for each character instead of
two, and `SourceCode.Code` makes the string again: once for as long as somebody holds it, and once for each call that finds none. A
text with any other character, or of a load while a debugger is attached, stays the string that it was.

**Affected:** hosts that rely on the exact size at which a chunk is refused, and hosts that read `Code` in a loop: keep it in a variable.

## Generated descriptors have a class of their own

**Before:** the source generator derived descriptors from `DispatchingUserDataDescriptor`.

**After:** from `GeneratedUserDataDescriptor`, which derives from it. The interpreter does not look for overridden methods there, which
took most of the first use of a type.

**Affected:** nobody who does not write such classes. Code from an older generator compiles and works; it does not get the gain.

**If you took MoonSharp from `next` on 2026-12-25:** compile assemblies with generated bindings again. Those that the generator of
that day wrote override `CallMember`, `GetMember` and `SetMember`, which are gone. No release had them.

## A load that fails leaves no source behind

**Before:** `Script.LoadString`, `LoadStream`, `LoadFunction` and Lua's `load` registered the source before they compiled it, and
kept it when the chunk did not compile: `SourceCodeCount` went up, the default chunk names (`chunk_3`) skipped a number, and the text stayed in
memory, and in the count of `Script.MemoryLimit`, for as long as the `Script` lived. Under a limit of 64 MB about 1,100 failed loads of
30 KB each used it up; every allocation failed from then on.

**After:** the source of a load that fails is removed again, with what it counted. The next chunk takes its number, so
`SourceCodeCount` and the default chunk names count the chunks that compiled. `GetSourceCode` no longer returns the text of a chunk that
failed. The message and the stack trace of the `SyntaxErrorException` are unchanged.

**Affected:** hosts that read the text of a failed chunk from `Script.GetSourceCode` after the error, or that rely on the number in a
default chunk name. Keep the text you passed in.

## The memory limit counts source lines when they are read

**Before:** under `Script.MemoryLimit` a chunk counted its text twice, once for `SourceCode.Lines`. Since `Lines` is made on its first
read, that was memory nobody held; when it was read, the lines of a text with short lines took several times more than was counted (24
bytes for each string and 8 in the array).

**After:** a chunk counts its text once. The first read of `SourceCode.Lines` counts the array and every line before it makes them, and
throws a `ScriptRuntimeException` "not enough memory" when they do not fit. `GetCodeSnippet` reads `Lines`. Without a limit nothing changes.

**Affected:** hosts and debuggers that read `SourceCode.Lines` or `GetCodeSnippet` of a script under a memory limit: the read can throw,
and the lines are part of `MeasureMemory` afterwards. A chunk between half the limit and the limit loads now.

## The memory limit counts functions and userdata from C#

**Before:** under `Script.MemoryLimit` a function or a userdata that a C# function returned counted only where the script stored it,
24 bytes in a table. A table of iterators from `string.gmatch`, of `json.null()` or of the userdata of a host's callback held several
times the limit before the next measurement (437 MB under 64 MB).

**After:** each such result counts what a measurement counts for it: 136 bytes for a function, 160 for an iterator of `gmatch`, 56 for a
userdata. Whether the object is new is not known, so a function that returns the same userdata every time uses up room until the next
measurement, as a string does. `pairs` and `ipairs` are not counted this way: their iterator is one function for every loop.

**Affected:** scripts under a memory limit that call C# functions returning userdata or functions: a measurement can come earlier. The
C# object behind a userdata is still not counted.

## Long string keys count as work in more places

`rawget`, `rawset`, `next`, a generic `for` over `next` or `pairs`, and a table constructor with a computed key report the length of a
string key of 1,024 characters or more to the interrupt handler, a step for 16 characters, as `t[k]` does. The instruction count that the
handler gets is unchanged.

**Before,** these did the hashing without reporting it: 200 of them with a key of a megabyte took 0.2 s between two calls of the handler.

**Affected:** interrupt handlers of scripts with very long keys are called more often. Nothing else.
## A script can run Lua 5.5

`new Script(CoreModules, LuaVersion.Lua55)`, or `Script.DefaultOptions.LanguageVersion = LuaVersion.Lua55` for the
scripts made after it, gives a script the language of Lua 5.5: numbers are 64-bit integers or floats, with the
operators `//`, `&`, `|`, `~`, `<<` and `>>`. The research note
[2026-12-24-lua-5.5.md](research/2026-12-24-lua-5.5.md) lists what is there. A script keeps the version it was made
with: setting another one on its `Options` throws `InvalidOperationException`.

Before: every script ran Lua 5.2. When this came, Lua 5.5 was a choice; since then it is
[the default](#lua-55-is-the-default), and Lua 5.2 is the choice. For a Lua 5.2 script and its host nothing
changes, with these exceptions:

- `DynValue` has `IsInteger`, `Integer` and `NewInteger(long)`. `IsInteger` is false for every value that a Lua
  5.2 script makes. An integer has `Type == DataType.Number`, and `Number` gives it as a double. `Integer` of a
  float gives its value when that is an integer (`3.0`) and throws `InvalidOperationException` otherwise.
- `DynValue.ToPrintString(Script)` and `CastToString(Script)` give the text that a script of that version
  shows: `1.0` for a float in a Lua 5.5 script. Without the argument they give the text of the default version,
  because a value does not know which script made it.
- The VM's value and `DynValue` place their fields explicitly, so that an integer shares the eight bytes of the
  double. On a 32-bit runtime a value in a table or on the stack takes 24 bytes, where it took 16. A build from
  source with the scripting define `MOONSHARP_COMPACT_VALUES` keeps the 16 bytes: it has no explicit layout and
  keeps an integer in the bits of the double. Meant for Unity players that include ARMv7; the same build runs on
  64-bit targets, where a value takes 24 bytes either way. Not for 32-bit x86, whose x87 registers can change
  such bits. The NuGet package is built without it.
- `ScriptOptions.WarningHandler` receives the warnings of `warn` in a Lua 5.5 script; when it is null they go to
  `DebugPrint`, each as "Lua warning: " and the message. Warnings are off until the script calls `warn("@on")`.

Affected: hosts on 32-bit targets (memory) and hosts that turn the new mode on. In the new mode:

- the fork's `|x| expr` lambda is not available, and a float prints as Lua 5.5 prints it (`1.0`, not `1`);
- `file:read`, `io.read` and `io.lines` take a format without its `*` (`"n"`, `"l"`, `"L"`, `"a"`), which is an
  error in a Lua 5.2 script;
- with Luau's syntax on (`ScriptOptions.LuauFeatures`), `//`, `//=`, `%` and `%=` are those of Lua 5.5 (two
  integers give an integer, and a division of integers by zero is an error), and an interpolated string writes a
  float as Lua 5.5 does. `if` expressions, `continue`, type annotations and the generalized `for` are the same
  in both versions, but for one rule: `>>` is an operator of Lua 5.5, so the two `>` that close nested type
  arguments need a space between them (`Array<Array<number> >`). `<const>` and `<close>` after the type of a
  local are its attribute (`local f: File <close> = open()`), so no type can have `const` or `close` as its first
  argument. A binary numeral (`0b101`) is an integer, a loop over a table gives its positions as integers, and a
  fourth value from `__iter` is closed when the loop ends;
- `local x <const>` and `local x <close>` are there, with `local <const> a, b` of Lua 5.5 and `coroutine.close`.
  The control variable of a `for` loop is read-only: `for i = 1, 3 do i = 5 end` is a syntax error. A generic
  `for` closes its fourth value when the loop ends, so `for l in io.lines(name) do break end` closes the file. A
  file has `__close`. `__close` runs at the end of the block, at `break`, `goto` and `return`, and when an error
  unwinds the block; it cannot yield, and a coroutine cannot close itself. An exception that is no script error
  (an interrupt, an exception of the host that is not a `ScriptRuntimeException`) is the host stopping the
  script, and no Lua code runs after it: a `__close` that is a Lua function is not called, and its variable counts
  as closed. A `__close` that is a C# function (a file, a lock of the host) is called once, the last declared
  first, with the exception's message; what it throws is dropped, and a call into the script from it fails with
  `ScriptInterruptedException`. The host gets its exception unchanged. For a script error the handlers run as in
  Lua, and their work counts against the limits. `error()` and `error(nil)` raise the text `<no error object>`, as Lua 5.5 does;
- `global` declarations are there: `global x, y`, `global <const> *`, `global x = 1` (an error when `x` is
  already defined) and `global function f`. Where a declaration is in scope, a name that is neither local nor
  declared is a syntax error ("variable 'x' not declared"). `global` stays an ordinary name where no declaration
  starts with it. `function f(...t)` gives the extra arguments as a table with their count in `t.n`;
- a numeric `for` whose limit, start or step is not a number (`0/0`) does not run; a `goto` cannot jump into the
  scope of a `global` declaration;
- a label cannot repeat a label of a block around it; `a <= b` no longer falls back to `not (b < a)` when there
  is no `__le`; `==` calls the `__eq` of either operand, where Lua 5.2 wants both to share it; no parameter can
  follow `...`, which the fork's Lua 5.2 allows;
- the library is that of Lua 5.5: `bit32`, `unpack`, `loadstring`, `table.maxn`, `math.pow`, `math.atan2`,
  `math.cosh`, `math.sinh`, `math.tanh` and `math.log10` are gone; `utf8`, `string.pack`, `string.unpack`,
  `string.packsize`, `table.move`, `table.create`, `math.type`, `math.tointeger`, `math.ult`, `warn` and
  `coroutine.isyieldable` are there; lengths, counts, positions, `os.time` and the fields of `os.date("*t")` are
  integers; a position or a count has to be an integer or a float with the value of one
  (`("x"):rep(1.5)` and `string.format("%d", 3.5)` are errors, whether the number came from the script or from
  the host); `table.insert`, `table.remove`, `table.concat`, `table.unpack` and `ipairs`
  use `__index` and `__newindex`; `os.difftime` needs both times; `collectgarbage` has the options of Lua 5.5;
  `io.lines` returns the file as a fourth value;
- `string.upper`, `string.lower` and the classes of patterns (`%a`, `%l`, `%u`, `%s`, `%p`, `%c`, `%w`, `%g`)
  know the letters of ASCII only, as Lua does in the "C" locale; a Lua 5.2 script still gets those of Latin-1.
  `string.format` refuses flags that a conversion does not take (`%#d`, `%+x`, `% s`, `%05c`). `table.sort`
  uses `__index` and `__newindex` like the other table functions, and they all want an integer from `__len`
  ("object length is not an integer");
- `string.pack` writes one byte into each char, with the sizes of a 64-bit C compiler and little-endian as the
  native order on every platform; `"!"` without a number aligns to 16. `utf8` works on text, because a string here is UTF-16: a code point is one char or a
  surrogate pair, `utf8.char(233)` is `"é"`, and positions count chars. UTF-8 bytes that a script holds itself are not
  decoded; the host hands over text ([lua-differences.md](lua-differences.md#lua-55-mode)).

## The delegate on an event holds the script's handlers

**Before:** the handlers that scripts add to an object's event (`obj.Event.add(f)`) were in a `ConditionalWeakTable`, which kept them as
long as the object. On Mono and IL2CPP that table grew with every object that ever had a handler, and every collection read all of it.

**After:** the delegate that MoonSharp adds to the event holds them, as with a handler written in C#. The table that finds them again for
`add` and `remove` follows the number of objects with handlers. For an object that keeps its delegates nothing changes.

**Affected:** an event whose own `add` keeps only a weak reference to the delegate: the script's handlers now end with the next collection, as
a C# lambda there does. And an object whose C# code clears the event (`Died = null`): the script's old handlers are gone, as before, but an
`add` after a collection now works again. Before, it never did until the script had removed every old handler.

## `Script.Call` with up to four arguments is generic

`Script.Call(function, a)` to `Script.Call(function, a, b, c, d)` have overloads with type parameters, and a host that is compiled again uses
them. They pass the same values to the function, without the array, the boxes and the `DynValue` that `params object[]` needs. A `string[]`, or
an array of any other class, that is the only argument is the list of the arguments, as C# made it before.

**Before,** all of these calls went to `Call(DynValue, params object[])` or `Call(object, params object[])`. Both are still there, and code
that is not compiled again calls them.

**Affected:** a generic method of the host that passes a value of its own type parameter `T`, alone, where `T` is an array of a class: the
array was one argument and is the list now. Pass `(object)value`. IL2CPP compiles one method for each combination of argument types that the
host uses.

## Several results through `ScriptExecutionContext.Return`

A callback can `return context.Return(x, y, z);`, with two to five values, and a script reads them with `local x, y, z = f()`. Nothing is
allocated for them. Code from the source generator does this for methods with `ref` and `out` parameters, so a generator of this version needs a
library of this version: with an older one the build stops with error MSUD004.

**Before,** these methods returned a tuple, 216 bytes for three numbers. Bindings that an older generator wrote still do.

**Affected:** no script. The values are those of `DynValue.FromObject`, as before.

`Return` is the last thing a callback does (`return context.Return(...);`). A callback that does it differently gets no error and no surprise in the
script: one that calls `Return` and then returns another value gives that other value, one that calls `Return` twice gives the values of the
second, and a result made with `Return` is still there after the callback called Lua (`Script.Call`, `Closure.Call`) before it returned. The one
thing that does not work is to call another callback's delegate (`CallbackFunction.ClrCallback`) and to put what it returns into a table or a
tuple: that value can be the placeholder. `CallbackFunction.Invoke` gives the real value.

## Tables with four or eight fields take less room

A table constructor makes room for the fields it names. **Before,** it made room for one more, so `{ a = 1, b = 2, c = 3, d = 4 }` took the
memory of eight fields.

**Affected:** `Script.MeasureMemory` and the memory limit count less for these tables, and more once for one that then gets a fifth field.

## The NuGet package brings the source generator

A .NET project that references the package gets generated bindings for its types with `[MoonSharpUserData]`, as Unity projects do. They are
used once the project calls `MoonSharp.Generated.GeneratedUserData.RegisterAll()`
([source-generator.md](source-generator.md#in-the-nuget-package)).

**Before,** the package had the library alone, and the generator needed the source.

**Affected:** a project with such types compiles more code, and gets warning MSUD001 for a member that only reflection can call. With warnings
as errors that stops the build. `ExcludeAssets="analyzers"` on the `PackageReference` leaves the generator out.

## Scripts run as register code

**Before:** scripts ran as stack code. **After:** each function is compiled to register code and runs that. Results, errors and their positions are those of the stack code. The old engine is gone since
([what its users have to do](#the-stack-engine-is-gone)).

**Affected:** every host. What it can notice:

- Fewer instructions run, about half in a loop, so `InterruptHandler`, `Coroutine.AutoYieldCounter` and an instruction limit see fewer.
- A call that returns nothing gives nil where one value is asked for in the middle of a list, as in Lua: `f(none(), 1)` calls `f` with
  nil and 1. In stack code a C# function gets a value of type `Void` there.
- The code of a chunk holds less memory, which the memory limit counts: `a = a + b` 176 bytes, not 700.
- `Script.Dump` and `string.dump` write register code, and every load checks it by rules of its own: code that breaks one is the load error
  `bad binary format (register code: ...)` ([what a dump holds](#a-load-makes-register-code-alone-and-a-dump-holds-nothing-else)).
- An error names its operand more often, as Lua 5.2.4 and 5.5.1 do. Register code knows the register that the operand is in; stack code
  looks back over its instructions and gives up at a comparison or a jump in the other operand. `local t, x; t[1] = (x == nil)`:
  "attempt to index local 't' (a nil value)" where stack code says "attempt to index a nil value". No message names another variable
  than before.
- An error in the `Continuation` of a `TailCallData` names the statement that called the C# function. Stack code names the last line of the
  function that ran before the continuation.
- A debugger that attaches while a script runs stops at the beginning of the next statement, not in the rest of the one that runs. Before
  that the functions on the call stack show their locals as they are. Two breakpoints are passed by, once, when the debugger attaches
  inside a function `f` that is running:
  - one on the line that called `f`: after `f` returns, the rest of `local r = f(1)`, `f(1) + 1` or `g(f(1), 2)` does not stop. The next line does.
  - one on the `end` of an `if` block whose last statement is that call.

  Attach before the script starts, or set the breakpoint on the line after. From the next time on, both lines stop.
- The value stack can hold 1,000,000 values, as in Lua, not 131,072: all results of a call are on it. A recursion without end goes up to
  three times deeper before "stack overflow", or meets a memory limit first. One that passes on all its arguments and one more,
  `return f(n + 1, n, ...)`, takes long to get there; an instruction limit stops it.
- Operators of rising priority inside each other, more than about 38 times `x or x and x == x .. x + x * -x ^ (`, are the syntax error "chunk
  has too many syntax levels". Stack code took five times as many, Lua takes 22.
- The first chunk that runs costs .NET about 0.1 s once in a process, to compile the loop. Code that is compiled ahead, IL2CPP and
  NativeAOT, does not have this. A time limit of some milliseconds on the first script sees it.

## `setmetatable` runs without a call frame

`setmetatable(t, mt)` with two tables is now one of the library functions that run without a call frame, as `math.floor` does. A
`nil` metatable, a read-only table and one whose metatable has `__metatable` take the ordinary path, with the same errors.

**Affected:** nothing a script can see. A constructor `setmetatable({ x = x, y = y }, Class)` takes a fifth less work.

## C# and the integers of Lua 5.5

**Before,** the border between a Lua 5.5 script and C# knew doubles only: `Globals["hp"] = 100` printed `100.0`, a `long` lost digits both ways
and `math.maxinteger` could not reach a `long` at all. **Now** both sides keep integers. For a Lua 5.2 script nothing changes.

**You meet this first:** `(double)value.ToObject()` and `(double)script.Globals["hp"]` throw `InvalidCastException` when the value is an integer, because the object
is a `long`. Write `value.Number` or `value.ToObject<double>()`. An `Equals(object)` or `CompareTo(object)` that scripts reach with `==` and `<`
gets a `long` in the same way. The same holds for a value that C# makes with `DynValue.NewNumber(5)` and reads itself, whatever the
version.

In a Lua 5.5 script:

| C# | The script gets |
|---|---|
| `sbyte` to `long`, a `ulong` up to `long.MaxValue`, an enum that is not registered | an integer |
| `float`, `double`, `decimal`, a larger `ulong` | a float |

| The script gives | C# gets |
|---|---|
| an integer, for an integral type or an enum | that number; a script error when the type does not hold it: `integer 300 is out of range for Byte` |
| an integer, for `object`, or `value.ToObject()` | a `long` |
| an integer, for `string` or `decimal` | all its digits |
| a float with the value of an integer (`3.0`), for an integral type | that number |
| a float with a fraction, for an integral type | a script error that names the parameter: `bad argument #1 'damage' to 'Hit' (number 2.5 has no integer representation: use // or math.floor)` |
| any number, for `double` or `float` | the nearest one |

- **Overloads.** An integer takes the smallest integral type that holds it, and `double`, `decimal`, `float` and `object`, in this order, only
  where there is none. `F(int)` beside `F(double)` with 9007199254740993 takes `double` and rounds it, as C# does with a `long`; no
  integer reaches an `object` or `decimal` overload that has a `double` beside it. A float takes `double`. When no numeric overload fits (`F(byte)` beside `F(string)` for 300), the
  script gets the error about the number, not the overload for its text.
- **`ulong`** above `long.MaxValue` has no exact number in Lua: it is rounded to a float, as before.
- **`ExactInt64Interop`** is always false, and `CoreModules.Int64` registers nothing: the language has these integers itself. `json.parse(text,
  false, "int64")` is the same as without the mode.
- **JSON** has integers with all their digits. The float `1.0` is written as `1`, as the hosting layer writes it, and parsing that text gives an integer.
- **`CallbackArguments.AsInt` and `AsLong`** are exact, and an error for a fraction; for a Lua 5.2 script they cut it off.
- **`DynValue.NewNumber(5)`** makes an integer: C# takes the new overload for an `int`, a `long` and what is smaller, and `return
  DynValue.NewNumber(count);` prints `5`. `NewNumber(5.0)` makes a float and prints `5.0`. A Lua 5.2 script turns the integer into the
  number it always had where it gets it, so one callback serves both versions.
- **A table without a script** (`new Table(null)`, a prime table, JSON parsed without a script) keeps integers. When a Lua 5.2 script gets such a table,
  its integers become floats, with those of the tables in it. From then on it is a table of Lua 5.2: what C# puts
  into it becomes a float at once, and so does what a Lua 5.5 script writes. C# and the Lua 5.5 script read floats back, so an
  integer beyond 2^53 is rounded.
- **`value.ToObject<int>()` and `value.ToObject<string>()`** on a value that C# holds know no script and follow
  `Script.DefaultOptions.LanguageVersion`: 2.5 is an error for `int` and `1.0` is the text `1.0` when that is Lua 5.5; 2.5 is rounded to 2 and `1.0` is
  `1` when it is Lua 5.2. **A host whose scripts run Lua 5.2 therefore sets the default options once, not only the argument of the constructor.**
- **`Table.Serialize` and `SerializeValue`** write a float with the value of an integer as `1.0`, where they wrote `1`. Lua 5.2 reads the same number.

**New for callbacks:** `context.Return(long)`, and `args.TryGetInteger(i, out n)`, which reads an integer without a `DynValue`.

**Dynamic expressions** (`dynamic.eval`, `Script.CreateDynamicExpression`, the watches and conditions of the debuggers) compute
as a script of that version does. In a Lua 5.5 script `//` and the bitwise operators failed there, `math.maxinteger + 1` was a
float and `7 % 0` gave `nan`. `DynValue.ToPrintString(script)` writes each value of a tuple that way too, and
`ToDebugPrintString(script)` is new.

**A `__close` handler** is called from the line that ends the scope: `error("late", 2)` in it names that line, as in Lua.

**Affected:** hosts that turn Lua 5.5 on. Bindings that an older source generator wrote still pass doubles: compile them again. Hosts of Lua 5.2 scripts: `JsonTableConverter.ObjectToJson` writes a
`long` above 2^53 with all its digits, where it rounded, and a table with two keys that a custom converter makes the same is a
`ScriptRuntimeException` for `Dictionary<object, object>` too, where it was an `ArgumentException`.


## IL2CPP before Unity 6: errors in place of wrong values and exceptions of the runtime

All are about a player, and all but the second about types without generated bindings.

**A Lua function as a delegate over value types** (`Action<int>`), Unity 2021.3. **Before:** the script could pass the function, and the
player threw an `ExecutionEngineException` when the game called the delegate. **After:** passing it is a script error that names the fix,
as on NativeAOT: list the delegate type in `[assembly: MoonSharpUserDataTypes]`, or register a factory with `UserData.RegisterDelegateType`.

**The stack trace of a C# exception that left a script**, IL2CPP players of Unity 2021.3 and 2022.3. **Before:** it began at `Script.Call`; the C# method
that threw was missing, except when the script had called it by reflection. **After:** it is there, followed by "End of stack trace from previous location"
and the callers. **Affected:** hosts that log C# errors, for the better, and hosts that compare such a trace as a text.

**A nullable enum parameter with a default** (`Fruit? f = Fruit.Plum`), Unity 2021.3 and 2022.3. **Before:** a call that left it out passed
a random number: libil2cpp reads memory it did not write. **After:** the call is a script error that names the parameter.

**A generic extension method whose constraints the type does not meet** (`where T : struct` on a `List<string>`), every version. **Before:**
the script saw the method, and the call ended with an `ExecutionEngineException`, `MethodAccessException` or `MissingMethodException`, which
`pcall` does not catch. **After:** the method does not exist for that type, as on every other platform.

## A generic `for` keeps three values on the stack; dump format 0x15E

**Before:** `for k, v in pairs(t) do` made 248 bytes of garbage each time it started, on 64-bit .NET (288 with `ipairs`, 280 with
`next, t`): a tuple of the three values after `in`, and an array in which the loop kept them. Dumps were format 0x156 (0x155 without
source locations, 0x158 and 0x157 with Luau's opcodes).

**After:** the loop keeps its iterator, its state and its control variable in three places on the value stack, as Lua keeps them in
three registers, and makes no garbage: not when it ends, and not when `break`, `goto`, `return`, an error or a yield leaves it. `pairs`
and `ipairs` of a table without a metatable give their three results on the stack. What a loop does has not changed: the expressions
after `in`, `__pairs`, `__ipairs`, `__iterator`, `__call`, Luau's `for k, v in t` and `__iter`, and the errors are as before.

**Affected:**

- **Dumps.** The format changed, and dumps of earlier versions do not load (see "Dumps have one format, and a dump of another
  version is refused"). Bytecode comes from the
  version of the library that loads it ([game-start.md](game-start.md)).
- **Instruction counts.** A loop that is not run as one fused instruction (three or more variables, an iterator other than `next` or
  that of `ipairs`, a debugger) counts two instructions more in each iteration, and a loop with three expressions after `in` one fewer
  at its start.
  `AutoYieldCounter` and instruction limits see that.
- **Debuggers.** The value stack shows the three values of a running loop where it showed one tuple.

## A chunk goes with its last function

**Before:** a `Script` kept every chunk that it loaded, code and text, until the `Script` itself was gone. A host that reloaded a module and ran a
line kept 8 KB more each time.

**After:** the functions of a chunk hold it, and so do the calls and coroutines that run them. When none is left, the collector frees the code, the
positions and the text. An idle `Script` keeps the code of the chunk that ran last, until it runs or loads another one; `Script.MeasureMemory` lets it
go. The `Script` keeps the name of each chunk, about 85 bytes with it, so that an error raised earlier still says where. While a debugger is attached the
`Script` holds every chunk that there is, because the breakpoints are in its text.

What a host can see:

- **`Script.GetSourceCode`** of a chunk that is gone gives an object with its name and an empty `Code`. Its `Lines` are the line with the name and an
  empty one, and `GetCodeSnippet` gives "". `SourceCodeCount` and the numbers stay as they were.
- **`Script.MemoryLimit` and `MeasureMemory`** count a chunk while something that the script can reach holds one of its functions. A script that calls
  `load` in a loop and keeps nothing does not reach the limit with the code any more, only with the names, after far more loads. A chunk that only a C#
  variable holds does not count, as with a table there.
- **`IDebugger.SetSourceCode`** is not called for a chunk that was gone before the debugger attached. **`SetByteCode`** gets the code of one
  chunk: of the one that was loaded, and of each chunk there is when the debugger attaches. It got the code of all chunks.
- **Breakpoints** of a chunk that is gone are gone when a debugger attaches again.
- **Addresses** count from 0 in each chunk, so they repeat: `Closure.EntryPointByteCodeLocation`, `InterpreterException.InstructionPtr`, the text
  `(Function 0000002A)`. The address that `IDebugger.GetAction` gets belongs to the chunk of its `sourceref`; for the few instructions without
  one a debugger cannot tell.
- **An interrupt** while a function gives 64 or more results to a caller in another chunk has the position of the call, not of the `return`.
- **Instruction counts** of a load no longer depend on the loads before it, so two loads of one text count the same, and the interrupt handler is
  called at other counts than before.
- **An assignment that reaches a C# `__newindex`** counts one instruction more: 713 instead of 613 for a loop of 100. A coroutine with
  `AutoYieldCounter` 1 yields once more there.
- **The position of an error that a C# function throws after a real tail call** (beyond `TailCallOptimizationThreshold`) is that of the tail
  call, `INNER:(2,2-14)`, as stack code always said. Register code named the line of the caller, `OUTER:(2,2-20)`.
- **The interrupt handler can load a chunk** while it runs inside another load. That raised "cannot load a chunk while the interrupt handler runs
  inside another load".

**Affected:** hosts that show source text from `GetSourceCode` some time after an error: hold the function, or keep the text that you passed in. And
hosts whose limit was there to stop scripts that load forever: use an instruction limit as well.

## A coroutine that an error ended keeps its stack

**Before:** `debug.traceback(co)`, `debug.getinfo(co, level)` and `Coroutine.GetStackTrace` of a coroutine that died of an error found nothing, so this usual
line gave no place but that of the error:

```lua
local co = coroutine.create(function() error("lost") end)
local ok, err = coroutine.resume(co)
local text = ok or debug.traceback(co, err)   -- the error and its calls, for the log
```

**After:** they give the calls as they were when the error was raised, as in Lua 5.2. The same for a coroutine that the interrupt handler or
an exception of a C# function ended. The locals are gone, and a coroutine that returned has no stack, as before.

**Affected:** a script that keeps coroutines that failed: each holds the functions that it was in and their chunks, and the memory limit counts them. Drop
the coroutine, call `coroutine.close(co)` (Lua 5.5), which leaves no stack as in Lua, or keep it no longer.

## The memory limit counts all strings from C# and what a chunk keeps

**Before:** under `Script.MemoryLimit` these were in memory without being counted, or were counted only at the next measurement:

- the string that a property or an indexer of a C# object gives, and the strings that a C# function stores in a table: 3,000 of 200 KB
  (600 MB) fitted under a limit of 8 MB;
- the text of an iterator of `string.gmatch` that was done, one for each depth of the stack (360 MB under 16 MB);
- the names in a text that did not compile: they stayed as long as the `Script` (300 MB under 16 MB);
- the string constants and names of a compiled chunk, up to as much again as its text.

**After:** a string, a function or a userdata from a property counts when the script reads it. What C# code stores with `Table.Set`,
`Table.Append` or an indexer of `Table` counts when it is stored, while a script runs; string keys only from 64 characters on. These
calls can throw a `ScriptRuntimeException` "not enough memory" inside a C# function, as a new or growing table could before. Between two
calls the host can store what it wants; the next measurement counts it. A failed load leaves no names. A chunk counts its constants, its
names and 500 bytes for itself, while something holds it; a name that several chunks use counts once.

**Affected:** scripts under a memory limit close to what they need: they can reach it earlier. The arrays and lists behind a userdata are
still not counted. Without a limit nothing changes.

## Failed loads, empty matches and long JSON strings count as work

**Before:** a `load` that failed counted only what the parser had read: 3,000 texts of 300 open parentheses ran for 1.1 s between two calls
of the interrupt handler. `string.gsub` with an empty pattern, and `json.serialize` of one long string, went over any length without a
call.

**After:** a load that fails counts 1,000 instructions, and 50 for each level of nesting that it leaves. An error that leaves a call from
C# back into Lua counts as work once more for each such call. Each match of `gsub` is a step, and a long JSON string reports its work,
and asks the memory limit, every 16,384 characters. `table.unpack` reports its work every 16,384 values instead of all at the start.

**Affected:** instruction limits of scripts that load wrong texts in a loop, which are reached earlier, and interrupt handlers, which
are called more often. The JSON text is the same.

## The hosts run on .NET 10

**Before:** the worker and the command line `moonsharp-host`, the CLI `moonsharp` and the CoreCLR component for Java
(`MoonSharp.Hosting.Native.dll`) needed the .NET 8 runtime, and their builds were in `bin/Release/net8.0`.

**After:** they need the .NET 10 runtime, and the builds are in `bin/Release/net10.0`. .NET 8 gets no security fixes since
2026-11-10. With only .NET 8 installed they do not start: "You must install or update .NET to run this application."

**Affected:** who runs one of these programs or loads the CoreCLR component. Install the .NET 10 runtime (`dotnet-runtime-10.0`;
the SDK is not needed) and change paths that contain `net8.0`. A machine with both runtimes is fine. Not affected: the NativeAOT
library, which needs no .NET on the machine, and the interpreter itself, which stays `netstandard2.0` and `net45` and is still
tested on .NET 8.

## Numbers with an exponent have a small e

`tostring(1e21)` and `1e21 .. ""` gave `1E+21`, .NET's way. Lua writes `1e+21`, as `string.format` and `json.serialize` did here already.
Now every text of a number has the small e: `tostring`, `..`, `print`, `table.concat`, a number for a `string` parameter of C#,
`DynValue.ToString`, `ToPrintString` and `CastToString`, the JSON of the hosting contract. The digits are as before.

**Affected:** numbers of 1e17 and more, or below 0.0001, that a script or a host turns into text and compares with stored text.
`tonumber` and `double.Parse` read both.



**A nullable enum parameter with a default** (`Fruit? f = Fruit.Plum`), Unity 2021.3 and 2022.3. **Before:** a call that left it out passed
a random number: libil2cpp reads memory it did not write. **After:** the call is a script error that names the parameter.

**A generic extension method whose constraints the type does not meet** (`where T : struct` on a `List<string>`), every version. **Before:**
the script saw the method, and the call ended with an `ExecutionEngineException`, `MethodAccessException` or `MissingMethodException`, which
`pcall` does not catch. **After:** the method does not exist for that type, as on every other platform.
## `assert`, `select` and `io.type` check their arguments as Lua 5.2 does

**Before:** `assert(false, {})` raised the text of the table ("table: 0000A1"), `select('#x')` failed, and `io.type()` returned nil.

**After:** the message of `assert` has to be a string or a number: "bad argument #2 to 'assert' (string expected, got table)". `select` counts
its arguments when the first one starts with `#`. `io.type()` without an argument is an error. In Lua 5.5 mode `assert` raises any value as
it is, so `pcall(assert, false, t)` gives `t`.

**Affected:** scripts that pass a table or a boolean as the message of `assert`: the assertion still fails, with another text.

## A script waits for a C# method that returns a task

[await.md](await.md) has the whole of it. What a host or a script that exists can notice:

**`DoStringAsync`, `DoStreamAsync`, `DoFileAsync`, `CallAsync` and `ResumeAsync`.** **Before:** they ran the whole call on a thread
of the pool, and the Unity package did not have them. **After:** they start the script on the thread that calls them, run it to
its first wait before they return, and are in every build. A script that never waits is finished when they return. Each has an
overload with a `CancellationToken`. A host that wants the pool writes `Task.Run(() => script.DoString(code))`.
`LoadStringAsync` and the other loading methods are unchanged.

**A registered method, a delegate or a generated binding whose return type can be awaited** (`Task`, `Task<T>`, `ValueTask`,
anything with `GetAwaiter`). **Before:** the script got the task as a userdata when its type was registered, and the error
"cannot convert clr type System.Threading.Tasks.Task: a script cannot wait for an async function, return the result instead
of the task" otherwise. **After:** the script waits and gets the result; a task that is done gives it at once. In a plain
`script.Call` or `DoString` a task that is not done is the error "attempt to wait for a task in a call that cannot wait
(use CallAsync or a coroutine)". A task as a value, in a property or a table, still gives the first error, which now ends with
"a script waits for a task that a method returns, not for one that is a value". Hardwire code must be generated again.
A method whose return type has "Task" or "Awaitable" in its name, has no `GetAwaiter` that reflection finds and is not
registered gave "cannot convert clr type ...: it is not registered". It now says that code stripping removed the awaiter,
and what to do.

**In a function that `CallAsync` or `DoStringAsync` runs,** `coroutine.running()` names a coroutine and not the main one.
`coroutine.yield` there is an error as before, "attempt to yield from outside a coroutine", with what to do after it:
"(a function that CallAsync runs has nobody to yield to: use coroutine.wrap, or ResumeAsync)".

**`CoroutineState.ForceSuspended`** was the state of a coroutine stopped by `AutoYieldCounter` only. A coroutine that waits has
it too, and `Coroutine.Awaited` tells them apart. `Resume()` before the work is done runs nothing and returns the same
request, so a loop that resumes until the state changes still ends, but it spins meanwhile.

**Affected:** hosts that relied on the pool thread of the `...Async` methods, for example to keep a long script off the main
thread; hosts that gave scripts task objects on purpose (wrap the task in a type of your own); code that compares the error text.

In a Lua 5.5 script, a variable to be closed stays open while the script waits and is closed when its scope ends, as
across a yield. A cancel and `Coroutine.Abandon` run no Lua code: of the variables that wait, those whose `__close` is a
C# function are closed, with the text of an `OperationCanceledException`, and the others count as closed. A `__close`
cannot wait ([await.md](await.md#variables-to-be-closed-lua-55)).

## A continuation or an error handler of a tail call cannot yield

**Before:** when the `Continuation` or the `ErrorHandler` of a callback's `TailCallData` returned a `YieldRequest`, the script
got the request as a value ("Unexpected LuaType YieldRequest" when it used it), or the call ended without running the code
after a `pcall`. Only as the last call of a chunk did it yield.

**After:** it is the error "attempt to yield across a CLR-call boundary" ("attempt to wait for a task across a CLR-call
boundary" for `context.Await`), which `pcall` catches, in every position.

**Affected:** hosts whose own callbacks return such a request from a continuation, also those for which it worked:
`return callback(f)` as the last call of a chunk, with a continuation that returns `DynValue.NewYieldReq`, suspended the
coroutine and went on with the resume value, and is an error now. One rule for every position. Nothing in the standard
library returns a request from a continuation.

## Numbers as `decimal` on .NET 11

.NET 11 changed its conversion from `double` to `decimal`: it is exact, so `(decimal)0.1` is 0.1000000000000000055511151231. MoonSharp keeps
the 15 digits of the other runtimes: 0.1 in a script is 0.1 in a `decimal` parameter, field or property on every one of them.

**Affected:** nobody who used MoonSharp on .NET 10 or older, on Mono or on IL2CPP. C# code of your own that casts a `double` from a script
to `decimal` gets .NET 11's digits there.

## Events with numbers, enums and structs

**Before:** an event such as `event Action<int> ScoreChanged` was not registered: `obj.ScoreChanged` was an unknown member, and nothing said
why. The same for an event whose handler returns a value or has a `ref` parameter.

**After:** `obj.ScoreChanged.add(f)` and `remove(f)` work, for handlers with up to four parameters, with a result too: the last handler's goes
to the C# code that raises the event. Each Lua function is on the event as a delegate of its own, as with `+=` in C#. Raising it makes no
garbage, but for a struct or enum that becomes userdata. The rules are those of other events: a function added twice runs twice, `remove`
takes one and does nothing for a function that is not there, and an error in a handler reaches the C# code that raised the event.

Where a Lua function cannot be such a handler, `add` is a script error that names the event and the reason: more than four parameters, a `ref`
or `out` parameter, or, on IL2CPP and NativeAOT, a type without generated bindings whose delegate has no compiled code. For the last,
list the delegate type in `[assembly: MoonSharpUserDataTypes(typeof(...))]` and call `GeneratedUserData.RegisterAll()`.

With generated bindings, `add` and `remove` of every accessible event are compiled code, and warning MSUD001 is gone for them.

**Affected:** a script that asks whether such an event exists (`obj.ScoreChanged` was an error), and code that calls
`EventMemberDescriptor.CheckEventIsCompatible` to find such events: it accepts them now. Generated bindings need this version of the
interpreter; those made by an older generator still work.

## Script handlers are on the event like C# handlers

**Before:** MoonSharp put one delegate on an event for all the script handlers of an object, and kept a list of them.

**After:** each Lua function is on the event as a delegate of its own, as with `+=` in C#. Raising an `Action<string>` takes 62 ns and makes no
garbage; it was 106 ns and 104 bytes. An `EventHandler` takes 109 ns instead of 168, and 112 bytes instead of 224, for the two objects that
Lua gets. What a script or a host can notice:

- A function that was added twice with another one between: `remove` takes the last of the two, as in C#. It took the first.
- C# and Lua handlers run in the order in which they were added. All Lua handlers ran where the first of them was.
- An event with its own `add` and `remove` gets a call for each Lua function, also a `remove` for one that was never added. It got one `add`
  for the first handler and one `remove` for the last.
- When such a `remove` throws, the function is still on the event, and adding it again makes two.

An event whose handler has 5 to 16 parameters works as before, but for the first point, and so does one on a platform that cannot make the delegate.

**Affected:** scripts that rely on that order, and events with accessors that count their calls.

## `json.serialize` asks the interrupt handler between values

**Before:** a table counted as work once, before its values were written, and only by its numbered part. 200,000 fractions took 0.15 s, and as
many short texts 0.08 s, without a call of the interrupt handler (x64, .NET 10). A key that is not in the numbered part, and a text of less
than 16,384 characters, did not count at all.

**After:** each value counts as a step, a number as four, and each text by its length. The handler runs at least every 4 ms or so for the
same tables. The end, where the finished text is copied once, is still one step: about 10 ms for 20 MB.

**Affected:** interrupt handlers, which are called more often during `json.serialize`. The JSON text and the instruction count are the same.

## `BinaryChunks.Refused` holds for the host too

**Before:** with `script.Options.BinaryChunks = BinaryChunks.Refused`, a script could load no dump, but the host's own `DoFile`,
`LoadFile`, `RequireModule`, `LoadStream`, `DoStream` and `CheckStream` still took one. A game that downloads scripts and
starts them with `DoFile` ran bytecode, which nothing checks, in spite of the setting.

**After:** they raise a `SyntaxErrorException`, "attempt to load a binary chunk (ScriptOptions.BinaryChunks is Refused)". Source
loads as before, and so does everything with `Allowed`, the default, and with `FromScriptLoader`.

**Affected:** hosts that set `Refused` and load their own bytecode from C#. Set `FromScriptLoader`: it takes what the host and
its script loader load, and still refuses `load` with a dump and a dump as text for `DoString`.

## The shell prints values as `print` does and names its version

**Before:** the shell of `moonsharp` had the prompt `>` and wrote the values of `="a", 10 / 2` as `"a", 5`, in both versions of Lua.

**After:** the prompt is `lua 5.5>` or `lua 5.2>`, and the values go through the script's `print`: `a` and `5.0` with a tab between
them, with `__tostring`. In Lua 5.5 an expression needs no `=` before it, as in the `lua` command since 5.3; `ReplInterpreter` does
that for every host that sets `HandleClassicExprsSyntax`, and so `debug.debug()`.

**Affected:** programs that read the output of the shell, and hosts with a console built on `ReplInterpreter` whose scripts run
Lua 5.5.

## An overload that drops arguments comes last

**Before:** the overload whose types fitted best was called, even when it had fewer parameters than the script gave arguments, and the
rest was lost without a word. `F(string)` beside `F(params object[])` with `("a", "b")` ran `F(string)`; `F(double)` beside
`F(double, params int[])` with `(1.0, 2, 3)` lost the 2 and the 3.

**After:** an overload that takes all the arguments is called when there is one, in both versions of Lua. `nil` counts as an argument.
Where every overload is too short, the choice is as before.

**Affected:** calls with more arguments than one overload takes, to a method that has an overload with `params`, or with
`CallbackArguments`, that takes them all.

## `DecoratedMessage` is never null, and a foreign function is named

**Before:** `InterpreterException.DecoratedMessage` was `null` for an error with no place in a script, such as `script.Call(f)` with a
function of another `Script`. A host that logs that property logged nothing, and the copy that `Rethrow` makes had no text. The
message for such a function was "Attempt to perform operations with resources owned by different scripts."

**After:** `DecoratedMessage` is `Message` where there is no place to name. The message is "attempt to use a function owned by another
script"; tables and other values of another script keep the old one.

**Affected:** hosts that test `DecoratedMessage` for `null`; `ex.DecoratedMessage ?? ex.Message` works as before.

## A metatable of another script is refused

**Before:** `Table.MetaTable` and `setmetatable` checked the owner of the metatable that a table had, not of the one it got. A script could
give a table without an owner (`new Table(null)`) a metatable of its own, and other scripts then got its values and functions by it.

**After:** the same rule as for a field: a table takes a metatable of its own script or one without an owner, and a table without an owner
takes only one without an owner. The errors are the ones that a field gives.

**Affected:** scripts that call `setmetatable` on a shared table. Set its metatable from C#, a `new Table(null)` as well.

## A Lua 5.5 host context refuses `int64`

**Before:** `ScriptHost.Create(true)`, `"int64": true` of the worker, `withInt64(true)` in Java, `MOONSHARP_CONTEXT_INT64` and
`createContext({ int64: true })` made a context with the `int64` and `uint64` modules. In a Lua 5.5 context, the default now, those modules
do not exist: the script's first `int64.new` failed.

**After:** they are refused when the context is created: "int64 is for lua: '5.2'; Lua 5.5 has 64-bit integers of its own, leave the option
out". It is an `ArgumentException` in .NET, an error of the kind `host` from the worker, an `IllegalArgumentException` in process in Java, a
`TypeError` in the browser and 0 from the C function.

`create(context, true)` in Java, which names no version, makes a Lua 5.2 context: scripts that use the modules were written for it, and
run as before. `ScriptHost.Create` is gone ([members that go](#the-public-api-before-the-first-release-members-that-go)).

**Affected:** hosts that ask for int64 in the other ways. Ask for Lua 5.2 too, or leave the option out and use plain integers.

## `Table`, `Closure`, `Coroutine` and `UserData` are sealed

**Before:** a C# class could derive from them.

**After:** it cannot (CS0509). None has a member that a subclass could override, so such a class only added its own.

**Who is affected:** a host with a class that derives from one of them. Keep the table in a field of your class, or the other
way round, your object in the table. The reason is speed: il2cpp compares one pointer in a cast to a sealed class and searches
the class hierarchy for any other.

## Upvalues have the order of Lua, and `debug.upvaluejoin` changes its first function

**Before:** `_ENV` was upvalue 1 of every function. `debug.setupvalue(g, 1, v)` replaced the environment of `g`, not its first captured
variable. `debug.upvaluejoin(f1, n1, f2, n2)` changed `f2`; `debug.setupvalue(g, 1)` without a value stored nil.

**After:** upvalues are numbered in the order of their first use, as in Lua. `_ENV` has its place where the function first uses a global.
A function that uses none still has it, as its last upvalue, which Lua does not: `dynamic.eval`, `load` and `require` find the environment
of their caller there. `upvaluejoin` makes upvalue `n1` of `f1` refer to upvalue `n2` of `f2`. `setupvalue` wants a value, `upvalueid` of an
index that does not exist is an error (nil in Lua 5.5 mode), and `getupvalue` and `setupvalue` of one give no result.

**Affected:** scripts and hosts (`Closure.GetUpvalue`, `SetUpvalue`, `GetUpvalueName`) that skip upvalue 1 or read `_ENV` there: look for the
name. A chunk from `load` still has `_ENV` as upvalue 1.

## `os.date` reaches the first and the last day that .NET has

**Before:** a time in the first day of year 1 or the last of year 9999 gave nil, and years below 1000 had zeros in front ("0001").

**After:** both days work, unless the time zone leads out of them, and `%Y`, `%F`, `%G` and `%c` write the year as C does ("1").

## What of the public API of MoonSharp 2.0.0 is gone or different

`src/TestRunners/ApiCheck` compares the public members with those of MoonSharp 2.0.0. This is what it finds beside the entries above. The
original made most of these changes itself in 3.0.0-beta.1; whoever comes from there has them already.

| 2.0.0 | Now |
|---|---|
| `JsonTableConverter.JsonToTable(json, script)` | still there, with a warning of the compiler: `JsonTableConverter.ParseString(json, script).Table` |
| `ObjectValueConverter.SerializeObjectToDynValue(script, o, valueForNulls)` | one more optional parameter, `valueForEmptyEnumerable` |
| `Script.Dump(function, stream)` | one more optional parameter, `includeSourceLocations` |
| `DoStringAsync`, `DoStreamAsync`, `DoFileAsync` | one more optional parameter, `cancellationToken` |
| `Script.LUA_VERSION` is "5.2" | "5.5", the version of a new `Script`. That of one script is `script.Options.LanguageVersion` |
| `IDebugger.Update(watchType, items)` | `Update(watchType, items, stackFrameIndex)` |
| `DebugService.ResetBreakPoints(source, HashSet<int>)` | `ResetBreakPoints(source, Dictionary<int, DynamicExpression>)`: a condition for each line, or null |
| `WatchType.Threads` and `MaxValue`, `DebuggerAction.ActionType.None` | the same names with a number that is 1 higher: compile again |
| `PlatformAutoDetector.IsPortableFramework` | gone with the portable build |
| `new MoonSharpVsCodeDebugServer(script, port, sourceFinder)`, `GetDebugger()` | `new MoonSharpVsCodeDebugServer(port)` and `AttachToScript(script, name, sourceFinder)` |
| `MoonSharpVsCodeDebugServer.Current` and `CurrentId` | gone: a client sees every attached script |
| `MoonSharp.VsCodeDebugger.SDK` | not public, see below |

**Affected:** C# code that uses one of these. A DLL that was compiled against 2.0.0 and is not compiled again finds the five methods of the
second to fourth row: each still has its signature of 2.0.0, hidden from the editor's list (`src/TestRunners/BinaryCompatCheck` runs such a DLL).

## The public API before the first release: members that go

A name of a release stays, so what was public without a reason went before the first one.

| Before | Now |
|---|---|
| `MoonSharp.VsCodeDebugger.SDK` (`DebugSession`, `ProtocolServer`, the messages, 35 types) and `DebuggerLogic.VariablesScopeState` | internal. They change with each addition to the protocol. The debugger is `MoonSharpVsCodeDebugServer` |
| `MoonSharpVsCodeDebugServer.GetSessionsByPortAndName()` and `GetListenersByPortAndDebuggerName()` | `Port`: the port on which the server listens, 0 while it does not |
| `JsonTableConverter.ParseString(json, script, emptyArrays)` and `(json, script, emptyArrays, bigIntegers)` | one method, `bigIntegers` is optional. Sources compile as they are |
| `ScriptExecutionContext.Return(Type enumType, long value)`, for generated code | `ReturnEnum`. `context.Return(type, 5L)` now returns two results, as every other call with two values does |
| `LuaInt64.ToDynValue()`, `LuaUInt64.ToDynValue()` | `LuaInt64.NewDynValue(value)`, `LuaUInt64.NewDynValue(value)` |
| `SourceRef.BreakpointCondition` | internal: `DebugService.ResetBreakPoints` sets it |
| `AutoDescribingUserDataDescriptor` | internal: `UserData.RegisterType` makes one for a type that implements `IUserDataType` |
| `Interop.IUserDataMemberDescriptor`, `Interop.UserDataMemberType` | gone: nothing used them. `IMemberDescriptor` is the interface of members |
| `ScriptHost.Create(int64, luau, languageVersion, allowBytecode)`, `new ScriptHost(modules, languageVersion)`, `ScriptHost.AllowBytecode` | `new ScriptHost(new ScriptHostOptions { LanguageVersion = LuaVersion.Lua52, AllowBytecode = true })`, each option by its name |
| `Hosting.InMemoryScriptLoader`, `Hosting.LuaJson` but for `WriteString` | internal: they are how `ScriptHost` keeps its modules and speaks JSON |
| `ScriptAwaitable.Wait(...)` | `Return`, for generated code: it never waited, unlike `Task.Wait`. A callback writes `context.Await(task)` |
| `YieldRequest.Awaited` | internal: `Coroutine.Awaited` says the same |
| `ScriptRuntimeException.AwaiterStripped`, `CannotWait` | internal: only MoonSharp raises these errors |

**Affected:** C# code that uses one of these; no script. A library with `ReturnEnum` and `ScriptAwaitable.Return` needs the source generator
of the same version for bindings that return an enum or a task, which the packages have. Hardwire code of a method that returns a task must be
generated again.

**A cancellation token beside `script.Globals["main"]`.** `script.CallAsync(script.Globals["main"], token)` gave the token to the Lua function
as an argument, which was the error "cannot convert clr type System.Threading.CancellationToken", because the indexer returns an `object`. There is
an overload for it now, and one for `coroutine.ResumeAsync(token, 1, "a")` with arguments that are not `DynValue`s.

## Tables take less memory, and the memory limit counts less for them

**Before:** each value in the array part of a table took 24 bytes and each entry of the hash part 60, in two arrays.

**After:** a list that only ever got numbers of one kind, all floats or in Lua 5.5 all integers, one after the other from `t[1]` on, takes 8 bytes a value.
An entry of the hash part takes 56, in one array. Such a list can lose its last value (`t[#t] = nil`, `table.remove(t)`) while it has no other keys. Anything
else that is stored in it, a string, a number of the other kind, or a nil in another place, makes it an ordinary table again, once and for good. Order, length and values are the same as before.

`table.unpack` checks the memory limit for the values it is about to make, not only for the list of them. A call that went over the limit by up to
40 bytes a value stops before it starts.

**Affected:** hosts that compare `Script.MeasureMemory()` or the place of a "not enough memory" error across versions.

## `pcall` of a library function names its library in a wrong argument

**Before:** `pcall(string.rep)` gave "bad argument #1 to 'rep' (string expected, got no value)". Lua 5.2 and 5.5 say `'string.rep'` there:
a function that `pcall` calls itself has no name at the call, so Lua looks it up in the libraries.

**After:** `'string.rep'`, `'math.floor'`, `'io.open'` and so on, in both language versions, for `pcall` and `xpcall` of a function that is
a field of a library table in the globals. A function that a script calls by its name keeps the short one (`string.rep()` inside a function
under `pcall` says `'rep'`), as in Lua, and so do the functions without a library (`setmetatable`) and the functions of a host.

**Affected:** scripts and tests that compare the whole text of such a message.

## `string.byte` refuses a million results

**Before:** `string.byte(s, 1, -1)` made a value for each character of any text. With 50 million characters on a small heap the host got an
`OutOfMemoryException`, which `pcall` does not catch. `os.date` with a format of millions of conversions ended the same way.

**After:** more than 1,000,000 results are refused before they are made, with Lua's text, "stack overflow (string slice too long)", in both
language versions; `utf8.codepoint` has the same text now (it said "string slice too long"). `os.date` raises "not enough memory" when its
result does not fit.

**Affected:** scripts that read a text of more than a million characters with one `string.byte`. Read it in pieces: `s:byte(i, i + 999)`.

## An argument that a C# method cannot take names its parameter

**Before:** a call of a C# method with an argument missing, or with a string, a table or an object where a number belongs, gave
"cannot convert a void to a clr type System.Int32 (is an argument missing?)" or "cannot convert a string to a clr type System.Int32".

**After:** "bad argument #2 'health' to 'Spawn' (int expected, got no value)", "... (int expected, got string)", "... (Enemy expected, got Tower)": the
number of the argument, the names of the parameter and of the method, the type as C# code writes it, and what the script gave, with reflection, generated and
Hardwire bindings alike. It is the form that a fraction for an `int` parameter already had. The position of the call is in front, as before.
A number that does not fit its type keeps its text, and so do a value for a property or a field (`tower.Reload = "fast"`), an element inside
a table that is converted, and a method with overloads ("function call doesn't match any overload of Pick"). A reference type or a
`Nullable` still takes a missing argument as null.

`script.Call` of nil is still an `ArgumentException`, as three tests and the remarks of `Script.Call` have it; its text now ends with
": does the script define the function that you call, and did the script load?".

**Affected:** scripts and tests that compare the text of these errors.

## Async calls with a token and no arguments have overloads of their own

**Before:** `closure.CallAsync(token)`, `script.CallAsync(function, token)` and `coroutine.ResumeAsync(token)` were calls of the overloads
with `params DynValue[]` and `params object[]`. The compiler of the .NET SDK takes the first; the C# compilers of Unity 2021.3 to 6000.0
(Roslyn up to 4.8) refuse the call as ambiguous, CS0121.

**After:** three overloads that end with the token. Code compiled before still finds the methods it was compiled against.

**Affected:** nobody has to change code; a game in Unity can drop the `new DynValue[0]` it had to pass.

## Scripts do not see what Unity's classes call by name

**Before:** a registered `MonoBehaviour` showed scripts every public member of its base classes. `hero:SendMessage("Secret")`,
`hero:Invoke("Secret", 0)` and `hero:StartCoroutine("Secret")` ran any method of the object with that name, also a private one, in every
sandbox. `Hero.Destroy(x)` and the other static members of `UnityEngine.Object` came with each component too.

**After:** a class of Unity that you register, and a type that derives from one, does not show what comes from Unity and

- reaches C# by a name in text: `SendMessage`, `SendMessageUpwards`, `BroadcastMessage`, `Invoke`, `InvokeRepeating`,
  `StartCoroutine(string)`. For Godot 3 and 4: `Call`, `Callv`, `CallDeferred`, `Get`, `Set`, `Connect`, `EmitSignal`,
  `Rpc`, `RpcId`, `Rset`, `PropagateCall`, `CallGroup` of the scene tree and their relatives, and on what a node gives out
  `Tween.TweenProperty`, `MultiplayerApi.Rpc`, `TreeItem.CallRecursive`, `UndoRedo.AddDoProperty`, `ClassDB.ClassCallStatic`;
- is static and inherited, but for operators: `Destroy`, `Instantiate`, `FindObjectsOfType`, `DontDestroyOnLoad`.

`name`, `transform`, `enabled`, `gameObject`, `GetComponent`, `CancelInvoke` and the rest stay. The error names the reason and the way back.
All ways to bind do the same: reflection, generated bindings, Hardwire. LuaCATS lists the same members.

`GameObject` hides its `SendMessage` too: through it a script would reach every private method of every component on the object. Its own
static members, such as `GameObject.Find`, stay, and `UnityEngine.Object` shows its `Destroy` when you register it.

What it does not know: a class of another package that calls by a name, such as `PhotonView.RPC`, shows it; use `[MoonSharpHideMember]` or do
not register it. Godot's list was compared with all 1,031 types of GodotSharp 4.6.0; a running Godot was not tried. `Godot.Callable`, `Godot.Expression`
and `Godot.JavaScriptBridge` exist to call by name or to run text: do not register them.

To show one, take what fits, best first:

- a public method of your own that sends what scripts may send;
- `[MoonSharpShowMember("SendMessage")]` on your class;
- `[assembly: MoonSharpShowMember(typeof(GameObject), "SendMessage")]` for a class that you cannot edit. It holds for derived classes too.
  With generated bindings it has to be in the assembly they are generated in;
- `UserData.ShowMember(typeof(GameObject), "SendMessage")` in code, after the registration.

**Affected:** scripts, also those of 2.0.0, that call these methods on a component or a `GameObject`. Bindings that were generated or hardwired before have to be made again.

## Library calls that worked for seconds now ask the limits

**Before:** some calls worked for seconds without a call of `ScriptOptions.InterruptHandler`, or took many times `Script.MemoryLimit`
before it was asked. With 16 MB and .NET 10: `string.pack("c400000000", "x")` took 1.5 GB; `package.searchpath` or `require` with a long
name and many `?` took 8 GB and ended with a .NET exception; a pattern with a set of a million characters before a `-` ran for
more than 12 seconds; `math.fmod(1, s)` with a string of three million characters in a loop for 9 seconds.

**After:** each long string that a script gives to a C# function counts as work, not only the first argument. `string.pack`, `string.unpack`,
`string.byte`, `string.unicode`, `string.format("%q")`, `utf8.codepoint`, `os.date`, `warn`, `package.searchpath`, `require` and its searchers
raise "not enough memory" before they take the memory, and long ones let the handler run on their way, as do
patterns, `table.sort` on a table with a metatable, `print` and `json.serialize`. The results are the same.

**Affected:** a handler is called more often while a script works on long texts; the count of instructions that it gets does not change. A
script close to its memory limit can get "not enough memory" from these functions where it went over the limit before.

## Syntax errors name what is missing, as Lua does

**Before:** most syntax errors said "unexpected symbol near" the token: `if x = 1 then end` gave "unexpected symbol near '='", a block
without its `end` gave "unexpected symbol near '<eof>'". A closing bracket named its opening one on the same line too
("')' expected (to close '(' at line 1)"), and `function f(a,) end` loaded.

**After:** the texts of Lua 5.2.4 and 5.5.1, which are the same: "'then' expected near '='", "'do' expected", "<name> expected",
"'=' or 'in' expected", "function arguments expected near '='", "syntax error near 'x'" for an expression that is no statement,
"'end' expected (to close 'if' at line 1) near <eof>" for a block (the opening keyword is named when it is on another line, and the end
of the chunk is `<eof>` without quotes), and "<name> or '...' expected near ')'" for the comma. An error at `..` or `...` says so; it said "near '.'" and "near '..'". `SyntaxErrorException` and its
`IsPrematureStreamTermination` are as before. A template library that passes the message of `load` on to its user (etlua does) now
passes Lua's.

**Affected:** scripts, tests and tools that compare the text of a syntax error; a chunk with a comma before the `)` of its parameters.

## The levels of `error` do not count a function that ended in a tail call

**Before:** in `local function raise(m) error(m, 2) end` and `local function check(m) return raise(m) end`, an error raised through
`check("x")` had the position of the `return` in `check`. In Lua 5.2 and 5.5 `check` has no frame any more after its tail call, so level 2
is the function that called `check`. Here the frame stays (below `ScriptOptions.TailCallOptimizationThreshold`), and `error` counted it.

**After:** `error` steps over a frame of a script's function whose call of another script's function was `return f(...)`: the position is
the line that called `check`, or none where Lua has none (the caller is `pcall` or the start of a coroutine). `return error(m, 2)` and
`return pcall(f)` keep their frame, as in Lua, because the function called is a C function there.

**Affected:** scripts and tests that compare the position in such a message. The library lunajson reports parse errors this way.

## `debug.getinfo` does not count a function that ended in a tail call

**Before:** after `local function log(m) return write(m) end`, `debug.getinfo(2, "Sl")` inside `write` was `log` at its `return`, and
`debug.getinfo(1, "t").istailcall` was false. In Lua 5.2 and 5.5 `log` has no frame any more: level 2 is the function that called `log`.
`debug.traceback()` listed `log` like any other function.

**After:** the levels are Lua's, as `error` counts them (above): `log` is no level, `debug.getinfo(2, "Sl")` in `write` is the function
that called `log`, with the line of that call, and `write` says `istailcall = true`. The level of `debug.traceback(msg, level)` counts
the same way. The traceback itself still has the line of `log`, now with `(tail call)` behind it, where Lua writes
`(...tail calls...)` and no line: the interpreter keeps that frame and Lua cannot, and `return spawn(x)` is often the line that the reader
of an error looks for. The same across chunks.

**Affected:** scripts that read a level of `debug.getinfo` through such a call: a helper written for Lua that reports "the caller's line"
now reports the line Lua reports; one written against the old levels is one level off. Tools that parse a traceback meet the words
`(tail call)` at the end of some lines.

## `debug.getinfo` gives the source of a file with its `@`

With `ScriptOptions.UseLuaErrorLocations`, the `source` of a function from a file, or from code that the host named without
a mark (`DoString(code, null, "mods/a.lua")`), is `@mods/a.lua`, as in Lua. It was `mods/a.lua`. `short_src` is the name as
before, a name that the host gave with `@` or `=` is as before, and so is the `source` of a chunk of `load`
(`=[string "..."]`). Without the option nothing changes.

Who is affected: a script that reads `debug.getinfo(...).source`. busted compares it with its own folder to leave its
frames out of what a failed test shows, and found none before: every failure had line 149 of its `core.lua`. A script that
took `source` for a file name must take off the `@`, as it must in Lua; `short_src` never had it.

## A file may start with a line that starts with `#`

`loadfile`, `dofile`, `require` and the host's `LoadFile` and `DoFile` skip the first line of a file when it starts with `#`, whatever
follows, as `lua` does: `#!/usr/bin/lua`, and `# made by a tool`. Only `#!` was skipped before, and any other such line was
"unexpected symbol near '#'". The line still counts, so the second line is line 2 in a message.

Who is affected: nobody whose files loaded. Text that `load`, `LoadString` or `DoString` get is as before: `#!` is skipped there, and
`#t` at the start is the length of `t`.

## A call over several lines has the line of Lua 5.5 in a Lua 5.5 script

With `ScriptOptions.UseLuaErrorLocations`, an error of a call names the line where the call's arguments start, as Lua 5.5 does. It
named the line where the expression starts, as Lua 5.2 does and as a Lua 5.2 script still gets it:

```lua
local t = { first = function(self) return self end }
local ok, message = pcall(function()
  return t
    :first()
    :second()    -- line 5: "attempt to call a nil value (method 'second')"; it was line 3
end)
```

| | Before, and a Lua 5.2 script | A Lua 5.5 script |
|---|---|---|
| The chain above, `second` is nil | `c:3:` | `c:5:` |
| `f` on line 1, `(` on line 2, `f` is nil | `c:1:` | `c:2:` |
| `error("x", 2)` in a function called that way | the line of `f` | the line of `(` |

Who is affected: a test that compares the line of such a message. Without the option a position has its columns as before.

## `coroutine.wrap` passes an error that is a number on as the number, in a Lua 5.5 script

`error(404)` inside the function of `coroutine.wrap` arrived at the caller as the string `c:1: 404`: the position of the call in
front of the number, which is what Lua 5.2 does and what a Lua 5.2 script still gets. Lua 5.5 puts the position in front of a
string only. A Lua 5.5 script now gets the number, so `if err == 404` holds, as it did with `coroutine.resume` already.
"not enough memory" keeps its text there too, as in Lua 5.5.

Who is affected: a Lua 5.5 script that read the position out of such a message. A string message has its position as before.

## A string that ends inside an escape names the escape

`'abc\x'`, `"\x5"`, `'abc\u'` and `'abc\u{11'` have their closing quote and an escape that lacks something. The message was
"unfinished string near ..."; it is "hexadecimal digit expected near '\x5'", "'{' expected near '\u'" and "'}' missing, or unicode
code point too large after '\u'", the messages that the same escapes had in the middle of a string. A string without its quote
is "unfinished string" as before.

Who is affected: a test that compares the message of such a string.

## `debug.getlocal` and `debug.setlocal` refuse a negative level

`debug.getlocal(-1, 1)` and `debug.setlocal(-1, 1, v)` are "bad argument #1 to 'getlocal' (level out of range)", as in Lua and as
for a level that is too high. They answered nil.

## `debug.getlocal` and `debug.setlocal` exist

**Before:** both were nil. An error handler of a mod, or a test framework such as busted or luaunit, could not print the locals
of the function that failed.

**After:** `debug.getlocal([thread,] level, n)` returns the name and the value of the `n`-th local variable that is in scope at
that level, in the order of the declarations, and nil when there are fewer; `debug.getlocal(f, n)` returns the name of the
`n`-th parameter of a function; `debug.setlocal([thread,] level, n, value)` assigns and returns the name. A level that does not
exist is "bad argument #1 to 'getlocal' (level out of range)". It is so in a Lua 5.2 and in a Lua 5.5 script, and the levels are those of `debug.getinfo`: through `pcall`, `xpcall` and its handler, a function that
`table.sort` or `string.gsub` calls, a metamethod, a coroutine. They are part of the `debug` module, which only
`CoreModules.Preset_Complete` includes: with `setlocal` a script changes the variables of every function that waits on the
stack, as it could change their upvalues with `debug.setupvalue`.

Where an answer differs from Lua: only variables with a name in the source are listed, so the numbers after a `for` loop's
variables are smaller than Lua's, which also counts `(for state)` and `(temporary)`; a negative `n` gives nil where Lua gives a
vararg. `debug.getinfo(level, "r")` of a Lua 5.5 script has `ftransfer` and `ntransfer`, both 0, since there are no hooks.

**Affected:** scripts that test `debug.getlocal` before they use it now take that path under `Preset_Complete`.

## A wrong argument is named as Lua names it: `FILE*` and `__name`

**Before:** `math.sin(io.stdout)` said "number expected, got userdata", `io.close({})` said "userdata expected, got table", and
`("x"):rep(t)` said "got table" for a table whose metatable has a `__name`.

**After:** a function that expects a file says "FILE* expected", in both versions of Lua. In a Lua 5.5 script the value that came
is a "FILE*" when it is a file and has the string `__name` of its metatable when it is a table, in every function of the
library, and in the comparisons of `math.max`, `math.min` and `table.sort` ("attempt to compare number with My Type").

**Affected:** scripts and tests that compare these texts.

## Four more things of a Lua 5.5 script that the official tests found

Each is what Lua 5.5.1 does. The cases, with Lua's answers, are the last three groups of
`src/DevTools/Research/Lua55/library-cases.txt` and the last of `syntax-cases.txt`.

| What | Before | After |
|---|---|---|
| `pcall(t)` and `xpcall(t, h)` when the `__call` of `t` is a table with a `__call` | "attempt to call a table value", where `t()` ran the function | the function at the end of the chain runs, with each table of the chain before the arguments. When the chain ends in no function, the message has the type of its last value. A Lua 5.2 script keeps one look, as Lua 5.2 has it |
| `global _ENV` | a syntax error at the declaration | compiles. The first global variable that is used in its scope is the error, by its name: "_ENV is global when accessing variable 'a'"; an undeclared name is still "variable 'a' not declared". `global _ENV = 1` stays a syntax error, which Lua compiles |
| A bitwise operator on a float that is no whole number: `math.huge << 1` | "number has no integer representation" | "number (field 'huge') has no integer representation": the variable is named as in the error of an operand of the wrong type, and a constant or a result has no name |
| The type of a table whose metatable has a string `__name`, in a message | "table" | the name: "attempt to perform arithmetic on a My Type value (global 'XX')", "attempt to compare two My Type values", "bad 'for' limit (number expected, got My Type)", "bad argument #1 to 'sin' (number expected, got My Type)". A file is a `FILE*` in the messages of operators, comparisons and `for` |

`ScriptRuntimeException.CompareInvalidType` is as it was for a host that calls it: it has the plain types.

**Affected:** scripts and tests that compare these texts, and a script that called `pcall` with such a table to see it fail.

## Seven small things of a Lua 5.5 script that the official tests found

Each is what Lua 5.5.1 does; a Lua 5.2 script keeps what it had. The cases, with Lua's answers, are the last group of
`src/DevTools/Research/Lua55/library-cases.txt`.

| What | Before | After |
|---|---|---|
| A metamethod that is no function: `setmetatable({}, {__add = 34}) + 1` | "attempt to call a number value" | "attempt to call a number value (metamethod 'add')", for every operator. A `__close` that is no function at the end of a chunk said "bytecode:28:" for its position; it has the line now |
| `tostring(v)` when `__tostring` returns no string and no number | returned that value, also nil or a table | "'__tostring' must return a string". `print` said "'tostring' must return a string to 'print'" and says the same text now |
| `string.format("%-----------d", 42)` | "invalid format (repeated flags)" from six flags on | accepted: Lua 5.5 counts the flags, digits and periods together, and 21 or more are "invalid format (too long)", which was "invalid format string to 'format'" |
| `string.format("%s", t)` and `print(t)` when the metatable of `t` has a string `__name` | `table: 0x...` | `name: 0x...`, as `tostring(t)` already gave |
| `coroutine.isyieldable()` inside a function that `string.gsub`, `table.sort` or the host calls | true in every coroutine | false: a `coroutine.yield()` there is refused |
| `coroutine.close(co)` inside the `__close` handler that a `coroutine.close(co)` runs | "cannot close a normal coroutine" | true; the first call closes the rest. Lua ends the handler at that call; here it goes on after it |
| The iterator of `ipairs` called by hand with an index beyond 2,147,483,647 | counted in 32 bits | adds one as Lua's integers do, around the end; with a float index such as `1.0` the next index is an integer |

**Affected:** scripts and tests that compare these texts, and a `__tostring` that returns nothing: `tostring` raised no error for
it and does now.

## `require` names the module that does not compile

**Before:** `require "bad"` of a module with a syntax error raised the syntax error alone: "bad.lua:(1,10-11): unexpected symbol near '='".

**After:** "error loading module 'bad' from file 'bad.lua':", a new line, a tab and that message, as in Lua 5.2 and 5.5 and as a file
that the loader cannot read already had. The same goes for a module that is a dump while `Options.BinaryChunks` refuses dumps. The
exception is still a `SyntaxErrorException` with the chunk and the line of the module; only its `DecoratedMessage` is longer.

**Affected:** hosts and tests that compare the whole text of such an error.

## `tostring` writes an address with `0x`

**Before:** `tostring({})` was "table: 000000E9": eight hexadecimal digits in capitals. Lua writes "table: 0x5581e3c0a2b0".

**After:** "table: 0x000000e9", and the same for a function, a coroutine, a userdata without `__tostring`, a file ("file (0x000000e9)")
and `%p` of `string.format` in a Lua 5.5 script. The number is still a count of objects, not a place in memory, and
`RefIdObject.FormatTypeString` writes it this way for a host too. Tests of libraries look for the shape: the specs of luassert match
"table: 0x%x+".

**Affected:** scripts, tests and logs that compare the text of such a value.

## `os.setlocale` answers "C" or nil

**Before:** `os.setlocale` returned "n/a" for every call.

**After:** as Lua does where only the C locale is installed: "C" for a query (`os.setlocale()`), for "C", "POSIX" and the empty string,
and nil for any other locale; a category that Lua does not know is a "bad argument #2 ... (invalid option ...)". The interpreter never
follows the locale of the machine, so nothing else changes. A library that tries a locale with a decimal comma and takes a name as
success (dkjson's tests do) now sees that it cannot have it.

**Affected:** scripts that compared the result with "n/a".

## `new Script()` has no files and no system functions, on .NET as in Unity

**Before:** on .NET `new Script()`, `new Script(LuaVersion)`, `Script.RunString` and `Script.RunFile` gave a script the modules of
`CoreModules.Preset_Default`: `io`, and `os.execute`, `os.exit`, `os.getenv`, `os.remove`, `os.rename`, `os.setlocale` and `os.tmpname` among them. In Unity
the same line had none of these.

**After:** it has none of them anywhere. `new Script(CoreModules.Preset_Default)` has them, as before: the value of the preset did not change. `io`
and the functions are nil, so `if io then` works, and a script that uses them reads why: "attempt to index a nil value (global 'io'): this script was
created without files; the host can give them with new Script(CoreModules.Preset_Default)". For `os.exit` it is "... without system functions; ...", and where
the platform has neither, as in Unity, "MoonSharp has no files and no system functions (io) on this platform". Nothing is added when the host gave the
module and the script took it away.

This is no sandbox: `load`, `require` and `dofile` stay, and the last two read Lua files from the disk. [`Script.CreateSandboxed()`](safe-scripts.md) is
the way without. `Script.MeasureMemory()` of a new script is 5 KB less. The JSON hosts (worker, browser, Java) are as before, since they never had
these modules; the command line `moonsharp` has them, as before.

**Affected:** .NET hosts whose scripts use files or the system after a plain `new Script()`: one argument for each place. A DLL that was compiled
against MoonSharp 2.0.0 and does so needs a new build.

## Errors have fields for what tools read from the text

**Before:** an error had `ChunkName` and `Line`; the columns, the kind, the variable and the calls were in texts only. An error whose value
is not a string and an interrupt had no `ChunkName`. In the JSON of the hosts, "not enough memory" and a `dofile` or `dynamic.eval` of code
that does not compile were of the kind `runtime`.

**After:** `InterpreterException` has `Kind`, `Column`, `EndLine`, `EndColumn`, `VariableKind`, `VariableName` and `ScriptStack`
([features.md](features.md#errors-as-data)), and the JSON of an error `column`, `endLine`, `endColumn`, `variable` and `frames`
([hosting.md](hosting.md#the-contract-version-1)). They do not change after the first release; the texts may.

- `ChunkName` and `Line` of an error with a table (or another value that is not a string) and of an interrupt say where the script was.
- The JSON kind of "not enough memory" is `memory`, and of code that `dofile` or `dynamic.eval` cannot compile `syntax`. An exception from
  host code names the chunk and the line of the call.
- An error that passes through two scripts keeps the calls of the inner one. `StackTrace` of such an error could throw
  `ArgumentOutOfRangeException`, or name a wrong chunk.
- A copy (`new ScriptRuntimeException(scriptRuntimeException)`) has all fields of the original.
- `StackTrace` counts only the frames that it can show in "... 64900 more", and names the main chunk of a dump "main chunk".
- The exception ID that VS Code shows is `memory` for that kind; it was `runtime`.
- Java: the record `HostError` has more components.

**Affected:** hosts that ask the JSON for `runtime` to find a lack of memory, and those that took `ChunkName == null` as the sign of an error object.

## `Script.VERSION` and `Script.LUA_VERSION` are fields, not constants

**Before:** `const string`. The compiler copies a constant into the DLL that uses it, so a plugin showed the version that it was compiled
against and not the one it runs with.

**After:** `static readonly string` with the same names and values. A DLL compiled before still runs, and still has its old copy.

**Affected:** source code that needs a constant there: an argument of an attribute, a `case`, another `const`, a default value of a parameter
(`CS0182`, `CS0133` and the like). Write the text there, or a `static readonly` field. No use in this repository needed one.

## The number in `table: 0x0000001a` is counted by each script

**Before:** every table, function, coroutine and C# object took a number of the whole process when it was made. `tostring({})` depended on
everything that had run before, in any script. `%p` of a string was another number in every process, and `%p` of a C# object the last word
of its `ToString`.

**After:** an object takes the next number of its script when it is first shown: `table: 0x00000001`. Two equal runs print the same, also in one
process. `%p` of a string is made from its characters alone, and `%p` of a C# object is its number.
`ReferenceID` in C# is that number, given when first read. An object that belongs to no script (`new Table(null)`, a C# function or object
that C# asks about first) has a number of the process, and a script that shows it later gives it one of its own.

**Affected:** hosts that use `ReferenceID` as a key for the objects of several scripts: two objects of two scripts can have the same number.
Use the object as the key.

## `string.byte` and `string.char` of a Lua 5.5 script work with UTF-16 units

**Before:** in a Lua 5.5 script `("€"):byte()` was 63, the same for every character above 255, and `string.char(8364)` was an error.
`string.unicode` gave a float: it showed `8364.0`.

**After:** `string.byte` gives the unit, 8364, and `string.char` takes 0 to 65535, so `string.char(s:byte(1, -1)) == s` for every text; above
that it is still "value out of range". `string.unicode` gives integers. **A Lua 5.2 script keeps 63**: games have hashes and keys made with
`string.byte` in their saved data, and another number would lose them without a message.

**Affected:** Lua 5.5 scripts that hash or encode text outside Latin-1, and those that count on the error of `string.char(256)`.

## Text that is no bytes is an error in `string.unpack` and in a binary file

**Before:** `string.unpack("B", "€")` gave 172, the low byte of the character, and a file opened with `"wb"` got that byte.

**After:** in a Lua 5.5 script both are errors that name the place: "bad argument #2 to 'unpack' (contains a character above 255 at position
1)". `z`, `s` and `c` of `string.pack` still carry any text. A Lua 5.2 script writes the low byte as before; it has no `string.unpack`.

**Affected:** Lua 5.5 scripts that wrote text outside Latin-1 into a binary file and got a file that nobody could read back. Open it as text
(`"w"`), which writes UTF-8.

## `ScriptHost.ContractVersion` and `PortableModules` are fields, not constants

**Before:** `const`, so the compiler copied both into the DLL of the host, which kept the old ones beside a new library.

**After:** `static readonly` with the same values, as [`Script.VERSION`](#scriptversion-and-scriptlua_version-are-fields-not-constants).

**Affected:** hosts that use one where C# needs a constant (an attribute, a `case`, another `const`), and any host that was compiled before:
compile it again.

## Weak tables

**Before:** `__mode` in a metatable did nothing: the table kept its entries for ever.

**After:** `collectgarbage()`, `collectgarbage("collect")` and the new `Script.CollectWeakTablesBlocking()` remove the entries whose weak key or value nothing else
holds. Nothing goes at any other time ([hosting.md](hosting.md#weak-tables)). They also let go of the keys of cleared fields (`t[k] = nil`), which stay in a table
until its next new key.

**Affected:** scripts with the word `__mode` in their code. Their `collectgarbage()` is a full collection that blocks, when there is an entry to decide about,
where it was a request that does not block, and entries that they saw afterwards can be gone, as in Lua. Every other script keeps what it had.

## A struct of C# as a table key is found by its value, and the table keeps a copy

**Before:** all keys of one struct type shared one hash code, so a table with many of them compared one after the other: with 4,000 `Vector3`
a read took 7 µs on .NET 10, and 18 µs for a struct without an `Equals` of its own. The table held the script's own object: a script that
changed `p.X` after `t[p] = 1` changed the key too, and ten writes with a changed `p` made one entry.

**After:** the hash comes from the struct's `GetHashCode`, and a read takes 0.5 µs for any number of keys. The table keeps a copy of a new key, so ten
values make ten entries, as in a `Dictionary` of C#. That is 88 bytes more for a new `Vector3` key, which `MemoryLimit` counts at once. A struct with its own `Equals` and no `GetHashCode` of
its own breaks the rule of C# and works as before. So do classes: the ones with their own `Equals` still share one hash.

**Affected:** scripts that changed a struct after they used it as a key and looked it up by the new value, and scripts that change `k` in
`for k, v in pairs(t)`: `k` is the key in the table, the loop goes on, but `t[k]` does not find a changed key any more.

## A table that becomes a list the build has no code for is an error of the script

**Before:** on NativeAOT, and with IL2CPP before Unity 2022.1, a table for an `IEnumerable<short>` parameter was an exception of .NET
(`NotSupportedException`) that passes `pcall`, when no C# code of the app makes a `List<short>`.

**After:** "cannot make a List<short> from a table: this build has no code for it. Write 'new List<short>();' in C# code that runs when the game
starts". `pcall` catches it. With generated bindings it does not happen: `GeneratedUserData.RegisterAll()` makes one of each list and
dictionary of value types that the members of generated types take.

**Affected:** nobody whose calls worked.

## Two threads that load into one `Script` at the same time are refused

**Before:** a load was refused only while a call ran on another thread. Two loads at the same moment ran into each other: exceptions such as
`ArgumentOutOfRangeException` and `NullReferenceException`, now and then. A call could also start while another thread loaded.

**After:** the second one gets the `InvalidOperationException` "Cannot enter the same MoonSharp processor from two different threads", whether it
calls or loads. That holds for `LoadString`, `LoadFile`, `LoadStream`, `LoadFunction`, their `Do...` forms and `CreateDynamicExpression`, in
every build. A load on another thread while nothing else runs is allowed, as before.

**Affected:** hosts that load on a background thread and use the same `Script` meanwhile. Wait for the load, or use a lock.
`ScriptOptions.CheckThreadAccess = false` turns the check off, not the danger.

## The continuation of a tail call can end in a tail call

**Before:** when `TailCallData.Continuation` or `ErrorHandler` returned `DynValue.NewTailCallReq(...)`, the script got the request itself as a value, and
using it raised "Unexpected LuaType TailCallRequest".

**After:** the call is made, and its results are those of the continuation. It is a call from C#, so the function it calls cannot yield.

**Affected:** C# functions that return such requests; nothing worked before that does not now.

## `Table.CollectDeadKeys` needs no memory and gives some back

**Before:** it counted its new array on top of the old one, so with a memory limit it could raise "not enough memory", as could a script that added and removed
keys in a table that took more than half of the limit. On a table that was more than half full it doubled the array.

**After:** the array is as large as the keys that are left need, and only an array that grows is counted.

**Affected:** nobody who did not get the error.

## A message handler that runs out of memory leaves the error as it was

**Before:** `xpcall` gave "error in error handling" when its handler got "not enough memory", so "not enough memory" of the function was
lost: the handler of a recursion that had reached `Script.MemoryLimit` mostly had no room to run.

**After:** under a memory limit a message handler and a `__close` have room for 256 values and 64 calls that the limit does not count, one at a
time in a `Script`, until they return. When that is not enough, `xpcall` gives "not enough memory", as Lua does: for a handler of such an error the
error itself, with its place, else that of the handler.

**Affected:** scripts and hosts that compare the message of such an error. A handler that fails in another way still gives "error in error handling".

## An exception keeps 200 calls of a deep stack

**Before:** `InterpreterException.CallStack` and `ScriptStack` had an item for every call that ran. After an endless recursion that was 131,072
items: 10 MB for as long as the host kept the exception, 20 MB once `ScriptStack` was read, and no `MemoryLimit` counted them.

**After:** of more than 200 calls they have the first 100 and the last 100, and between them one item for the others: in `CallStack` one with the
name "... 130872 more" and no location, in `ScriptStack` one whose `Omitted` is 130872. The exception keeps 17 KB, or 35 KB when both lists are read. The message and
`StackTrace` are as before, and so is the JSON of the hosts. The same holds for the calls in the `Data` of an exception of C#, and for the frames
that a coroutine keeps after an error: the text of `debug.traceback(co)` is as before, `Coroutine.GetStackTrace` has the item in the middle,
and `debug.getinfo(co, level)` knows 200 levels. For code that runs, a debugger, `debug.traceback` and `GetStackTrace` still see every call.

**Affected:** hosts that count the items of `CallStack` to know the depth, or that expect a `Location` or a function in each.

## An error that a script catches has no list of its calls

**Before:** every `InterpreterException` got its `CallStack` and `ScriptStack` when it left the function that raised it, also when a `pcall` of
the script caught it.

**After:** an exception that a `pcall` or `xpcall` catches in the same run of the script gets none: `CallStack` is null and `ScriptStack` empty. Only C# code that
threw the exception itself and kept it can see that. What the script gets is as before, and so is `debug.traceback` in a message handler. An
error that reaches the host, or a C# function that called the script, has both lists, and so has every error while a debugger is attached.

**Affected:** hosts that throw a `ScriptRuntimeException` from a C# function, keep it, and read its calls after the script caught it.

## A pattern counts towards the memory limit

**Before:** `string.find`, `match`, `gmatch` and `gsub` read the text of the pattern at every place they looked at. That took no memory.

**After:** they take the pattern apart first, and a script keeps up to 32 patterns of at most 128 characters for the next call. That counts: 48 bytes for each item
of a pattern and 280 for each set, such as `[a-z]`. With 2 MB left, `string.find('x', ('[a-z]'):rep(40000))` raises "not enough memory".

**Affected:** scripts under `Script.MemoryLimit` that build patterns of tens of thousands of characters.

## What the original changed between 2.0.0 and the base of this fork

The entries above start at the fork's base, the original's `master` of 2020. A game that comes from the release 2.0.0 of 2016 also meets what
the original changed in between. Found by running one host on both ([upgrading.md](upgrading.md),
`src/DevTools/Research/UpgradeFrom2`):

| 2.0.0 | Now |
|---|---|
| a fraction for an `int`, `long`, `byte` or another integral type of C# was cut off: 99.9 gave 99, 2.5 gave 2 | rounded, halves to the even number: 100 and 2 (3.5 gives 4). A Lua 5.5 script gets an error instead |
| a number outside the type wrapped: 300 for a `byte` gave 44, -1 for a `uint` 4294967295 | a script error, `cannot convert a number to a clr type System.Byte` |
| strings compared by the rules of the device's culture: `"Z" < "a"` was false, and a sorted list was `_x a A b B` | by their characters, as Lua does in the C locale: true, and `A B _x a b` |

**Affected:** scripts that give fractions to integers of C#, and scripts that sort or compare text. [upgrading.md](upgrading.md#two-converters-and-the-random-numbers-of-200)
has the converter that cuts a fraction off again, and the comparison of 2.0.0.
## A Lua 5.2 script writes a number with 14 digits, as Lua 5.2 does

**Before:** a number that is not whole became text with the fewest digits that read back as the same number: `100 * 1.1` was
`110.00000000000001`, `0.1 + 0.2` was `0.30000000000000004` and `1 / 3` was `0.3333333333333333`. MoonSharp 2.0.0 on Unity's Mono
printed `110` (15 digits at most), so a game that came from it saw new digits in its score lines and labels.

**After:** in a Lua 5.2 script such a number is written as Lua 5.2 writes it, with C's `%.14g`: `110`, `0.3`, `0.33333333333333`,
`2.5e-05`. That is the text of `tostring`, `..`, `print`, `string.format("%s")` and `%q`, `table.concat`, `io.write`, the number that
`tonumber(n, base)` reads, `DynValue.CastToString` and `ToPrintString`, and a number that a C# `string` parameter takes. The digits are made
from the exact value of the number and rounded half to even, so they are the same on .NET, Mono, IL2CPP and in a browser.

| | Lua 5.2.4 | Before | After |
|---|---|---|---|
| `100 * 1.1` | `110` | `110.00000000000001` | `110` |
| `1 / 3` | `0.33333333333333` | `0.3333333333333333` | `0.33333333333333` |
| `2^53`, `1e15`, `123456789012345` | `9.007199254741e+15`, `1e+15`, `1.2345678901234e+14` | all digits | all digits |
| `2^53 + 2`, `1e16` | `9.007199254741e+15`, `1e+16` | `9007199254740994`, `10000000000000000` | `9.007199254741e+15`, `1e+16` |
| `2^63` | `9.2233720368548e+18` | `9.223372036854776e+18` | `9.2233720368548e+18` |
| `5e-324` | `4.9406564584125e-324` | `5e-324` | `4.9406564584125e-324` |

What stays: a whole number up to 2^53 keeps all its digits, where Lua 5.2 goes to an exponent from `1e+15` on, so an id or an amount
that a double holds exactly is never cut. `json.serialize`, `Table.Serialize`, `DynValue.ToString` and the debuggers keep the digits that
read back (`110.00000000000001`). `string.format("%.17g", x)` gives every digit to a script that wants them. A Lua 5.5 script writes what
Lua 5.5.1 writes, as before (`110.00000000000001`, `0.1`, `1e+15`).

**Affected:** Lua 5.2 scripts and hosts that compare or store the text of a number that is not whole, and scripts that turn such a text
back into a number: `tonumber(tostring(x))` is no longer always `x` (it is not in Lua 5.2 either). Send a number as a number, as JSON, or
with `%.17g`. Whole numbers above 2^53, which a double holds only in steps, show 14 digits and an exponent.

## On Mono a number has the digits that .NET writes

**Before:** the digits of a float in a Lua 5.5 script, and the shortest digits of `DynValue.ToString`, `json.serialize` and the hosts'
JSON, came from the runtime's formatter and were checked with its parser. Mono rounds a tie at the seventeenth digit away from zero and
misreads numbers below 2.2e-308, so on Mono and in Unity about one number in a hundred of a wide sample had other digits than on .NET:
`-1207630610.6445313` for `-1207630610.6445312` in a Lua 5.5 script, `5.000000000000002e+103` for `5.0000000000000016e+103` and
`4.99999999e-315` for `4.999999987e-315` as JSON. Some of those texts read back as another number.

**After:** the digits come from the exact value of the number by integer arithmetic, and whether a text reads back is decided the same
way. Every runtime writes what .NET wrote, and a Lua 5.5 script what Lua 5.5.1 writes
([research](research/2026-12-24-number-text.md#mono-wrote-other-digits)).

**Affected:** a host on Mono or Unity that stored or compared such a text with one made before; on .NET nothing changes.

## A debugger is asked for a pause less often

While a debugger is attached, the interpreter called `IDebugger.IsPauseRequested` before every instruction and ran the
script without fused instructions and without register code: 6 to 12 times the time, also with no client and no
breakpoint. Now it does that only while there is something to look for: until the first statement after the debugger
came, during a step, and while a pause is asked for. Otherwise the script runs as without a debugger, and
`IsPauseRequested` is called when a call of the host begins and every 10,000 instructions. A breakpoint is a trap in
the code of its function, which asks the debugger where a line of that function begins. Register code is not left for
a debugger that looks: it asks where each of its statements starts.

- An `IDebugger` that sets a flag of its own and answers it in `IsPauseRequested` still stops the script, but up to
  10,000 instructions later, or with the next call of the host. For a stop at the next statement it calls the new
  `DebugService.RequestPause()`, from any thread; it need not answer true in `IsPauseRequested` then. The debug server of
  the library does.
- A breakpoint counts when `DebugService.ResetBreakPoints` or a `DebuggerAction` sets it. One written directly into
  `SourceRef.Breakpoint` is hit only once one of the two has been called for that source afterwards, or the source was
  loaded afterwards. The field cannot tell the script: it is a public field since 2.0.0, which a compiled debugger
  writes as a field, and a `SourceRef` does not know its `Script`.
- A breakpoint that another thread sets while a script runs is hit from the script's next call of the host on, or up
  to 10,000 instructions later; one that is set during a stop, at once.
- A step stops where a statement starts. So a step out of a function, a step over its last line, and a step from a
  stop at an error go on at the next statement of the caller; they ended in the rest of the line that made the call.
  A step no longer stops at `repeat`, at `else`, at the `end` of an `if` or of a `do` block, or a second time on the
  line of a `for ... in` when its loop ends. It still stops at the `end` of a loop in each round, at `while` and
  `for ... in` in each round, at an `elseif` and at the `end` of a function. A debugger that steps by `SourceRef`, not by line, gets
  one stop for a statement, not one for each part of it.
- `else`, `repeat` and the `end` of an `if` or of a `do` block are no places for a breakpoint: their `SourceRef` has
  `CannotBreakpoint`, `DebugService.GetBreakpointLines` leaves their lines out, and `ResetBreakPoints` does not set
  one there. The VS Code server moves such a breakpoint to the next line with a statement, as it does from an empty
  line. A dump that was written before keeps these places.
- `global x` of Lua 5.5 without a value is no place for a breakpoint either: it only tells the compiler of a name, and a breakpoint there was
  taken but never hit.
- `DebuggerAction.ActionType.ByteCodeStepIn`, `ByteCodeStepOver` and `ByteCodeStepOut` are steps by statement
  (`StepIn`, `StepOver`, `StepOut`). Neither debug server sends them.
- A pause stops where the next statement starts, which can be one statement earlier than before.
- A function with a breakpoint counts more instructions for `InterruptHandler` than without, as every function did.
- The count that `ScriptOptions.InterruptHandler` gets is that of a script without a debugger while the debugger rests.

**Affected:** hosts with an `IDebugger` of their own. Scripts and the debug server: nothing but the speed.

## A stop holds until the host's call has returned

**Before:** when `ScriptOptions.InterruptHandler` returned true or `Script.TimeLimitMs` was over, the VM threw `ScriptInterruptedException`
once. A C# function between the script and the host, as in `try { f.Call(); } catch (Exception) { }`, could catch it, and the script went on. With a
handler that says it once, it went on for good.

**After:** the stop holds until the host's outermost call into the `Script` has returned. Whatever catches the exception, it is thrown
again at the next check: the next function that starts, the next call of the script from C#, the next resume of a coroutine and the next long library
step. That call ends with `ScriptInterruptedException` also when the C# function was the last thing in it, or asks to wait. C# `__close`
functions run as before. The next call from outside, and a coroutine that the host resumes, start anew.

**Affected:** hosts that caught `ScriptInterruptedException` inside a callback to stop only a part of a script. Run that part in a `Script` of its own.

## The limits see the time in C# functions

**Before:** the handler and the time limit were asked every 10,000 instructions or library steps. `for i = 1, 50 do slow() end` with a C#
function of 20 ms ran for a second under a limit of 100 ms.

**After:** they are asked as well when 10 ms or more have gone by between two looks at a clock, which the VM takes after calls of C#
functions, methods and properties: after each one while they are slow, after every fourth while they are fast. The handler gets **the count of its last call
again** then, 1 before the first, so a budget such as `n => n >= limit` stops a script at the same instruction as before. A single call of a C#
function is never cut short.

With a handler or a time limit a call of a C# function costs 5 to 10 ns more, of 60 to 120. Without one nothing changed that could be measured.

**Affected:** handlers that count how often they are called, or that expect a higher count each time.

## A script can go on after a recursion that ran out of memory

**Before:** under `Script.MemoryLimit` a `pcall` caught the "not enough memory" of a deep recursion, but the stacks that it had filled still counted.
With some limits (one in ten in a test) every allocation after it failed too, until the host's call returned.

**After:** the stacks are given back when the error is caught, as Lua does.

**Affected:** nobody who relied on it; such scripts work now.

## The parser takes three texts as Lua does

**Before:** `\n\r` was two line ends, `1.0local` was a number and a keyword in every script, and a second `)` after the parameters of a function was
skipped: `function f(a)) end` loaded. So was the second `|` of `|a| |b| a + b`, which did not load.

**After:** `\n\r` is one line end, as `\r\n` and `\r` are. In a Lua 5.5 script a letter, a `_` or a second dot right after a number is "malformed
number near '1.0l'", as Lua 5.5 says; so are `1e` and `0x`, which were other errors. A Lua 5.2 script still reads `1.0local`, because old minified
scripts have it. The second `)` is an error, "unexpected symbol near ')'", and a lambda can return a lambda.

**Affected:** Lua 5.5 scripts without a space after a number, scripts with a `)` too many, and line numbers in files with `\n\r`.

## A single assignment evaluates its target first

**Before:** the value came first, then the table and the key. `log[#log + 1] = sub()`, where `sub` adds an entry of its own, kept both entries;
`t[next()] = next()` wrote `t[2] = 1`; and `state.pos.x = move()`, where `move` puts another table into `state.pos`, wrote into the new table.

**After:** the order of Lua 5.2 and 5.5: the table, the key, the value. The second entry of `log` takes the place of the first, `t[1]` is 2 and the
old `pos` gets the `x`. When the table cannot be found the function is not called any more: `missing.pos.x = f()` fails before `f`. When it is found and is nil,
as in `missing.x = f()`, `f` still runs first. As in Lua, a local that is the table or the key is read last, so `t.x = f()` writes into the `t` that `f` leaves.

An indexer of C# with two arguments got both results of `f` in `u[f()] = value`. It gets the first one now, unless the value is a constant or a local variable
(`u[f()] = 1` is unchanged). Name them: `local x, y = f() u[x, y] = value`.

**Affected:** scripts written for MoonSharp whose value changes what the target reads: mostly functions that add to the same list. Take the value into a
local first: `local entry = sub() log[#log + 1] = entry`. Scripts that ran on real Lua get what they had there.

## A property of a userdata is one value

**Before:** a getter that returned a `DynValue` with several values gave all of them where a list ends (`return u.Both`, `f(u.Both)`, `{u.Both}`), and
one that returned `DynValue.Void` gave none. Only the stack engine did so, which [is gone](#the-stack-engine-is-gone); register code gave one value.

**After:** the first value, and nil for none, as each index in Lua.

**Affected:** properties and indexers that return a tuple. Make them a method.

## The accessors of a hidden property are hidden too

**Before:** `[MoonSharpHidden]` or `[MoonSharpHideMember]` on a property hid `player.Secret`, but `player:get_Secret()` and `player:set_Secret(x)` worked,
because the accessors are public methods. So did `add_X` and `remove_X` of a hidden event, and on an indexer the attribute did nothing: `player[1]` ran it.
It was so in 2.0.0, with every way to bind.

**After:** the accessors are hidden with their property, indexer or event. One that has `[MoonSharpVisible(true)]` itself stays.

**Affected:** scripts that called an accessor of a hidden member: "it has no public member of that name". Generated and hardwired bindings have to be made again.
The source generator does it with the next build; compile a finished DLL that has bindings again, and run Hardwire again. An old binding that still shows a hidden
accessor, or a method of Unity or Godot that [calls by a name](#scripts-do-not-see-what-unitys-classes-call-by-name), is refused when it is registered, with an
`InvalidOperationException` that names the type and the methods. One that shows nothing hidden works as before.

## Extension methods have the visibility of other methods

**Before:** `UserData.RegisterExtensionType` gave scripts every extension method of the class, also private and internal ones and those with `[MoonSharpHidden]`.

**After:** the public ones without `[MoonSharpHidden]`, and any with `[MoonSharpVisible(true)]`.

**Affected:** scripts that call an extension method that is not public. Make it public or mark it.

## Automatic registration leaves reflection out

**Before:** with `InteropRegistrationPolicy.Automatic`, or a policy of your own that allows a type, `player:GetType()` gave a script the `System.Type` as an
object. Its `Assembly` creates any object, and `MethodInfo.Invoke` calls anything, private methods too.

**After:** types, members, parameters, modules and assemblies (what implements `ICustomAttributeProvider`) are not registered by themselves. A `Type` becomes
the static members of the type, as without the policy, which also makes `Globals["Player"] = typeof(Player)` work there. The others are an error,
"it is not registered".

**Affected:** scripts that used reflection through that policy. To give it to scripts that you trust, register the types: `UserData.RegisterType(typeof(int).GetType())`.

## The time limit of the hosts covers compiling

**Before:** `timeLimitMs` of a `ScriptHost`, a worker, the browser package or Java began to stop things when Lua ran. The source that a host passed
to `run` or `validate` was compiled to its end first: 7 MB took 2.2 s under a limit of 100 ms. A call that the host made itself through
`ScriptHost.Script` was stopped by the clock of the last operation, so often at once.

**After:** compiling counts as part of the operation and stops with the same `interrupted` error, "time limit of 100 ms exceeded"; `chunk` and `line`
are `null`. `ScriptHost.TimeLimitMs` is the `TimeLimitMs` of its `Script`, so setting one sets the other, and each call through `Script` has that time for itself.

**Affected:** hosts that validate long sources under a short limit: validate in a context with a longer one, or with none for sources of your own.

## The Flash debugger is gone

**Before:** `MoonSharp.RemoteDebugger` (on NuGet `MoonSharp.Debugger`) served a debugger as a web page: `new RemoteDebuggerService()`, `Attach`, and
`HttpUrlStringLocalHost` for the browser. The page is a Flash file, which no browser has run since 2021.

**After:** the project, its DLL and its public types are gone. `MoonSharp.VsCodeDebugger` is the debugger of the library: breakpoints, steps, variables and watches
in Visual Studio Code, or in any other client of the Debug Adapter Protocol.

```csharp
using MoonSharp.Interpreter;
using MoonSharp.VsCodeDebugger;

var script = new Script();

// Before:
//   var debugger = new RemoteDebuggerService();
//   debugger.Attach(script, "game logic", false);
//   Process.Start(debugger.HttpUrlStringLocalHost);
var debugger = new MoonSharpVsCodeDebugServer(41912).Start();
debugger.AttachToScript(script, "game logic");    // before the script loads its files
// ...
debugger.Dispose();
```

Then attach from the editor ([debugging.md](debugging.md)). `Attach` with `false` as its last argument stopped the script at its first statement until the page said
"run". The new server lets it run: set a breakpoint, or wait for the client before you start the script.

The command `!debug` of the program `moonsharp` starts this server and says at which port. It opened the page.

`IDebugger`, `DebugService` and `Script.AttachDebugger`, for a debugger of your own, are as they were. The old `MoonSharp.Debugger` package does not
load beside this library: its class lacks a member that `IDebugger` has now.

**Affected:** hosts that start the web page.

## Build symbols that are gone

**Before:** whoever compiled the sources could set `USE_DYNAMIC_STACKS`, for stacks that grow in place of stacks of a fixed size.

**After:** the symbol does nothing, and its class is gone. The stacks of the library start small and grow by themselves. The library did not
compile with the symbol any more.

Other symbols that no supported version of Unity and no build of the library sets do nothing now, too: `ENABLE_DOTNET`, `NETSTANDARD1_6`,
`UNITY_5`, `DEBUG_OVERLOAD_RESOLVER`, and those of old consoles and phones in the name that `GetPlatformName()` returns.

**Affected:** builds of the sources that set one of them. Take it out.

## On Mono a numeral is the nearest number

**Before:** `tonumber`, a number in the source and `json.parse` read a numeral with a point or an exponent with the runtime's `double.Parse`.
Mono's gives the double beside the nearest one for about one numeral in 2,800 of a sample with up to 12 digits: `110.12220224` was
`110.12220224000001` with `%.17g`.

**After:** a numeral of up to 15 digits whose power of ten is within 22 is one exact division or multiplication, so it is the
nearest double on every runtime, as in Lua. Longer ones go to the runtime as before.

**Affected:** a host on Mono (the Unity editor too) that compares such a number, or a checksum of it, with one computed before. On .NET
nothing changes.

## A load makes register code alone, and a dump holds nothing else

**Before:** a load compiled each function to stack code and then to register code, and kept both. A dump held both.

**After:** a script compiles to register code alone, and its dumps hold that alone. For 197 files with
455,000 characters (.NET 10, x64) a load from source takes 23 ms, not 51, and one from dumps 12, not 25; the code that stays takes 5.0 MB, not 10.5,
and the dumps 505 KB, not 908.

**Affected:**

- **Stored bytecode.** Every dump of before is refused: "bad binary format (the chunk was made by another version of MoonSharp: make this bytecode again
  with this version)".
- **Limits.** A load counts less work for `InterruptHandler`, for an instruction limit and for a memory limit, because it does less.
  `Script.MeasureMemory` counts less for code: 192 bytes for `a = 1`, with the cache that the name gets when it runs.
- **The text of a refusal.** A dump that is cut is "bad binary format (the chunk ends too early)", one whose bytes cannot be read, or that is no
  Base64, "bad binary format (the chunk is damaged)". They were texts of .NET, and others on Mono and IL2CPP.
- **A debugger of your own.** `IDebugger.SetByteCode` gets one line for each instruction of register code, `GetAction` a line of that text in `ip`.
  After a block `do local a ... end` whose last statement is a label, `a` can show once more,
  at the first statement of a `repeat` that follows.
- **Numbers of instructions.** `InterpreterException.InstructionPtr` is -1 for an error in register code. `Closure.EntryPointByteCodeLocation` and
  `WatchItem.Address` count the functions of a chunk from 6 on. They were addresses in stack code.
- **A statement whose first part is a function,** as `function t.f(a)` or `for k, v in function(s, c) ... end do`, has its own position when a debugger
  stops there. It had that of the function's parameters, and such a loop stopped twice, the first time there.
- **A stack overflow while a chunk is entered** has the position of the call, as in Lua. It was that of the chunk's first statement.

## The stack engine is gone

**Before:** `ScriptOptions.RegisterVm = false`, for a script or in `Script.DefaultOptions`, ran scripts on the engine of MoonSharp 2 and 3, as
stack code.

**After:** every script runs as [register code](register-code.md), as it did by default. The option stays for one version, `[Obsolete]`, and only
says what happened. An IL2CPP game downloads about 90 KB less (ARM64, High stripping).

**Affected:** hosts that turned register code off. What to do:

- **Take the line `RegisterVm = false` out.** It is a `NotSupportedException` with that advice now, so that no game runs for months on something else
  than its author chose. `RegisterVm = true` does nothing; take it out too.
- **Make stored bytecode again** that such a script wrote. It is refused: "bad binary format (the chunk has no register code: make this
  bytecode again with this version)", and `Script.CanLoadDump` is false.
- **Look at limits that count.** A loop counts about half the instructions for `InterruptHandler`, for an instruction limit and for
  `Coroutine.AutoYieldCounter`, so a budget lasts longer, and code takes less of a memory limit. So does a call that waits, also in a script that ran as register
  code before: 64 bytes, not 72. What else such a script can notice is the list in
  [Scripts run as register code](#scripts-run-as-register-code).
- **The environment variable `REGISTER_VM=0`** of this repository's test runners and of `moonsharp-host` ends them with a message. Take it out.
- **Tell us** if a script ran on the old engine because it behaves differently on the new one: that is a bug here.

**Affected without the option:** a source with a function that needs more than 16,000 registers, one for each local in all its blocks and for each value
that waits, such as the arguments of one call. It ran as stack code, and is the syntax error "function or expression needs too many registers" now, as
in Lua, which ends at 255. Put such values into a table, whose constructor can have any length.

## A named field after a call or `...` cuts it to one value in Lua 5.5

**Before:** `{f(), x = 1}` and `{..., n = select("#", ...)}` kept all the values of `f()` and of `...`, in every version of the language.

**After:** a Lua 5.5 script gets one value there, as in Lua: only the last field of a constructor can give several. A Lua 5.2 script keeps all of them.

**Affected:** Lua 5.5 scripts with a call or `...` as the last value of a list and a named field after it. There is no error, the other values are
missing. Put the call last, `{x = 1, f()}`, or use `table.pack(...)`, which has `n`. Bytecode that an earlier build made keeps the old result.

## In Play mode a script is loaded so that it can change

**Before:** the Unity editor read a changed script in the next Play session.

**After:** the package sets `Script.DefaultOptions.HotReload` when Play mode starts, and a `.lua` file that you save goes on in the running game
([script-reload.md](script-reload.md)). Outside of the editor the option is false, and nothing changes.

**Affected:** only what looks at the local variables at the top of a file, in Play mode: an error says "upvalue 'speed'" where it said "local 'speed'",
`debug.getlocal` does not list them, a debugger shows them among the upvalues, and they live as long as the script does. As with any upvalue in Lua, `t[i], n = f(), 1`
reads such a variable when its turn comes. The menu item MoonSharp > Reload Scripts in Play Mode, or `HotReload = false` in your code, turns it off.

## `Script.RecycleCoroutine` is obsolete

**Before:** `script.RecycleCoroutine(dead, function)` made a coroutine from the buffers of a dead one. MoonSharp 2.0.0 did not have it.

**After:** the same, with the warning CS0618, and so has `Coroutine.CoroutineType.Recycled`. Both go in a later version: they promise that a coroutine has
such buffers.

**Affected:** hosts that call it. Call `script.CreateCoroutine(function)`.
