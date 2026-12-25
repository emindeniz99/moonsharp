function f() { throw { code: 5, toString() { return "my own"; } }; }
f();
