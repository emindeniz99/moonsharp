// Fields and computed names of classes that are numbers, where a prototype has an accessor of that name: they are defined, and the accessor is not called.
const out = []; class A { 3 = 1; [4]; set 3(v) { out.push('raw3'); } set 4(v) { out.push('raw4'); } get 3() { return 'g'; } }
class B extends A { [3] = 'b'; static 5 = 6; } const a = new A(), b = new B();
[Object.keys(a).join(), a[3], a[4], b[3], B[5], Object.keys(b).join(), Object.getOwnPropertyDescriptor(a, 3).writable, out.length].join("\n")
