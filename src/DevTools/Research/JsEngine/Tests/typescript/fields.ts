// options {"target": 8, "useDefineForClassFields": false}
// Field initializers that read a parameter field. tsc for ES2022 runs them before the parameter is there, and says so as an error; for the older targets
// of most games the parameter comes first. So it does here, in every case where a program without errors can see it.
declare function print(x: unknown): void;
class Mob { full = this.hp * 2; name = this.make(); constructor(public hp: number, private readonly kind: string = 'mob') { print(this.full + this.name); } make(): string { return this.kind + this.hp; } }
class Boss extends Mob { rage = this.level + this.hp; constructor(readonly level: number, hp: number) { super(hp, 'boss'); print(this.rage); } }
new Mob(4); new Boss(3, 10); print(Object.keys(new Mob(1)).join()); print(Object.keys(new Boss(1, 2)).join());
class Late { get = () => this.value; constructor(protected value: number) { this.value++; } } print(new Late(1).get());
'end'
