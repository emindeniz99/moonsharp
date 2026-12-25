// Runs a script in Node under its own file name, without the lines of a stack that are Node's. A script can give its text later, as a function.
const path = require("path"), vm = require("vm"), file = process.argv[2];
const result = new vm.Script(require("fs").readFileSync(file, "utf8"), { filename: path.basename(file) }).runInThisContext();
function show(text) { process.stdout.write(String(text).split("\n").filter(l => !/^    at .*(node:|named\.cjs)/.test(l)).join("\n") + "\n"); }
if (typeof result === "function") setTimeout(() => show(result()), 50); else show(result);
