# A proposal for the licence file

For the owner. [LICENSE](../LICENSE) is not changed. This is a reading of the file against the repository on 2026-12-25, not legal advice.

The licence stays what it is, the 3-clause BSD licence, and every copyright line that names a holder stays: the licence asks for that.
Three lines would change:

| Line today | Proposal | Why |
|---|---|---|
| `Copyright (c) 2014-2016, Marco Mastropaolo` | The same, and under it a new line: `Copyright (c) 2026, the authors of this fork` | The fork's changes have authors too. Which name stands there is the owner's choice: their own name, or this text |
| "Remote Debugger icons are from the Eclipse project (https://www.eclipse.org/)." and "Copyright of The Eclipse Foundation" | Take both out | The icons went with the debugger in the browser. No file of theirs is left: the images in the repository are the MoonSharp icon and screenshots. History and the packages of the original have them, with their notice |
| "Neither the name of the {organization} nor the names of its contributors" | "Neither the name of the copyright holder nor the names of its contributors" | A template was never filled in. "Copyright holder" is the text of the licence at [opensource.org](https://opensource.org/license/bsd-3-clause) |

**What stays, with the reason:** KopiLua (parts of the string library), vscode-mono-debug (the protocol classes of the debug server), and the icon by Isaac
(`src/MoonSharp/moonsharp.ico`, and the icon of the VS Code extension).

**The third change touches a condition of the original author**, not only a notice. It says what everybody reads into it, but the careful way is to ask them, or to
leave that line. The other two need nobody.

The same text is in the packages, which copy the file, and `src/moonsharp-vscode-debug/LICENSE.txt` is a file of its own. "Copyright" in the two
`.csproj` files says 2014-2015: add the fork's line there too.
