// For debugger-forms.py: what has instructions of its own, on lines of its own.
const log = [];
class Coins { constructor(n) { this.n = n; }
  valueOf() {
    return this.n;
  }
}
function pair(a, b) {
  return [a, b];
}
function named(a, b) {
  return { a, b };
}
function* two(a, b) {
  yield a;
  yield b;
}
function bad() {
  throw new Error("bad");
}
function pushes(k) {
  const list = [];
  list.push(k);
  const n = list.push(k + 1);
  list.push(
    list.length,
  );
  list.push(...pair(k, 1));
  list.push();
  list.push(new Coins(k) + 1);
  if (list.push(9) > 6) log.push(n);
  for (let i = 0; i < 2; i++) list.push(i);
  try {
    list.push(bad());
  } catch (e) { log.push(e.message); }
  try {
    Object.freeze([1]).push(2);
  } catch (e) { log.push(e.name); }
  try {
    let none = null;
    none.push(k);
  } catch (e) { log.push(e.name); }
  const own = { push(x) {
    return x * 2;
  } };
  own.push(k);
  const last = own.push(k) + list.push(k);
  return list.length + last;
}
function codes(s, k) {
  let sum = 0;
  for (let i = 0; i < s.length; i++) sum += s.charCodeAt(i);
  const c = s.charCodeAt(k);
  const none = s.charCodeAt(99);
  const slow = s.charCodeAt(new Coins(1));
  try {
    k.charCodeAt(0);
  } catch (e) { log.push(e.name); }
  return [sum, c, none, slow];
}
function maths(a, b) {
  let x;
  x = Math.max(a, b);
  x = Math.min(a, b) + x;
  Math.floor(a);
  const y = Math.floor(b / 2), z = Math.sqrt(b);
  x += Math.round(y + 0.5) + Math.abs(-a) + Math.trunc(z) + Math.pow(a, 2);
  x = Math.max(a, new Coins(5));
  x = Math.max(a, b, 11);
  x = Math.max(Math.min(a, b), Math.floor(z));
  if (Math.ceil(z) > 2) log.push(x);
  while (Math.abs(x) > 1) x = Math.floor(x / 3);
  try {
    Math.floor(bad());
  } catch (e) { log.push(e.message); }
  try {
    x = Math.max(a, 1n);
  } catch (e) { log.push(e.name); }
  return x + y;
}
function apart(k) {
  const [a, b] = pair(k, 2);
  const list = [a, b, 7];
  let [c, d] = list;
  [c, d] = [d, c];
  const [, , e = 1, f = named(1, 2)] = list;
  const [g, h] = two(k, c);
  const [i, j] = new Map([[k, d]]);
  const { a: l, b: m } = named(k, d);
  const [n, ...o] = list;
  let p;
  [p] = "xyz";
  try {
    const [q, r] = null;
    log.push(q, r);
  } catch (e) { log.push(e.name); }
  return a + b + c + d + e + f.b + g + h + i[1] + l + m + n + o.length + p;
}
function pairs(k) {
  const map = new Map([["x", k], ["y", 2], ["z", 3]]);
  let sum = "";
  for (const [key, value] of map) {
    sum += key;
    sum += value;
  }
  for (const [key, value] of map) sum += key + value;
  for (const [key, value] of map.entries()) {
    if (value === 2) continue;
    if (value === 3) break;
    sum += key;
  }
  for (let [i, x] of ["p", "q"].entries()) {
    i++;
    sum += i + x;
  }
  for (const [name, value] of Object.entries({ n: 1, m: k })) {
    sum += name + value;
  }
  for (const [a, b] of new Set([1, 2]).entries()) sum += a + b;
  for (const [a, b = 5] of [[1], two(3, 4)]) {
    sum += a + b;
  }
  const keep = [];
  for (const [key, value] of map) {
    keep.push(() => key + value);
    if (key === "x") map.delete("y");
  }
  try {
    for (const [key] of map) {
      bad(key);
    }
  } catch (e) { log.push(e.message); }
  return sum + keep.map(f => f()).join();
}
function broken() {
  const { proxy, revoke } = Proxy.revocable([5, 6], {});
  let sum = 0;
  try {
    for (const [i, x] of [].entries.call(proxy)) {
      sum += i + x;
      revoke();
    }
  } catch (e) { log.push(e.name); }
  try {
    for (const [i, x] of { [Symbol.iterator]: () => ({ next: () => 1 }) }) {
      sum += i + x;
    }
  } catch (e) { log.push(e.name); }
  try {
    for (const [i, x] of [[1, 2], null]) {
      sum += i + x;
    }
  } catch (e) { log.push(e.name); }
  return sum;
}
function bits(a) {
  let x;
  x = a & 255;
  x = (a << 3) ^ (a >>> 1);
  x |= 64;
  x = new Coins(77) & 15;
  x = ~x >> 1;
  try {
    x = 1n & 3;
  } catch (e) { log.push(e.name); }
  return x;
}
function others(k) {
  const coins = new Coins(k);
  const own = coins instanceof Coins;
  const is = k == null || coins === null || own !== true;
  const weak = new WeakMap([[coins, k]]);
  const got = weak.get(coins);
  const sorted = [3, 1, 2].sort((a, b) =>
    a - b);
  const found = sorted.find((x, i, all) => {
    return x > 1 && all.length > i;
  });
  const s = `${k}` + found + is + got + coins;
  return s;
}
let out = [];
for (let round = 0; round < 2; round++) {
  out.push(pushes(round));
  out.push(codes("abc", round));
  out.push(maths(round + 3, 9));
  out.push(apart(round));
  out.push(pairs(round));
  out.push(broken());
  out.push(bits(1000 + round));
  out.push(others(round));
}
const real = Math.max;
Math.max = function mine(a, b) {
  return real(a, b) + 100;
};
Array.prototype.push = function mine(x) {
  this[this.length] = x;
  return this.length;
};
log[0] = maths(1, 2);
log[1] = pushes(1);
JSON.stringify([out, log]);
