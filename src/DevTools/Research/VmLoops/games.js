// The nine game_* programs of ops.lua in JavaScript, line by line the same work with the same results.
//
// ES2015, a plain script without modules, and nothing of a host. Evaluated, the file gives an object with the nine functions by their
// names. Each takes the number of steps; its property "steps" is the number that ops.lua gives the same program.
//
// Where the languages differ:
//   metatables with __index          a class
//   a table as a list, from 1        an array, from 0; the numbers in the lists are the same
//   a table with holes (dist)        an object with numbers as keys, as the table is
//   nil                              null in a field, undefined for what is not there
//   two results                      an object with two fields, taken apart by name: an array would go through its iterator
//   text:gmatch("(%w+)=([^;]+)")     a new /([A-Za-z0-9]+)=([^;]+)/g each time, and exec until it gives null
//   tonumber(v) or v                 Number(v), or v where that is NaN
(function () {
"use strict";
const games = {};
function add(name, n, f) { f.steps = n; games[name] = f; }

// Entities with a state machine, written as classes.
class Vec {
  constructor(x, y) { this.x = x; this.y = y; }
  add(o) { return new Vec(this.x + o.x, this.y + o.y); }
  scale(k) { return new Vec(this.x * k, this.y * k); }
  len2() { return this.x * this.x + this.y * this.y; }
}

class Entity {
  constructor(id) {
    this.id = id; this.hp = 100; this.alive = true; this.state = "idle"; this.timer = 0; this.pos = new Vec(id, 0); this.vel = new Vec(1, 0.5); this.target = null;
  }
  isReady() { return this.alive && this.timer <= 0; }
  damage(n) { this.hp = this.hp - n; if (this.hp <= 0) { this.hp = 100; return true; } return false; }
  update(dt) {
    if (!this.alive) return;
    this.timer = this.timer - dt;
    if (this.state === "idle") {
      if (this.isReady()) { this.state = "move"; this.timer = 0.5; }
    } else if (this.state === "move") {
      this.pos.x = this.pos.x + this.vel.x * dt;
      this.pos.y = this.pos.y + this.vel.y * dt;
      if (this.pos.x > 50) this.vel.x = -this.vel.x; else if (this.pos.x < 0) this.vel.x = 1;
      if (this.isReady()) { this.state = "attack"; this.timer = 0.2; }
    } else {
      if (this.target && this.target.damage(3)) this.target = null;
      if (this.isReady()) { this.state = "idle"; this.timer = 0.1; }
    }
  }
}
add("game_entities", 400, function (n) {
  const list = [];
  for (let i = 0; i < 20; i++) list[i] = new Entity(i + 1);
  for (let i = 0; i < 20; i++) list[i].target = list[(i + 1) % 20];
  for (let f = 1; f <= n; f++) {
    for (let i = 0; i < list.length; i++) list[i].update(0.016);
  }
  return list[2].hp;
});

add("game_vectors", 5000, function (n) {
  let p = new Vec(0, 0);
  const v = new Vec(1, 2);
  for (let i = 1; i <= n; i++) {
    p = p.add(v.scale(0.016));
    if (p.len2() > 100) p = new Vec(0, 0);
  }
  return p.x;
});

// Particles in arrays of numbers and flags.
add("game_particles", 300, function (n) {
  const x = [], y = [], vx = [], vy = [], on = [];
  for (let i = 0; i < 50; i++) { x[i] = i + 1; y[i] = 0; vx[i] = 0.1 * (i + 1); vy[i] = 1; on[i] = (i + 1) % 5 !== 0; }
  let count = 0;
  for (let f = 1; f <= n; f++) {
    for (let i = 0; i < 50; i++) {
      if (on[i]) {
        vy[i] = vy[i] - 9.8 * 0.016;
        x[i] = x[i] + vx[i] * 0.016;
        y[i] = y[i] + vy[i] * 0.016;
        if (y[i] < 0) { y[i] = 0; vy[i] = 1; count = count + 1; }
      }
    }
  }
  return count;
});

// Breadth-first search over a grid with walls.
add("game_path", 20, function (n) {
  const W = 16, H = 16;
  const wall = [];
  for (let y = 0; y < H; y++) { wall[y] = []; for (let x = 0; x < W; x++) wall[y][x] = ((x + 1) * 7 + (y + 1) * 3) % 5 === 0; }
  const dirs = [[1, 0], [-1, 0], [0, 1], [0, -1]];
  let steps;
  for (let r = 1; r <= n; r++) {
    const dist = {}, queue = [{ x: 0, y: 0 }];
    let head = 0;
    dist[0] = 0;
    steps = undefined;
    while (head < queue.length) {
      const c = queue[head];
      head = head + 1;
      const d = dist[c.y * W + c.x];
      if (c.x === W - 1 && c.y === H - 1) { steps = d; break; }
      for (const dir of dirs) {
        const nx = c.x + dir[0], ny = c.y + dir[1];
        if (nx >= 0 && nx < W && ny >= 0 && ny < H && !wall[ny][nx]) {
          const k = ny * W + nx;
          if (dist[k] === undefined) {
            dist[k] = d + 1;
            queue.push({ x: nx, y: ny });
          }
        }
      }
    }
  }
  return steps;
});

// Event dispatch through closures and rest parameters.
add("game_events", 3000, function (n) {
  const handlers = {};
  function on(name, f) { let l = handlers[name]; if (!l) { l = []; handlers[name] = l; } l.push(f); }
  function emit(name, ...args) { const l = handlers[name]; if (!l) return; for (let i = 0; i < l.length; i++) l[i](...args); }
  let gold = 0, log = 0;
  on("loot", function (who, amount) { gold = gold + amount; });
  on("loot", function (who, amount) { if (amount > 5) log = log + 1; });
  on("hit", function (who, amount) { gold = gold - 1; });
  for (let i = 1; i <= n; i++) {
    emit("loot", "p1", i % 10);
    emit("hit", "p1", 1);
    emit("miss");
  }
  return gold + log;
});

// Item records: build, filter, sum, describe.
add("game_inventory", 300, function (n) {
  let total = 0;
  for (let i = 1; i <= n; i++) {
    const items = [];
    for (let k = 1; k <= 10; k++) {
      items.push({ id: k, name: "item" + k, count: k % 3, price: k * 10, rare: k % 4 === 0, tags: ["a", "b"] });
    }
    let worth = 0;
    const names = [];
    for (const it of items) {
      if (it.count > 0 && (it.rare || it.price < 50)) {
        worth = worth + it.count * it.price;
        names.push(it.name + "x" + it.count);
      }
    }
    total = total + worth + names.join(",").length;
  }
  return total;
});

// Functions with several results, and options with defaults.
add("game_results", 5000, function (n) {
  function split(v) { return { a: Math.floor(v), b: v % 1 }; }
  function clamp(v, lo, hi) { lo = lo || 0; hi = hi || 1; if (v < lo) return { c: lo, cut: true }; else if (v > hi) return { c: hi, cut: true }; return { c: v, cut: false }; }
  let s = 0;
  for (let i = 1; i <= n; i++) {
    const { a, b } = split(i / 7);
    const { c, cut } = clamp(b, undefined, 0.5);
    if (cut) s = s + a; else s = s + c;
  }
  return s;
});

// A behaviour tree of closures.
add("game_behaviour", 2000, function (n) {
  const world = { hungry: false, enemy: null, hp: 10, t: 0 };
  function sequence(...l) { return function (w) { for (let i = 0; i < l.length; i++) if (!l[i](w)) return false; return true; }; }
  function selector(...l) { return function (w) { for (let i = 0; i < l.length; i++) if (l[i](w)) return true; return false; }; }
  const tree = selector(
    sequence(function (w) { return w.enemy !== null; }, function (w) { w.enemy = null; w.hp = w.hp - 1; return true; }),
    sequence(function (w) { return w.hungry; }, function (w) { w.hungry = false; return true; }),
    function (w) { w.t = w.t + 1; return true; });
  for (let i = 1; i <= n; i++) {
    if (i % 7 === 0) world.enemy = world;
    if (i % 5 === 0) world.hungry = true;
    if (world.hp <= 0) world.hp = 10;
    tree(world);
  }
  return world.t;
});

// Parse "key=value;" lines with string functions.
add("game_parse", 1000, function (n) {
  const text = "hp=10;name=bob;speed=2.5";
  let c = 0;
  for (let i = 1; i <= n; i++) {
    const t = {};
    const pairs = /([A-Za-z0-9]+)=([^;]+)/g;
    let m;
    while ((m = pairs.exec(text)) !== null) { const v = m[2], x = Number(v); t[m[1]] = Number.isNaN(x) ? v : x; }
    if (t.hp === 10 && t.name.substring(0, 1) === "b") c = c + t.name.toUpperCase().length;
  }
  return c;
});

return games;
})()
