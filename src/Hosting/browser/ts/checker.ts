// Looks for syntax errors while somebody types: validate in a Web Worker of its own, so neither the page nor a script that runs
// in the other worker has to wait.
import type { ContextOptions, HostError } from "./moonsharp.js";
import { WorkerClient } from "./worker-client.js";

const PAUSE_MS = 300; // after the last key

export class Checker {
  private worker: WorkerClient | null = null;
  private context: Promise<number> | null = null;
  private timer = 0;
  private asked = 0;

  /** found gets the error of the latest text, or null when it has none. */
  constructor(private readonly options: () => ContextOptions, private readonly found: (error: HostError | null) => void) {}

  /** The text has changed. Answers for older texts are dropped. */
  textChanged(chunk: string, source: string): void {
    const id = ++this.asked;
    clearTimeout(this.timer);
    this.timer = window.setTimeout(async () => {
      try {
        this.worker ??= WorkerClient.start();
        this.context ??= this.worker.createContext(this.options());
        const r = await this.worker.validate(await this.context, chunk, source);
        if (id === this.asked) this.found(r.ok ? null : r.error);
      } catch (e) {
        // reset ended the worker, or it could not start: the buttons still work.
        if (id === this.asked) console.warn("The script was not checked:", e);
      }
    }, PAUSE_MS);
  }

  /** Another answer for the latest text has come, of a run or a load. One of this class would take its place, so it is dropped. */
  answered(): void {
    this.asked++;
    clearTimeout(this.timer);
  }

  /** The options have changed: the next text gets a new context. */
  reset(): void {
    this.answered();
    const old = this.context;
    this.context = null;
    old?.then(id => this.worker?.dispose(id)).catch(() => {});
  }
}
