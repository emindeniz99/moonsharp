# A script that waits for C#

A C# function that returns a task is a call like any other for a script. The script stops in that line, the game's frame
goes on, and the script continues with the result when the task is done. Nothing blocks and no thread is added.

```lua
local text = web:Get("https://example.com/news")   -- waits here
show(text)
```

**In an IL2CPP player generate the bindings of types whose methods return `ValueTask`, UniTask or `Awaitable`**
([source-generator.md](source-generator.md)). By reflection only `Task` and `Task<T>` are safe there: code stripping
removes what reflection needs of the others, at every stripping level for `ValueTask`, and the call is then an error
that says so ([In a player](#in-a-player)).

The design, with the reasons, is in [research/2026-12-24-await.md](research/2026-12-24-await.md).

## C#: a method that returns a task

Register the type as any other ([registration.md](registration.md)). A method whose declared return type is `Task`,
`Task<T>`, `ValueTask`, `ValueTask<T>`, Unity's `Awaitable`, UniTask or any other type that C# can `await` waits. The
interpreter has no reference to these types: it looks for `GetAwaiter()`, once, when the type is registered. The
[source generator](source-generator.md) writes the same as typed C#, without reflection.

```csharp
using System.Threading.Tasks;

UserData.RegisterType<Web>();

var script = new Script();
script.Globals["web"] = new Web();

DynValue length = await script.DoStringAsync(@"
    local text = web:Get('https://example.com/news')
    return #text");

Console.WriteLine(length.Number);   // 32

public class Web
{
    public async Task<string> Get(string url)
    {
        await Task.Delay(50);       // a request, a file, an asset bundle
        return "news of " + url;
    }
}
```

A callback asks for the wait itself, with `context.Await`:

```csharp
using System.Threading.Tasks;

var script = new Script();

script.Globals["wait"] = DynValue.NewCallback((context, args) =>
    context.Await(Task.Delay((int)(args[0].Number * 1000))));

await script.DoStringAsync("wait(0.05) print('later')");
```

`context.Await` takes a `Task`, a `Task<T>` or a `ScriptAwaitable`. `ScriptAwaitable.Create(isCompleted, onCompleted,
getResult)` makes one from three delegates, for work that is no task.

- **Typed Lua** ([luacats.md](luacats.md)): the definitions declare such a method with the result, `number` for
  `Task<int>`, and a note that it waits.
- **A task that is done already** is no wait: the call returns its result like any call, in the same frame and without
  garbage.
- **A task that fails** is an error of the script in that line, with the message of the exception. `pcall` catches it.
  The message is the one that the same function gives when it throws at once: with the position of the call,
  `script.lua:(3,13-28): `, when the script calls it, and without one in `pcall(wait, 2)`.
- **A task as a value** (in a property, in a table, as an argument) is not waited for. Only what a call returns is.
- **The result is converted as the result of any call**: a `Task<int>` gives an integer in a Lua 5.5 script and a float
  in a Lua 5.2 script ([MIGRATING.md](MIGRATING.md#c-and-the-integers-of-lua-55)).

## The host: three ways to run a script that waits

```csharp
using System.Threading;
using System.Threading.Tasks;

var script = new Script();
script.Globals["wait"] = DynValue.NewCallback((context, args) => context.Await(Task.Delay(20)));
DynValue function = script.DoString("return function(n) wait() return n * 2 end");
var stop = new CancellationTokenSource();

// 1. A whole file or text.
await script.DoStringAsync("wait()", null, "start.lua", stop.Token);

// 2. One function.
DynValue six = await function.Function.CallAsync(stop.Token, 3);

// 3. A coroutine that the game's own loop resumes, without tasks on the host's side.
Coroutine coroutine = script.CreateCoroutine(function).Coroutine;
DynValue result = coroutine.Resume(4);

while (coroutine.Awaited != null)       // in a game: once in each frame
{
    if (coroutine.Awaited.IsCompleted)
        result = coroutine.Resume();
    else
        Thread.Sleep(1);
}

Console.WriteLine(six.Number + " " + result.Number);   // 6 8
```

- **Where it runs.** `DoStringAsync` and `CallAsync` start the script on the thread that calls them and run it to its
  first wait before they return. With a `SynchronizationContext` (Unity's main thread has one) the script continues on
  that thread: in the same frame when the task completes there, as `Awaitable` and UniTask do, and in the next update
  when it completes on another thread. Without one (a console program, a server) it continues where the task completed,
  as `await` does in C#. Until the task of the call is done, nothing else may use the `Script`.
- **Stopping.** Cancelling the token while the script waits ends the call at once with an `OperationCanceledException`.
  **No Lua code runs after that**: no `pcall` handler, no cleanup that the script meant to do after the call, no
  `__close` written in Lua. What must be closed belongs to C# ([below](#variables-to-be-closed-lua-55)). The coroutine is dead and stays dead. The C# work is not stopped: give it the same token.
  When it is done after all, its result is taken and dropped, and an exception of it goes to nobody.
  Without a driver, `coroutine.Abandon()` does the same.
- **One owner.** A coroutine that `CallAsync` or `ResumeAsync` drives is not the host's to resume until their task is
  done. Several calls of one `Script` may wait at the same time, each with its own limits count; they continue one after
  the other on the context's thread. Without a `SynchronizationContext` two of them can complete on two threads at once,
  which a `Script` does not allow: give such a host a context, or one waiting call at a time.
- **Work that never completes** keeps the script waiting, and through its continuation keeps it in memory. Cancel it.
  A `Script` has no `Dispose`: a call that waits ends with its token.
- **Limits.** A wait runs no instruction. The instruction count that `ScriptOptions.InterruptHandler` gets goes on after a
  wait, so one budget covers the whole call. A handler that stops a script by the clock must not count the time of a wait.
- **A plain `script.Call` or `DoString` cannot wait.** A function that would wait there gives "attempt to wait for a
  task in a call that cannot wait (use CallAsync or a coroutine)".

## Where a script cannot wait

Where C# code is between the script and the function that waits, the error is "attempt to wait for a task across a
CLR-call boundary": in the comparison function of `table.sort`, in the function of `string.gsub`, in a function that a
C# callback calls with `script.Call`, in a Lua function called as a C# delegate, and in the `Continuation` or the
`ErrorHandler` of a callback's `TailCallData`. `pcall`, metamethods and `tostring` can wait. The message handler of
`xpcall` cannot, as it cannot yield in Lua: the result is `false, "error in error handling"`.

A coroutine that a script resumes waits only when that script can wait. In a scheduler written in Lua that the game
calls with a plain call in each frame ([frames.md](frames.md)), a coroutine that calls a method which returns a task
gets the error "attempt to wait for a task in a coroutine that was resumed in a call that cannot wait (use CallAsync
for that call)" in its own line, where its `pcall` catches it. The scheduler's `coroutine.resume` returns `false` and
the message, and the other coroutines go on.

`coroutine.yield` directly in a function that `CallAsync` runs has nobody to yield to and is the error "attempt to yield
from outside a coroutine", which names the two ways out: inside a coroutine that the script made (`coroutine.wrap`) a
yield works as always, and `ResumeAsync` returns what a coroutine yields.

A method that returns a task always waits. To give a script the task itself, declare the method's return type as
`object` and register the task's type, or put the task into a type of your own.

## Several scripts that wait side by side

A coroutine that waits inside `coroutine.resume` or a function of `coroutine.wrap` makes the resuming script wait too,
and `resume` returns what it would have returned without the wait: a coroutine never gets a value that it did not yield.
The price: **a scheduler written in Lua stands still while one of its coroutines waits.** Nothing is wrong and nothing
is reported; the loop that resumes the others simply does not come back until the work is done.

Let C# start what must run side by side. Each `CallAsync` has its own coroutine, and all of them may wait at once:

```csharp
using System.Threading.Tasks;

var script = new Script();
var running = new List<Task>();

script.Globals["wait"] = DynValue.NewCallback((context, args) => context.Await(Task.Delay((int)args[0].Number)));
script.Globals["start"] = DynValue.NewCallback((context, args) =>
{
    running.Add(args[0].Function.CallAsync());   // runs to its first wait, then returns
    return DynValue.Void;
});

script.DoString(@"
    start(function() wait(300) print('slow') end)
    start(function() wait(20) print('fast') end)
    print('both started')");

await Task.WhenAll(running);   // both started, fast, slow
```

A scheduler in Lua that only waits for frames or for seconds needs none of this: it yields with `coroutine.yield`, as
in [frame-garbage.md](frame-garbage.md), and no task is involved.

## Variables to be closed (Lua 5.5)

A `local x <close>` and the closing value of a generic `for` work across a wait as they do across a yield. Nothing is
closed while the script waits; the variable is closed when its scope ends afterwards, also when the task fails, and
then its `__close` gets the error.

```csharp
using System.Threading.Tasks;

var script = new Script();
script.Options.DebugPrint = Console.WriteLine;
script.Globals["wait"] = DynValue.NewCallback((context, args) => context.Await(Task.Delay(20)));

await script.DoStringAsync(@"
    local function door(name)
        return setmetatable({}, { __close = function() print(name .. ' closed') end })
    end

    do
        local d <close> = door('door')
        wait()
        print('waited')
    end
    print('after')");   // waited, door closed, after
```

- **A `__close` cannot wait**, as it cannot yield in this interpreter: it gets the error "attempt to wait for a task
  across a CLR-call boundary". Do the work that waits before the scope ends.
- **A cancel, and `coroutine.Abandon()`,** run no Lua code, so a `__close` that is a Lua function is not called and its
  variable counts as closed. A `__close` that is a C# function is the host's own clean-up and is called, the last
  declared first and the coroutines that wait with the call before it, on the thread that cancels, with the text of an `OperationCanceledException` as the error. A lock or
  a file that must not stay open when a call is cancelled belongs in such a value.
- **`coroutine.close(co)`** of a coroutine that waits for C# work closes its variables, Lua handlers included, and
  leaves it dead. The work is not stopped. A script that waits with that coroutine, inside `coroutine.resume(co)`,
  continues when the work is done and gets `false, "cannot resume dead coroutine"`.
- **`for page in coroutine.wrap(f), nil, nil, closer do`**: the iterator may wait in every round, and the closing value
  is closed when the loop ends or is left with `break`.

## Unity and IL2CPP

Everything runs on the main thread. The sample "A script that waits" of the package loads a text in the background, shows
it and counts down, with `Awaitable` from Unity 2023.1 on and a task before that.

### An object that is destroyed while its script waits

Give the call a token and cancel it in `OnDestroy`. The script then stops where it waits and never runs again, and
the `await` in your method throws an `OperationCanceledException`: catch it there. Without the token the script goes on
when the task is done, after its object is gone, and its next call into Unity fails as a script error. Without the
`catch`, Unity logs the exception of an `async void` method as unhandled.

```csharp
using System;
using System.Threading;
using System.Threading.Tasks;
using MoonSharp.Interpreter;
using UnityEngine;

public class Shop : MonoBehaviour
{
    readonly CancellationTokenSource destroyed = new CancellationTokenSource();

    async void Start()
    {
        var script = new Script();
        script.Globals["wait"] = DynValue.NewCallback((context, args) => context.Await(Task.Delay(1000)));

        try
        {
            await script.DoStringAsync("wait() print('a second later')", null, "shop.lua", destroyed.Token);
        }
        catch (OperationCanceledException)
        {
            // Destroyed while the script waited: nothing of the script ran after that.
        }
        catch (InterpreterException e)
        {
            Debug.LogError(e.DecoratedMessage ?? e.Message, this);
        }
    }

    void OnDestroy()
    {
        destroyed.Cancel();
    }
}
```

From Unity 2022.2 on, `destroyCancellationToken` of the `MonoBehaviour` is such a token without the field and without
`OnDestroy`.

### In a player

Use the source generator in a player ([unity-setup.md](unity-setup.md)): it compiles `GetAwaiter()`, `IsCompleted` and
`GetResult()` ahead of time for the type that your method returns. By reflection `Task` and `Task<T>` work as they are.
Another awaitable (`ValueTask<int>`, `Awaitable`, UniTask) is found by reflection only when its `GetAwaiter` survived
code stripping, and **in an IL2CPP player a `ValueTask<T>` of the framework does not survive it at any level**: the
linker always strips the framework, also at Minimal. The call is then the error "Loader.Get returns
...ValueTask`1[System.Int32], whose GetAwaiter was removed by code stripping: use generated bindings
([MoonSharpUserData] with the source generator), return a Task, or keep the type in link.xml".

| Method registered by reflection returns | Stripping level High | Minimal |
|---|---|---|
| `Task<int>` | works | works |
| `ValueTask<int>` | the error above | the error above |
| an awaitable of the game's own assembly | the error above | works |

Measured with Unity's linker and il2cpp of 2021.3.45f2, 2022.3.62f3 and 6000.0.85f1 on Linux x64, without the engine;
Low and Medium, the repair by link.xml and generated bindings were not tried there. NativeAOT removes the method too,
even when C# code of the program awaits the same type (`ValueTaskTests`; there `[DynamicDependency]` on one
`ValueTask<T>` keeps it for all). By reflection each call also boxes the awaiter. A `GetAwaiter` that
is an extension method (Unity's `AsyncOperation`) is not found, by reflection or by the generator: return a task or an
`Awaitable` from a method of your own.

## Cost

| | Garbage (64-bit .NET) |
|---|---|
| A call that does not return a task | as before; a method that cannot wait runs the code it ran before |
| A task that is done already | none beyond the task itself (the result of `Task<T>` with a number, string or bool; boxed for another `T` by reflection) |
| A wait | 80 bytes for the request, and whatever the task itself needs |
| `CallAsync` that never waits | a finished task |
| `CallAsync` that waits | one driver and one task for the call, however often it waits |

The instruction loop has no new instruction and no new check per instruction. Measured with
`AwaitInteropTests.ATaskThatIsDoneMakesNoGarbage` and `AWaitMakesOneRequest`.
