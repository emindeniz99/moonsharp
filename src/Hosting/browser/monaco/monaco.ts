// Monaco for the playground: the editor with the features that a script needs and the colours for Lua. build.mjs makes one file
// of it, wwwroot/monaco/monaco.js; the package without it is the same as before.
import { MarkerSeverity, Range, editor as monaco, languages } from "monaco-editor/editor";
import "monaco-editor/features/anchorSelect/register";
import "monaco-editor/features/bracketMatching/register";
import "monaco-editor/features/caretOperations/register";
import "monaco-editor/features/clipboard/register";
import "monaco-editor/features/codicon/register";
import "monaco-editor/features/comment/register";
import "monaco-editor/features/contextmenu/register";
import "monaco-editor/features/cursorUndo/register";
import "monaco-editor/features/find/register";
import "monaco-editor/features/folding/register";
import "monaco-editor/features/gotoError/register";
import "monaco-editor/features/hover/register";
import "monaco-editor/features/indentation/register";
import "monaco-editor/features/lineSelection/register";
import "monaco-editor/features/linesOperations/register";
import "monaco-editor/features/multicursor/register";
import "monaco-editor/features/parameterHints/register";
import "monaco-editor/features/quickCommand/register";
import "monaco-editor/features/smartSelect/register";
import "monaco-editor/features/snippet/register";
import "monaco-editor/editor/contrib/suggest/browser/suggestController"; // features/suggest has only the inline ones
import "monaco-editor/features/toggleTabFocusMode/register";
import "monaco-editor/features/wordHighlighter/register";
import "monaco-editor/features/wordOperations/register";
import "monaco-editor/languages/definitions/lua/register";
import type { Mark, ScriptEditor } from "../ts/editor";
import { callHelp, complete, explain } from "../ts/language";
import type { Api } from "../ts/luacats";

const file = (name: string) => new URL(name, import.meta.url).href;

(self as any).MonacoEnvironment = { getWorker: () => new Worker(file("editor.worker.js"), { type: "module" }) };

function loadStyles(): Promise<void> {
  return new Promise((resolve, reject) => {
    const link = document.createElement("link");
    link.rel = "stylesheet";
    link.href = file("monaco.css");
    link.onload = () => resolve();
    link.onerror = () => reject(new Error(`${link.href} did not load`));
    document.head.append(link);
  });
}

const apis = new WeakMap<monaco.ITextModel, Api>();
const kinds = { function: languages.CompletionItemKind.Function, value: languages.CompletionItemKind.Field, class: languages.CompletionItemKind.Class,
  keyword: languages.CompletionItemKind.Keyword, local: languages.CompletionItemKind.Variable };
// First the names of the script, then those of the host and the library, then the words of Lua.
const order = { local: "0", function: "1", class: "1", value: "1", keyword: "2" };

languages.registerCompletionItemProvider("lua", {
  triggerCharacters: [".", ":"],
  provideCompletionItems(model, position) {
    const api = apis.get(model), word = model.getWordUntilPosition(position);
    const range = new Range(position.lineNumber, word.startColumn, position.lineNumber, position.column);
    const found = api ? complete(api, model.getValue(), model.getOffsetAt(position)) : [];
    return { suggestions: found.map(s => ({ label: s.name, kind: kinds[s.kind], insertText: s.name, sortText: order[s.kind] + s.name, detail: s.detail, documentation: s.doc, range })) };
  },
});

languages.registerHoverProvider("lua", {
  provideHover(model, position) {
    const api = apis.get(model), found = api && explain(api, model.getValue(), model.getOffsetAt(position));
    if (!found) return null;
    const from = model.getPositionAt(found.start), to = model.getPositionAt(found.end);
    return { range: Range.fromPositions(from, to), contents: [{ value: "```lua\n" + found.code + "\n```" }, ...(found.doc ? [{ value: found.doc }] : [])] };
  },
});

languages.registerSignatureHelpProvider("lua", {
  signatureHelpTriggerCharacters: ["(", ","],
  provideSignatureHelp(model, position) {
    const api = apis.get(model), help = api && callHelp(api, model.getValue(), model.getOffsetAt(position));
    if (!help) return null;
    // The first signature that has room for the argument; the last parameter "..." takes all that follow.
    const active = Math.max(0, help.signatures.findIndex(s => help.active < s.params.length || s.params[s.params.length - 1]?.startsWith("...")));
    const signatures = help.signatures.map(s => ({ label: s.label, documentation: help.doc, parameters: s.params.map(label => ({ label })) }));
    return { value: { signatures, activeSignature: active, activeParameter: Math.min(help.active, Math.max(0, help.signatures[active].params.length - 1)) }, dispose() {} };
  },
});

export async function replace(box: HTMLTextAreaElement, host: HTMLElement): Promise<ScriptEditor> {
  await loadStyles();
  const dark = matchMedia("(prefers-color-scheme: dark)");
  const theme = () => (dark.matches ? "vs-dark" : "vs");
  const model = monaco.createModel(box.value, "lua");
  // From here on nothing waits, so no key can fall between the text box and the editor.
  const focused = document.activeElement === box, start = box.selectionStart, end = box.selectionEnd;
  const view = monaco.create(host, {
    model, theme: theme(), automaticLayout: true, minimap: { enabled: false }, scrollBeyondLastLine: false, fontSize: 13,
    tabSize: 2, ariaLabel: box.labels?.[0]?.textContent ?? "Lua source", fixedOverflowWidgets: true,
    // No guesses from the words of the text next to the names that are known.
    wordBasedSuggestions: "off",
  });
  dark.addEventListener("change", () => monaco.setTheme(theme()));
  box.hidden = true;
  const from = model.getPositionAt(start), to = model.getPositionAt(end);
  view.setSelection({ startLineNumber: from.lineNumber, startColumn: from.column, endLineNumber: to.lineNumber, endColumn: to.column });
  if (focused) view.focus();

  const editor: ScriptEditor = {
    kind: "monaco",
    get value() { return model.getValue(); },
    set value(text) { model.setValue(text); },
    onChange: () => {},
    know: () => {},
    mark(marks: Mark[]) {
      monaco.setModelMarkers(model, "moonsharp", marks.map(m => {
        // Without columns the whole line is marked. A mark at the end of the text has no character to stand under.
        const line = Math.min(m.line, model.getLineCount()), last = model.getLineMaxColumn(line);
        let startColumn = m.column ?? model.getLineFirstNonWhitespaceColumn(line), endColumn = m.column !== null && m.endColumn !== null ? m.endColumn : last;
        const endLine = m.column !== null && m.endLine !== null ? Math.min(m.endLine, model.getLineCount()) : line;
        if (endLine === line && endColumn <= startColumn) { startColumn = Math.max(1, Math.min(startColumn, last) - 1); endColumn = startColumn + 1; }
        return { severity: MarkerSeverity.Error, message: m.message, startLineNumber: line, startColumn, endLineNumber: endLine, endColumn };
      }));
    },
  };
  editor.know = api => { apis.set(model, api); };
  model.onDidChangeContent(() => editor.onChange());
  return editor;
}
