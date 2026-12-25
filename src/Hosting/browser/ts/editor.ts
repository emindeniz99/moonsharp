// The editor of the playground: Monaco when it could be loaded (../monaco), else the text box that the page starts with.

/** A place in the text to mark. Lines and columns count from 1, and the end is behind the last character, as in Position. */
export interface Mark {
  message: string;
  line: number;
  column: number | null;
  endLine: number | null;
  endColumn: number | null;
}

import type { Api } from "./luacats.js";

export interface ScriptEditor {
  readonly kind: "monaco" | "text box";
  value: string;
  /** Called after each change of the text, by a person or by value. */
  onChange: () => void;
  /** Replaces the marks. A text box has none: the page shows the message below it. */
  mark(marks: Mark[]): void;
  /** The names for completion and hover. A text box has neither. */
  know(api: Api): void;
}

/** What ../monaco exports. */
export interface MonacoModule {
  /** Puts Monaco into the element, with the text, the selection and the focus of the text box, which it hides. */
  replace(textBox: HTMLTextAreaElement, host: HTMLElement): Promise<ScriptEditor>;
}

export function textBoxEditor(box: HTMLTextAreaElement): ScriptEditor {
  const editor: ScriptEditor = {
    kind: "text box",
    get value() { return box.value; },
    set value(text) { box.value = text; editor.onChange(); },
    onChange: () => {},
    mark: () => {},
    know: () => {},
  };
  box.oninput = () => editor.onChange();
  return editor;
}

/**
 * Loads Monaco and puts it in place of the text box. Null where the text box stays: on a phone or tablet, which Monaco does
 * not support, and when its files are not there or do not load.
 */
export async function loadMonaco(box: HTMLTextAreaElement, host: HTMLElement): Promise<ScriptEditor | null> {
  if (matchMedia("(pointer: coarse)").matches) return null;

  try {
    const url = new URL("../monaco/monaco.js", import.meta.url).href;
    return await ((await import(url)) as MonacoModule).replace(box, host);
  } catch (e) {
    console.warn("The text box stays, Monaco did not load:", e);
    return null;
  }
}
