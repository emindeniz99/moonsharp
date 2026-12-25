// Runs the shared fixture suites (src/Hosting/fixtures) with the same rules as the .NET and Java runners.
import { ContextOptions, MoonSharpRuntime, HostError, HostResult, Position, toJson } from "./moonsharp.js";

export interface CaseReport { name: string; pass: boolean; detail: string | null }
export interface SuiteReport { suite: string; cases: CaseReport[] }

type Answer = HostResult | Promise<HostResult>;

/** What a suite needs of a context: a ScriptContext, or one in a Web Worker, whose answers come later. */
export interface SuiteContext {
  load(module: string, source: string): Answer;
  validate(chunk: string, source: string): Answer;
  invoke(module: string, fn: string, args: unknown[] | { json: string }): Answer;
  runJson(chunk: string, source: string, inputJson: string | null): Answer;
  dispose(): void;
}

/** A suite file (src/Hosting/fixtures/README.md), read. */
export interface Suite {
  suite: string;
  context?: Omit<ContextOptions, "lua"> & { lua?: string | string[] };
  modules?: Record<string, string>;
  cases: Case[];
}

interface Case {
  name: string; op?: string; module?: string; function?: string;
  args?: unknown[]; argsJson?: string; expect?: unknown; expectOutput?: string;
  expectError?: { kind?: string; messageContains?: string } & Partial<Position> & Partial<Pick<HostError, "variable" | "frames">>;
  chunk?: string; source?: string; repeat?: number; input?: unknown; inputJson?: string;
}

/**
 * "lua" in a suite's context is one version or a list of them: the suite then runs once in each, and from the
 * second on its name ends in "@" and the version.
 */
export async function runSuites(runtime: MoonSharpRuntime, suiteUrl: string): Promise<SuiteReport[]> {
  const lua = (await (await fetch(suiteUrl)).json()).context?.lua;
  if (!Array.isArray(lua)) return [await runSuite(runtime, suiteUrl)];
  const reports: SuiteReport[] = [];
  for (const version of lua as string[]) reports.push(await runSuite(runtime, suiteUrl, version));
  return reports;
}

export async function runSuite(runtime: MoonSharpRuntime, suiteUrl: string, lua?: string): Promise<SuiteReport> {
  const suite = await (await fetch(suiteUrl)).json();
  const base = new URL(".", new URL(suiteUrl, location.href));
  return runCases(suite, async path => (await fetch(new URL(path, base))).text(), options => runtime.createContext(options), lua);
}

/** Runs the cases of a suite in one new context. read gives the text of a script by the path that the suite has for it. */
export async function runCases(suite: Suite, read: (path: string) => Promise<string>,
  create: (options: ContextOptions) => SuiteContext | Promise<SuiteContext>, lua?: string): Promise<SuiteReport> {
  const listed = Array.isArray(suite.context?.lua) ? suite.context!.lua as string[] : null;
  const version = lua ?? (listed ? listed[0] : suite.context?.lua as string | undefined);
  const context = await create((version === undefined ? suite.context ?? {} : { ...suite.context, lua: version }) as ContextOptions);
  const cases: CaseReport[] = [];

  try {
    for (const [id, path] of Object.entries(suite.modules ?? {})) {
      const loaded = await context.load(id, await read(path));
      if (!loaded.ok) cases.push({ name: `load ${id}`, pass: false, detail: JSON.stringify(loaded.error) });
    }

    for (const c of suite.cases) {
      const detail = check(c, await execute(context, c));
      cases.push({ name: c.name, pass: detail === null, detail });
    }
  } finally {
    context.dispose();
  }

  return { suite: listed && version !== listed[0] ? `${suite.suite}@${version}` : suite.suite, cases };
}

function execute(context: SuiteContext, c: Case): Answer {
  const source = (c.source ?? "").repeat(c.repeat ?? 1); // "repeat" makes a long source of a short one
  switch (c.op ?? "invoke") {
    case "invoke":
      return context.invoke(c.module!, c.function!, c.argsJson !== undefined ? { json: c.argsJson } : c.args ?? []);
    case "load":
      return context.load(c.chunk ?? c.name, source);
    case "validate":
      return context.validate(c.chunk ?? c.name, source);
    case "run":
      return context.runJson(c.chunk ?? c.name, source, c.inputJson ?? (c.input === undefined ? null : toJson(c.input)));
    default:
      throw new Error(`unknown op ${c.op}`);
  }
}

export function check(c: Case, r: HostResult): string | null {
  if (c.expectOutput !== undefined && c.expectOutput !== r.output) return `output: expected "${c.expectOutput}", got "${r.output}"`;
  if (!c.expectError) {
    if (!r.ok) return `unexpected error: ${JSON.stringify(r.error)}`;
    return diff(c.expect, r.value, "$");
  }
  if (r.ok) return `expected an error, got ${JSON.stringify(r.value)}`;
  const e = c.expectError;
  if (e.kind !== undefined && e.kind !== r.error.kind) return `error kind: expected ${e.kind}, got ${r.error.kind} (${r.error.message})`;
  if (e.messageContains !== undefined && !r.error.message.includes(e.messageContains))
    return `error message: expected to contain "${e.messageContains}", got "${r.error.message}"`;
  if (e.line !== undefined && e.line !== r.error.line) return `error line: expected ${e.line}, got ${r.error.line}`;
  if (e.chunk !== undefined && e.chunk !== r.error.chunk) return `error chunk: expected ${e.chunk}, got ${r.error.chunk}`;
  for (const name of ["column", "endLine", "endColumn", "variable", "frames"] as const) {
    const difference = name in e ? diff(e[name], r.error[name], `error.${name}`) : null;
    if (difference !== null) return difference;
  }
  return null;
}

/** Structural comparison: object key order is ignored, numbers compare by value. */
export function diff(expected: unknown, actual: unknown, path: string): string | null {
  const show = (v: unknown) => JSON.stringify(v ?? null);
  const kind = (v: unknown) => (v === null || v === undefined ? "null" : Array.isArray(v) ? "array" : typeof v);

  if (kind(expected) !== kind(actual)) return `${path}: expected ${show(expected)}, got ${show(actual)}`;

  if (Array.isArray(expected)) {
    const a = actual as unknown[];
    if (expected.length !== a.length) return `${path}: expected ${expected.length} items, got ${a.length} (${show(actual)})`;
    for (let i = 0; i < expected.length; i++) {
      const d = diff(expected[i], a[i], `${path}[${i}]`);
      if (d) return d;
    }
    return null;
  }

  if (kind(expected) === "object") {
    const e = expected as Record<string, unknown>, a = actual as Record<string, unknown>;
    for (const k of Object.keys(e)) {
      if (!(k in a)) return `${path}.${k}: missing (expected ${show(e[k])})`;
      const d = diff(e[k], a[k], `${path}.${k}`);
      if (d) return d;
    }
    for (const k of Object.keys(a)) if (!(k in e)) return `${path}.${k}: unexpected key (value ${show(a[k])})`;
    return null;
  }

  return expected === actual || kind(expected) === "null" ? null : `${path}: expected ${show(expected)}, got ${show(actual)}`;
}
