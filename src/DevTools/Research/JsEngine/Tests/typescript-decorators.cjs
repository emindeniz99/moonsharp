// typescript-decorators.cjs SEED COUNT: a .ts file of COUNT random classes with decorators, which log every call. typescript.sh compares it with tsc and Node.
// No class with static members is replaced by its decorator: by the standard its static fields go to the replacement, and tsc leaves some with the first one.
// Nor is one decorated that has a static field without a decorator, if it is private or has no value: tsc then runs the initializers of the class before those of its static methods.
'use strict';
let seed = +process.argv[2] * 2654435761 >>> 0; const count = +process.argv[3];
const random = n => { seed = Math.imul(seed ^ seed >>> 15, 2246822519) + 1 >>> 0; seed ^= seed >>> 13; return (seed >>> 0) % n; }, pick = a => a[random(a.length)], maybe = (f, n = 2) => random(n) ? '' : f();
console.log(`(Symbol as any).metadata ??= Symbol('metadata');
let log: string[] = [], number = 0; const say = (x: string): any => { log.push(x); };
const who = (x: any) => typeof x === 'function' ? 'class' : x === undefined ? 'nothing' : 'object';
// logs, and by its number replaces, adds initializers, uses access or fails
function d(n: number, how = 0): any { say('@' + n); return function (this: any, v: any, c: any) {
	say(n + ' ' + [c.kind, String(c.name), c.static, c.private, typeof v, who(this), Object.keys(c).join('')].join()); c.metadata[n] = c.kind;
	if (how & 1) c.addInitializer(function (this: any) { say('init ' + n + ' ' + who(this)); if (c.access?.get && how & 8) say('has ' + c.access.has(this)); });
	if (how & 2) switch (c.kind) {
		case 'class': return class extends v { extra = n; };
		case 'field': return function (this: any, x: any) { say('field ' + n + ' ' + who(this)); return [x, n]; };
		case 'accessor': return { get(this: any) { return [v.get.call(this), n]; }, init: (x: any) => { say('accessor ' + n); return x + n; }, ...(how & 4 && { set(this: any, x: any) { say('set ' + n); v.set.call(this, x); } }) };
		case 'setter': return function (this: any, x: any) { say('setter ' + n); v.call(this, x); };
		default: return function (this: any, ...a: any[]) { return [v.apply(this, a), n]; };
	}
	if (how === 16) return 5; if (how === 32) throw new Error('mine ' + n);
}; }
const o = { d, e: { d } }; class Base { base = 1; m0() { return 'base'; } static [Symbol.metadata] = { inherited: 1 }; }
const key = (k: any): any => { say('key ' + String(k)); return k; }, tag = Symbol('tag');`);
for (let k = 0; k < count; k++) {
  const how = () => random(30) ? random(16) : pick([16, 32]), dec = () => pick(['@d(++number, HOW)', '@o.d(++number, HOW)', '@(o.e.d(++number, HOW))']).replace('HOW', how()), decs = (n, not) => Array.from({ length: random(n) }, dec).join(' ').replace(/\+\+number, (\d+)/g, (x, h) => not && h < 16 ? '++number, ' + (h & ~2) : x) + ' ';
  const names = [], name = i => { const p = random(4) === 0, n = p ? '#p' + i : random(6) === 0 ? pick([`[key('k${i}')]`, `[key(${i} + 20)]`, names.some(n => n[1] === '[tag]') ? 'm' + i : '[tag]', `'s ${i}'`, String(i)]) : 'm' + i; names.push([p, n]); return n; };
  const members = Array.from({ length: random(7) }, (_, i) => { const s = maybe(() => 'static ', 3), n = name(i), value = pick(['1', '"x"', 'this.constructor.name', 'number']);
    return decs(4) + s + pick([() => `${n}(a = 1) { return a; }`, () => `get ${n}() { return ${i}; }` + maybe(() => ` ${decs(3)}${s}set ${n}(v) { say('raw'); }`), () => `set ${n}(v: any) { say('raw ' + v); }`, () => `${n}${maybe(() => ' = ' + value, 4) || ' = ' + i};`, () => `${n}: any;`, () => `accessor ${n} = ${i};`])(); });
  const base = maybe(() => ' extends Base', 3), all = members.some(m => /^\s*static (#p\d( =|;|:)|\S+: any;|\[.*\]: any;|.s \d.: any;)/.test(m)) ? '' : decs(3, members.some(m => / static /.test(m))), expression = random(4) === 0;
  const use = names.filter(n => n[0]).map(n => `try { const v = this.${n[1]}; say(typeof v === 'function' ? 'f ' + JSON.stringify(v.call(this, 2)) : JSON.stringify(v)); this.${n[1]} = 3; } catch (e: any) { say(e.name); }`).join(' ');
  members.splice(random(members.length + 1), 0, maybe(() => `static { say('block ' + who(this)${names.length % 2 ? ' + C.name' : ''}); }`, 4), maybe(() => `constructor(public z = 1) { ${base && 'super(); '}say('constructor'); }`, 3), `use() { ${use} }`);
  const text = expression ? `const C: any = ${all}class ${maybe(() => 'Named')}${base} { ${members.join('\n\t')} };`.replace(/\bC\.name/g, "'C'") : `${all}class C${base} { ${members.join('\n\t')} }`;
  console.log(`log = []; number = 0; (function () { try { ${text}
	const c: any = new C(); c.use?.(); const s = (x: any): string => { try { return Reflect.ownKeys(x).map(k => { const p = Object.getOwnPropertyDescriptor(x, k)!; return String(k) + (p.enumerable ? '' : '-') + (p.get ? 'g' : '') + (p.set ? 's' : ''); }).join(); } catch (e: any) { return e.name; } };
	say(s(c) + ' | ' + s(C.prototype) + ' | ' + s(C) + ' | ' + C.name + ' ' + JSON.stringify((C as any)[(Symbol as any).metadata]) + (C as any)[(Symbol as any).metadata]?.inherited);
	for (const x of [c, C]) for (const k in x) try { say(k + '=' + JSON.stringify(x[k])); x[k] = 4; } catch (e: any) { say(e.name); }
	for (const k of Object.getOwnPropertyNames(C.prototype)) if (k !== 'constructor' && k !== 'use') try { say(k + '=' + (typeof c[k] === 'function' ? JSON.stringify(c[k](5)) : JSON.stringify(c[k]))); c[k] = 6; } catch (e: any) { say(e.name); } } catch (e: any) { say(e.name + (e.message.startsWith('mine') ? e.message : '')); } })(); console.log(${k}, log.join('; '));`);
}
