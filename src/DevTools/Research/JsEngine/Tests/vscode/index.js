// Runs inside VS Code (--extensionTestsPath): starts the configuration that Add Configuration writes, and debugs the program that waits at its port. vscode.sh starts both.
const vscode = require("vscode"), fs = require("fs"), path = require("path");

const { VSIX_NAME: type, FILES: files } = process.env;
const results = [], waiting = [], stops = [], said = [];
const check = (what, got, expected) => {
  const ok = JSON.stringify(got) === JSON.stringify(expected);
  results.push(`${ok ? "ok" : "FAILED"} ${what}${ok ? "" : `: ${JSON.stringify(got)} and not ${JSON.stringify(expected)}`}`);
};
const stopped = () => new Promise((yes, no) => {
  if (stops.length) return yes(stops.shift());
  waiting.push(yes);
  setTimeout(() => no(new Error("no stop within 30 seconds")), 30000);
});

exports.run = async () => {
  try {
    const extension = vscode.extensions.getExtension(process.env.VSIX_ID), folder = vscode.workspace.workspaceFolders[0];
    check("the extension is there", !!extension, true);
    // What a person gets: the first configuration of the extension in launch.json.
    const { debuggers: [{ initialConfigurations, configurationSnippets: [{ body }] }] } = extension.packageJSON.contributes;
    check("the snippet is the same", JSON.parse(JSON.stringify(body).replace(/\^\\"\\\\\$\{workspaceFolder\}\\"/, "${workspaceFolder}")), initialConfigurations[0]);
    fs.mkdirSync(path.join(folder.uri.fsPath, ".vscode"), { recursive: true });
    fs.writeFileSync(path.join(folder.uri.fsPath, ".vscode", "launch.json"), JSON.stringify({ version: "0.2.0", configurations: initialConfigurations }));

    vscode.debug.registerDebugAdapterTrackerFactory(type, {
      createDebugAdapterTracker: () => ({
        onDidSendMessage(m) {
          if (m.event === "stopped") (waiting.shift() || (s => stops.push(s)))(m.body);
          if (m.event === "output") said.push(m.body.output);
        }
      })
    });

    for (const name of files.split(",")) {
      const uri = vscode.Uri.file(path.join(folder.uri.fsPath, name)), document = await vscode.workspace.openTextDocument(uri);
      await vscode.window.showTextDocument(document);
      const line = document.getText().split("\n").findIndex(l => l.includes("// stop here"));
      vscode.debug.addBreakpoints([new vscode.SourceBreakpoint(new vscode.Location(uri, new vscode.Position(line, 0)), true, name.endsWith(".js") ? undefined : "n > 1")]);
    }

    // launch.json was just written, and VS Code reads it when it notices.
    let started = false;
    for (let k = 0; k < 40 && !started; k++) {
      await new Promise(yes => setTimeout(yes, 250));
      if ((vscode.workspace.getConfiguration("launch", folder.uri).get("configurations") || []).length)
        started = await vscode.debug.startDebugging(folder, initialConfigurations[0].name);
    }
    check("it starts from launch.json", started, true);
    const session = vscode.debug.activeDebugSession, ask = (command, a) => session.customRequest(command, a);
    const top = async () => (await ask("stackTrace", { threadId: 1 })).stackFrames;

    check("a breakpoint with a condition in TypeScript", (await stopped()).reason, "breakpoint");
    let frames = await top();
    check("the call stack", frames.map(f => [path.basename(f.source.path), f.line]), [["lib.ts", 5], ["main.js", 4]]);
    check("the editor's own file", fs.existsSync(frames[0].source.path), true);
    check("a watch", (await ask("evaluate", { expression: "n + twice", frameId: frames[0].id, context: "watch" })).result, "6");
    const editor = await new Promise(async yes => {
      for (let k = 0; k < 40; k++) {
        const e = vscode.window.activeTextEditor;
        if (e && e.document.fileName.endsWith("lib.ts") && e.selection.active.line === 4) return yes(true);
        await new Promise(next => setTimeout(next, 250));
      }
      yes(false);
    });
    check("the editor shows the line", editor, true);

    // The buttons.
    await vscode.commands.executeCommand("workbench.action.debug.stepOver");
    check("step over", [(await stopped()).reason, (await top())[0].line], ["step", 6]);
    await vscode.commands.executeCommand("workbench.action.debug.stepOut");
    check("step out", [(await stopped()).reason, (await top())[0].line], ["step", 3]);

    for (const [name, line] of [["main.js", 4], ["lib.ts", 3]]) {
      await vscode.commands.executeCommand("workbench.action.debug.stepInto");
      await stopped();
      const [{ source, line: at }] = await top();
      check("step into " + name, [path.basename(source.path), at], [name, line]);
    }

    vscode.debug.removeBreakpoints(vscode.debug.breakpoints.filter(b => b.location.uri.fsPath.endsWith("lib.ts")));
    await vscode.commands.executeCommand("workbench.action.debug.continue");
    check("a breakpoint in JavaScript", [(await stopped()).reason, (await top())[0].line], ["breakpoint", 8]);
    const scopes = (await ask("scopes", { frameId: (await top())[0].id })).scopes;
    const { variables } = await ask("variables", { variablesReference: scopes[0].variablesReference });
    check("a variable is there", variables.find(v => v.name === "total").value, "12");
    await ask("setVariable", { variablesReference: scopes[0].variablesReference, name: "total", value: "42" });

    const ended = new Promise(yes => vscode.debug.onDidTerminateDebugSession(yes));
    await vscode.commands.executeCommand("workbench.action.debug.continue");
    await Promise.race([ended, new Promise((_, no) => setTimeout(() => no(new Error("the session did not end")), 20000))]);
    check("console.log is in the Debug Console", said.join("").includes("total 42"), true);
  } catch (e) {
    results.push("FAILED " + (e.stack || e));
  }
  fs.writeFileSync(process.env.RESULTS, results.join("\n") + "\n");
};
