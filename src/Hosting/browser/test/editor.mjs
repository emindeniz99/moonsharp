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
  const type = async (page, text) => {
    await page.locator(".monaco-editor .view-lines").first().click();
    await page.keyboard.press("ControlOrMeta+A");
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
    check(`${name} a syntax error is shown while typing`, wrong && await page.locator(".squiggly-error").count() === 1, message);
    await type(page, "local n = 1\nif n == 2 then\nend\n");
    check(`${name} and goes when it is repaired`, await problemIs(page, "") && await page.locator(".squiggly-error").count() === 0, await problem(page));
    await type(page, "if x then");
    check(`${name} an error at the end of the text has a mark`, await problemIs(page, "Line 1") && await page.locator(".squiggly-error").count() === 1, await problem(page));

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
      check(`${name} an error of the run marks its line${inWorker ? ", in a worker" : ""}`, await problemIs(page, "Line 2, column") && await page.locator(".squiggly-error").count() === 1, await problem(page));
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
    check(`${name} no error in the page`, page.errors.length === 0, page.errors);
    if (shots) { await type(page, "local n = 1\nif n = 2 then\n  print(n)\nend\n"); await problemIs(page, "Line 2"); await page.screenshot({ path: `${shots}/editor-${name}.png` }); }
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
