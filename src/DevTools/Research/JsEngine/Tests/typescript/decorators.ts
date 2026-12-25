// The decorators of the standard on everything that can have one: order, this, replacements, initializers, access and errors.
const log: string[] = [];
const seen = (n: string) => (v: any, c: any) => { log.push(`${n}:${c.kind}:${String(c.name)}:${c.static}:${c.private}:${typeof v}`); c.addInitializer?.(function (this: any) { log.push(`init ${n} ${typeof this === 'function' ? 'class' : 'object'}`); }); };
const twice = (v: Function, c: any) => function (this: any, ...a: any[]) { return v.apply(this, a) * 2; };
const plus = (n: number) => (v: undefined, c: any) => (x: number) => x + n;
const watch = ({ get, set }: any, c: any) => ({ get(this: any) { log.push('get'); return get.call(this); }, set(this: any, v: any) { log.push('set ' + v); set.call(this, v); }, init: (x: number) => x * 10 });
const o = { k: 5, dec(this: any, v: any, c: any) { log.push('this ' + (this === o)); } };
const key = (s: string) => { log.push('key ' + s); return s; };
const replace = (v: any, c: any) => class Other extends v { extra = 'e'; };
let access: any = {};
const keep = (n: string) => (v: any, c: any) => { access[n] = c.access; };
@seen('C') class C {
	@seen('m') @twice m(n: number) { return n; }
	@seen('sm') static s() { return 's'; }
	@seen('g') get g() { return 1; } @seen('st') set g(v) { log.push('g=' + v); }
	@seen('f1') @plus(1) @plus(2) f = 1; @seen('sf') static sf = C.name; @plus(5) static [key('sc')] = 1;
	@seen('a') @watch accessor a = 4; @o.dec @(o.dec) x = 0; @seen('pm') @keep('p') #p() { return 7; } p() { return this.#p(); }
	@keep('q') #q = 9; @keep('f') h = 3; @seen('ck') [key('cm')]() { return 'cm'; } @seen('pa') accessor #r = 1; r() { return ++this.#r; } @seen('1') 1() { } @keep('a2') accessor [key('z')] = 2;
}
const c: any = new C(); c.g = 3; c.a = 6;
console.log(c.m(4), c.f, C.sf, (C as any).sc, c.a, c.p(), c.r(), c.cm(), c.z);
console.log(log.join('\n')); console.log(Object.keys(access).map(k => k + Object.keys(access[k])).join(' '), access.p.get(c).call(c), access.q.get(c), (access.q.set(c, 8), access.q.get(c)), access.f.has(c), access.f.has({}), access.q.has({}), access.q.has(c), access.a2.get(c));
@replace class D { static n = D.name; static make() { return new D(); } } console.log(D.name, (D.make() as any).extra, D.n, new D() instanceof D);
const E = @seen('E') class { }; console.log(E.name); class F extends (@seen('F') class { q = 1; }) { @plus(1) w = 1; constructor(public z = 1) { super(); } } console.log(new F());
for (let i = 0; i < 2; i++) { class G { @plus(i) #v = i; @twice m() { return this.#v; } } console.log(new G().m()); }
const no = (f: () => void) => { try { f(); console.log('no error'); } catch (e: any) { console.log(e.name); } };
no(() => { @(5 as any) class A { } }); no(() => { class A { @((() => 5) as any) m() { } } }); no(() => { class A { @((() => 5) as any) accessor m = 1; } }); no(() => { let g: any; class A { @((v: any, c: any) => { g = c; }) m() { } } g.addInitializer(() => { }); });
no(() => { class A { @((v: any, c: any) => { c.addInitializer(5); }) m() { } } }); no(() => { @((() => ({})) as any) class A { } }); no(() => { access.q.get({}); });
