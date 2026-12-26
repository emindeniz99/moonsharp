// getComponent of UnityTypes.cs. By the class it also says what comes back: self.getComponent(Monster).

interface Component {
	getComponent<T extends Component>(type: { prototype: T }): T | null;
	getComponent(name: string): any;
}

// JsGame.Wait.cs. The promises of a component's own waits fail when it is destroyed: what stands in `finally` runs, and nobody hears of it.
interface JsBehaviour {
	/** Aborted when the component is destroyed. */
	readonly destroyed: AbortSignal;
	/** Goes on after some seconds of the game's time, which stands still while Time.timeScale is 0. */
	wait(seconds: number, signal?: AbortSignal): Promise<void>;
	/** Goes on after some seconds of real time. */
	waitUnscaled(seconds: number, signal?: AbortSignal): Promise<void>;
	/** Goes on in the next frame. */
	waitFrame(signal?: AbortSignal): Promise<void>;
	/** Goes on as soon as the test gives something true. It is called now, and then once in each frame. */
	waitUntil(test: () => unknown, signal?: AbortSignal): Promise<void>;
}
declare namespace JsBehaviour {
	// For code without a component: nothing ends these but the signal.
	function wait(seconds: number, signal?: AbortSignal): Promise<void>;
	function waitUnscaled(seconds: number, signal?: AbortSignal): Promise<void>;
	function waitFrame(signal?: AbortSignal): Promise<void>;
	function waitUntil(test: () => unknown, signal?: AbortSignal): Promise<void>;
}

// JsPhysics and JsPhysics2D.
interface JsBehaviour {
	onCollisionEnter?(collision: Collision): void;
	onCollisionExit?(collision: Collision): void;
	onTriggerEnter?(other: Collider): void;
	onTriggerExit?(other: Collider): void;
	onCollisionEnter2D?(collision: Collision2D): void;
	onCollisionExit2D?(collision: Collision2D): void;
	onTriggerEnter2D?(other: Collider2D): void;
	onTriggerExit2D?(other: Collider2D): void;
}

interface GameObject {
	getComponent<T extends Component>(type: { prototype: T }): T | null;
	getComponent(name: string): any;
}
