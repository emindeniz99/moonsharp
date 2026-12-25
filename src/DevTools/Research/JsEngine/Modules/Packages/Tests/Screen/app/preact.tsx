// Preact draws on what looks like the document of a browser: the few members that it asks for, over the boxes of C#.
import { render, createContext, Component } from "preact";
import { useState, useEffect, useMemo, useRef, useContext } from "preact/hooks";
import { memo } from "preact/compat";
import { makeApp } from "./app";

class Element extends Box {
	get nodeType() { return this.type === "text" ? 3 : 1; }
	get localName() { return this.type; }
	get parentNode() { return this.parent; }
	get childNodes() { const all = []; for (let c = this.firstChild; c; c = c.nextSibling) all.push(c); return all; }
	get data() { return this.text; }
	set data(text: unknown) { this.text = String(text); } // a browser takes numbers
	insertBefore(child: Box, before: Box | null) { this.insert(child, before); }
	setAttribute(name: string, value: unknown) { this.set(name, value); }
	removeAttribute(name: string) { this.set(name, null); }
	addEventListener(type: string, f: unknown) { this.listen(type.toLowerCase(), f); }
	removeEventListener(type: string) { this.listen(type.toLowerCase(), null); }
}
// Of an element, remove() takes itself out.
(Element.prototype as any).remove = function (this: Box) { Box.prototype.remove.call(this.parent, this); };

(globalThis as any).document = {
	createElementNS: (_: string, type: string) => new Element(type),
	createElement: (type: string) => new Element(type),
	createTextNode: (text: string) => { const t = new Element("text"); t.text = String(text); return t; },
};

const App = makeApp({ useState, useEffect, useMemo, useRef, useContext, createContext, memo, Component } as any);
const root = new Element("root");
screen.insert(root, null);
render(<App />, root as any);
export const unmount = () => render(null, root as any);
