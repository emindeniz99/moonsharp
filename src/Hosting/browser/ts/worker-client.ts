// Promise-based client for worker.ts. Same operations as ScriptContext, but asynchronous.
import type { Args, ContextOptions, HostResult } from "./moonsharp.js";

export class WorkerClient {
  private next = 1;
  private pending = new Map<number, { resolve: (v: any) => void; reject: (e: Error) => void }>();

  private failure: Error | null = null;

  constructor(private readonly worker: Worker) {
    // A worker script that cannot be loaded, or an error outside a request: no answer will come.
    worker.onerror = e => this.fail(new Error(`the MoonSharp worker failed: ${e.message || "its script did not load"}`));
    worker.onmessageerror = () => this.fail(new Error("the MoonSharp worker sent a message that cannot be read"));
    worker.onmessage = (e: MessageEvent) => {
      const { id, result, error } = e.data;
      const p = this.pending.get(id);
      if (!p) return;
      this.pending.delete(id);
      if (error !== undefined) p.reject(new Error(error));
      else p.resolve(result);
    };
  }

  static start(workerUrl = "./js/worker.js"): WorkerClient {
    return new WorkerClient(new Worker(workerUrl, { type: "module" }));
  }

  private call<T>(method: string, ...args: unknown[]): Promise<T> {
    if (this.failure) return Promise.reject(this.failure);
    const id = this.next++;
    return new Promise<T>((resolve, reject) => {
      this.worker.postMessage({ id, method, args }); // throws for a function, which has no copy
      this.pending.set(id, { resolve, reject });
    });
  }

  private fail(error: Error): void {
    this.failure = error;
    for (const p of this.pending.values()) p.reject(error);
    this.pending.clear();
  }

  version(): Promise<string> { return this.call("version"); }
  createContext(options: ContextOptions = {}): Promise<number> { return this.call("createContext", options); }
  dispose(context: number): Promise<boolean> { return this.call("dispose", context); }
  validate(context: number, chunk: string, source: string): Promise<HostResult<null>> { return this.call("validate", context, chunk, source); }
  load<T = unknown>(context: number, moduleId: string, source: string): Promise<HostResult<T>> { return this.call("load", context, moduleId, source); }
  invoke<T = unknown>(context: number, moduleId: string, fn: string, args: Args = []): Promise<HostResult<T>> { return this.call("invoke", context, moduleId, fn, args); }
  run<T = unknown>(context: number, chunk: string, source: string, input?: unknown): Promise<HostResult<T>> { return this.call("run", context, chunk, source, input); }
  runJson<T = unknown>(context: number, chunk: string, source: string, inputJson: string | null): Promise<HostResult<T>> { return this.call("runJson", context, chunk, source, inputJson); }
  /** Ends the worker, also in the middle of a call. Calls that wait for an answer are rejected, and so are later ones. */
  terminate(): void {
    this.worker.terminate();
    this.fail(new Error("the MoonSharp worker was terminated"));
  }
}
