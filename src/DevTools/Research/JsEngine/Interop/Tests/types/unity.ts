// Checked by tsc against ../../../Unity/Types/unity.d.ts.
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
