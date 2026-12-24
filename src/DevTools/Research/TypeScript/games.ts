class Vec {
    constructor(public x: number, public y: number) {}
    add(o: Vec) { return new Vec(this.x + o.x, this.y + o.y); }
    scale(k: number) { return new Vec(this.x * k, this.y * k); }
    len2() { return this.x * this.x + this.y * this.y; }
}
type State = "idle" | "move" | "attack";
class Entity {
    hp = 100; alive = true; state: State = "idle"; timer = 0; pos: Vec; vel = new Vec(1, 0.5); target?: Entity;
    constructor(readonly id: number) { this.pos = new Vec(id, 0); }
    isReady() { return this.alive && this.timer <= 0; }
    damage(n: number) { this.hp -= n; if (this.hp <= 0) { this.hp = 100; return true; } return false; }
    update(dt: number) {
        if (!this.alive) return;
        this.timer -= dt;
        if (this.state === "idle") {
            if (this.isReady()) { this.state = "move"; this.timer = 0.5; }
        } else if (this.state === "move") {
            this.pos.x += this.vel.x * dt;
            this.pos.y += this.vel.y * dt;
            if (this.pos.x > 50) this.vel.x = -this.vel.x; else if (this.pos.x < 0) this.vel.x = 1;
            if (this.isReady()) { this.state = "attack"; this.timer = 0.2; }
        } else {
            if (this.target?.damage(3)) this.target = undefined;
            if (this.isReady()) { this.state = "idle"; this.timer = 0.1; }
        }
    }
}
export function game_entities(n: number) {
    const list: Entity[] = [];
    for (let i = 1; i <= 20; i++) list.push(new Entity(i));
    for (let i = 0; i < 20; i++) list[i].target = list[(i + 1) % 20];
    for (let f = 0; f < n; f++) for (const e of list) e.update(0.016);
    return list[2].hp;
}
export function game_vectors(n: number) {
    let p = new Vec(0, 0); const v = new Vec(1, 2);
    for (let i = 0; i < n; i++) { p = p.add(v.scale(0.016)); if (p.len2() > 100) p = new Vec(0, 0); }
    return p.x;
}
export function game_particles(n: number) {
    const x: number[] = [], y: number[] = [], vx: number[] = [], vy: number[] = [], on: boolean[] = [];
    for (let i = 1; i <= 50; i++) { x.push(i); y.push(0); vx.push(0.1 * i); vy.push(1); on.push(i % 5 !== 0); }
    let count = 0;
    for (let f = 0; f < n; f++) for (let i = 0; i < 50; i++) if (on[i]) {
        vy[i] -= 9.8 * 0.016; x[i] += vx[i] * 0.016; y[i] += vy[i] * 0.016;
        if (y[i] < 0) { y[i] = 0; vy[i] = 1; count++; }
    }
    return count;
}
export function game_path(n: number) {
    const W = 16, H = 16; const wall: boolean[][] = [];
    for (let y = 1; y <= H; y++) { const row: boolean[] = []; for (let x = 1; x <= W; x++) row.push((x * 7 + y * 3) % 5 === 0); wall.push(row); }
    const dirs = [[1, 0], [-1, 0], [0, 1], [0, -1]]; let steps: number | undefined;
    for (let r = 0; r < n; r++) {
        const dist = new Map<number, number>([[0, 0]]); const queue = [{ x: 0, y: 0 }]; let head = 0; steps = undefined;
        while (head < queue.length) {
            const c = queue[head++]; const d = dist.get(c.y * W + c.x)!;
            if (c.x === W - 1 && c.y === H - 1) { steps = d; break; }
            for (const [dx, dy] of dirs) {
                const nx = c.x + dx, ny = c.y + dy;
                if (nx >= 0 && nx < W && ny >= 0 && ny < H && !wall[ny][nx]) {
                    const k = ny * W + nx;
                    if (!dist.has(k)) { dist.set(k, d + 1); queue.push({ x: nx, y: ny }); }
                }
            }
        }
    }
    return steps ?? -1;
}
type Handler = (who: string, amount: number) => void;
export function game_events(n: number) {
    const handlers = new Map<string, Handler[]>(); let gold = 0, log = 0;
    const on = (name: string, f: Handler) => { const l = handlers.get(name); if (l) l.push(f); else handlers.set(name, [f]); };
    const emit = (name: string, who: string, amount: number) => { const l = handlers.get(name); if (!l) return; for (const f of l) f(who, amount); };
    on("loot", (_, a) => { gold += a; }); on("loot", (_, a) => { if (a > 5) log++; }); on("hit", () => { gold--; });
    for (let i = 1; i <= n; i++) { emit("loot", "p1", i % 10); emit("hit", "p1", 1); emit("miss", "p1", 0); }
    return gold + log;
}
export function game_inventory(n: number) {
    let total = 0;
    for (let i = 0; i < n; i++) {
        const items = [];
        for (let k = 1; k <= 10; k++) items.push({ id: k, name: "item" + k, count: k % 3, price: k * 10, rare: k % 4 === 0, tags: ["a", "b"] });
        const kept = items.filter(it => it.count > 0 && (it.rare || it.price < 50));
        total += kept.reduce((s, it) => s + it.count * it.price, 0) + kept.map(it => `${it.name}x${it.count}`).join(",").length;
    }
    return total;
}
export function game_results(n: number) {
    const split = (v: number): [number, number] => [Math.floor(v), v % 1];
    const clamp = (v: number, lo = 0, hi = 1): [number, boolean] => v < lo ? [lo, true] : v > hi ? [hi, true] : [v, false];
    let s = 0;
    for (let i = 1; i <= n; i++) { const [a, b] = split(i / 7); const [c, cut] = clamp(b, undefined, 0.5); s += cut ? a : c; }
    return s;
}
interface World { hungry: boolean; enemy?: World; hp: number; t: number }
type Node = (w: World) => boolean;
export function game_behaviour(n: number) {
    const world: World = { hungry: false, hp: 10, t: 0 };
    const sequence = (...l: Node[]): Node => w => l.every(f => f(w)); const selector = (...l: Node[]): Node => w => l.some(f => f(w));
    const tree = selector(sequence(w => w.enemy !== undefined, w => { w.enemy = undefined; w.hp--; return true; }), sequence(w => w.hungry, w => { w.hungry = false; return true; }), w => { w.t++; return true; });
    for (let i = 1; i <= n; i++) { if (i % 7 === 0) world.enemy = world; if (i % 5 === 0) world.hungry = true; if (world.hp <= 0) world.hp = 10; tree(world); }
    return world.t;
}
export function game_parse(n: number) {
    const text = "hp=10;name=bob;speed=2.5"; let c = 0;
    for (let i = 0; i < n; i++) {
        const t: Record<string, string | number> = {};
        for (const part of text.split(";")) { const [k, v] = part.split("="); const x = Number(v); t[k] = Number.isNaN(x) ? v : x; }
        if (t.hp === 10 && (t.name as string).startsWith("b")) c += (t.name as string).toUpperCase().length;
    }
    return c;
}
