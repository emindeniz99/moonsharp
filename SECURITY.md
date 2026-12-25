# Security policy

## Supported versions

This fork has no release yet. Fixes land on `master`; only `master` is supported.
For MoonSharp's own releases, see
[moonsharp-devs/moonsharp](https://github.com/moonsharp-devs/moonsharp).

## Reporting a vulnerability

Report security problems privately through GitHub's
[private vulnerability reporting](https://github.com/emindeniz99/moonsharp/security/advisories/new),
not in a public issue. Include:

- the commit you tested;
- the runtime (.NET version, Mono, Unity version and scripting backend, browser,
  JVM) and the platform;
- the host setup that matters: the `CoreModules` the `Script` gets, the types it
  registers, and the hosting limits if you use `src/Hosting`;
- a script or steps that reproduce the problem.

## Scope

- A script runs with what the host grants it. The modules a `Script` gets
  (`CoreModules`), the CLR types the host registers, and the limits on time,
  instructions and memory that the host sets
  ([docs/safe-scripts.md](docs/safe-scripts.md)) decide what a script can reach, how
  long it can run and how much it can hold. All limits are off until the host sets them.
- In scope: a script, or bytecode that passes the check, that reaches something its host did not grant, that ends or
  corrupts the host process instead of raising a Lua error, or that gets past the
  hosting limits; and flaws in the hosting transports (JSON contract, JNI shim,
  browser worker).
- Out of scope: what a host exposes on purpose. A script that can call a
  registered type, or that has the `io`, `os` or `load` modules, can do whatever
  those allow. Bytecode is checked when it is loaded, except by `Script.LoadVerifiedDump`, which is for bytes that the host has
  verified. What the check and the limits do not cover is in
  [What is not protected](docs/safe-scripts.md#what-is-not-protected).
