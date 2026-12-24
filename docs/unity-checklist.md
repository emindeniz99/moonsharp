# What only a Unity editor and a phone can show

Everything else is checked without them. Ten steps for the day you have both, in this order, with Unity 6 or 2021.3. When one shows
something else, note the text of the Console.

| | Do | You should see |
|---|---|---|
| 1 | [Copy the package](../README.md#1-get-the-package) into a new project and open it | No red line in the Console. Window > Package Manager > In Project: MoonSharp with five samples |
| 2 | [The script and the type](../README.md#2-write-a-script-and-a-type-for-it) of the README, Play | `gold: 5` |
| 3 | Write `player.Gld` in line 1 of `main.lua`, Play | A red line that starts with `main.lua:(1,` and names `Gld` |
| 4 | Import each sample, add its component to a cube, Play | The Lua file is in the component's field by itself. The cube turns; the others show buttons or text, and "Go!" at the end of the one that waits |
| 5 | In Game rules, change `damage = 8` and save while it plays | The next click on Hit takes the new number |
| 6 | Project Settings > Editor: no Domain Reload. Play, stop, change a script, Play | The new text runs |
| 7 | [The class with `[LuaCatsScript]`](luacats.md#in-unity), then MoonSharp > Generate LuaCATS Definitions | A folder `LuaTypes` beside `Assets`; Visual Studio Code with the Lua extension offers `Gold` after `player.` |
| 8 | MoonSharp > Compile Scripts at Build. Write `x =` in a script, build | A check mark in the menu. The build stops and names the file and `(1,`. Without the mistake it builds, and Play still runs the source |
| 9 | `python3 src/Unity/PhoneTest/phone.py doctor`, then `android` or `ios` ([PHONE.md](../src/Unity/PhoneTest/PHONE.md)) | Two apps with a large PASS, and `PASS Scripts from Resources (they are bytecode)` in the file |
| 10 | [Your own project of step 2 on the phone](../README.md#3-build-for-a-phone) | `gold: 5` in `adb logcat -s Unity`, or in the console of Xcode |
