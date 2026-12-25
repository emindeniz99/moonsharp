# Ready for a first release?

State of 2026-12-25, `next` at c35ab30c. Nothing is released, tagged or registered. **What is missing is mostly the owner's:** a run in an editor
and on a phone, the decisions below and about an hour of clicks. Times are estimates for a person, not measured.

## Missing before 3.0.0

The most important first. "Owner" is what nobody else can do.

| # | What | Who | Why it cannot come after |
|---|---|---|---|
| 1 | **A Unity editor and a phone** ([steps](#3-the-phone-run)) | Owner | In an editor and on a phone only the reload of scripts was tried, on a Mac on 2026-12-25. The samples, the other menu items and the test app ran on a stub of Unity's API only |
| 2 | **`next` on `master`** | Owner allows, we merge | A visitor reads `master`, 276 commits behind `next`: it has another engine, no reload, and a README whose first command took a package of `next` 1,293 commits old. That command is repaired on `next` |
| 3 | **Names and version** ([table](#2-names-and-version)) | Owner | They are in the projects of users from the first day |
| 4 | **Issues and private vulnerability reporting** | Owner, 5 minutes | The README and `SECURITY.md` send people there, and both are off |
| 5 | **The dry run** of `upm-release.yml` on GitHub | Owner starts it | It never ran there |

**Settled on 2026-12-25:** of the four names that are new since 2.0.0 two are obsolete and two stay
([list](research/2026-12-24-promised-api-regrets.md#for-the-owner-by-what-a-release-makes-dearer)); bytecode that comes as text stays refused by default; the VS Code extension is not in
the first release, and `upm-release.yml` leaves it out.

`perf/script-cache` (a cache for scripts that come as text) is finished on its branch and not in `next`. It can wait: it only adds
`ScriptOptions.ScriptCache`. If it comes before the release, its lines in CHANGELOG and [game-start.md](game-start.md) come with it.

## What a version number promises

**3.0.0 promises, until 4.0.0:**

- The types of [promised.txt](../src/TestRunners/ApiCheck/Lists/promised.txt) keep their public members
  ([which API stays](features.md#which-api-stays)). `ApiCheck` fails in our tests when one goes. `ScriptReload` and `ScriptProfiler`, both new, are among them.
- The fields of an error stay, its text does not ([errors as data](features.md#errors-as-data)).
- A script gives the same results: the default version of Lua, the default options and what the library returns. A repair that brings a result nearer to
  real Lua is allowed, and is in [MIGRATING.md](MIGRATING.md). This is the wording we suggest; no page promises it to users yet.

**It does not promise:** bytecode (made again with every version), instruction counts, speed, the other public types, and `ScriptOptions.RegisterVm`, which goes
in a later 3.x.

**`3.0.0-beta.1` promises nothing of this.** It is a prerelease on GitHub and NuGet, and people can try it before the phone run is done.

`Script.VERSION` is a text in `Script.cs`, `3.0.0.0`: the tag does not change it. For 3.0.x it needs an edit by hand with every release, or it stays
the number of the major version.

## The texts against the code, 2026-12-25

| Text | Checked | Result |
|---|---|---|
| README, Unity | Each step from an empty folder: the package staged, `Main.cs`, the seven samples and `first-game.md` compiled with the C# compilers of Unity 2021.3 and 6000.0, for the editor and for a player; `main.lua` run as IL2CPP code of 6000.0 | Works. Repaired: the command that took an old package; what a second copy of MoonSharp looks like |
| README, .NET and NuGet from a folder | Run from an empty folder | Works. Repaired: a compiler warning in the sample |
| [upgrading.md](upgrading.md) | A made-up game for 2.0.0, on 2.0.0 and here with Lua 5.2 and 5.5 | Every difference that the game met is on the page now; missing were the number in `chunk_9`, the second line of an `ArgumentException`, `CS0433`, and what the Asset Store's package leaves behind |
| README of the Unity and the NuGet package | Read | Repaired: neither had the line for Lua 5.2; the Unity one left out a sample |
| [unity-setup.md](unity-setup.md), `SECURITY.md`, the description on NuGet | Read | Repaired: they were from before the reload in Play mode, before bytecode was checked, and before the fork |
| CHANGELOG | Lua 5.5, the end of the stack engine, reload, limits, the profiler | All are there. One section with everything since the fork; short enough for GitHub's release notes (81,000 characters, the limit in the workflow is 120,000) |
| [MIGRATING.md](MIGRATING.md) | Lua 5.5, the end of the stack engine, reload, limits, and its index | All are there. The profiler is not: it changes nothing for who does not use it. Not read entry by entry |
| `LICENSE` | Against the files of the repository | Two lines are out of date: the icons of the Eclipse project went with the Flash debugger, and "{organization}" was never filled in. Not changed: it is the original's licence ([proposal](licence-proposal.md)). `THIRD-PARTY-NOTICES.md` names what is in the packages |

## Only the owner

In this order. Steps 1 to 3 can be done on any day before.

| # | What | Time | Without it |
|---|---|---|---|
| 1 | Repository settings | 5 min | Nobody can report a bug or a security problem |
| 2 | Names and version | 15 min | Nothing can be published |
| 3 | The phone run | half a day with installing Unity, else 1 to 2 hours | The owner's own condition for a release |
| 4 | NuGet account | 15 min | No `dotnet add package`; Unity users do not need it |
| 5 | Release | 1 hour, most of it waiting | |

### 1. Repository settings

On <https://github.com/emindeniz99/moonsharp/settings>:

- General, Features: tick **Issues**. They are off, so the bug form has no page yet.
- Advanced Security (Code security): enable **Private vulnerability reporting**. It is off, and
  [SECURITY.md](../SECURITY.md) sends people to it.
- Rules, Rulesets, New tag ruleset: name `release tags`, target `v*`, enforcement Active, tick Restrict deletions, Restrict
  updates and Block force pushes. The same as a branch ruleset for `master`. xlua-ng has both.
- The gear next to About on the start page: the description is the original's, and the link goes to moonsharp.org. Suggested:
  "Lua for Unity games and .NET, an interpreter in pure C#: a fork of MoonSharp", and no link.

### 2. Names and version

These are decisions; the advice is ours, nothing was changed.

| Question | Today | Advice |
|---|---|---|
| Unity package ids | `org.moonsharp.moonsharp`, `org.moonsharp.debugger.vscode`: the original's | An id of the fork's own. A project stores it in `manifest.json`, so it cannot change later, and two projects under one id shut each other out of a registry |
| NuGet ids | `MoonSharp`, `MoonSharp.Debugger.VsCode`: they belong to the original on nuget.org, so a push is refused | An id of its own. Keep the assembly name and the namespace, so that code moves without a change |
| Version | The tag decides: MinVer for NuGet, `upm-release.yml` for Unity. `Script.VERSION` says `3.0.0.0` | `3.0.0-beta.1` first, then `3.0.0` when an editor and a phone have run it. It is what `Script.VERSION` and `_VERSION` say already, and it tells users of 2.0.0 that something breaks. The original has a tag `v3.0.0-beta.1` too: one more reason for ids of our own. (This page advised `0.1.0` before, when the API was not yet promised) |
| VS Code extension | Publisher `xanathar`, id `moonsharp-debug`, version 1.8.2, with the original author's name and address: VS Code takes it for the original's | Not in the first release (settled). Until it has a publisher of the fork, a user builds it ([debugging.md](debugging.md)) |
| `LICENSE` | The original's text, with two lines that are out of date | [The proposal](licence-proposal.md): three lines, every holder stays |

**Where the names are set:** the two of Unity at the top of [upm-common.sh](../tools/upm/upm-common.sh), and in `PackageLinkXml.cs`, which `check-package.sh` compares
with them; the two of NuGet as `PackageId` in the two `.csproj` files. The scripts and the workflow read them from there. The GUIDs of the files stay when a name changes, so
no project loses a reference. Then the texts: `git grep -n "org\.moonsharp\.\(moonsharp\|debugger\)" -- '*.md' '*.json' '*.py' '*.yml'` (folders called `.upm-staging/org...` can stay).

### 3. The phone run

[PHONE.md](../src/Unity/PhoneTest/PHONE.md), on a Mac with an iPhone and an Android phone. `phone.py doctor` first; it says
what is missing and builds nothing. Send the result files; nobody needs to read them on the spot.

### 4. NuGet

1. An account on <https://www.nuget.org> with two-factor sign-in.
2. The first version of a new id: whether NuGet's trusted publishing may create an id is not in
   [its documentation](https://learn.microsoft.com/nuget/nuget-org/trusted-publishing), so take a key. API Keys, Create: scope
   Push, glob pattern of the new ids, expires in 1 day.
3. The key goes into the repository secret `NUGET_API_KEY` (Settings, Secrets and variables, Actions). Without the secret the
   release skips NuGet and does the rest.
4. After the release delete the key. Then Trusted Publishing, Add policy: owner `emindeniz99`, repository `moonsharp`, workflow
   `upm-release.yml`. We change the workflow to it for the second release.

### 5. Release

1. Merge the finished batch to `master`; CI is green there.
   On a machine with Unity's files, which may not go to GitHub ([how](../src/DevTools/Research/UnityLocal/README.md)), once
   for 2021.3 and once for the newest Unity: `src/DevTools/Research/UnityLocal/gc-check.sh <Editor/Data> <version> /tmp/gc`.
   It runs the suite, the samples and the soak as IL2CPP code with Unity's default collector and ends with 0.
2. In `CHANGELOG.md` rename `## Unreleased` to `## 3.0.0-beta.1 (<date>)`, with a new empty `## Unreleased` above it. Change the
   sentences of [Texts that change on the day](#texts-that-change-on-the-day). Merge.
3. Actions, **CI**, Run workflow on `master`. This commit changes only Markdown, which starts no CI, and the release takes the
   files that CI made for exactly this commit. Wait until it is green.
4. **Dry run:** Actions, **UPM Release**, Run workflow on `master`, version `3.0.0-beta.1`. It publishes nothing. Look at the
   artifacts `dry-run-release` (with the release notes) and `dry-run-nuget`. Put the Unity package into a project as the
   README says, press Play with the first sample, and import the others.
5. `git tag v3.0.0-beta.1 <commit of step 2> && git push origin v3.0.0-beta.1`. **This publishes**: the branches `upm/beta/v3` and `upm/beta/v3.0`, the
   GitHub release, and last NuGet.
6. Look at the release page and install from it once.

A version is never replaced: a mistake costs a number. `v3.0.0` later goes to the branches `upm/v3` and `upm/v3.0`.

**Not needed: a signature for Unity.** From 6.7 on, Unity's default level takes only packages from Unity, the Asset Store and
the user's own organizations; a package signed by us is blocked like one without
([Unity 6000.7](https://docs.unity.com/en-us/engine/6000.7/manual/packages-list/upm-signature-lp/upm-pkg-sec-settings)). The same
holds for OpenUPM and any other registry. A folder in `Packages` and a git URL are not in Unity's list of what it
checks; nobody has tried either in 6.7. OpenUPM can follow later: a
[form](https://openupm.com/packages/add/), 15 minutes, once a tag exists.

## Done, with the proof

From 2026-12-24, `batch/2026-12-24-i` (308596a), before Lua 5.5 and register code became the defaults, where no other date stands.

| What a user needs | Proof |
|---|---|
| The licence and the notices of others' code in every package | `THIRD-PARTY-NOTICES.md`, in the Unity packages (`tools/upm/check-package.sh` fails without), the NuGet packages and the command line archives; looked at in built ones. The Unity package lacked Lua's notice as a file of its own, the archives had no licence at all |
| Links that lead to the release | `upm-release.yml` puts the tag into the links of `package.json`, the README and the changelog of the packages and into the release notes; run here for `v3.0.0-beta.1` |
| Release notes | The section of the version in `CHANGELOG.md`; without one the tag fails before anything is published |
| A changelog that a user can read | It begins with eleven things to check for somebody who comes from the original |
| A rehearsal | The dry run of `upm-release.yml`. Its steps for the Unity packages ran here with a stand-in for GitHub's `gh`; **it has not run on GitHub**. It found that the Windows archive of the command line program would have been the wrong file |
| The packages as such | `check-package.sh`; the package compiled by Unity's own compiler and IL2CPP without the editor ([research](research/2026-12-23-il2cpp-without-unity.md)); the samples on a stub (`UnitySamplesCheck`) |
| The way of a new user | Walked: [Unity](research/2026-12-24-first-phone-build.md), [.NET](research/2026-12-24-first-hour.md); both again on 2026-12-25 (above) |
| An upgrade | Every observable change in [MIGRATING.md](MIGRATING.md); fixed GUIDs, checked by `check-package.sh` |
| A place for bugs | The form `.github/ISSUE_TEMPLATE`, once Issues are on |
| CI | Green on `master` (84503018) on 2026-12-25: CI, Hosting and LuaCATS |

**Not proven by anybody:** a Unity editor and a phone, but for the reload of scripts; Windows with the package.

## What we can do

| What | Size | Waits for |
|---|---|---|
| The new names, where the table above says, and the texts | 1 hour | Decision 2 |
| The README's step 1 without git, .NET and Node: a download from the release (text below) | 15 min | The release |
| `upm-release.yml` with NuGet's trusted publishing | 1 hour | The first version on NuGet |
| One dry run on GitHub, before the day | 20 min | The merge to `master`; it is a release workflow, so the owner starts it |
| Unity CI (`unity.yml`), which opens the package in three editors | 1 hour | The Unity secrets ([ROADMAP.md](ROADMAP.md#needs-the-owner)) |

## Texts that change on the day

- `README.md`: the second paragraph ("no release of its own yet"), step 1 of Unity, and "This fork is not on NuGet".
- `SECURITY.md`: "This fork has no release yet" becomes "The latest release and `master` are supported".
- `CHANGELOG.md`: the first paragraph.
- `docs/upstream.md` and `docs/choosing.md`: `git grep -nE "no release|not on NuGet|release yet"` finds them all.

Step 1 of the README then is, with the final package id (tried with a package made here):

```sh
curl -fLO https://github.com/emindeniz99/moonsharp/releases/download/v3.0.0-beta.1/org.moonsharp.moonsharp-3.0.0-beta.1.tgz
rm -rf MyGame/Packages/org.moonsharp.moonsharp
mkdir -p MyGame/Packages/org.moonsharp.moonsharp
tar -xzf org.moonsharp.moonsharp-3.0.0-beta.1.tgz -C MyGame/Packages/org.moonsharp.moonsharp --strip-components=1
```

or, in Window > Package Manager > + > Install package from git URL:
`https://github.com/emindeniz99/moonsharp.git?path=/interpreter#upm/beta/v3.0` (the form of the branch; not tried, since there is none).
