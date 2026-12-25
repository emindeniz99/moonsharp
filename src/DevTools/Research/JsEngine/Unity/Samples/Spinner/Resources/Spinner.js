// The JavaScript component makes one object of this class. self is the component: self.transform, self.gameObject ..
export default class Spinner {
    constructor(self) {
        this.transform = self.transform;
    }

    start() {
        console.log(`Hello from ${this.transform.name}`);
    }

    // Once per frame.
    update(seconds) {
        this.transform.rotate(0, 90 * seconds, 0);
    }
}
