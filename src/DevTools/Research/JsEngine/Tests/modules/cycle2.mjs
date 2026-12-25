import { log } from "./log.mjs"; import { ping } from "./cycle1.mjs"; try { ping; } catch (e) { log(e.name, e.message); } export const pong = n => n ? ping(n - 1) + "o" : "!"; log("cycle2 runs");
