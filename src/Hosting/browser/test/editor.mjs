// The editor of the playground in a real browser: Monaco in place of the text box, and errors while typing.
// usage: node test/editor.mjs <published wwwroot> <fixturesDir> [browser...] [--shot folder]
import { createRequire } from "node:module";
import { serve } from "./serve.mjs";

const playwright = createRequire(import.meta.url)("playwright");
const args = process.argv.slice(2), at = args.indexOf("--shot");
const shots = at < 0 ? null : args.splice(at, 2)[1];
const [root, fixtures, ...names] = args;
const server = await serve(root, fixtures);
const origin = `http://127.0.0.1:${server.address().port}/`;
let failed = 0;

function check(name, ok, seen) {
  console.log(`${ok ? "pass" : "FAIL"}  ${name}${ok ? "" : ": " + JSON.stringify(seen)}`);
  if (!ok) failed++;
}

for (const name of names.length ? names : ["chromium"]) {
  const browser = await playwright[name].launch();
  const open = async (options = {}, before = async () => {}) => {
    const context = await browser.newContext({ viewport: { width: 1280, height: 900 }, deviceScaleFactor: 2, ...options });
    const page = await context.newPage();
    page.errors = [];
    page.on("pageerror", e => page.errors.push(String(e)));
    await before(page);
    await page.goto(origin);
    return page;
  };
  const ready = page => page.waitForFunction(() => window.playground, null, { timeout: 60000 });
  const kind = page => page.evaluate(() => window.playground.editor.kind);
  const problem = page => page.locator("#problem").textContent();
  const problemIs = (page, text) => page.waitForFunction(t => t === "" ? document.getElementById("problem").textContent === "" : document.getElementById("problem").textContent.includes(t), text, { timeout: 30000 }).then(() => true, () => false);
  // Monaco draws a mark one frame after the text beside it is there.
  const marksAre = (page, count) => page.waitForFunction(n => document.querySelectorAll(".squiggly-error").length === n, count, { timeout: 5000 }).then(() => true, () => false);
  // Monaco takes the keys of a Mac when the browser says that it runs on one, and Playwright's WebKit says so on Linux too.
  const press = async (page, key) => page.keyboard.press(`${await page.evaluate(() => navigator.userAgent.includes("Macintosh")) ? "Meta" : "Control"}+${key}`);
  const type = async (page, text) => {
    await page.locator(".monaco-editor .view-lines").first().click();
    await press(page, "A");
    await page.keyboard.press("Delete");
    await page.keyboard.insertText(text);
  };

  try {
    // Somebody types while the runtime loads: the text, the place of the cursor and the focus stay.
    let early = null;
    const page = await open({}, page => page.route("**/monaco/**", async r => {
      early ??= !await page.evaluate(() => "moonsharp" in window);
      await r.continue();
    }));
    await page.locator("#source").fill("return 'early'");
    await page.locator("#source").evaluate(e => e.setSelectionRange(8, 13));
    await ready(page);
    check(`${name} Monaco takes the place of the text box`, await kind(page) === "monaco" && !await page.locator("#source").isVisible(), await kind(page));
    check(`${name} nothing of Monaco is asked for before the runtime is ready`, early === false, early);
    await page.keyboard.type("late");
    const text = await page.evaluate(() => window.playground.editor.value);
    check(`${name} what was typed before stays, with the cursor`, text === "return 'late'", text);

    await type(page, "local n = 1\nif n = 2 then\nend\n");
    const wrong = await problemIs(page, "Line 2, column 6:"), message = await problem(page);
    check(`${name} a syntax error is shown while typing`, wrong && await marksAre(page, 1), message);
    await type(page, "local n = 1\nif n == 2 then\nend\n");
    check(`${name} and goes when it is repaired`, await problemIs(page, "") && await marksAre(page, 0), await problem(page));
    await type(page, "if x then");
    check(`${name} an error at the end of the text has a mark`, await problemIs(page, "Line 1") && await marksAre(page, 1), await problem(page));

    // Only the last text counts: an answer for an older one must not come through.
    await type(page, "x = = 1");
    await page.waitForTimeout(320);
    await type(page, "x = 1");
    await page.waitForTimeout(1500);
    check(`${name} no error of an older text`, await problem(page) === "", await problem(page));

    for (const inWorker of [false, true]) {
      await page.locator("#use-worker").setChecked(inWorker);
      await type(page, "local t = {}\nlocal function f() return t.a.b end\nprint(f())\n");
      await page.locator("#run").click();
      check(`${name} an error of the run marks its line${inWorker ? ", in a worker" : ""}`, await problemIs(page, "Line 2, column") && await marksAre(page, 1), await problem(page));
      // The check of the typed text ends later than the run and finds nothing wrong.
      await page.waitForTimeout(1500);
      check(`${name} and the mark stays${inWorker ? ", in a worker" : ""}`, await problem(page) !== "" && await page.locator(".squiggly-error").count() === 1, await problem(page));
    }
    await type(page, "string.rep()\n");
    await page.locator("#run").click();
    check(`${name} an error of the library marks the call`, await problemIs(page, "Line 1"), await problem(page));

    await type(page, "local n = 1 n += 1 return n");
    const refused = await problemIs(page, "Line 1");
    await page.locator("#luau").check();
    check(`${name} the switch for Luau's syntax checks again`, refused && await problemIs(page, ""), await problem(page));
    await page.locator("#sample").selectOption("runtime error");
    check(`${name} a sample goes into the editor`, (await page.evaluate(() => window.playground.editor.value)).includes("function M.fail"), "");
    // Completion, hover and call help, with keys and mouse.
    const shown = () => page.locator(".suggest-widget.visible .monaco-list-row").allTextContents().then(rows => rows.map(r => r.trim()));
    await type(page, "local s = 'x'\n");
    await page.keyboard.type("s:up");
    await page.locator(".suggest-widget.visible").waitFor({ timeout: 10000 });
    const offered = await shown();
    await page.keyboard.press("Enter");
    const completed = await page.evaluate(() => window.playground.editor.value);
    check(`${name} completion by keys`, offered[0]?.startsWith("upper") && completed.endsWith("s:upper"), [offered, completed]);
    await page.keyboard.type("() string.rep(");
    await page.locator(".parameter-hints-widget.visible").waitFor({ timeout: 10000 });
    check(`${name} help for a call`, (await page.locator(".parameter-hints-widget .signature").textContent()).includes("rep(s: string, n: integer, sep?: string): string"), "");
    await type(page, "print(math.floor(1.5))");
    // The colours come a moment after the text, and a word that is drawn anew under a mouse at rest shows nothing.
    for (let i = 0; i < 5 && await page.locator(".monaco-hover:visible").count() === 0; i++) {
      await page.mouse.move(5, 5);
      // The place of the word itself: its span can hold "math." too, and then the width of the letters says what is in its middle.
      const at = await page.evaluate(() => {
        const walker = document.createTreeWalker(document.querySelector(".view-lines"), NodeFilter.SHOW_TEXT);
        while (walker.nextNode()) {
          const i = walker.currentNode.data.indexOf("floor");
          if (i < 0) continue;
          const word = document.createRange();
          word.setStart(walker.currentNode, i);
          word.setEnd(walker.currentNode, i + 5);
          const r = word.getBoundingClientRect();
          return { x: r.x + r.width / 2, y: r.y + r.height / 2 };
        }
      });
      if (at) await page.mouse.move(at.x, at.y);
      await page.locator(".monaco-hover:visible").first().waitFor({ timeout: 2000 }).catch(() => {});
    }
    const hover = await page.locator(".monaco-hover:visible").first().textContent();
    check(`${name} hover`, hover.includes("floor(x: number): integer") && hover.includes("The largest integer"), hover);

    await press(page, "F");
    check(`${name} find`, await page.locator(".find-widget.visible").waitFor({ timeout: 5000 }).then(() => true, () => false), "");
    await page.keyboard.press("Escape");

    // api/library.lua and the generated file have the names that a context has, no more and no fewer.
    const differences = await page.evaluate(async () => {
      const api = await (await fetch("./api/library.json")).json();
      const run = window.moonsharp.runtime.createContext().run("names", `local all = {}
        for name, value in pairs(_G) do
          if type(name) == "string" then
            all[#all + 1] = name
            if type(value) == "table" and value ~= _G then for field in pairs(value) do if type(field) == "string" then all[#all + 1] = name .. "." .. field end end end
          end
        end
        return all`);
      const known = Object.entries(api.globals).flatMap(([n, m]) => [n, ...Object.keys(api.classes[m.type]?.members ?? {}).map(f => `${n}.${f}`)]);
      return { missing: run.value.filter(n => !known.includes(n) && !n.startsWith("__")), tooMany: known.filter(n => !run.value.includes(n)) };
    });
    check(`${name} the names of the library are those of a context`, differences.missing.length + differences.tooMany.length === 0, differences);
    // The tab "Tests": every sample's own suite is green, a changed rule is red with the difference, and Stop ends a loop.
    const report = async () => {
      await page.locator("#run-tests").click();
      await page.waitForFunction(() => /passed|Not run|Stopped/.test(document.getElementById("test-summary").textContent), null, { timeout: 30000 });
      return [await page.locator("#test-summary").textContent(), await page.locator("#test-report .fail").count(), await page.locator("#test-report code").allTextContents()];
    };
    await page.locator("#luau").uncheck();
    await page.locator("#tab-tests").click();
    const greens = [];
    for (const sample of await page.locator("#sample option").allTextContents()) {
      await page.locator("#sample").selectOption(sample);
      await page.waitForFunction(game => document.getElementById("suite").value.includes('"healing"') === game, sample.includes("tests"));
      greens.push((await report())[0]);
    }
    check(`${name} the suite of each sample passes`, greens.join() === [...Array(5).fill("1 passed, 0 failed"), "6 passed, 0 failed"].join(), greens);
    // The files of the last sample, and the names of the game.
    const rule = await page.evaluate(() => window.playground.editor.value);
    await page.evaluate(() => { const e = window.playground.editor; e.value = e.value.replace("40 or 20", "30 or 20"); });
    const red = await report();
    check(`${name} a changed rule is red, with the difference`, red[0] === "5 passed, 1 failed" && red[1] === 1 && red[2][0] === "$.healed: expected 40, got 30", red);
    await page.locator("#file").selectOption("scripts/healing_standins.lua");
    const other = await page.evaluate(() => window.playground.editor.value);
    await page.locator("#file").selectOption("scripts/healing.lua");
    check(`${name} each file keeps its changes`, other.includes("function Player:Heal") && (await page.evaluate(() => window.playground.editor.value)).includes("30 or 20"), other);
    await type(page, "---@param p Sample.Player\nlocal function f(p)\n");
    await page.keyboard.type("p.Hea");
    await page.locator(".suggest-widget.visible").waitFor({ timeout: 10000 });
    check(`${name} the names of the game complete`, (await shown()).some(r => r.startsWith("Health")), await shown());
    await page.keyboard.press("Escape");
    await page.evaluate(text => { window.playground.editor.value = text.replace("local M = {}", "local M = {} while true do end"); }, rule);
    const suite = await page.locator("#suite").inputValue();
    const limited = await report();
    check(`${name} the limits of the suite hold`, limited[1] === 8 && limited[2][0] === "interrupted error: instruction limit of 1000000 exceeded", limited);
    await page.locator("#suite").fill(suite.replace(/"context": .*\n/, "\n"));
    await page.locator("#run-tests").click();
    await page.waitForTimeout(1500);
    const busy = await page.locator("#test-summary").textContent();
    await page.locator("#stop-tests").click();
    await page.waitForFunction(() => document.getElementById("test-summary").textContent === "Stopped.", null, { timeout: 5000 });
    check(`${name} without limits Stop ends the run`, busy === "Running…" && await page.locator("#run-tests").isEnabled(), busy);
    for (const [text, says] of [["{ ", "Not run: "], ["{}", 'Not run: "suite", the name, is missing'], ['{ "suite": "x", "modules": { "a": "none.lua" }, "cases": [] }', "Not run: the page has no file none.lua"],
      ['{ "suite": "x", "context": { "memorylimit": 1 }, "cases": [] }', "createContext has no option memorylimit"]]) {
      await page.locator("#suite").fill(text);
      const seen = (await report())[0];
      check(`${name} what is wrong with a suite: ${says}`, seen.includes(says), seen);
    }
    check(`${name} no error in the page`, page.errors.length === 0, page.errors);
    if (shots) {
      await page.locator("#sample").selectOption(await page.locator("#sample option").last().textContent());
      await page.waitForFunction(() => document.getElementById("suite").value.includes("healing"));
      await page.evaluate(() => { const e = window.playground.editor; e.value = e.value.replace("40 or 20", "30 or 20"); });
      await report();
      await page.evaluate(() => { const e = window.playground.editor; e.value = e.value.replace("return 0 end", "return 0"); });
      await page.waitForFunction(() => document.getElementById("problem").textContent !== "");
      await page.mouse.move(5, 5);
      await page.locator("section.editor").screenshot({ path: `${shots}/browser-editor-${name}.png` });
      await page.locator("section.results").screenshot({ path: `${shots}/browser-tests-${name}.png` });
    }
    await page.context().close();

    // Without Monaco: the page works as before, and the message is below the text.
    for (const [why, options, before] of [
      ["its files are missing", {}, page => page.route("**/monaco/**", r => r.abort())],
      ["the device is a phone", name === "firefox" ? null : { hasTouch: true, isMobile: true }, async () => {}],
    ]) {
      if (options === null) continue; // Playwright has no phones in Firefox
      const plain = await open(options, before);
      const asked = [];
      plain.on("request", r => { if (r.url().includes("/monaco/")) asked.push(r.url()); });
      await ready(plain);
      await plain.locator("#source").fill("x = = 1");
      check(`${name} the text box stays when ${why}`, await kind(plain) === "text box" && await problemIs(plain, "Line 1, column 5"), [await kind(plain), await problem(plain)]);
      if (options.isMobile) check(`${name} and a phone downloads nothing of Monaco`, asked.length === 0, asked);
      await plain.context().close();
    }
  } finally {
    await browser.close();
  }
}

server.close();
console.log(failed === 0 ? "browser editor: all passed" : `browser editor: ${failed} failed`);
process.exit(failed === 0 ? 0 : 1);
