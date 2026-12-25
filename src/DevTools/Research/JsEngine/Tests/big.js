// Big and strange things for `app log`: what console.log costs.
(function () {
  const numbers = []; for (let k = 0; k < 1000000; k++) numbers.push(k * 0.37);
  const names = {}; for (let k = 0; k < 100000; k++) names["name" + k] = k;
  const map = new Map(); for (let k = 0; k < 100000; k++) map.set("key" + k, { k });
  let deep = null; for (let k = 0; k < 100000; k++) deep = { deep };
  const cube = []; for (let a = 0; a < 100; a++) { const b = []; for (let c = 0; c < 100; c++) { const d = []; for (let e = 0; e < 100; e++) d.push("t" + e); b.push(d); } cube.push(b); }
  let long = "0123456789\n"; while (long.length < 5000000) long += long;
  const texts = []; for (let k = 0; k < 100; k++) texts.push(long);
  const enemies = []; for (let k = 0; k < 100; k++) enemies.push({ id: k, name: "enemy " + k, at: { x: k, y: -k, z: 0.5 }, tags: ["a", "b"], alive: true, target: null });
  const world = { enemies, map: [] }; for (const e of enemies) { e.world = world; e.others = enemies; }
  class Unit { constructor(n) { this.n = n; } get power() { throw 1; } } const units = []; for (let k = 0; k < 1000; k++) units.push(new Unit(k));
  const holes = [1]; holes.length = 500000; holes.push(2);
  const bytes = new Uint8Array(1000000);
  return { small: { name: "Orc", hp: 10, at: { x: 1, y: 2 } }, number: 5, text: "hello", numbers, names, map, deep, cube, long, texts, enemies, world, units, holes, bytes, error: new Error("e", { cause: new Error("c") }), function: numbers.push, global: globalThis };
})()
