// Checked by tsc against unity.d.ts, which Unity/types.sh writes.
declare const cube: GameObject;
export {};

const t = cube.transform, p = new Vector3();
t.position = Vector3.add(t.getPosition(p), { x: Input.getAxis("Horizontal") * Time.deltaTime, y: 0, z: 0 }, p);
t.rotate(0, 90 * Time.deltaTime, 0, Space.Self);
t.setParent(null);
const copy = UnityObject.instantiate(cube, p, Quaternion.identity) as GameObject;
copy.setActive(false);
Debug.log(copy);
if (Input.getKeyDown("space") && Debug.isAlive(copy)) UnityObject.destroy(copy, 2);

// @ts-expect-error Unity makes them
new Transform();
// @ts-expect-error it can only be read
Time.deltaTime = 1;

class Mover extends JsBehaviour {
	speed = 2;
	private readonly t = this.transform;
	private readonly p = new Vector3();
	override onCollisionEnter(c: Collision) { if (c.gameObject.compareTag("Wall") && c.relativeVelocity.magnitude > 1) this.speed = 0; }
	override onTriggerExit2D(other: Collider2D) { this.enabled = !other.isTrigger; }
	override start() { this.gameObject.name = "mover"; }
	override update(deltaTime: number) {
		const p = this.t.getPosition(this.p);
		p.x += this.speed * deltaTime;
		this.t.position = p;
		if (p.x > 10) this.enabled = false;
	}
}
// @ts-expect-error the loop gives a number
class Wrong extends JsBehaviour { override update(deltaTime: string) { } }
// @ts-expect-error no such message
class Unknown extends JsBehaviour { override upd() { } }

class Waiter extends JsBehaviour {
	override async start() {
		await this.wait(2);
		await this.waitUntil(() => cube.activeSelf, AbortSignal.any([this.destroyed, AbortSignal.timeout(500)]));
		const c = new AbortController();
		await Promise.all([this.waitFrame(c.signal), JsBehaviour.waitUnscaled(1), Waiter.wait(1, this.destroyed)]);
		c.abort();
		// @ts-expect-error a number
		await this.wait("2");
		// @ts-expect-error a function
		await this.waitUntil(true);
		// @ts-expect-error made by a controller
		new AbortSignal();
	}
}
