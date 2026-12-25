# A changed script goes on in the running game

You change `speed = 5` to `7` in `enemy.lua` and save. The enemies on the screen are faster, the wave and the score stay, and you do not
leave Play mode.

```csharp
var script = new Script();
script.Options.HotReload = true;                                                   // before the first file is loaded
script.DoString("local speed = 5 function step(x) return x + speed end", null, "enemy.lua");

// Between two frames, with the new text. Without a text, script.Reload("enemy.lua") asks the script loader for it.
ScriptReload result = script.Reload("enemy.lua", "local speed = 7 function step(x) return x + speed end");
Console.WriteLine(result);                                                         // enemy.lua: 0 functions, 1 statement and 0 fields changed
Console.WriteLine(script.Call(script.Globals.Get("step"), 1).Number);              // 8
```

`result.ToString()` is what happened: "enemy.lua: 1 function, 2 statements and 1 field changed", and a line for each thing that stays old.

**In the Unity editor** a script that you save in Play mode does this by itself, and that text is a line in the Console. Unity imports a saved file when the editor has the focus again
(Preferences, Asset Pipeline, Auto Refresh). The menu item **MoonSharp > Reload Scripts in Play Mode** turns it off for the project. A tool of
your own finds the scripts with `ScriptReload.GetScripts()` and their files with `ScriptReload.GetFiles(script)`. Tried in the Unity editor on a Mac on 2026-12-25, and tested
on a stub of it (`UnityImporterCheck`).

**Files saved together** need no order: a file is reloaded after those that its text gives to `require`, and one that fails is tried again when another has
changed since. Only what fails then is an error in the Console. A line before the error that did something outside of the file, such as `spawn(1)`, does it once for each try. Without
`require`, `local power = Enemy.power` is nil when the file with `Enemy` came later, and nothing says so: save the first file again with a change in that line.

A file is what the script loader gave (`DoFile`, `require`, `dofile`, `loadfile`), or a text with a name: `DoString(text, null, "enemy.lua")`, `DoString(asset.text, null, asset.name)`. A text that a script
gives to `load` is none.

## The rule

**The game is as if the new text had been there from the start, but for what it has done since.** So a reload does not run the file
again. It compares the two texts, statement by statement at the top of the file, without comments and spaces:

| In the new text | What happens |
|---|---|
| The body of a function has changed | Each function made from the old text goes on with the new body: in a table, in a metatable, as a callback, as a C# delegate or event handler. It is the same function as before (`==`), with the variables it had |
| A statement is as before, or only functions in it have changed | It does not run. `local enemies = {}` keeps its enemies, `on_hit(function() ... end)` is not registered twice |
| A statement is new or has changed | It runs: `local speed = 7`, `Enemy.range = 3`, `spawn("boss")` |
| A table that is written out has changed, `local Enemy = { speed = 7, hp = 100 }` | It stays the same table, which others hold. Only the fields whose text has changed are set, one that is gone from the text is removed, also in tables inside it. The same in `return { ... }` and `setmetatable({ ... }, ...)` |
| A variable is computed from one that changed, `local fast = speed * 2` | It is computed again, when that calls nothing and nothing else in the file sets the variable. The same for a field of a table: a field `hp = max_hp` that a function sets with `self.hp = ...` stays |
| `local Enemy = class(Base)` has changed, so `Enemy` is another object | What the file does with `Enemy` at the top runs again. Objects of the old one keep the old one |
| A function is gone from the text | It is taken out of its table or global, if it is still there |

## What stays

- **Variables at the top of the file**, also for a function that is new or that did not use them before.
- **Tables, objects, metatables**, whoever holds them. Other modules see the change through the table that `require` gave them.
- **Coroutines that wait.** The functions that are running in one end with their old bodies; what they call is new. A loop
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
- A statement that did something and is gone, or is another now: what it did stays. `spawn(1)` that becomes `spawn(2)` has spawned both.
- A value that another file copied, `local speed = Enemy.speed`, stays there.

And with an exception that says so:

- **Bytecode has no text to compare**: "enemy.lua was loaded from bytecode, which cannot be reloaded: load the source".
- A file loaded before `HotReload` was set, or one that was never loaded.
- While the script runs: call it between two frames, not from a function that a script calls.
- A `goto` label or a `<close>` variable at the top of a file: such a file is loaded as without the option.

A file that is loaded twice is two files: `Reload` changes each. One chunk that is called several times (`loadfile` once, then many calls) keeps
the variables of each call; a function that asks for a variable it did not use before keeps its old body there.

## What it costs

Without the option: nothing. With it, a call is as fast, and each function and each coroutine that a script makes is written down in a list of weak references. A variable at the top
of a file is a captured one for the top itself, too: a loop there is slower, a debugger shows the variable among the upvalues, and an error calls it "upvalue 'speed'" and not "local 'speed'".
The last run of each file keeps its variables, also those that no function uses. A reload of a file with 500 functions takes 0.04 to 0.15 seconds (.NET 10, a shared x64 machine).
A player in Unity that is no development build does not have the code:
there `Reload` is an exception that names the define `MOONSHARP_HOT_RELOAD`, which brings it back, as `MOONSHARP_DEBUG_SERVER` does for the [debug server](debugging.md).

## Compared

| | How it does it | The difference |
|---|---|---|
| [lume.hotswap](https://github.com/rxi/lume), with [lurker](https://github.com/rxi/lurker) for LÖVE | Runs the whole file again, then puts the new fields into the old tables | What the top does, it does twice; a variable at the top starts anew |
| [hotfix](https://github.com/jinq0123/hotfix), [silly](https://findstr.github.io/silly/en/reference/patch.html) | Run the new file and join its upvalues to the old ones with the debug library | You write what is to be joined, or it runs twice; a function that a C object holds is not found |
| [Defold](https://defold.com/manuals/modules) | Runs the file again and replaces the module | A script that holds the old module has the old one |
| [Our JavaScript engine](https://github.com/emindeniz99/moonsharp/tree/research/javascript-on-registers/src/DevTools/Research/JsEngine) | Compares the statements at the top, as here | A changed object literal is a new object there. In Lua a class is such a table, so it is filled in place here; and an error of a statement takes the new functions back |

xLua and LÖVE's other tools were not looked at: a search found no page that says what they keep.

## How it works

- **The top of the file.** With the option, a local at the top is an upvalue also for the chunk itself,
  so it has a cell that a later text can be given, by its name (the second `x` of a file is another one than the first).
- **Comparing.** The parser notes for each statement at the top, each function and each field of a table that is written out where its tokens begin and end. Two pieces are the same when their
  tokens are, with each function as one token. Functions are paired inside paired pieces: by name, then by text, then by place if as many are left on both sides.
- **The new chunk** asks before each statement whether it is to run, and before each field of a table whether it is to be set. A call of it that is no reload runs everything.
- **The switch.** `Closure` gets the chunk, the register code and the upvalues of its successor. The upvalues are found by name: those of the top in the cells of the file, the others in the
  closure itself. A frame of a coroutine that waits gets a copy of the closure as it was, so the running body does not change under it. Nothing in the call path asks for any of this.
- **Going back** after an error is the same switch the other way, with the values that the cells had.
