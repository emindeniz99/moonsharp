import { moveTowards } from "./steering.js";

// One object of this class for each enemy. It is the component: this.transform, this.name, this.getComponent(..).
export default class Brain extends JsBehaviour {
    private readonly enemy = this.getComponent(Enemy)!; // a class of the game: Enemy.cs
    private readonly position = new Vector3(); // two objects to write into, so that a frame makes no garbage
    private readonly goal = new Vector3();
    private wait = 0;

    start(): void {
        this.enemy.onDamaged(left => console.log(`${this.name} has ${left} left`));
    }

    update(seconds: number): void {
        const p = this.transform.getPosition(this.position); // this.transform.position is a new object each time
        const arrived = moveTowards(p, this.enemy.getGoal(this.goal), this.enemy.speed * seconds);
        this.transform.position = p;
        this.wait -= seconds;

        if (arrived && this.wait <= 0) {
            this.wait = 1;
            this.enemy.hit(10);
        }
    }
}
