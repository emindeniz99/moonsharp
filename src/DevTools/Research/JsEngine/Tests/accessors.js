// Getters and setters of prototypes, whose place an access remembers: what changes between two runs of one access. Compared with Node.
(function () {
const out = [];
const log = (name, f) => { let r; try { r = f(); } catch (e) { r = e.constructor.name; } out.push(name + ": " + r); };
const read = o => o.p, write = (o, v) => { o.p = v; };
const make = () => { class A { constructor() { this.n = 1; } get p() { return "get" + this.n; } set p(v) { this.n = v; } } return A; };

log("again and again", () => { const A = make(), a = new A(); let s = ""; for (let i = 0; i < 4; i++) { write(a, i); s += read(a); } return s; });
log("another getter", () => { const A = make(), a = new A(); const s = read(a) + read(a); Object.defineProperty(A.prototype, "p", { get() { return "new"; }, set(v) { this.n = -v; }, configurable: true }); write(a, 5); return s + read(a) + a.n; });
log("a value in place of the getter", () => { const A = make(), a = new A(); const s = read(a) + read(a); write(a, 2); write(a, 3); Object.defineProperty(A.prototype, "p", { value: 7, writable: true, configurable: true }); const t = read(a); write(a, 8); return s + t + read(a) + a.n + A.prototype.p; });
log("a getter in place of a value", () => { class A { } A.prototype.p = 1; const a = new A(); const s = [read(a), read(a)]; Object.defineProperty(A.prototype, "p", { get() { return "got"; } }); return s + read(a) + read(a); });
log("an own property over it", () => { const A = make(), a = new A(); read(a); read(a); write(a, 2); Object.defineProperty(a, "p", { value: "own", writable: true, enumerable: true, configurable: true }); const s = read(a); write(a, 3); return s + read(a) + a.n + read(new A()); });
log("a class between", () => { const A = make(); class B extends A { } const b = new B(); const s = read(b) + read(b); write(b, 4); write(b, 5); Object.defineProperty(B.prototype, "p", { get() { return "B"; }, set(v) { this.n = "B" + v; }, configurable: true }); write(b, 6); return s + read(b) + b.n; });
log("deleted", () => { const A = make(), a = new A(); read(a); read(a); write(a, 2); write(a, 3); delete A.prototype.p; const s = read(a); write(a, 4); return s + read(a) + a.n; });
log("only a getter", () => { "use strict"; class A { get p() { return 1; } } const a = new A(); let n = 0; for (let i = 0; i < 3; i++) try { (() => { a.p = 1; })(); } catch (e) { n++; } return n; });
log("only a setter", () => { class A { set p(v) { this.n = v; } } const a = new A(); write(a, 3); write(a, 4); return [read(a), read(a), a.n]; });
log("a setter that goes", () => { const A = make(), a = new A(); write(a, 1); write(a, 2); Object.defineProperty(A.prototype, "p", { set: undefined }); write(a, 3); return a.n; });
log("a setter that defines the property", () => { let calls = 0; class A { set p(v) { calls++; Object.defineProperty(this, "p", { value: v * 2, writable: true, enumerable: true, configurable: true }); } } const s = []; for (let i = 0; i < 4; i++) { const a = new A(); write(a, i); s.push(a.p); } return s + " " + calls; });
log("another prototype", () => { const A = make(), a = new A(); read(a); read(a); Object.setPrototypeOf(a, { get p() { return "other"; } }); return read(a) + read(new A()); });
log("objects of several classes", () => { const A = make(), B = make(), l = [new A(), new B(), { p: 3 }, new A(), [], "text", 5]; let s = ""; for (let i = 0; i < 3; i++) for (const o of l) s += read(o); return s; });
log("a getter that throws", () => { class A { get p() { throw new RangeError("x"); } } const a = new A(); let n = 0; for (let i = 0; i < 3; i++) try { read(a); } catch (e) { n += e instanceof RangeError; } return n; });
log("a getter that changes the class", () => { let n = 0; class A { get p() { if (++n === 2) Object.defineProperty(A.prototype, "p", { value: "value" }); return n; } } const a = new A(); return [read(a), read(a), read(a), read(a)]; });
log("a getter that calls the same access", () => { class A { constructor(next) { this.next = next; } get p() { return this.next ? 1 + read(this.next) : 0; } } let a = null; for (let i = 0; i < 50; i++) a = new A(a); return read(a) + read(a); });
return out.join("\n");
})()
