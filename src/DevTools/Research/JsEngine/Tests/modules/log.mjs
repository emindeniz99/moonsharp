export const log = (...a) => (globalThis.print ?? console.log)(a.map(String).join(" ")); log("log runs");
