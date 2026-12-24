const fs: (() => number)[] = []; for (let i = 0; i < 4; i++) fs.push(() => i * i); out(fs.map(f => f()).join());
let n = 0; const inc = () => ++n; inc(); inc(); out(n); const add = (a: number) => (b: number) => a + b; out(add(2)(3)); function rec(k: number): number { return k ? k * rec(k - 1) : 1; } out(rec(10));
let gs: (() => number)[] = []; let j = 0; for (; j < 3; j++) { const q = j; gs.push(() => q + j); } out(gs.map(g => g()).join());
