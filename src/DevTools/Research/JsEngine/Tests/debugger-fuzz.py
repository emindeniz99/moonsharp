#!/usr/bin/env python3
"""debugger-fuzz.py SECONDS SEED PROGRAM...: random requests, in any order and with odd arguments, from clients that come and go, while a script runs whose result is known. The script
must print what it prints without a debugger, and every request must have an answer."""
import json, os, random, subprocess, sys, tempfile, time

SECONDS, SEED, APP = float(sys.argv[1]), int(sys.argv[2]), sys.argv[3:]
sys.argv[1:] = APP
R = random.Random(SEED)
source = open(os.path.join(os.path.dirname(os.path.abspath(__file__)), "debugger.py")).read()
exec(source[:source.index("class Script:")])  # its Client

TEXT = """function fib(n) {
  if (n < 2) { return n; }
  const a = fib(n - 1), b = fib(n - 2);
  return a + b;
}
function* count(n) { for (let i = 0; i < n; i++) yield i; }
async function add(list) {
  let sum = 0;
  for (const x of list) {
    sum += await x;
  }
  return sum;
}
class Thing { #n = 0; get n() { return this.#n; } hit(by) { try { if (by > 3) throw new Error('hard'); this.#n += by; } catch (e) { this.#n--; } finally { this.last = by; } } }
const thing = new Thing(), out = [];
// What has instructions of its own, on lines of its own.
function forms(k) {
  const list = [], text = 'abc';
  let x;
  x = Math.max(k, 3);
  list.push(x);
  list.push(Math.floor(k / 2), k & 255);
  x = text.charCodeAt(k % 3);
  const [a, b] = list;
  [x, list[0]] = [list[0], x];
  let sum = a - x + b;
  for (const [key, value] of new Map([['a', 1], ['b', k]])) {
    sum += value;
    if (key === 'b') break;
  }
  for (const [i, v] of list.entries()) sum += i;
  sum = Math.min(sum, 1e9) | 0;
  return sum - list.length + list[0] - text.charCodeAt(k % 3);
}
async function round(k) {
  thing.hit(k % 5);
  out.push(fib(k % 7) + [...count(3)].map(x => x * k).reduce((a, b) => a + b, 0));
  out.push(await add([1, Promise.resolve(2), k]));
  out.push(forms(k));
}
(async () => {
  let done = 0;
  for (let k = 0; !stopped(); k++) {
    out.length = 0;
    await round(k);
    const right = [0, 1, 1, 2, 3, 5, 8][k % 7] + 3 * k + ',' + (k + 3) + ',' + (Math.floor(k / 2) + k + 1);
    if (out.join() !== right) print('WRONG ' + k + ' ' + out + ' ' + right);
    done++;
  }
  print(done > 0 ? 'fine' : 'nothing done');
})();
0;
"""
folder = tempfile.mkdtemp()
path, end = os.path.join(folder, "main.js"), os.path.join(folder, "end")
open(path, "w").write(TEXT)
process = subprocess.Popen(APP + ["run", path], stdout=subprocess.PIPE, stderr=subprocess.PIPE, text=True, env={**os.environ, "JS_DEBUG_PORT": "0", "JS_END": end})
port = int(process.stderr.readline().split()[1])
EXPRESSIONS = ["1", "k", "this", "out", "fib(5)", "thing", "nothing", "}{", "(() => { throw 1; })()", "n > 3", "[...count(3)]", "add([1])", "null.x", "", "'\\ud800'", "Array(1e6)", "new Proxy({}, {})", "i = i", "import('x')", "forms(4)", "Math.max(k, 1) > 2", "(([a, b]) => a)([1, 2])"]
requests = clients = stops = 0


def number():
    return R.choice([0, 1, 2, -1, 1e300, 2147483647, R.randrange(200), "x", None])


def one(c, known):
    name = R.choice(["setBreakpoints"] * 2 + ["stackTrace", "scopes", "variables", "setVariable", "evaluate", "exceptionInfo", "source", "threads", "pause", "setExceptionBreakpoints", "attach", "configurationDone", "initialize", "x"]
                    + ["continue", "next", "stepIn", "stepOut"] * 3 + ["variables", "evaluate"] * 3)
    a = {"threadId": 1}
    if name == "setBreakpoints":
        a = {"source": {"path": path}, "breakpoints": [{"line": R.randrange(1, 56), **({"condition": R.choice(EXPRESSIONS)} if R.random() < .4 else {}), **({"column": number()} if R.random() < .2 else {})} for _ in range(R.randrange(4))]}
    elif name in ("variables", "setVariable"):
        a = {"variablesReference": R.choice(known) if known and R.random() < .9 else number(), "name": R.choice(["#n", "last", "x", "length"]), "value": R.choice(["1x", "}", "nothing"])}
    elif name == "scopes":
        a = {"frameId": R.choice(known) if known else number()}
    elif name == "evaluate":
        a = {"expression": R.choice(EXPRESSIONS), **({"frameId": R.choice(known) if known else number()} if R.random() < .7 else {})}
    elif name == "stackTrace":
        a = {"startFrame": number(), "levels": number()}
    elif name == "setExceptionBreakpoints":
        a = {"filters": R.sample(["all", "uncaught", "y"], R.randrange(3))}
    m = c.ask(name, **a)

    def collect(v):
        if isinstance(v, dict):
            for k, x in v.items():
                if k in ("variablesReference", "id") and x:
                    known.append(x)
                collect(x)
        elif isinstance(v, list):
            for x in v:
                collect(x)

    if name in ("continue", "next", "stepIn", "stepOut") and m["success"]:
        known.clear()
    collect(m.get("body"))


until = time.time() + SECONDS
while time.time() < until:
    c = Client(port)
    clients += 1
    known = []
    try:
        for command in ("initialize", "attach", "configurationDone"):
            c.ask(command)
        for _ in range(R.choice([3, 30, 300, 1500])):
            if time.time() > until:
                break
            one(c, known)
            requests += 1
            if process.poll() is not None:
                break
        stops += sum(1 for e in list(c.events.queue) if e["event"] == "stopped")
        if R.random() < .5:
            c.ask("disconnect")
    except TimeoutError as e:
        if not c.closed:
            process.kill() if "KEEP" not in os.environ else None
            sys.exit(f"no answer to {e}, seed {SEED}, process {process.pid}")
    try:
        c.socket.shutdown(2)
    except OSError:
        pass
    time.sleep(0.05)
    if process.poll() is not None:
        sys.exit("the host has ended: " + str(process.communicate())[-1500:])
open(end, "w").close()
try:
    printed = process.communicate(timeout=60)[0].strip()
except subprocess.TimeoutExpired:
    process.kill()
    printed = "no end"
# An import('x') in the console of the editor is a promise of the script.
printed = "\n".join(line for line in printed.split("\n") if not line.startswith("unhandled: "))
print(f"seed {SEED}: {clients} clients, {requests} requests, {stops} stops, the script says: {printed[:300]}")
sys.exit(printed != "fine\n0")
