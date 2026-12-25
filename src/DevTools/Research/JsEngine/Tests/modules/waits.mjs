import { log } from "./log.mjs"; log("waits starts"); export const waited = await Promise.resolve("waited"); log("waits goes on");
