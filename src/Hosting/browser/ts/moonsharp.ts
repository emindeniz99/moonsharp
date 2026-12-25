// TypeScript API for MoonSharp running on .NET WebAssembly in the browser.
// Scripts run locally: nothing is sent to a server.

export type ErrorKind = "syntax" | "runtime" | "memory" | "input" | "output" | "host" | "interrupted";

/** A place in a script. Lines and columns count from 1, and the end is behind the last character. Null for what is not known. */
export interface Position {
  chunk: string | null;
  line: number | null;
  column: number | null;
  endLine: number | null;
  endColumn: number | null;
}

/** A call: function is null for the main chunk, chunk is null for a function of C#. */
export interface Frame extends Position {
  function: string | null;
}

export interface HostError extends Position {
  kind: ErrorKind;
  /** For people: the text may change in any version, the other members may not. */
  message: string;
  /** The variable that "attempt to index a nil value (field 'x')" blames. */
  variable: { kind: "global" | "local" | "upvalue" | "field" | "method" | "constant"; name: string | null } | null;
  /** The calls as text for people. */
  stack: string[];
  /** The calls, the innermost first. Of more than 100 the first and the last 50, with the number of the others between them. */
  frames: (Frame | { omitted: number })[];
}

export type HostResult<T = unknown> =
  | { ok: true; value: T; output: string; timing: { compileMs?: number; runMs?: number } }
  | { ok: false; error: HostError; output: string };

export interface ContextOptions {
  /** Adds the int64 and uint64 modules (exact 64-bit integers). Only with lua: "5.2": Lua 5.5 has integers of its own. */
  int64?: boolean;
  /** Scripts can use Luau's syntax (docs/lua-differences.md). */
  luau?: boolean;
  /** The version of the language the context runs: "5.5" (the default) or "5.2". */
  lua?: "5.2" | "5.5";
  /**
   * validate, load and run take a dump as text (moonsharp-host compile) in place of source. Off by default:
   * nothing checks the code of a dump and a changed one can end the process, so never set it for text that
   * other people wrote.
   */
  allowBytecode?: boolean;
  /**
   * Instructions one call may run before it stops with error kind "interrupted" (0 or absent: no limit).
   * Checked every 10,000 instructions; the count is the same on every host.
   */
  instructionLimit?: number;
  /** Milliseconds one call may run before it stops with error kind "interrupted" (0 or absent: no limit). */
  timeLimitMs?: number;
  /**
   * Bytes the script's values may take (0 or absent: no limit). A script that needs more gets the error
   * "not enough memory" (kind "memory"), which pcall catches.
   */
  memoryLimit?: number;
}

/** Arguments as JS values, or raw JSON text when a JS number cannot hold the value exactly. */
export type Args = unknown[] | { json: string };

interface Exports {
  Version(): string;
  CreateContext(int64: boolean, luau: boolean, allowBytecode: boolean, instructionLimit: number, timeLimitMs: number, memoryLimit: number, lua52: boolean): number;
  DisposeContext(context: number): boolean;
  Validate(context: number, chunk: string, source: string): string;
  Load(context: number, moduleId: string, source: string): string;
  Unload(context: number, moduleId: string): boolean;
  Invoke(context: number, moduleId: string, fn: string, argsJson: string): string;
  Run(context: number, chunk: string, source: string, inputJson: string | null): string;
}

/**
 * Serializes a value to JSON. bigint values become exact integer literals, so a 64-bit id given as
 * a bigint reaches the host unrounded (the host then rejects it if it exceeds 2^53).
 */
export function toJson(value: unknown): string {
  // Random, so that no string in the value can look like a bigint, and plain, so that JSON escapes nothing in it.
  const marker = `bigint:${Math.random()}:`;
  const text = JSON.stringify(value, (_key, v) => (typeof v === "bigint" ? marker + v.toString() : v)) ?? "null";
  return text.replace(new RegExp(`"${marker}(-?\\d+)"`, "g"), "$1");
}

/** One independent Lua state. Modules loaded here are visible to require() in this context only. */
export class ScriptContext {
  private disposed = false;

  constructor(private readonly exports: Exports, readonly id: number) {}

  /** Compiles without running. */
  validate(chunk: string, source: string): HostResult<null> {
    return JSON.parse(this.live().Validate(this.id, chunk, source));
  }

  /** Runs a module once and keeps it for invoke() and require(). Loading the same id replaces it. */
  load<T = unknown>(moduleId: string, source: string): HostResult<T> {
    return JSON.parse(this.live().Load(this.id, moduleId, source));
  }

  unload(moduleId: string): boolean {
    return this.live().Unload(this.id, moduleId);
  }

  /** Calls a function exported by a loaded module. Compiled code is reused across calls. */
  invoke<T = unknown>(moduleId: string, fn: string, args: Args = []): HostResult<T> {
    const json = Array.isArray(args) ? toJson(args) : args.json;
    return JSON.parse(this.live().Invoke(this.id, moduleId, fn, json));
  }

  /** Compiles and runs a chunk; if it returns a function, calls it with the input. */
  run<T = unknown>(chunk: string, source: string, input?: unknown): HostResult<T> {
    return this.runJson(chunk, source, input === undefined ? null : toJson(input));
  }

  /** Like run, with the input as JSON text (or null for none), for values a JS number cannot hold exactly. */
  runJson<T = unknown>(chunk: string, source: string, inputJson: string | null): HostResult<T> {
    return JSON.parse(this.live().Run(this.id, chunk, source, inputJson));
  }

  dispose(): void {
    if (!this.disposed) {
      this.exports.DisposeContext(this.id);
      this.disposed = true;
    }
  }

  private live(): Exports {
    if (this.disposed) throw new Error(`script context ${this.id} is disposed`);
    return this.exports;
  }
}

export class MoonSharpRuntime {
  constructor(private readonly exports: Exports) {}

  get version(): string {
    return this.exports.Version();
  }

  /**
   * A new Lua state. With int64: true and lua: "5.2" it has the int64 and uint64 modules (docs/int64.md), with
   * luau: true scripts can use Luau's syntax (docs/lua-differences.md), with lua: "5.2" it runs Lua 5.2 and not 5.5, with
   * allowBytecode: true validate, load and run take a dump as text; instructionLimit and timeLimitMs stop a call
   * that runs too long, memoryLimit one that takes too much (docs/hosting.md, "Limits").
   */
  createContext(options: ContextOptions = {}): ScriptContext {
    // A misspelled limit is no limit. TypeScript finds it, JavaScript and options read from JSON do not.
    const known = ["int64", "luau", "lua", "allowBytecode", "instructionLimit", "timeLimitMs", "memoryLimit"];
    for (const name of Object.keys(options))
      if (!known.includes(name)) throw new TypeError(`createContext has no option ${name}, its options are ${known.join(", ")}`);
    const lua = options.lua ?? "5.5";
    if (lua !== "5.2" && lua !== "5.5") throw new TypeError(`unknown Lua version '${lua}' (5.2 or 5.5)`);
    if (options.int64 && lua === "5.5") throw new TypeError("int64 is for lua: '5.2'; Lua 5.5 has 64-bit integers of its own, leave the option out");
    const id = this.exports.CreateContext(options.int64 ?? false, options.luau ?? false, options.allowBytecode ?? false, options.instructionLimit ?? 0,
      options.timeLimitMs ?? 0, options.memoryLimit ?? 0, lua === "5.2");
    return new ScriptContext(this.exports, id);
  }
}

/**
 * Starts the .NET runtime and returns the API. frameworkUrl is the URL of the `_framework` folder
 * produced by `dotnet publish`, relative to the page (or to the worker script inside a Web Worker).
 */
export async function createMoonSharp(frameworkUrl = "./_framework"): Promise<MoonSharpRuntime> {
  const dotnetUrl = new URL(`${frameworkUrl}/dotnet.js`, globalThis.location.href).href;
  const { dotnet } = await import(/* @vite-ignore */ dotnetUrl);
  const runtime = await dotnet.create();
  const config = runtime.getConfig();
  const assemblyExports = await runtime.getAssemblyExports(config.mainAssemblyName);
  return new MoonSharpRuntime(assemblyExports.MoonSharp.Hosting.Browser.Exports as Exports);
}
