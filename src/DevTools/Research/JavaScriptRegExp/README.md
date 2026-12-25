# Regular expressions of JavaScript

A regular expression engine in C# for a JavaScript engine that does not exist yet, beside those of .NET, Jint and Okojo.
What was found, with the numbers: [2026-12-25-javascript-regexp.md](../../../../docs/research/2026-12-25-javascript-regexp.md).
It is not a part of the interpreter; it moves when the JavaScript engine has its place.

## The engine: `Engine/`

All patterns of ECMAScript 2025 with Annex B, the flags `d g i m s u v y`, C# 9, `netstandard2.0`, no unsafe code, no code made at
run time.

```csharp
RegExpUnicode.Use();                                    // once: \p{...}
var program = new RegExpProgram("(\\d+)-(\\d+)", "g");  // RegExpSyntaxException for a SyntaxError; share it freely
var matcher = new RegExpMatcher { Steps = 10000000 };   // one for each engine or thread
if (matcher.Execute(program, "10-20", 0) == RegExpResult.Match)
	Console.WriteLine(matcher.Start(1) + " " + matcher.End(1));
```

`Execute` searches from an index, or tries only there with the flag `y`. `lastIndex`, `g`, `replace` and the result object are for
the JavaScript engine: with an empty match it goes on one character later.

| File | What it has |
|---|---|
| `Parser.cs`, `Nodes.cs` | A pattern to a tree; every early error of the standard. 250 levels at most |
| `CharSet.cs`, `CaseTables.cs` | Sets of characters, and which are equal with the flag `i`, decided when the pattern is compiled |
| `Compiler.cs`, `Op.cs` | The tree to a program of numbers. It knows which characters can come next, so most loops keep no way back |
| `RegExpMatcher.cs` | The loop, with a stack of its own that it keeps between matches. `Steps` ends a hostile pattern, `MaxEntries` limits the stack |
| `UnicodeProperties.cs`, `UnicodeTables.cs` | `\p{...}`. Leave both files out, and such a pattern is refused |

Written from the standard, with no code of another engine. The two tables hold data of Unicode 17.0.0
([Unicode License v3](https://www.unicode.org/license.txt)). To write them again:

```sh
mkdir -p /tmp/unicode && (cd /tmp/unicode && npm init -y && npm install --ignore-scripts @unicode/unicode-17.0.0@2.1.1 \
  unicode-property-aliases-ecmascript@3.0.0 unicode-property-value-aliases-ecmascript@3.0.0)
node make-tables.mjs /tmp/unicode
```

## The checks

**A slow pattern** of `fuzz.py regexp 2000 2`, `(?:.|(?:(a??a[a]* {1,}|.*?\W{0,2}?|){1,}|( [\w]+[^1a]_+|a|\w))*)c\S` on 12 characters without a `c`, takes 9 s here, 0.8 s in V8's interpreter and 0.13 s in its
machine code. In all three each character more takes about six times as long, so only the time limit stops it. Leaving out a way back where the next character does not fit gave 8% there and nothing elsewhere.

The judge is V8 in the Chromium of Playwright. Node's own V8 is too old for it: 12.4 has faults in modifiers, duplicate names and
`\q{...}`. test262 and QuickJS-ng were not used, see the note.

```sh
dotnet build -c Release
run="dotnet bin/Release/net10.0/JavaScriptRegExp.dll"
node cases.mjs rules > rules.txt && $run check rules.txt                 # rules.mjs: a pattern or more for each rule of the standard
node cases.mjs random 60000 1 > random.txt && $run check random.txt      # any seed
node cases.mjs loops 20000 1 > loops.txt && STEPS=300000 $run check loops.txt   # what the compiler does about ways back
node tables.mjs > tables.txt && $run tables tables.txt                   # each property and each pair of the flag i, all code points
$run limits                                                              # hostile patterns on a thread with 256 KB; no garbage
$run dotnet rules.txt                                                    # the same cases with .NET's Regex
```

## Speed and size

```sh
$run speed ours match 5          # or dotnet, compiled; or compile in place of match
node speed.mjs 5                 # V8; with --regexp-interpret-all --no-regexp-tier-up its interpreter
dotnet build -c Release -p:Others=true                  # Others.cs: E is ours, dotnet, jint, okojo or okojo-linear
dotnet bin/others/JavaScriptRegExp.dll times E          # name, matches, ns, bytes, ns to compile; or: lua
dotnet bin/others/JavaScriptRegExp.dll right E rules.txt   # EXAMPLES=1 names the patterns
dotnet bin/others/JavaScriptRegExp.dll hostile E 0      # to 43, one for each process, because it can end
./il2cpp.sh UNITY_DATA /tmp/il x64 speed && /tmp/il/speed/build/app ours match 5
CROSS_ROOT=... RUN=... OPT=-Os ./il2cpp.sh UNITY_DATA /tmp/il-arm arm64
```

`il2cpp.sh` needs Unity's files: [UnityLocal](../UnityLocal/README.md).
