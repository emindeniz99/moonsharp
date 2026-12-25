# A changed script goes on in the running game

You change `speed = 5` to `7` in `enemy.lua` and save. The enemies on the screen are faster, the wave and the score stay, and you do not
leave Play mode.

**State: the design, being built on `feat/script-reload`.** What is not there yet is marked.

```csharp
script.Options.HotReload = true;                       // before the first file is loaded
script.DoFile("main.lua");
...
ScriptReload result = script.Reload("enemy.lua");      // between two frames: asks the script loader for the text again
ScriptReload other = script.Reload("enemy.lua", text); // or with a text that you have
```

In the Unity editor a saved `.lua` file does this by itself in Play mode.

## The rule

**The game is as if the new text had been there from the start, but for what it has done since.** So a reload does not run the file
again. It compares the two texts, statement by statement at the top of the file, without comments and spaces:

| In the new text | What happens |
|---|---|
| The body of a function has changed | Each function made from the old text goes on with the new body: in a table, in a metatable, as a callback, as a C# delegate or event handler. It is the same function as before (`==`), with the variables it had |
| A statement is as before, or only functions in it have changed | It does not run. `local enemies = {}` keeps its enemies, `on_hit(function() ... end)` is not registered twice |
| A statement is new or has changed | It runs: `local speed = 7`, `Enemy.range = 3`, `spawn("boss")` |
| A table that is written out has changed, `local Enemy = { speed = 7, hp = 100 }` | It stays the same table, which others hold. Only the fields whose text has changed are set, one that is gone from the text is removed, also in tables inside it. The same in `return { ... }` and `setmetatable({ ... }, ...)` |
| A variable is computed from one that changed, `local fast = speed * 2` | It is computed again, when that calls nothing and nothing else in the file sets the variable |
| `local Enemy = class(Base)` has changed, so `Enemy` is another object | What the file does with `Enemy` at the top runs again. Objects of the old one keep the old one |
| A function is gone from the text | It is taken out of its table or global, if it is still there |

## What stays

- **Variables at the top of the file**, also for a function that is new or that did not use them before.
- **Tables, objects, metatables**, whoever holds them. Other modules see the change through the table that `require` gave them.
- **Coroutines that wait.** The function that is running in one ends with its old body; what it calls is new. A loop
  `while true do step() coroutine.yield() end` so gets a new `step` in the next round, and its own change only when it starts again.
- **Timers, delegates and events** go on and call the new body.

## When the new text is wrong

A syntax error, or an error of a statement that runs, is an exception of `Reload`, and **the old text goes on**: functions and variables of
the file are as they were. What a statement before the error did to something else, such as a table or a C# object, stays done. The next
`Reload` compares with the old text again, so everything that changed is tried again.

## What cannot work

`ScriptReload.Kept` says each of these in words, with the line, and the Unity Console shows them:

- A function wants a variable of the function around it that its old body did not use: nobody kept the value. It keeps its old body until
  it is made again.
- A function whose successor is not clear, such as one of two without a name when a third has come. The same.
- A statement that did something and is gone: what it did stays.
- A value that another file copied, `local speed = Enemy.speed`, stays there.

And with an exception that says so:

- **Bytecode has no text to compare**: "enemy.lua was loaded from bytecode, which cannot be reloaded: load the source".
- A file loaded before `HotReload` was set, or one that was never loaded.
- While the script runs: call it between two frames, not from a function that a script calls.
- A `goto` label at the top of a file: such a file is loaded as without the option.

A file that is loaded twice is two files: `Reload` changes each. One chunk that is called several times (`loadfile` once, then many calls) keeps
the variables of each call; a function that asks for a variable it did not use before keeps its old body there.

## What it costs

Without the option: nothing, and no call is slower with it. With it, a variable at the top of a file is a captured one for the
top itself, and each function and each coroutine that a script makes is written down in a list of weak references. A player in Unity that is no development build does not have the code:
there `Reload` is an exception that names the define `MOONSHARP_HOT_RELOAD`, which brings it back, as with the [debug server](debugging.md#in-unity).

## Compared

| | How it does it | The difference |
|---|---|---|
| [lume.hotswap](https://github.com/rxi/lume), with [lurker](https://github.com/rxi/lurker) for LÖVE | Runs the whole file again, then puts the new fields into the old tables | What the top does, it does twice; a variable at the top starts anew |
| [hotfix](https://github.com/jinq0123/hotfix), [silly](https://findstr.github.io/silly/en/reference/patch.html) | Run the new file and join its upvalues to the old ones with the debug library | You write what is to be joined, or it runs twice; a function that a C object holds is not found |
| [Defold](https://defold.com/manuals/modules) | Runs the file again and replaces the module | A script that holds the old module has the old one |
| [Our JavaScript engine](https://github.com/emindeniz99/moonsharp/tree/research/javascript-on-registers/src/DevTools/Research/JsEngine) | Compares the statements at the top, as here | A changed object literal is a new object there. In Lua a class is such a table, so it is filled in place here; and an error of a statement takes the new functions back |

xLua and LÖVE's other tools were not looked at: a search found no page that says what they keep.

## How it works

- **The top of the file.** With the option, a local at the top (not one with `<close>`) belongs to a scope around the chunk. For the chunk and for every function it is an upvalue,
  so it has a cell that a later text can be given, by its name (the second `x` of a file is another one than the first).
- **Comparing.** The parser notes for each statement at the top, each function and each field of a table that is written out where its tokens begin and end. Two pieces are the same when their
  tokens are, with each function as one token. Functions are paired inside paired pieces: those with the same text first, then by name, then by place if as many are left on both sides.
- **The new chunk** has the code of all functions, but only the statements that run are reached: the others stand behind its end.
- **The switch.** `Closure` gets the chunk, the register code and the upvalues of its successor. The upvalues are found by name: those of the top in the cells of the file, the others in the
  closure itself. A frame of a coroutine that waits gets a copy of the closure as it was, so the running body does not change under it. Nothing in the call path asks for any of this.
- **Going back** after an error is the same switch the other way, with the values that the cells had.
