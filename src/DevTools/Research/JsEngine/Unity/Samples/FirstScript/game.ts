import { Turner } from "./turner.js";

// FirstScript.cs gives this function to the script.
declare function turn(degrees: number): void;

const turner = new Turner(90);
console.log("Hello from TypeScript");
setTimeout(() => console.log("One second"), 1000);

/** FirstScript.cs calls this in every frame. */
export function update(seconds: number): void {
    turn(turner.step(seconds));
}
