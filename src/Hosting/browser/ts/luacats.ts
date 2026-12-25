// Reads the LuaCATS files that moonsharp-luacats writes (docs/luacats.md), or files of the same kind, into one value that goes into a
// JSON file: what language.ts needs to complete and explain names. It knows the annotations that such files have, not all of LuaCATS.

export interface Param { name: string; type: string; optional?: boolean }
export interface Signature { params: Param[]; returns: string[] }

/** A global variable, a field or a function. Types are LuaCATS types as text. */
export interface Member {
  type: string;
  doc?: string;
  /** Only for functions: the overloads after the first are those of @overload. */
  signatures?: Signature[];
  /** Declared with a colon: the object is an argument that the parameters leave out. */
  method?: boolean;
  /** "read-only", "static" and the like, as the generator writes them behind the type. */
  note?: string;
}

export interface ClassInfo { bases: string[]; doc?: string; members: Record<string, Member> }
export interface Api { globals: Record<string, Member>; classes: Record<string, ClassInfo> }

/** The type at the start of the text, and what follows it: "fun(a: number): string? the rest". */
export function readType(text: string): [string, string] {
  let depth = 0, quote = "", i = 0;
  text = text.trim();
  for (; i < text.length; i++) {
    const c = text[i];
    if (quote) { if (c === quote) quote = ""; }
    else if (c === '"' || c === "'") quote = c;
    else if ("(<{[".includes(c)) depth++;
    else if (")>}]".includes(c)) depth--;
    else if (c === " " && depth === 0) {
      // "fun(): string" and "a | b" go on behind the space.
      if (!/[:|,]$/.test(text.slice(0, i).trimEnd()) && !/^[|:]/.test(text.slice(i).trimStart())) break;
    }
  }
  return [text.slice(0, i).trim(), text.slice(i).trim()];
}

/** Splits at commas outside of brackets and strings. */
export function splitList(text: string): string[] {
  const parts: string[] = [];
  let depth = 0, quote = "", start = 0;
  for (let i = 0; i < text.length; i++) {
    const c = text[i];
    if (quote) { if (c === quote) quote = ""; }
    else if (c === '"' || c === "'") quote = c;
    else if ("(<{[".includes(c)) depth++;
    else if (")>}]".includes(c)) depth--;
    else if (c === "," && depth === 0) { parts.push(text.slice(start, i)); start = i + 1; }
  }
  parts.push(text.slice(start));
  return parts.map(p => p.trim()).filter(p => p !== "");
}

function closing(text: string, open: number): number {
  let depth = 0;
  for (let i = open; i < text.length; i++) {
    if ("(<{[".includes(text[i])) depth++;
    else if (")>}]".includes(text[i]) && --depth === 0) return i;
  }
  return text.length;
}

/** The signature of "fun(a: number, b?: string): boolean", or null for another type. */
export function functionType(type: string): Signature | null {
  if (!type.startsWith("fun(")) return null;
  const end = closing(type, 3);
  const params = splitList(type.slice(4, end)).map(p => {
    const colon = p.indexOf(":"), name = (colon < 0 ? p : p.slice(0, colon)).trim();
    return { name: name.replace("?", ""), type: colon < 0 ? "any" : p.slice(colon + 1).trim(), ...(name.endsWith("?") ? { optional: true } : {}) };
  });
  const rest = type.slice(end + 1).trim();
  return { params, returns: rest.startsWith(":") ? splitList(rest.slice(1)) : [] };
}

/** The fields of "{ add: fun(), remove: fun() }", or null for another type. */
export function tableType(type: string): Record<string, string> | null {
  if (!type.startsWith("{")) return null;
  const fields: Record<string, string> = {};
  for (const part of splitList(type.slice(1, closing(type, 0)))) {
    const colon = part.indexOf(":");
    if (colon > 0) fields[part.slice(0, colon).trim().replace("?", "")] = part.slice(colon + 1).trim();
  }
  return fields;
}

export function emptyApi(): Api { return { globals: {}, classes: {} }; }

/** Adds the declarations of a file. A later file adds to the classes of an earlier one and replaces members of the same name. */
export function readLuaCats(api: Api, text: string): Api {
  const names: Record<string, string> = {};   // the variable behind a class: Sample_Player is Sample.Player
  let doc: string[] = [], params: Param[] = [], returns: string[] = [], overloads: Signature[] = [], type = "", cls = "";
  const clear = () => { doc = []; params = []; returns = []; overloads = []; type = ""; cls = ""; };
  const described = () => (doc.length ? { doc: doc.join("\n") } : {});
  const classOf = (name: string) => (api.classes[name] ??= { bases: [], members: {} });

  for (const raw of text.split(/\r?\n/)) {
    const line = raw.trim();
    let m: RegExpMatchArray | null;

    if ((m = line.match(/^---@(\w+)\s*(.*)$/))) {
      const rest = m[2];
      if (m[1] === "class") {
        const [name, bases] = rest.replace(/^\(\w+\)\s*/, "").split(/\s*:\s*/);
        cls = name.trim();
        const info = classOf(cls);
        if (bases) info.bases = splitList(bases);
        if (doc.length) info.doc = doc.join("\n");
        doc = [];
      } else if (m[1] === "field") {
        const f = rest.match(/^(?:public\s+)?([\w.]+\??)\s+(.*)$/);
        if (f && cls) {
          const [t, note] = readType(f[2]), optional = f[1].endsWith("?") && !t.endsWith("?");
          classOf(cls).members[f[1].replace("?", "")] = { type: optional ? t + "?" : t, ...described(), ...(note ? { note } : {}) };
        }
        doc = [];
      } else if (m[1] === "type") type = readType(rest)[0];
      else if (m[1] === "param") {
        const p = rest.match(/^(\.\.\.|\w+)(\??)\s+(.*)$/);
        if (p) params.push({ name: p[1], type: readType(p[3])[0], ...(p[2] ? { optional: true } : {}) });
      } else if (m[1] === "return") {
        const [t, name] = readType(rest);
        returns.push(name === "..." ? t + "..." : t);
      } else if (m[1] === "overload") {
        const s = functionType(rest);
        if (s) overloads.push(s);
      }
    } else if (line.startsWith("---")) doc.push(line.slice(3).trim());
    else if ((m = line.match(/^function\s+([\w.]+)(?:([.:])(\w+))?\s*\(([^)]*)\)/))) {
      // [\w.]+ is greedy: "game.find" is in m[1] with a dot, a method has its name in m[3].
      const path = m[3] ? [...m[1].split("."), m[3]] : m[1].split("."), method = m[2] === ":";
      const declared = splitList(m[4]).map(name => params.find(p => p.name === name) ?? { name, type: "any" });
      const own = overloads.map(s => (method && s.params[0]?.name === "self" ? { ...s, params: s.params.slice(1) } : s));
      add(path, { type: "function", ...described(), signatures: [{ params: declared, returns }, ...own], ...(method ? { method } : {}) });
      clear();
    } else if ((m = line.match(/^(local\s+)?([\w.]+)\s*=/))) {
      if (cls) names[m[2]] = cls;
      if (!m[1]) add(m[2].split("."), { type: cls || type || "any", ...described() });
      clear();
    } else if (line === "") {
      if (!cls) clear();   // a class goes on to the variable that stands for it
      doc = [];
    }
  }

  function add(path: string[], member: Member) {
    const name = path.pop()!, owner = path.join(".");
    if (owner === "") {
      api.globals[name] = member;
      // Another file declared functions of it before this one said which class it is.
      if (member.type !== name && api.classes[name] && api.classes[member.type]) {
        api.classes[member.type].members = { ...api.classes[name].members, ...api.classes[member.type].members };
        delete api.classes[name];
      }
    }
    else classOf(names[owner] ?? api.globals[owner]?.type ?? owner).members[name] = member;
  }

  return api;
}
