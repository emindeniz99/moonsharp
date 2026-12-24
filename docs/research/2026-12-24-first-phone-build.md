# From nothing to the first phone build

Date: 2026-12-24. Branch: `fix/first-phone-build`, walked at `80ca966`. Machine: 4-core Linux x64 VM, empty HOME, fresh clone.
The reader is a Unity developer who wants one script, one type of their own and a build for a phone, and follows README.md
to the letter.

No Unity editor and no phone took part. In their place: Unity's own C# compiler, linker and il2cpp of 6000.0.85f1, the
engine assemblies of its Linux player, and a stub of the engine to run the result
([UnityLocal](../../src/DevTools/Research/UnityLocal/README.md)).

## The walk

| Step | Time here | Where one had to guess, or was stopped | Now |
|---|---|---|---|
| Find the Unity part | | At line 153, after .NET, the command line and the tests | A link before the .NET part |
| Package from CI | 2 s | `gh` needs a login; nothing said so. The file is `...-0.0.0-ci.N.tgz`, the README named another | Written; the commands do not depend on the name |
| Package built | 23 s for all tools of `mise.toml`, 10 s to stage, 1 s to pack | No `git clone` in the Unity part; Java, Maven, CMake and Node for a folder of C# files | .NET SDK and `rsync` are enough, `npm` is not needed |
| **Install** | | **"Add package from tarball" was the only way, and Unity 6.7 blocks it** (below) | The folder goes into `Packages`, without the Package Manager window or `manifest.json` |
| One script | | No Lua code in the README, so nothing to compare the Console with | `main.lua`, and the line it prints |
| One type | 1 s to compile | The type stood in one sample without `using`, the component in another, and nothing said where `RegisterAll()` goes | One file that is complete |
| Types of Unity | 2 s | Not in the Unity part. Fifteen common ones gave 62 warnings with advice nobody can follow for Unity's types ("declare the struct partial") | The attribute is shown; 6 warnings, one per type (MSUD003) |
| Build | 85 s for the game as IL2CPP code | Not one word: backend, architecture, what MoonSharp needs (nothing), where the output is | Five steps, and what to look for |

[C] The files of the README, extracted from it, compile against the engine assemblies of 6000.0.85f1 and 2021.3.45, and print
`gold: 5` as IL2CPP code at stripping level High.

[C] Changing a struct of the engine from a script (`v.x = 0`, `v:Set(1, 2, 2)`, `v:Normalize()`) changes it at High too, on a stub
of `Vector3`: the members that MSUD003 names are slower, not broken.

## Unity and packages without a signature

- [S] Unity 6.3 and later check tarballs and packages of registries for a signature, and show a warning for one without
  ([manual, 6000.3](https://docs.unity.com/en-us/engine/6000.3/manual/packages-list/upm-signature-lp/upm-signature)).
- [S] Unity 6.7 has a threshold, by default "Accept packages from Unity, Asset Store, or my organizations", at which "Package
  Manager blocks the installation" of a package without a signature
  ([manual, 6000.7](https://docs.unity.com/en-us/engine/6000.7/manual/packages-list/upm-signature-lp/upm-pkg-sec-settings)).
- [U] A folder in `Packages`, a folder on disk and a git URL are not in the lists of what is checked. No page says in words that
  they are not checked.
- [S] A folder in `Packages` needs no line in `manifest.json`
  ([manual, 2021.3](https://docs.unity3d.com/2021.3/Documentation/Manual/upm-embed.html)).

## Only an editor and a phone can show

1. That Unity 6.7 takes the embedded package without a question, and that the samples of an embedded package have their
   Import button.
2. That the `.meta` files, the importer and the analyzer label of the package work. They are written after Unity's formats.
3. The build itself, the size of the app and the first start.

`phone.py` ([PHONE.md](../../src/Unity/PhoneTest/PHONE.md)) covers 2 and 3 with one command per platform.
