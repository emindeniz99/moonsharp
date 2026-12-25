// Written by JsEngine.Generator for Unity/Components; Unity/types.sh makes it anew.
declare class Debug {
	protected constructor();
	static log(message: any): void;
	static logWarning(message: any): void;
	static logError(message: any): void;
	static drawLine(start: Vector3Like, end: Vector3Like, color: ColorLike, duration?: number): void;
	static isAlive(o: UnityObject | null): boolean;
}

declare class Collision {
	constructor();
	readonly relativeVelocity: Vector3;
	getRelativeVelocity(into?: Vector3): Vector3;
	readonly collider: Collider;
	readonly transform: Transform;
	readonly gameObject: GameObject;
}

declare class Collision2D {
	constructor();
	readonly collider: Collider2D;
	readonly transform: Transform;
	readonly gameObject: GameObject;
	readonly relativeVelocity: Vector2;
	getRelativeVelocity(into?: Vector2): Vector2;
}

declare class Input {
	protected constructor();
	static getAxis(axisName: string): number;
	static getAxisRaw(axisName: string): number;
	static getButton(buttonName: string): boolean;
	static getButtonDown(buttonName: string): boolean;
	static getButtonUp(buttonName: string): boolean;
	static getMouseButton(button: number): boolean;
	static getMouseButtonDown(button: number): boolean;
	static getMouseButtonUp(button: number): boolean;
	static getKey(key: number): boolean;
	static getKey(name: string): boolean;
	static getKeyUp(key: number): boolean;
	static getKeyUp(name: string): boolean;
	static getKeyDown(key: number): boolean;
	static getKeyDown(name: string): boolean;
	static readonly mousePosition: Vector3;
	static getMousePosition(into?: Vector3): Vector3;
}

declare class UnityObject {
	protected constructor();
	static instantiate(original: UnityObject | null, position: Vector3Like, rotation: QuaternionLike): UnityObject;
	static instantiate(original: UnityObject | null, position: Vector3Like, rotation: QuaternionLike, parent: Transform | null): UnityObject;
	static instantiate(original: UnityObject | null): UnityObject;
	static instantiate(original: UnityObject | null, parent: Transform | null): UnityObject;
	static instantiate(original: UnityObject | null, parent: Transform | null, instantiateInWorldSpace: boolean): UnityObject;
	static destroy(obj: UnityObject | null, t: number): void;
	static destroy(obj: UnityObject | null): void;
	static dontDestroyOnLoad(target: UnityObject | null): void;
	name: string;
}

declare class Time {
	protected constructor();
	static readonly time: number;
	static readonly deltaTime: number;
	static readonly unscaledDeltaTime: number;
	static fixedDeltaTime: number;
	static timeScale: number;
	static readonly frameCount: number;
}

interface ColorLike { readonly r: number; readonly g: number; readonly b: number; readonly a: number; }
declare class Color {
	r: number;
	g: number;
	b: number;
	a: number;
	constructor();
	constructor(r: number, g: number, b: number, a: number);
	constructor(r: number, g: number, b: number);
	static lerp(a: ColorLike, b: ColorLike, t: number, into?: Color): Color;
	static readonly red: Color;
	static readonly green: Color;
	static readonly blue: Color;
	static readonly white: Color;
	static readonly black: Color;
	static readonly yellow: Color;
	static readonly gray: Color;
	static readonly clear: Color;
}

declare class Component extends UnityObject {
	protected constructor();
	compareTag(tag: string): boolean;
	readonly transform: Transform;
	readonly gameObject: GameObject;
	tag: string;
}

declare class GameObject extends UnityObject {
	constructor(name: string);
	constructor();
	setActive(value: boolean): void;
	compareTag(tag: string): boolean;
	static find(name: string): GameObject;
	readonly transform: Transform;
	layer: number;
	readonly activeSelf: boolean;
	tag: string;
}

interface QuaternionLike { readonly x: number; readonly y: number; readonly z: number; readonly w: number; }
declare class Quaternion {
	x: number;
	y: number;
	z: number;
	w: number;
	constructor();
	constructor(x: number, y: number, z: number, w: number);
	static inverse(rotation: QuaternionLike, into?: Quaternion): Quaternion;
	static slerp(a: QuaternionLike, b: QuaternionLike, t: number, into?: Quaternion): Quaternion;
	static angleAxis(angle: number, axis: Vector3Like, into?: Quaternion): Quaternion;
	static lookRotation(forward: Vector3Like, upwards: Vector3Like, into?: Quaternion): Quaternion;
	static lookRotation(forward: Vector3Like, into?: Quaternion): Quaternion;
	static multiply(lhs: QuaternionLike, rhs: QuaternionLike, into?: Quaternion): Quaternion;
	static multiply(rotation: QuaternionLike, point: Vector3Like, into?: Vector3): Vector3;
	static angle(a: QuaternionLike, b: QuaternionLike): number;
	static euler(x: number, y: number, z: number, into?: Quaternion): Quaternion;
	static euler(euler: Vector3Like, into?: Quaternion): Quaternion;
	static rotateTowards(from: QuaternionLike, to: QuaternionLike, maxDegreesDelta: number, into?: Quaternion): Quaternion;
	static readonly identity: Quaternion;
	get eulerAngles(): Vector3;
	set eulerAngles(value: Vector3Like);
	getEulerAngles(into?: Vector3): Vector3;
}

interface Vector2Like { readonly x: number; readonly y: number; }
declare class Vector2 {
	x: number;
	y: number;
	constructor();
	constructor(x: number, y: number);
	static lerp(a: Vector2Like, b: Vector2Like, t: number, into?: Vector2): Vector2;
	static moveTowards(current: Vector2Like, target: Vector2Like, maxDistanceDelta: number, into?: Vector2): Vector2;
	static dot(lhs: Vector2Like, rhs: Vector2Like): number;
	static angle(from: Vector2Like, to: Vector2Like): number;
	static distance(a: Vector2Like, b: Vector2Like): number;
	static add(a: Vector2Like, b: Vector2Like, into?: Vector2): Vector2;
	static subtract(a: Vector2Like, b: Vector2Like, into?: Vector2): Vector2;
	static multiply(a: Vector2Like, b: Vector2Like, into?: Vector2): Vector2;
	static multiply(a: Vector2Like, d: number, into?: Vector2): Vector2;
	static multiply(d: number, a: Vector2Like, into?: Vector2): Vector2;
	static divide(a: Vector2Like, b: Vector2Like, into?: Vector2): Vector2;
	static divide(a: Vector2Like, d: number, into?: Vector2): Vector2;
	readonly normalized: Vector2;
	readonly magnitude: number;
	readonly sqrMagnitude: number;
	static readonly zero: Vector2;
	static readonly one: Vector2;
	static readonly up: Vector2;
	static readonly right: Vector2;
}

interface Vector3Like { readonly x: number; readonly y: number; readonly z: number; }
declare class Vector3 {
	x: number;
	y: number;
	z: number;
	constructor();
	constructor(x: number, y: number, z: number);
	constructor(x: number, y: number);
	static lerp(a: Vector3Like, b: Vector3Like, t: number, into?: Vector3): Vector3;
	static moveTowards(current: Vector3Like, target: Vector3Like, maxDistanceDelta: number, into?: Vector3): Vector3;
	static cross(lhs: Vector3Like, rhs: Vector3Like, into?: Vector3): Vector3;
	static dot(lhs: Vector3Like, rhs: Vector3Like): number;
	static angle(from: Vector3Like, to: Vector3Like): number;
	static distance(a: Vector3Like, b: Vector3Like): number;
	static add(a: Vector3Like, b: Vector3Like, into?: Vector3): Vector3;
	static subtract(a: Vector3Like, b: Vector3Like, into?: Vector3): Vector3;
	static multiply(a: Vector3Like, d: number, into?: Vector3): Vector3;
	static multiply(d: number, a: Vector3Like, into?: Vector3): Vector3;
	static divide(a: Vector3Like, d: number, into?: Vector3): Vector3;
	readonly normalized: Vector3;
	readonly magnitude: number;
	readonly sqrMagnitude: number;
	static readonly zero: Vector3;
	static readonly one: Vector3;
	static readonly forward: Vector3;
	static readonly back: Vector3;
	static readonly up: Vector3;
	static readonly down: Vector3;
	static readonly left: Vector3;
	static readonly right: Vector3;
}

declare class Behaviour extends Component {
	protected constructor();
	enabled: boolean;
	readonly isActiveAndEnabled: boolean;
}

declare class Collider extends Component {
	protected constructor();
	enabled: boolean;
	isTrigger: boolean;
}

declare enum Space { World = 0, Self = 1 }

declare class Transform extends Component {
	protected constructor();
	setParent(p: Transform | null): void;
	setParent(parent: Transform | null, worldPositionStays: boolean): void;
	setPositionAndRotation(position: Vector3Like, rotation: QuaternionLike): void;
	translate(translation: Vector3Like, relativeTo: Space): void;
	translate(translation: Vector3Like): void;
	translate(x: number, y: number, z: number, relativeTo: Space): void;
	translate(x: number, y: number, z: number): void;
	translate(translation: Vector3Like, relativeTo: Transform | null): void;
	translate(x: number, y: number, z: number, relativeTo: Transform | null): void;
	rotate(eulers: Vector3Like, relativeTo: Space): void;
	rotate(eulers: Vector3Like): void;
	rotate(xAngle: number, yAngle: number, zAngle: number, relativeTo: Space): void;
	rotate(xAngle: number, yAngle: number, zAngle: number): void;
	rotate(axis: Vector3Like, angle: number, relativeTo: Space): void;
	rotate(axis: Vector3Like, angle: number): void;
	lookAt(target: Transform | null, worldUp: Vector3Like): void;
	lookAt(target: Transform | null): void;
	lookAt(worldPosition: Vector3Like, worldUp: Vector3Like): void;
	lookAt(worldPosition: Vector3Like): void;
	transformPoint(position: Vector3Like, into?: Vector3): Vector3;
	transformPoint(x: number, y: number, z: number, into?: Vector3): Vector3;
	inverseTransformPoint(position: Vector3Like, into?: Vector3): Vector3;
	inverseTransformPoint(x: number, y: number, z: number, into?: Vector3): Vector3;
	find(n: string): Transform;
	getChild(index: number): Transform;
	get position(): Vector3;
	set position(value: Vector3Like);
	getPosition(into?: Vector3): Vector3;
	get localPosition(): Vector3;
	set localPosition(value: Vector3Like);
	getLocalPosition(into?: Vector3): Vector3;
	get eulerAngles(): Vector3;
	set eulerAngles(value: Vector3Like);
	getEulerAngles(into?: Vector3): Vector3;
	get right(): Vector3;
	set right(value: Vector3Like);
	getRight(into?: Vector3): Vector3;
	get up(): Vector3;
	set up(value: Vector3Like);
	getUp(into?: Vector3): Vector3;
	get forward(): Vector3;
	set forward(value: Vector3Like);
	getForward(into?: Vector3): Vector3;
	get rotation(): Quaternion;
	set rotation(value: QuaternionLike);
	getRotation(into?: Quaternion): Quaternion;
	get localRotation(): Quaternion;
	set localRotation(value: QuaternionLike);
	getLocalRotation(into?: Quaternion): Quaternion;
	get localScale(): Vector3;
	set localScale(value: Vector3Like);
	getLocalScale(into?: Vector3): Vector3;
	get parent(): Transform;
	set parent(value: Transform | null);
	readonly childCount: number;
}

declare class Collider2D extends Behaviour {
	protected constructor();
	isTrigger: boolean;
}

declare class JsBehaviour extends Behaviour {
	protected constructor();
	start?(): void;
	update?(seconds: number): void;
	fixedUpdate?(seconds: number): void;
	lateUpdate?(seconds: number): void;
	onEnable?(): void;
	onDisable?(): void;
	onDestroy?(): void;
	onApplicationPause?(paused: boolean): void;
	onCollisionEnter?(collision: Collision): void;
	onCollisionExit?(collision: Collision): void;
	onTriggerEnter?(other: Collider): void;
	onTriggerExit?(other: Collider): void;
	onCollisionEnter2D?(collision: Collision2D): void;
	onCollisionExit2D?(collision: Collision2D): void;
	onTriggerEnter2D?(other: Collider2D): void;
	onTriggerExit2D?(other: Collider2D): void;
}

