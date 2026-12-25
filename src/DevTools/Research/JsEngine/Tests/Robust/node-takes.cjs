// node node-takes.cjs FILE: texts and whether the engine took them, from `robust broken SEED COUNT FILE`: does Node say the same? What stays: `using`, which this Node does not know.
const vm = require('vm'), fs = require('fs'), { spawnSync } = require('child_process');
const lines = fs.readFileSync(process.argv[2], 'utf8').split('\n').filter(x => x), say = s => fs.writeSync(1, s + '\n');
if (process.argv[3] !== undefined) // the work, from a line on
  for (let k = +process.argv[3]; k < lines.length; k++) {
    const [took, text] = JSON.parse(lines[k]); let error = null; fs.writeSync(3, k + '\n');
    try { new vm.Script(text); } catch (e) { error = e; }
    if ((error === null) !== took) say((took ? 'we take, Node: ' + error.message : 'Node takes') + '\t' + JSON.stringify(text));
  }
else {
  let other = 0, crashed = 0;
  for (let from = 0; from < lines.length;) { // some texts end Node itself, by an assertion about where to draw the ^^^ under the error
    const p = spawnSync(process.execPath, ['--no-warnings', __filename, process.argv[2], String(from)], { stdio: ['ignore', 'pipe', 'ignore', 'pipe'], maxBuffer: 1 << 30, encoding: 'utf8' });
    const last = +p.output[3].trimEnd().split('\n').pop(); from = last + 1; if (p.status !== 0) crashed++;
    for (const line of p.stdout.split('\n')) if (line) { other++; console.log(line); }
  }
  console.log(`${lines.length - other - crashed} the same, ${other} not, ${crashed} that end Node`);
}
