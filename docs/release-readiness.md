# Ready for a first release?

State of 2026-12-24; the proofs below are from `batch/2026-12-24-i` (308596a), before Lua 5.5 and the register engine became
the defaults. Nothing is released, tagged or registered. **What is missing is the
owner's:** a phone run, four decisions and about an hour of clicks. Times are estimates for a person, not measured.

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

- General, Features: tick **Issues**. They are off, so the bug form of this branch has no page yet.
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
| Version | The tag decides: MinVer for NuGet, `upm-release.yml` for Unity. `Script.VERSION` says `3.0.0.0` | `0.1.0` with new ids: the API may still change. With the old ids it would be older than 2.0 and 3.0 beta, and no one would get it as an update. `Script.VERSION` follows |
| VS Code extension | Publisher `xanathar`, id `moonsharp-debug`, version 1.8.2, with the original author's name and address | Leave it out of the first release, or give it a publisher of the fork. As it is, VS Code takes it for the original's extension |

After the decision we change the names in one commit (list below).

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
2. In `CHANGELOG.md` rename `## Unreleased` to `## 0.1.0 (<date>)`, with a new empty `## Unreleased` above it. Change the
   sentences of [Texts that change on the day](#texts-that-change-on-the-day). Merge.
3. Actions, **CI**, Run workflow on `master`. This commit changes only Markdown, which starts no CI, and the release takes the
   files that CI made for exactly this commit. Wait until it is green.
4. **Dry run:** Actions, **UPM Release**, Run workflow on `master`, version `0.1.0`. It publishes nothing. Look at the
   artifacts `dry-run-release` (with the release notes) and `dry-run-nuget`. Put the Unity package into a project as the
   README says, press Play with the first sample, and import the other six.
5. `git tag v0.1.0 <commit of step 2> && git push origin v0.1.0`. **This publishes**: the branches `upm/v0` and `upm/v0.1`, the
   GitHub release, and last NuGet.
6. Look at the release page and install from it once.

A version is never replaced: a mistake costs a number. `0.1.0-beta.1` as a tag makes a prerelease on `upm/beta/...` branches
instead, if a try in public is wanted first.

**Not needed: a signature for Unity.** From 6.7 on, Unity's default level takes only packages from Unity, the Asset Store and
the user's own organizations; a package signed by us is blocked like one without
([Unity 6000.7](https://docs.unity.com/en-us/engine/6000.7/manual/packages-list/upm-signature-lp/upm-pkg-sec-settings)). The same
holds for OpenUPM and any other registry. A folder in `Packages` and a git URL are not in Unity's list of what it
checks; nobody has tried either in 6.7. OpenUPM can follow later: a
[form](https://openupm.com/packages/add/), 15 minutes, once a tag exists.

## Done, with the proof

| What a user needs | Proof |
|---|---|
| The licence and the notices of others' code in every package | `THIRD-PARTY-NOTICES.md`, in the Unity packages (`tools/upm/check-package.sh` fails without), the NuGet packages and the command line archives; looked at in built ones. The Unity package lacked Lua's notice as a file of its own, the archives had no licence at all |
| Links that lead to the release | `upm-release.yml` puts the tag into the links of `package.json`, the README and the changelog of the packages and into the release notes; run here for `v0.1.0` |
| Release notes | The section of the version in `CHANGELOG.md`; without one the tag fails before anything is published |
| A changelog that a user can read | It begins with eleven things to check for somebody who comes from the original |
| A rehearsal | The dry run of `upm-release.yml`. Its steps for the Unity packages ran here with a stand-in for GitHub's `gh`; **it has not run on GitHub**. It found that the Windows archive of the command line program would have been the wrong file |
| The packages as such | `check-package.sh`; the package compiled by Unity's own compiler and IL2CPP without the editor ([research](research/2026-12-23-il2cpp-without-unity.md)); the samples on a stub (`UnitySamplesCheck`) |
| The way of a new user | Walked: [Unity](research/2026-12-24-first-phone-build.md), [.NET](research/2026-12-24-first-hour.md) |
| An upgrade | Every observable change in [MIGRATING.md](MIGRATING.md); fixed GUIDs, checked by `check-package.sh` |
| A place for bugs | The form `.github/ISSUE_TEMPLATE`, once Issues are on |
| CI | Green on `master` on 2026-12-24 ([run 51549765152](https://github.com/emindeniz99/moonsharp/actions/runs/51549765152)) |

**Not proven by anybody:** a Unity editor, a phone, macOS and Windows with the package.

## What we can do

| What | Size | Waits for |
|---|---|---|
| The new names in `stage-local-package.sh`, `check-package.sh`, `upm-release.yml`, the two `.csproj`, README, `docs/upstream.md`; `Script.VERSION` and its test | 2 hours | Decision 2 |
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
curl -fLO https://github.com/emindeniz99/moonsharp/releases/download/v0.1.0/org.moonsharp.moonsharp-0.1.0.tgz
rm -rf MyGame/Packages/org.moonsharp.moonsharp
mkdir -p MyGame/Packages/org.moonsharp.moonsharp
tar -xzf org.moonsharp.moonsharp-0.1.0.tgz -C MyGame/Packages/org.moonsharp.moonsharp --strip-components=1
```

or, in Window > Package Manager > + > Install package from git URL:
`https://github.com/emindeniz99/moonsharp.git?path=/interpreter#upm/v0.1` (the form of the branch; not tried, since there is none).
