// What an editor can say about a place in a Lua text, from the names of an Api and from the text itself. It follows locals,
// parameters with @param, @type, fields, calls and loops over lists. It is no type checker: what it does not understand has no answer.
import { Api, functionType, Member, Signature, splitList, tableType } from "./luacats.js";

export interface Suggestion { name: string; kind: "function" | "value" | "class" | "keyword" | "local"; detail: string; doc?: string }
export interface Explanation { code: string; doc?: string; start: number; end: number }
export interface CallHelp { label: string; params: string[]; doc?: string; signatures: { label: string; params: string[] }[]; active: number }

interface Token { kind: "name" | "string" | "number" | "op" | "comment"; text: string; start: number; end: number; open?: boolean }

const KEYWORDS = ["and", "break", "do", "else", "elseif", "end", "false", "for", "function", "goto", "if", "in", "local", "nil", "not", "or", "repeat", "return", "then", "true", "until", "while"];
const reserved = new Set(KEYWORDS);

export function tokens(text: string): Token[] {
  const list: Token[] = [];
  const rule = /(--\[(=*)\[[\s\S]*?(?:\]\2\]|$(?![\s\S]))|--[^\n]*)|(\[(=*)\[[\s\S]*?(?:\]\4\]|$(?![\s\S]))|"(?:\\[\s\S]|[^"\\\n])*"?|'(?:\\[\s\S]|[^'\\\n])*'?)|(0[xX][\da-fA-F.]+(?:[pP][+-]?\d+)?|(?:\d+\.?\d*|\.\d+)(?:[eE][+-]?\d+)?)|([A-Za-z_]\w*)|(\.\.\.|\.\.=?|::|[=~<>+\-*\/%^]=|\/\/|<<|>>|[^\s\w])/g;
  for (let m; (m = rule.exec(text)); ) {
    const kind = m[1] !== undefined ? "comment" : m[3] !== undefined ? "string" : m[5] !== undefined ? "number" : m[6] !== undefined ? "name" : "op";
    const t: Token = { kind, text: m[0], start: m.index, end: rule.lastIndex };
    if (kind === "string" && !/^\[/.test(m[0]) && (m[0].length === 1 || m[0][m[0].length - 1] !== m[0][0])) t.open = true;
    list.push(t);
  }
  return list;
}

/** What a local variable or a parameter is: a type, or the tokens of the expression that it gets. */
interface Definition { type?: string; from?: number; nth?: number; table?: Record<string, Member>; member?: Member }

class Text {
  readonly all: Token[];
  readonly code: Token[];
  readonly scope = new Map<string, Definition>();

  /** Reads up to the position: the names that are visible there. */
  constructor(readonly api: Api, text: string, readonly position: number) {
    this.all = tokens(text);
    this.code = this.all.filter(t => t.kind !== "comment");
    this.walk();
  }

  // The annotations directly above a token.
  private notes(before: number): { type?: string; params: Record<string, string> } {
    const found: { type?: string; params: Record<string, string> } = { params: {} };
    let i = this.all.findIndex(t => t.start === before) - 1;
    for (; i >= 0 && this.all[i].kind === "comment"; i--) {
      const p = this.all[i].text.match(/^---@param\s+(\w+)\??\s+(\S.*)$/), t = this.all[i].text.match(/^---@type\s+(\S.*)$/);
      if (p) found.params[p[1]] = p[2];
      if (t) found.type = t[1];
    }
    return found;
  }

  private walk() {
    const code = this.code, blocks: Map<string, Definition | undefined>[] = [new Map()];
    let waiting: [string, Definition][] = [];   // the variables of a loop, until its "do"
    const define = (name: string, d: Definition) => {
      const block = blocks[blocks.length - 1];
      if (!block.has(name)) block.set(name, this.scope.get(name));
      this.scope.set(name, d);
    };
    const open = () => { blocks.push(new Map()); };
    const close = () => {
      for (const [name, old] of blocks.length > 1 ? blocks.pop()! : [])
        if (old) this.scope.set(name, old); else this.scope.delete(name);
    };

    for (let i = 0; i < code.length && code[i].start < this.position; i++) {
      const t = code[i];
      if (t.kind !== "name") continue;
      const before = code[i - 1]?.text;
      if (before === "." || before === ":") continue;

      switch (t.text) {
        case "function": {
          let j = i + 1;
          const path: string[] = [];
          while (code[j] && code[j].text !== "(") { if (code[j].kind === "name") path.push(code[j].text); j++; }
          // "local function f" and "M.f = function" have their annotations above the line.
          let first = i;
          if (before === "local") first = i - 1;
          else if (before === "=") { first = i - 2; while (code[first - 1]?.text === "." || code[first - 1]?.text === "local") first -= code[first - 1].text === "local" ? 1 : 2; }
          const notes = this.notes(code[Math.max(first, 0)].start), params: string[] = [];
          for (j++; code[j] && code[j].text !== ")"; j++)
            if ((code[j].kind === "name" && code[j - 1].text !== ":") || code[j].text === "...") params.push(code[j].text);
          const member: Member = { type: "function", signatures: [{ params: params.map(name => ({ name, type: notes.params[name] ?? "any" })), returns: [] }] };
          if (path.length === 1) { if (before === "local") define(path[0], { member }); }
          else if (path.length === 2) { const owner = this.scope.get(path[0]); if (owner?.table) owner.table[path[1]] = { ...member, ...(code[i + 2].text === ":" ? { method: true } : {}) }; }
          // The body begins behind the parameters: before that the names mean nothing.
          if (code[j] && code[j].end <= this.position) {
            open();
            if (path.length > 1 && this.scope.get(path[0])) define("self", this.scope.get(path[0])!);
            for (const name of params) define(name, { type: notes.params[name] ?? "any" });
          }
          i = j;
          break;
        }
        case "local": {
          if (code[i + 1]?.text === "function") break;
          const names: string[] = [];
          let j = i + 1;
          for (; code[j]?.kind === "name" && !reserved.has(code[j].text); ) {
            names.push(code[j].text);
            j++;
            if (code[j]?.text === "<") j += 3;
            if (code[j]?.text !== ",") break;
            j++;
          }
          const notes = this.notes(t.start), from = code[j]?.text === "=" ? j + 1 : -1;
          const starts = from < 0 ? [] : this.expressions(from);
          const end = starts.length ? this.endOf(starts[starts.length - 1]) : j;
          names.forEach((name, n) => {
            // The text of the value itself does not see the variable.
            if (from >= 0 && (end <= from || code[end - 1].end >= this.position)) return;
            const at = Math.min(n, starts.length - 1);
            define(name, notes.type && n === 0 ? { type: notes.type }
              : at < 0 ? { type: "any" } : { from: starts[at], nth: n - at, ...(code[starts[at]]?.text === "{" ? { table: this.literal(starts[at]) } : {}) });
          });
          i = j - 1;
          break;
        }
        case "for": {
          const names: string[] = [];
          let j = i + 1;
          for (; code[j]?.kind === "name" && !reserved.has(code[j].text); j++) { names.push(code[j].text); if (code[j + 1]?.text === ",") j++; }
          if (code[j]?.text === "=") waiting = [[names[0], { type: "number" }]];
          else if (code[j]?.text === "in") waiting = names.map((name, n) => [name, { type: this.looped(j + 1, n) }]);
          i = j;
          break;
        }
        case "do": case "then": case "repeat":
          open();
          for (const [name, d] of waiting) define(name, d);
          waiting = [];
          break;
        case "else": close(); open(); break;
        case "elseif": case "end": case "until": close(); break;
        default:
          // M.name = value gives a table of the script a field.
          if (!reserved.has(t.text) && code[i + 1]?.text === "." && code[i + 3]?.text === "=" && code[i + 4]?.text !== "function") {
            const owner = this.scope.get(t.text);
            if (owner?.table) owner.table[code[i + 2].text] ??= { type: this.expression(i + 4) ?? "any" };
          } else if (!reserved.has(t.text) && code[i + 1]?.text === "." && code[i + 4]?.text === "function") {
            const owner = this.scope.get(t.text);
            if (owner?.table) owner.table[code[i + 2].text] ??= { type: "function" };
          }
      }
    }
  }

  // The fields of { name = value, ... }.
  private literal(open: number): Record<string, Member> {
    const fields: Record<string, Member> = {}, end = this.match(open);
    for (let i = open + 1, depth = 0; i < end; i++) {
      const c = this.code[i].text;
      if (depth === 0 && this.code[i].kind === "name" && this.code[i + 1]?.text === "=" && "{,;".includes(this.code[i - 1].text)) fields[c] = { type: this.expression(i + 2) ?? "any" };
      if ("({[".includes(c) || c === "function") depth++;
      else if (")}]".includes(c) || c === "end") depth--;
    }
    return fields;
  }

  // The token behind the bracket that closes the one at i.
  private match(i: number): number {
    let depth = 0;
    for (; i < this.code.length; i++) {
      if (this.code[i].kind !== "op") continue;
      if ("({[".includes(this.code[i].text)) depth++;
      else if (")}]".includes(this.code[i].text) && --depth === 0) return i;
    }
    return this.code.length;
  }

  private endOf(i: number): number { return Math.min(this.endOfExpression(i), this.code.length); }

  // Behind the expression that starts at i: a name, literal or call, and operators with more of them.
  private endOfExpression(i: number): number {
    let value = false;   // whether a value has ended before i
    for (; i < this.code.length; ) {
      const t = this.code[i];
      if (t.text === "function") {
        for (let depth = 0; i < this.code.length; i++) {
          if (["function", "do", "then", "repeat"].includes(this.code[i].text)) depth++;
          else if (["end", "until", "elseif"].includes(this.code[i].text) && --depth === 0) break;
        }
        i++; value = true;
      } else if ("({[".includes(t.text) && t.kind === "op") { i = this.match(i) + 1; value = true; }
      else if (t.kind === "op" ? ",;)}]=".includes(t.text) : false) return i;
      else if (t.kind === "op" || t.text === "and" || t.text === "or" || t.text === "not") { i++; value = t.text === "..."; }
      else if (value && t.kind !== "string") return i;   // the next statement
      else if (reserved.has(t.text) && !["nil", "true", "false"].includes(t.text)) return i;
      else { i++; value = true; }
    }
    return i;
  }

  private expressions(i: number): number[] {
    const starts = [i];
    for (let end = this.endOf(i); this.code[end]?.text === ","; end = this.endOf(end + 1)) starts.push(end + 1);
    return starts;
  }

  // The nth variable of "for a, b in ...".
  private looped(i: number, n: number): string {
    const how = this.code[i]?.text;
    if ((how === "ipairs" || how === "pairs") && this.code[i + 1]?.text === "(") i += 2;
    else if (n > 0) return "any";
    const type = plain(this.expression(i) ?? "any"), map = type.match(/^table<(.*)>$/);
    if (map) return splitList(map[1])[n] ?? "any";
    if (type.endsWith("[]")) return n === 0 && how !== "ipairs" && how !== "pairs" ? type.slice(0, -2) : n === 0 ? "integer" : type.slice(0, -2);
    return n === 0 && how === "ipairs" ? "integer" : "any";
  }

  private depth = 0;

  /** The type of the expression that starts at a token, as far as it is a literal or a chain of names and calls. */
  expression(i: number, nth = 0): string | undefined {
    if (this.depth > 12) return undefined;
    this.depth++;
    try {
      const t = this.code[i];
      if (!t) return undefined;
      const end = this.endOf(i);
      // The operator between two values decides, except "or", whose first value does.
      for (let j = i, value = false; j < end; j++) {
        const x = this.code[j];
        if (x.kind === "op" && "({[".includes(x.text)) { j = this.match(j); value = true; continue; }
        if (value && (x.kind === "op" || x.text === "and" || x.text === "or")) {
          if (["==", "~=", "<", ">", "<=", ">="].includes(x.text)) return "boolean";
          if (x.text === "..") return "string";
          if (["+", "-", "*", "/", "//", "%", "^"].includes(x.text)) return "number";
          if (x.text === "and" || x.text === "or") break;
        }
        value = x.kind !== "op";
      }
      if (t.kind === "string" && this.code[i + 1]?.text !== ":") return "string";
      if (t.kind === "number") return /^\d+$/.test(t.text) ? "integer" : "number";
      if (t.text === "true" || t.text === "false" || t.text === "not") return "boolean";
      if (t.text === "#" || t.text === "-") return "number";
      if (t.text === "function") return "function";
      if (t.text === "{") return "table";
      let last = i;
      if (t.text === "(") last = this.match(i);
      for (;;) {
        const next = this.code[last + 1];
        if ((next?.text === "." || next?.text === ":") && this.code[last + 2]?.kind === "name") last += 2;
        else if (next?.text === "(" || next?.text === "[") last = this.match(last + 1);
        else break;
      }
      return this.chain(last, nth)?.type;
    } finally {
      this.depth--;
    }
  }

  /** What the chain of names, calls and indexes that ends at a token stands for: hero.Inventory:Find("x"). */
  chain(i: number, nth = 0): Member | undefined {
    const t = this.code[i];
    if (!t || i < 0) return undefined;

    if (t.text === ")" || t.text === "]" || t.text === "}") {
      let depth = 0, open = i;
      for (; open >= 0; open--) {
        if (this.code[open].kind !== "op") continue;
        if (")}]".includes(this.code[open].text)) depth++;
        else if ("({[".includes(this.code[open].text) && --depth === 0) break;
      }
      const before = this.code[open - 1], called = before && (before.text === ")" || before.text === "]" || (before.kind === "name" && !reserved.has(before.text)));
      if (t.text === "}") return { type: "table" };
      if (!called) return t.text === ")" ? wrap(this.expression(open + 1)) : undefined;
      const of = this.chain(open - 1);
      if (!of) return undefined;
      if (t.text === "]") { const type = plain(of.type), map = type.match(/^table<(.*)>$/); return type.endsWith("[]") ? { type: type.slice(0, -2) } : map ? wrap(splitList(map[1])[1]) : undefined; }
      const returns = (of.signatures ?? [functionType(plain(of.type))].filter(s => s !== null))[0]?.returns;
      return wrap(returns?.[nth]?.replace(/\.\.\.$/, ""));
    }

    if (t.kind === "string") return { type: "string" };
    if (t.kind !== "name" || reserved.has(t.text)) return undefined;
    const dot = this.code[i - 1]?.text;
    if (dot === "." || dot === ":") return own(this.membersOf(this.owner(i - 1)), t.text);
    return this.scope.has(t.text) ? this.chainOf(t.text) ?? { type: "any" } : own(this.api.globals, t.text);
  }

  /** What a name stands for that is visible here. */
  chainOf(name: string): Member | undefined {
    const local = this.scope.get(name);
    return local?.member ?? (local?.table ? { type: "table" } : wrap(local?.type ?? (local ? this.expression(local.from!, local.nth) : undefined)));
  }

  /** What stands in front of a dot or colon: its type, or the table of the script. */
  owner(dot: number): { type?: string; table?: Record<string, Member> } {
    const t = this.code[dot - 1], before = this.code[dot - 2]?.text;
    if (t?.kind === "name" && before !== "." && before !== ":") {
      const local = this.scope.get(t.text);
      if (local?.table) return { table: local.table };
    }
    return { type: this.chain(dot - 1)?.type };
  }

  membersOf(of: { type?: string; table?: Record<string, Member> }): Record<string, Member> {
    if (of.table) return of.table;
    if (!of.type) return {};
    const type = plain(of.type);
    if (type === "string") return this.membersOf({ type: this.api.globals.string?.type });
    const fields = tableType(type);
    if (fields) return Object.fromEntries(Object.entries(fields).map(([name, t]) => [name, { type: t }]));
    const members: Record<string, Member> = {}, seen = new Set<string>();
    const collect = (name: string) => {
      if (seen.has(name) || !own(this.api.classes, name)) return;
      seen.add(name);
      for (const [n, m] of Object.entries(this.api.classes[name].members)) members[n] ??= m;
      this.api.classes[name].bases.forEach(collect);
    };
    collect(type);
    return members;
  }
}

/** A name of a script can be "constructor", which every object of JavaScript has. */
const own = <T>(o: Record<string, T>, name: string): T | undefined => (Object.prototype.hasOwnProperty.call(o, name) ? o[name] : undefined);

const wrap = (type: string | undefined): Member | undefined => (type === undefined ? undefined : { type });

/** Without "?" and "|nil": what is behind a value that may be nil. Of several types the first. */
function plain(type: string): string {
  const parts: string[] = [];
  let depth = 0, start = 0;
  if (type.startsWith("fun(")) return type;
  for (let i = 0; i <= type.length; i++) {
    if (i === type.length || (type[i] === "|" && depth === 0)) { parts.push(type.slice(start, i).trim()); start = i + 1; }
    else if ("(<{[".includes(type[i])) depth++;
    else if (")>}]".includes(type[i])) depth--;
  }
  return (parts.find(p => p !== "nil") ?? "nil").replace(/\?$/, "");
}

const label = (name: string, s: Signature) =>
  `${name}(${s.params.map(p => `${p.name}${p.optional ? "?" : ""}: ${p.type}`).join(", ")})${s.returns.length ? ": " + s.returns.join(", ") : ""}`;

const signaturesOf = (m: Member): Signature[] => m.signatures ?? [functionType(plain(m.type))].filter((s): s is Signature => s !== null);

function detail(name: string, m: Member): string {
  const s = signaturesOf(m);
  return s.length ? s.map(x => label(name, x)).join("\n") : `${name}: ${m.type}${m.note ? "  -- " + m.note : ""}`;
}

/** Whether the position is inside a comment or a string, where names mean nothing. */
function inert(all: Token[], position: number): boolean {
  return all.some(t => (t.kind === "comment" && t.start < position && (position < t.end || (position === t.end && !t.text.endsWith("]"))))
    || (t.kind === "string" && t.start < position && (position < t.end || (t.open === true && position === t.end))));
}

export function complete(api: Api, text: string, position: number): Suggestion[] {
  const here = new Text(api, text, position);
  if (inert(here.all, position)) return [];
  let i = here.code.length - 1;
  while (i >= 0 && here.code[i].start >= position) i--;
  if (here.code[i]?.kind === "name" && here.code[i].end >= position) i--;   // the word that is being written
  else if (here.code[i]?.kind === "number" && here.code[i].end >= position) return [];
  const suggest = (name: string, m: Member, kind?: Suggestion["kind"]): Suggestion =>
    ({ name, kind: kind ?? (signaturesOf(m).length || m.type === "function" ? "function" : own(api.classes, m.type) ? "class" : "value"), detail: detail(name, m), ...(m.doc ? { doc: m.doc } : {}) });

  const dot = here.code[i]?.text;
  if (dot === "." || dot === ":") {
    return Object.entries(here.membersOf(here.owner(i))).filter(([, m]) => dot === "." || signaturesOf(m).length > 0 || m.type === "function").map(([name, m]) => suggest(name, m));
  }
  // The name of a new variable is nobody's.
  if (dot === "local" || dot === "function" || dot === "for" || dot === "goto" || dot === "::") return [];
  const found = new Map<string, Suggestion>();
  for (const name of here.scope.keys()) {
    const m = here.chainOf(name);
    found.set(name, suggest(name, m ?? { type: "any" }, m && signaturesOf(m).length ? "function" : "local"));
  }
  for (const [name, m] of Object.entries(api.globals)) if (!found.has(name)) found.set(name, suggest(name, m));
  for (const name of KEYWORDS) found.set(name, { name, kind: "keyword", detail: "" });
  return [...found.values()];
}

export function explain(api: Api, text: string, position: number): Explanation | null {
  const probe = tokens(text).find(t => t.kind === "name" && t.start <= position && position <= t.end);
  if (!probe || reserved.has(probe.text)) return null;
  const here = new Text(api, text, probe.end);
  if (inert(here.all, position)) return null;
  const m = here.chain(here.code.findIndex(t => t.start === probe.start));
  return m ? { code: detail(probe.text, m), ...(m.doc ? { doc: m.doc } : {}), start: probe.start, end: probe.end } : null;
}

/** The call that the position is in: its signatures and which parameter is being written. */
export function callHelp(api: Api, text: string, position: number): CallHelp | null {
  const here = new Text(api, text, position);
  let i = here.code.length - 1, depth = 0, active = 0;
  while (i >= 0 && here.code[i].start >= position) i--;
  if (here.all.some(t => t.kind === "comment" && t.start < position && position <= t.end)) return null;
  for (; i > 0; i--) {
    const t = here.code[i];
    if (t.kind === "name" && ["function", "end", "then", "do", "local", "return"].includes(t.text)) return null;
    if (t.kind !== "op") continue;
    if (")}]".includes(t.text)) depth++;
    else if ("({[".includes(t.text)) {
      if (depth > 0) depth--;
      else if (t.text !== "(") { active = 0; }   // in a table or an index that is itself an argument
      else break;
    } else if (t.text === "," && depth === 0) active++;
  }
  const name = here.code[i - 1];
  if (i <= 0 || name?.kind !== "name" || reserved.has(name.text) || here.code[i - 2]?.text === "function") return null;
  const m = here.chain(i - 1);
  const signatures = m ? signaturesOf(m) : [];
  if (!m || signatures.length === 0) return null;
  // hero.Damage(hero, 5) writes the object itself, ("x"):rep(3) does not write the first argument.
  const colon = here.code[i - 2]?.text === ":";
  const shown = signatures.map(s => {
    const params = m.method && !colon ? [{ name: "self", type: "any" }, ...s.params] : !m.method && colon ? s.params.slice(1) : s.params;
    return { label: label(name.text, { ...s, params }), params: params.map(p => `${p.name}${p.optional ? "?" : ""}: ${p.type}`) };
  });
  return { ...shown[0], ...(m.doc ? { doc: m.doc } : {}), signatures: shown, active };
}
