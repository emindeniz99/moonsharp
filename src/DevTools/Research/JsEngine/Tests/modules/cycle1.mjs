import { log } from "./log.mjs"; import { pong } from "./cycle2.mjs"; export const ping = n => n ? pong(n - 1) + "i" : "."; log("cycle1 runs");
