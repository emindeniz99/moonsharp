// Headless browser smoke test: in each browser, every fixture suite runs in the page and is checked
// against known-failures/browser-<browser>.json, and an eligibility call runs through a Web Worker.
// The browsers run beside each other, so the times it prints at the end are of a busy machine: name one
// browser to measure. The cases of a browser are printed together, with its summary after them.
// The page runs with a Turkish locale (the interpreter must not depend on the culture) and a fixed time
// zone, which os.date must follow (the runtime keeps its time zone data: InvariantTimezone stays off).
// usage: node test/smoke.mjs <published wwwroot> <fixturesDir> [chromium] [firefox] [webkit]
import fs from "node:fs";
import path from "node:path";
import { createRequire } from "node:module";
import { serve } from "./serve.mjs";

// require() also finds a globally installed Playwright, which ESM import does not.
const playwright = createRequire(import.meta.url)("playwright");

const [root, fixtures, ...names] = process.argv.slice(2);
const server = await serve(root, fixtures);
const origin = `http://127.0.0.1:${server.address().port}`;
let failed = 0;

// A new method with an expression tree that ILLink.Substitutions.xml of the interpreter does not name brings the assembly back: 72 KB.
const expressions = fs.readdirSync(path.join(root, "_framework")).filter(f => f.startsWith("System.Linq.Expressions."));
if (expressions.length > 0) { console.log(`FAIL  the trimmer kept ${expressions[0]}: which method is missing in ILLink.Substitutions.xml?`); failed++; }

try {
  const unknown = names.find(name => !["chromium", "firefox", "webkit"].includes(name));
  if (unknown) throw new Error(`unknown browser ${unknown}`);

  await Promise.all((names.length > 0 ? names : ["chromium"]).map(async name => {
    const browser = await playwright[name].launch();
    try {
      await smoke(browser, `browser-${name}`);
    } finally {
      await browser.close();
    }
  }));
} finally {
  server.close();
}

console.log(failed === 0 ? "browser smoke: all passed" : `browser smoke: ${failed} failed`);
process.exit(failed === 0 ? 0 : 1);

async function smoke(browser, host) {
  const context = await browser.newContext({ locale: "tr-TR", timezoneId: "Asia/Tokyo" });
  const page = await context.newPage();
  const transferred = [];
  page.on("response", async r => {
    try { transferred.push({ url: r.url(), bytes: (await r.body()).length }); } catch { }
  });
  page.on("pageerror", e => { console.log(`${host}: page error: ${e}`); failed++; });

  const t0 = Date.now();
  await page.goto(`${origin}/`);
  await page.waitForFunction(() => window.moonsharp !== undefined, null, { timeout: 60000 });
  const startupMs = Date.now() - t0;

  const suiteFiles = fs.readdirSync(fixtures).filter(f => f.endsWith(".suite.json")).sort();
  const report = await page.evaluate(async files => {
    const { runtime, runSuites } = window.moonsharp;
    const suites = [];
    for (const f of files) suites.push(...await runSuites(runtime, `./fixtures/${f}`));
    return { version: runtime.version, suites };
  }, suiteFiles);

  failed += checkKnownFailures(report.suites, host, path.join(fixtures, "known-failures", `${host}.json`));

  // The same eligibility call through the Web Worker.
  const viaWorker = await page.evaluate(async () => {
    const { WorkerClient } = await import("./js/worker-client.js");
    const w = WorkerClient.start("./js/worker.js");
    // Lua 5.2, where an integer beyond 2^53 is refused; a Lua 5.5 context keeps it.
    const ctx = await w.createContext({ lua: "5.2" });
    const src = await (await fetch("./fixtures/scripts/eligibility.lua")).text();
    await w.load(ctx, "eligibility", src);
    const r = await w.invoke(ctx, "eligibility", "eligible", [{ level: 12, country: "DE", flags: { beta: true } }, "offers"]);
    const big = await w.invoke(ctx, "eligibility", "eligible", { json: "[9007199254740993]" });
    const limited = await w.createContext({ instructionLimit: 100000 });
    const loop = await w.run(limited, "loop.lua", "while true do end");
    // bigint arguments are exact integers: one that a double holds, one that it does not.
    const kept = await w.run(ctx, "big.lua", "return function(x) return type(x) .. ' ' .. x end", 9007199254740992n);
    const refused = await w.run(ctx, "big.lua", "return function(x) return x end", [9007199254740993n]);
    // No call waits for an answer that cannot come.
    const outcome = p => Promise.race([p.then(() => "answered", e => e.message), new Promise(r => setTimeout(r, 10000, "waits"))]);
    const running = outcome(w.run(ctx, "forever.lua", "while true do end"));
    w.terminate();
    const missing = outcome(WorkerClient.start("./js/no-such-worker.js").version());
    return { r, big, loop, kept, refused, lost: [await running, await outcome(w.version()), await missing] };
  });

  const workerOk = viaWorker.r.ok && viaWorker.r.value === true && !viaWorker.big.ok && viaWorker.big.error.kind === "input"
    && !viaWorker.loop.ok && viaWorker.loop.error.kind === "interrupted"
    && viaWorker.kept.value === "number 9007199254740992" && !viaWorker.refused.ok && viaWorker.refused.error.kind === "input"
    && viaWorker.lost.join() === "the MoonSharp worker was terminated,the MoonSharp worker was terminated,the MoonSharp worker failed: its script did not load";
  console.log(`${workerOk ? "pass" : "FAIL"}  ${host} web worker / eligibility, 2^53+1 rejection, instruction limit, bigint, lost worker`);
  if (!workerOk) { failed++; console.log(JSON.stringify(viaWorker)); }

  const misspelled = await page.evaluate(() => {
    try { window.moonsharp.runtime.createContext({ memorylimit: 1000000 }); return "no error"; } catch (e) { return String(e); }
  });
  const misspelledOk = misspelled.startsWith("TypeError: createContext has no option memorylimit");
  const int64 = await page.evaluate(() => {
    try { window.moonsharp.runtime.createContext({ int64: true }); return "no error"; } catch (e) { return String(e); }
  });
  const int64Ok = int64.startsWith("TypeError: int64 is for lua: '5.2'");
  console.log(`${int64Ok ? "pass" : "FAIL"}  ${host} int64 in a Lua 5.5 context is an error`);
  if (!int64Ok) { failed++; console.log(int64); }
  console.log(`${misspelledOk ? "pass" : "FAIL"}  ${host} a misspelled option of createContext is an error`);
  if (!misspelledOk) { failed++; console.log(misspelled); }

  // The editor of the playground has a test of its own, editor.mjs.
  await page.waitForFunction(() => window.playground, null, { timeout: 60000 });
  // The playground itself: Run, and the switch for Luau's syntax, on the page and in the Web Worker.
  for (const inWorker of [false, true]) {
    await page.locator("#use-worker").setChecked(inWorker);
    const seen = [];
    for (const luau of [false, true]) {
      await page.locator("#luau").setChecked(luau);
      await page.evaluate(() => { window.playground.editor.value = "local n = 1 n += 1 print('n', n) return n"; });
      await page.locator("#status").evaluate(e => { e.textContent = ""; });
      await page.locator("#run").click();
      await page.waitForFunction(() => document.getElementById("status").textContent !== "");
      seen.push(await page.locator("#status").textContent(), await page.locator("#result").textContent(), await page.locator("#output").textContent());
    }
    const pageOk = seen[0].startsWith("run: syntax error at main:1") && seen[3].startsWith("run: ok") && seen[4] === "2" && seen[5] === "n\t2\n";
    console.log(`${pageOk ? "pass" : "FAIL"}  ${host} playground${inWorker ? " in a worker" : ""}: Run, Luau's syntax`);
    if (!pageOk) { failed++; console.log(JSON.stringify(seen)); }
  }

  // Local time is the browser's zone (UTC+9, no daylight saving time); "!" asks for UTC.
  const clock = await page.evaluate(() => window.moonsharp.runtime.createContext()
    .run("clock.lua", "return { os.date('%Y-%m-%d %H:%M', 0), os.date('!%Y-%m-%d %H:%M', 0) }"));
  const clockOk = clock.ok && clock.value[0] === "1970-01-01 09:00" && clock.value[1] === "1970-01-01 00:00";
  console.log(`${clockOk ? "pass" : "FAIL"}  ${host} os.date follows the browser's time zone`);
  if (!clockOk) { failed++; console.log(JSON.stringify(clock)); }

  // Cached invocation cost, including JSON marshaling between JS and .NET.
  const perf = await page.evaluate(async () => {
    const { runtime } = window.moonsharp;
    const ctx = runtime.createContext();
    const src = await (await fetch("./fixtures/scripts/eligibility.lua")).text();
    const t0 = performance.now();
    ctx.load("eligibility", src);
    const loadMs = performance.now() - t0;
    const args = [{ level: 12, country: "DE", flags: { beta: true } }, "offers"];
    for (let i = 0; i < 2000; i++) ctx.invoke("eligibility", "eligible", args);
    const n = 20000, t1 = performance.now();
    for (let i = 0; i < n; i++) ctx.invoke("eligibility", "eligible", args);
    const perCallUs = (performance.now() - t1) * 1000 / n;
    ctx.dispose();
    return { loadMs, perCallUs };
  });

  const bytes = transferred.reduce((s, t) => s + t.bytes, 0);
  const framework = transferred.filter(t => t.url.includes("/_framework/")).reduce((s, t) => s + t.bytes, 0);
  console.log(JSON.stringify({ host, engine: report.version, browser: browser.version(), startupMs, transferredBytes: bytes,
    frameworkBytes: framework, loadEligibilityMs: +perf.loadMs.toFixed(2), invokeUs: +perf.perCallUs.toFixed(2) }));
  await context.close();
}

/**
 * The same two-way check as the .NET runner (KnownFailures in FixtureRunner.cs): a new failure, a changed
 * detail, a listed failure that passes now and a listed case that no longer exists each count as a failure.
 */
function checkKnownFailures(suites, host, file) {
  const known = fs.existsSync(file) ? JSON.parse(fs.readFileSync(file, "utf8")) : {};
  const actual = {}, ran = new Set(), seen = new Set();
  const n = { cases: 0, passed: 0, known: 0, new: 0, changed: 0, fixed: 0, stale: 0 };

  for (const s of suites) {
    ran.add(s.suite);
    for (const c of s.cases) {
      const key = `${s.suite} / ${c.name}`, listed = Object.hasOwn(known, key);
      seen.add(key);
      n.cases++;
      if (!c.pass) actual[key] = c.detail;
      if (c.pass && !listed) { n.passed++; console.log(`pass  ${key}`); }
      else if (c.pass) { n.fixed++; console.log(`FIXED ${key}: passes now, remove it from ${path.basename(file)}`); }
      else if (!listed) { n.new++; console.log(`FAIL  ${key}: ${c.detail}`); }
      else if (known[key] !== c.detail) { n.changed++; console.log(`CHANGED ${key}: ${c.detail} (known: ${known[key]})`); }
      else { n.known++; console.log(`known ${key}: ${c.detail}`); }
    }
  }

  for (const key of Object.keys(known)) {
    const suite = key.split(" / ")[0];
    if (ran.has(suite) && !seen.has(key)) { n.stale++; console.log(`STALE ${key}: listed in ${path.basename(file)}, but there is no such case`); }
    else if (!ran.has(suite)) actual[key] = known[key];
  }

  console.log(`${host}: ${n.cases} cases, ${n.passed} passed, ${n.known} known failures; ${n.new} new, ${n.changed} changed, ${n.fixed} fixed, ${n.stale} stale`);
  const errors = n.new + n.changed + n.fixed + n.stale;
  if (errors > 0) {
    const sorted = Object.fromEntries(Object.keys(actual).sort().map(k => [k, actual[k]]));
    console.log(`The known failures changed. If that is intended, write this to ${file}:\n${JSON.stringify(sorted, null, 2)}`);
  }
  return errors;
}
