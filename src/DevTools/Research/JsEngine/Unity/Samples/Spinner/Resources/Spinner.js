// One object of this class for each component. It is the component: this.transform, this.gameObject, this.name ..
export default class Spinner extends JsBehaviour {
    // Once, before the first update.
    start() {
        console.log(`Hello from ${this.name}`);
    }

    // Once per frame.
    update(seconds) {
        this.transform.rotate(0, 90 * seconds, 0);
    }
}
