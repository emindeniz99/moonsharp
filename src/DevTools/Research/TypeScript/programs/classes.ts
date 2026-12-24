class A { static n = 0; _p = 3; constructor(public x: number, protected name = "a") { A.n++; } get p() { return this._p; } set p(v) { this._p = v * 2; } hi() { return `${this.name}:${this.x}`; } static make() { return new A(9); } toString() { return "A!" + this.x; } }
const a = new A(1), b = A.make(); a.p = 5;
out(a.hi(), b.hi(), A.n, a.p, b.p, `${a}`, "" + b, a instanceof A, a.constructor === A, A.name);
