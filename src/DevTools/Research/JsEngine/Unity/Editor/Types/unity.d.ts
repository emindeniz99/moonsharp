// getComponent of UnityTypes.cs. By the class it also says what comes back: self.getComponent(Monster).

interface Component {
	getComponent<T extends Component>(type: { prototype: T }): T | null;
	getComponent(name: string): any;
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
