import { towards } from "./steering.js";

// What this script uses of C#. A mistake in it shows in your code editor; the game leaves types out.
interface Enemy {
    readonly health: number;
    speed: number;
    goal: { x: number, y: number, z: number };
    hit(damage: number): void;
    onDamaged(f: (left: number) => void): () => void;
}

export default class Brain {
    private readonly enemy: Enemy;
    private wait = 0;

    constructor(private readonly self: any) {
        this.enemy = self.getComponent("Enemy");
        this.enemy.onDamaged(left => console.log(`${self.name} has ${left} left`));
    }

    update(seconds: number): void {
        const { transform } = this.self;
        const [position, arrived] = towards(transform.position, this.enemy.goal, this.enemy.speed * seconds);
        transform.position = position;
        this.wait -= seconds;

        if (arrived && this.wait <= 0) {
            this.wait = 1;
            this.enemy.hit(10);
        }
    }
}
