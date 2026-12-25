export class Turner {
    private turned = 0;

    constructor(readonly speed: number) { }

    /** How many degrees to turn in so many seconds. */
    step(seconds: number): number {
        const degrees = this.speed * seconds;
        this.turned += degrees;

        if (this.turned >= 360) {
            this.turned -= 360;
            console.log("Once around");
        }

        return degrees;
    }
}
