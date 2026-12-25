// Runs a script in Node under its own file name, without the lines of a stack that are Node's.
const path = require("path"), vm = require("vm"), file = process.argv[2];
const text = String(new vm.Script(require("fs").readFileSync(file, "utf8"), { filename: path.basename(file) }).runInThisContext());
process.stdout.write(text.split("\n").filter(l => !/^    at .*(node:|named\.cjs)/.test(l)).join("\n") + "\n");
