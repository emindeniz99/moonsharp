import { createMoonSharp, HostError, HostResult, MoonSharpRuntime, ScriptContext } from "./moonsharp.js";
import { runSuite, runSuites } from "./fixtures.js";
import { WorkerClient } from "./worker-client.js";
import { Checker } from "./checker.js";
import { readSuite, TestRun } from "./tests.js";
import { loadMonaco, Mark, ScriptEditor, textBoxEditor } from "./editor.js";

interface Sample { fn: string; args: string; source: string; expect: string }

// The example with several files comes from wwwroot/example, a copy of files that the .NET and Java hosts run too (build.mjs).
const GAME = "a game's rule, with tests";

const samples: Record<string, Sample> = {
  "a script (Run)": {
    fn: "",
    args: "",
    expect: '"expect": 3',
    source: `local words = { "one", "two", "three" }

for i, word in ipairs(words) do
  print(i, word)
end

return #words`,
  },
  "eligibility v1": {
    expect: '"expect": true',
    fn: "eligible",
    args: '[{ "level": 12, "country": "DE", "flags": { "beta": true } }, "offers"]',
    source: `local M = {}

function M.eligible(player, feature)
  print("checking " .. feature .. " for level " .. player.level)
  if player.level < 10 then return false end
  if feature == "offers" then return player.flags.beta == true end
  return true
end

return M`,
  },
  "eligibility v2 (stricter)": {
    expect: '"expect": false',
    fn: "eligible",
    args: '[{ "level": 12, "country": "DE", "flags": { "beta": true } }, "offers"]',
    source: `local M = {}

function M.eligible(player, feature)
  if player.level < 20 then return false end
  return feature ~= "offers" or player.flags.beta == true
end

return M`,
  },
  "json document": {
    expect: '"expect": { "id": "18446744073709551615", "tags": ["a", "b"], "items": [], "none": [], "ratio": 0.30000000000000004, "text": "Ünïcödé ✓" }',
    fn: "build",
    args: '[{ "id": "18446744073709551615", "tags": ["a", "b"], "items": [] }]',
    source: `local M = {}

function M.build(input)
  return {
    id = input.id,
    tags = input.tags,
    items = input.items,          -- an empty input array stays []
    none = json.emptyarray(),
    ratio = 0.1 + 0.2,
    text = "Ünïcödé ✓",
  }
end

return M`,
  },
  "runtime error": {
    expect: '"expectError": { "kind": "runtime", "line": 5 }',
    fn: "fail",
    args: '["boom"]',
    source: `local M = {}

function M.fail(reason)
  local t = nil
  return t.field .. reason      -- line 5: indexes nil
end

return M`,
  },
};

const $ = <T extends HTMLElement>(id: string) => document.getElementById(id) as T;
const status = $("status"), result = $("result"), output = $("output");

let runtime: MoonSharpRuntime;
let context: ScriptContext;
let worker: WorkerClient | null = null;
let workerContext = 0;
let editor: ScriptEditor = textBoxEditor($<HTMLTextAreaElement>("source"));

// What is wrong with the text: a mark in it and the message below. null: nothing is.
function showProblem(error: HostError | null) {
  // An error in a function of the library or of another module: the call in this script that led there.
  const place = error && [error, ...error.frames].find(f => "chunk" in f && f.chunk === moduleId() && f.line !== null) as Omit<Mark, "message"> | undefined;
  const message = error?.message.replace(/^[^\n]*?:\(\d+,\d+(-\d+)?(,\d+-\d+)?\): /, "") ?? "";   // the place is said already
  editor.mark(place ? [{ message, line: place.line, column: place.column, endLine: place.endLine, endColumn: place.endColumn }] : []);
  $("problem").textContent = place ? `Line ${place.line}${place.column !== null ? `, column ${place.column}` : ""}: ${message}` : "";
}

// The names for completion and hover, from wwwroot/api. Without the file there are none.
let names = "";

async function know(file: string) {
  names = file;
  if (editor.kind === "text box") return;
  try {
    const api = await (await fetch(`./api/${file}.json`)).json();
    if (names === file) editor.know(api);   // else another sample was chosen meanwhile
  } catch (e) {
    console.warn(`No names for the editor, ${file}.json did not load:`, e);
  }
}

const checker = new Checker(() => options(), showProblem);

function textChanged() {
  files.set(file, editor.value);
  showProblem(null);   // it was about the text before
  checker.textChanged(moduleId(), source());
}

// text is what ran. When somebody has typed since, the editor holds another one, and its marks are the checker's.
function show(r: HostResult, label: string, text: string) {
  if (text === source()) {
    checker.answered();
    showProblem(r.ok ? null : r.error);
  }
  output.textContent = r.output;
  if (r.ok) {
    const t = r.timing.compileMs ?? r.timing.runMs;
    status.className = "status ok";
    status.textContent = `${label}: ok${t !== undefined ? ` in ${t} ms` : ""}`;
    result.textContent = JSON.stringify(r.value, null, 2);
  } else {
    status.className = "status bad";
    const where = r.error.line !== null ? ` at ${r.error.chunk}:${r.error.line}` : "";
    status.textContent = `${label}: ${r.error.kind} error${where}`;
    result.textContent = r.error.message + (r.error.stack.length ? "\n\n" + r.error.stack.join("\n") : "");
  }
}

const moduleId = () => $<HTMLInputElement>("module").value;
const fnName = () => $<HTMLInputElement>("function").value;
const source = () => editor.value;

function args(): { json: string } {
  const text = $<HTMLTextAreaElement>("args").value.trim();
  return { json: text === "" ? "[]" : text };   // passed as text, so large integers are not rounded by JSON.parse
}

// A script typed here that never returns or that fills the memory stops instead of freezing the page.
const options = () => ({ timeLimitMs: 5000, memoryLimit: 64 * 1024 * 1024, luau: $<HTMLInputElement>("luau").checked });

async function useWorker(): Promise<boolean> {
  if (!$<HTMLInputElement>("use-worker").checked) return false;
  if (!worker) {
    worker = WorkerClient.start();
    workerContext = await worker.createContext(options());
  }
  return true;
}

async function load(text: string) {
  const r = (await useWorker())
    ? await worker!.load(workerContext, moduleId(), text)
    : context.load(moduleId(), text);
  show(r, "load", text);
  return r.ok;
}

$("validate").onclick = async () => {
  const text = source();
  show((await useWorker()) ? await worker!.validate(workerContext, moduleId(), text) : context.validate(moduleId(), text), "validate", text);
};

$("run").onclick = async () => {
  const text = source();
  show((await useWorker()) ? await worker!.run(workerContext, moduleId(), text) : context.run(moduleId(), text), "run", text);
};

// The syntax is a choice of the context: new ones, without the modules of the old.
$("luau").onchange = () => {
  context.dispose();
  context = runtime.createContext(options());
  worker?.terminate();
  worker = null;
  checker.reset();
  textChanged();
};

$("load").onclick = () => load(source());

$("invoke").onclick = async () => {
  const text = source();
  if (!(await load(text))) return;
  const r = (await useWorker())
    ? await worker!.invoke(workerContext, moduleId(), fnName(), args())
    : context.invoke(moduleId(), fnName(), args());
  show(r, "invoke", text);
};

$("bench").onclick = async () => {
  const text = source();
  if (!(await load(text))) return;
  const n = 1000, a = args(), inWorker = await useWorker();
  const start = performance.now();
  let last: HostResult | undefined;
  for (let i = 0; i < n; i++)
    last = inWorker ? await worker!.invoke(workerContext, moduleId(), fnName(), a) : context.invoke(moduleId(), fnName(), a);
  const perCall = (performance.now() - start) / n;
  show(last!, "invoke", text);
  status.textContent += ` · ${n} calls, ${(perCall * 1000).toFixed(1)} µs per call including JSON marshaling`;
};

$("fixtures").onclick = async () => {
  const report = await runSuite(runtime, "./fixtures/logic.suite.json");
  const failed = report.cases.filter(c => !c.pass).length;
  const rows = report.cases.map(c =>
    `<tr><td class="${c.pass ? "pass" : "fail"}">${c.pass ? "pass" : "FAIL"}</td><td>${escape(c.name)}${c.detail ? "<br>" + escape(c.detail) : ""}</td></tr>`);
  $("fixture-report").innerHTML = `<p>${report.cases.length - failed} passed, ${failed} failed</p><table>${rows.join("")}</table>`;
};

function escape(s: string) {
  return s.replace(/[&<>"]/g, ch => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;" }[ch]!));
}

// The files of the page by the paths that a suite has for them. The samples but one have a single file, without a suite.
let files = new Map<string, string>();
let file = "main.lua";

function showFile(path: string) {
  file = path;
  $<HTMLSelectElement>("file").value = path;
  $<HTMLInputElement>("module").value = path.replace(/^.*\//, "").replace(/\.lua$/, "");
  editor.value = files.get(path) ?? "";
}

function showFiles(all: Map<string, string>) {
  files = all;
  const select = $<HTMLSelectElement>("file");
  select.replaceChildren(...[...all.keys()].map(path => new Option(path, path)));
  $("files").hidden = all.size < 2;
  showFile([...all.keys()][0]);
}

async function selectGame() {
  const text = async (path: string) => {
    const r = await fetch(`./example/${path}`);
    if (!r.ok) throw new Error(`${path}: ${r.status}`);
    return r.text();
  };
  const suite = await text("healing.suite.json"), paths = Object.values(readSuite(suite).modules!);
  const texts = await Promise.all(paths.map(text));
  if ($<HTMLSelectElement>("sample").value !== GAME) return;   // another one was chosen meanwhile
  $<HTMLTextAreaElement>("suite").value = suite;
  $<HTMLTextAreaElement>("args").value = '[{ "Health": 10 }, "boss"]';
  $<HTMLInputElement>("function").value = "help";
  showFiles(new Map(paths.map((path, i) => [path, texts[i]])));
  await know("game");
  showTab("tests");
}

async function selectSample(name: string) {
  if (name === GAME) return selectGame();
  const s = samples[name];
  void know("library");
  $<HTMLTextAreaElement>("suite").value = suiteOf(s);
  showFiles(new Map([["main.lua", s.source]]));
  $<HTMLTextAreaElement>("args").value = s.args;
  $<HTMLInputElement>("function").value = s.fn;
}

// A suite with one case for a sample of one file.
function suiteOf(s: Sample): string {
  const call = s.fn ? `"module": "main", "function": "${s.fn}",\n      "args": ${s.args}` : `"op": "run", "source": "return require('main')"`;
  return `{
  "suite": "mine",
  "context": { "timeLimitMs": 1000, "memoryLimit": 67108864 },
  "modules": { "main": "main.lua" },
  "cases": [
    { "name": "it answers", ${call},
      ${s.expect} }
  ]
}`;
}

function showTab(name: "result" | "tests") {
  for (const other of ["result", "tests"]) {
    const selected = other === name;
    $(`tab-${other}`).setAttribute("aria-selected", String(selected));
    $(`tab-${other}`).tabIndex = selected ? 0 : -1;
    $(`panel-${other}`).hidden = !selected;
  }
}

for (const name of ["result", "tests"] as const) {
  $(`tab-${name}`).onclick = () => showTab(name);
  $(`tab-${name}`).onkeydown = e => {
    if (e.key !== "ArrowLeft" && e.key !== "ArrowRight") return;
    const other = name === "result" ? "tests" : "result";
    showTab(other);
    $(`tab-${other}`).focus();
  };
}

// The runners give an error as JSON, which the lists of known failures compare. A person needs its text.
function readable(detail: string): string {
  const m = detail.match(/^(?:unexpected error: )?(\{"kind":.*\})$/s);
  if (!m) return detail;
  const error = JSON.parse(m[1]) as HostError;
  return `${error.kind} error: ${error.message}`;
}

$("run-tests").onclick = async () => {
  const summary = $("test-summary"), table = $("test-report"), start = $<HTMLButtonElement>("run-tests"), stop = $("stop-tests");
  const say = (text: string, kind = "") => { summary.className = kind; summary.textContent = text; };
  table.replaceChildren();
  files.set(file, editor.value);

  let run: TestRun | null = null, stopped = false;
  try {
    const suite = readSuite($<HTMLTextAreaElement>("suite").value);
    start.disabled = true;
    stop.hidden = false;
    say("Running…");
    run = new TestRun();
    stop.onclick = () => { stopped = true; run!.stop(); };
    const reports = await run.run(suite, path => files.get(path));
    const cases = reports.flatMap(r => r.cases.map(c => ({ ...c, name: reports.length > 1 ? `${r.suite}: ${c.name}` : c.name })));
    const failed = cases.filter(c => !c.pass).length;
    for (const c of cases) {
      const row = document.createElement("tr"), mark = row.insertCell(), text = row.insertCell();
      mark.className = c.pass ? "pass" : "fail";
      mark.textContent = c.pass ? "pass" : "FAIL";
      text.textContent = c.name;
      if (c.detail) { const code = document.createElement("code"); code.textContent = readable(c.detail); text.append(document.createElement("br"), code); }
      table.append(row);
    }
    say(`${cases.length - failed} passed, ${failed} failed`, failed ? "bad" : "ok");
  } catch (e) {
    say(stopped ? "Stopped." : `Not run: ${(e as Error).message}`, "bad");
  } finally {
    start.disabled = false;
    stop.hidden = true;
  }
};

async function main() {
  const select = $<HTMLSelectElement>("sample");
  for (const name of [...Object.keys(samples), GAME]) select.add(new Option(name, name));
  $<HTMLSelectElement>("file").onchange = () => showFile($<HTMLSelectElement>("file").value);
  select.onchange = () => {
    selectSample(select.value).catch(e => { status.className = "status bad"; status.textContent = `The sample did not load: ${e}`; });
  };
  await selectSample(select.value);

  const start = performance.now();
  runtime = await createMoonSharp("./_framework");
  context = runtime.createContext(options());
  $("engine").textContent = runtime.version;
  // The page is drawn and editable while the runtime downloads; the buttons need it.
  document.querySelectorAll<HTMLButtonElement | HTMLInputElement>("[disabled]").forEach(control => { control.disabled = false; });
  status.className = "status ok";
  status.textContent = `Runtime ready in ${(performance.now() - start).toFixed(0)} ms`;
  (window as any).moonsharp = { runtime, runSuite, runSuites };   // used by the Playwright smoke test

  // After the runtime, so that the first load is no larger (test/budget.mjs).
  const monaco = await loadMonaco($<HTMLTextAreaElement>("source"), $("editor"));
  if (monaco) {
    editor = monaco;
    await know(names);
  }
  editor.onChange = textChanged;
  textChanged();
  (window as any).playground = { get editor() { return editor; } };   // used by test/editor.mjs
}

main().catch(err => {
  status.className = "status bad";
  status.textContent = `Runtime failed to start: ${err}`;
});
