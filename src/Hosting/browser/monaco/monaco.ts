// Monaco for the playground: the editor with the features that a script needs and the colours for Lua. build.mjs makes one file
// of it, wwwroot/monaco/monaco.js; the package without it is the same as before.
import { MarkerSeverity, editor as monaco } from "monaco-editor/editor";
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
import "monaco-editor/features/suggest/register";
import "monaco-editor/features/toggleTabFocusMode/register";
import "monaco-editor/features/wordHighlighter/register";
import "monaco-editor/features/wordOperations/register";
import "monaco-editor/languages/definitions/lua/register";
import type { Mark, ScriptEditor } from "../ts/editor";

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
  model.onDidChangeContent(() => editor.onChange());
  return editor;
}
