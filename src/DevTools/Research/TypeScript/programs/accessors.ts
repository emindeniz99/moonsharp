class T { private _c = 0; get f() { return this._c * 9 / 5 + 32; } set f(v) { this._c = (v - 32) * 5 / 9; } } class U extends T { get f() { return super.f + 1000; } set f(v) { super.f = v; } }
const u = new U(); u.f = 212; out(u.f, "f" in u);
