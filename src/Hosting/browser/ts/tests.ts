// The tab "Tests": a suite of src/Hosting/fixtures' format on the scripts of the page, each run in a new Web Worker that a script
// without an end cannot hold: Stop ends it.
import { runCases, Suite, SuiteReport } from "./fixtures.js";
import { WorkerClient } from "./worker-client.js";

/** Reads a suite, or throws an error that says what is wrong with the text. */
export function readSuite(text: string): Suite {
  const suite = JSON.parse(text);
  if (typeof suite !== "object" || suite === null || Array.isArray(suite)) throw new Error("a suite is a JSON object");
  if (typeof suite.suite !== "string") throw new Error('"suite", the name, is missing');
  if (!Array.isArray(suite.cases)) throw new Error('"cases", a list, is missing');
  suite.cases.forEach((c: any, i: number) => { if (typeof c?.name !== "string") throw new Error(`case ${i + 1} has no "name"`); });
  return suite;
}

export class TestRun {
  private readonly worker = WorkerClient.start();

  stop(): void { this.worker.terminate(); }

  /** read gives a script by its path in the suite. A list of versions in "lua" gives a report for each. */
  async run(suite: Suite, read: (path: string) => string | undefined): Promise<SuiteReport[]> {
    const worker = this.worker, reports: SuiteReport[] = [];
    try {
      for (const version of Array.isArray(suite.context?.lua) ? suite.context!.lua as string[] : [undefined])
        reports.push(await runCases(suite, async path => {
          const text = read(path);
          if (text === undefined) throw new Error(`the page has no file ${path}`);
          return text;
        }, async options => {
          const id = await worker.createContext(options);
          return {
            load: (module, source) => worker.load(id, module, source),
            validate: (chunk, source) => worker.validate(id, chunk, source),
            invoke: (module, fn, args) => worker.invoke(id, module, fn, args),
            runJson: (chunk, source, input) => worker.runJson(id, chunk, source, input),
            dispose: () => {},   // the worker ends with the run
          };
        }, version));
      return reports;
    } finally {
      worker.terminate();
    }
  }
}
