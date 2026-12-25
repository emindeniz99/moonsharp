# Debugging scripts

`MoonSharp.VsCodeDebugger` is a debug server for the scripts of a host application. It speaks the
[Debug Adapter Protocol](https://microsoft.github.io/debug-adapter-protocol/) over TCP on
127.0.0.1, so Visual Studio Code and any other client of the protocol can attach to it.

## In the host

Reference the `MoonSharp.VsCodeDebugger` project, or in Unity the package
`org.moonsharp.debugger.vscode`:

```csharp
using MoonSharp.Interpreter;
using MoonSharp.VsCodeDebugger;

var server = new MoonSharpVsCodeDebugServer(41912).Start();

var script = new Script();
server.AttachToScript(script, "game logic"); // the name that the client shows
script.DoFile("scripts/main.lua");

server.Dispose(); // when the host ends; a stopped script goes on
```

- Attach a script before it loads its files. Each attached script is a thread of its own in the
  client: it stops and runs on its own.
- The client finds a file by the name its chunk was loaded with. When that name is not a path, pass
  a third argument that gives the path: `AttachToScript(script, name, source => path)`. `@` in front of
  the name of a file, as Lua writes it, does not count.
- A stopped script blocks the thread that called it. In Unity that is the main thread, so the editor
  or player does not respond until the script goes on, and play mode cannot be left: continue in VS Code
  first. A time limit (`TimeLimitMs`, or one in `InterruptHandler`) keeps counting.
- During a step, and in a function with a breakpoint, an attached script counts more instructions than without a
  debugger, so an instruction limit can stop it earlier.
- `ReplaceAttachedScript(old, new)` keeps the thread for a new `Script`, for example after a
  hot reload. `Detach(script)` ends debugging and lets the script go on.
- An attached script runs as fast as without a debugger while there is nothing to look for: no client, or a
  client that waits for a breakpoint or an error. A breakpoint is a mark in the code of its function: that function
  takes four to six times as long while it has one, the others do not. During a step, and from a pause to its stop,
  the debugger is asked where each statement starts: a step over a long call takes about three times as long as the
  call alone. The functions that run at that moment go on as they were.
- While the server reads a request, a running script waits for it, 20 ms at most: with IL2CPP a script that allocates without a pause
  would keep the server's thread from its turn for seconds.
- The server lets anyone on the machine read and change the scripts. Leave it out of the builds you ship;
  [in Unity](#in-unity) it is out by itself.

## In Unity

**The server is in the editor and in development builds. A release build does not have it**, at any stripping level: the class is there, so
your code compiles, but its members do nothing, no port is opened and `Start` says so once in the log. You need no `#if`. To debug a
release build, add `MOONSHARP_DEBUG_SERVER` to Project Settings > Player > Scripting Define Symbols, and take it out again before you ship.
A project that has `MoonSharp.VsCodeDebugger.dll` in place of the package has the server in every build.

This component starts the server with the first script and frees the port at the end. Copy it if you like, add it to an object that
lives as long as the scripts, and call `Attach` before the script loads its files:

```csharp
using MoonSharp.Interpreter;
using UnityEngine;

public class ScriptDebugging : MonoBehaviour
{
    MoonSharp.VsCodeDebugger.MoonSharpVsCodeDebugServer server;

    public void Attach(Script script, string name)
    {
        if (server == null)
            server = new MoonSharp.VsCodeDebugger.MoonSharpVsCodeDebugServer(41912).Start();

        server.AttachToScript(script, name);
    }

    // Also when play mode ends: else the port stays taken while Domain Reload is off.
    void OnDestroy()
    {
        if (server != null)
            server.Dispose();
    }
}
```

**On an Android phone** make a development build, connect the cable and forward the port, `adb forward tcp:41912 tcp:41912`. Then
attach as on the computer.

Nobody has run this in Unity yet.

## In Visual Studio Code

Build the extension in `src/moonsharp-vscode-debug` (`npm install`, `npm run package:vsix`), install
the `.vsix` file and add this to `.vscode/launch.json`:

```json
{
  "version": "0.2.0",
  "configurations": [
    {
      "name": "Attach to MoonSharp",
      "type": "moonsharp-lua",
      "request": "attach",
      "debugServer": 41912,
      "path": "${workspaceFolder}",
      "stopOnEntry": false
    }
  ]
}
```

| Setting | Meaning |
|---|---|
| `debugServer` | The port of the server |
| `path` | The folder that relative chunk names start from. Without it, the host's current folder |
| `stopOnEntry` | `true` (the default) stops a script that has not run since it was attached at its first statement |

In Unity, the default loader knows scripts by file name only. Set `path` to their folder,
`${workspaceFolder}/Assets/Resources/MoonSharp/Scripts`, and load them with the extension, `DoFile("main.lua")`: a chunk
named `main` is no file to VS Code. [In Unity](#in-unity) has the rest.

### Scripts with Luau's syntax

When the host turns on [Luau's syntax](lua-differences.md#luaus-syntax-as-an-option), VS Code's Lua mode marks `+=`,
`continue` and types as errors, and so does lua-language-server. Install an extension that knows the language `luau`, such
as [Luau Language Server](https://marketplace.visualstudio.com/items?itemName=JohnnyMorganz.luau-lsp), and give the
scripts that mode in `.vscode/settings.json`:

```json
{
  "files.associations": { "**/scripts/**/*.lua": "luau" },
  "luau-lsp.platform.type": "standard"
}
```

Files that end in `.luau` have it already. Breakpoints work in both modes, with an extension built from this version. Watches
and conditions can use the syntax too, for example `` `{x // 2}` ``. That extension's own check knows Luau's library, not the
functions of your host. Nobody has run this in VS Code yet.

## Other clients

Connect to the port with TCP and send `initialize`, then `attach` with `path` and `stopOnEntry` as
arguments. There is no program to start: `launch` does the same as `attach`. One client can be
connected at a time. When it leaves, or its connection breaks, its breakpoints are gone and
stopped scripts go on. A client that hangs is dropped when it has read nothing for 10 seconds;
until then a script that sends it something, such as a log message, waits.

## What works

- Breakpoints by line, with a condition, a hit count (`5` means from the fifth time on; `==`, `>`,
  `<`, `>=`, `<=` and `%` work too) or a log message with `{expressions}`. One on a line without code
  moves to the next line that has some. One in a file that is not loaded yet waits for it. One on the
  line of a function stops at the first statement of each call, and where the function is created.
  A chunk loaded from bytecode can have breakpoints too, unless it was dumped without source locations.
- Stops on errors: those that no `pcall`, `xpcall` or `coroutine.resume` catches, or all. An exception that a C#
  function throws, a `NullReferenceException` for example, is one that nothing in the script catches: the stop is at
  the line that called the function, and the exception then goes on to the host.
- Step over, into and out, also across coroutines; pause.
- Locals, upvalues, globals and table fields, which can be changed while the script is stopped.
- Lua 5.5: `5` and `5.0` are shown apart, with `integer` or `float` as the type. Watches, conditions and log messages compute
  as the script does, with `//`, `&`, `|`, `~`, `<<`, `>>` and integers that wrap around. `<const>` and `<close>` variables are
  among the locals. A breakpoint in a `__close` handler stops, and below it the call stack shows the line that ends the scope.

## Limits

- Watches, conditions and new values are expressions that call no functions, run no metamethods and
  read no members of C# objects.
- In a coroutine the call stack shows the frames of that coroutine only.
- "All errors" does not see an error that a C# function raises directly under `pcall`, as in
  `pcall(error, "x")`.
- The client gets the first 10,000 characters of a value, 1,000 when it is a field of an opened table, and the first
  10,000 fields. `#t` and `t[15000]` in a watch still see all of it.
- A step stops where a statement starts, as Lua's own line hook does: also at the `end` of a loop in each round, at
  `while` and `for ... in` again in each round, at an `elseif` and at the `end` of a function. It does not stop in
  the rest of a line after a call in it has returned, so a step out of a function, or over the last line of one, stops
  at the next line of the caller. `repeat`, `else` and the `end` of an `if` or of a `do` block are no places to stop
  either, nor is `global x` of Lua 5.5 without a value: a breakpoint on such a line moves to the next line where a statement starts, as one on an
  empty line does.
- A breakpoint with a condition computes the condition each time its line begins, which takes about a microsecond:
  a short loop with one takes 40 to 60 times as long.
- Source maps are not supported.
