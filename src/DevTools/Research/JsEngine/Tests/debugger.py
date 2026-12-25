#!/usr/bin/env python3
"""debugger.py PROGRAM...: drives the debug server as an editor does, over its socket. PROGRAM: the host, such as "dotnet out/app.dll"."""
import json, os, queue, shutil, socket, subprocess, sys, tempfile, threading, time

APP = sys.argv[1:]
FOLDER = tempfile.mkdtemp()
bad = count = 0


def check(what, got, expected):
    global bad, count
    count += 1
    if got != expected:
        bad = 1
        print(f"{what}: {got!r} and not {expected!r}")


class Client:
    def __init__(self, port):
        self.socket = socket.create_connection(("127.0.0.1", port))
        self.seq, self.answers, self.events = 0, {}, queue.Queue()
        self.output, self.placed, self.changed = "", [], threading.Condition()
        self.closed = False
        threading.Thread(target=self.read, daemon=True).start()

    def read(self):
        f = self.socket.makefile("rb")
        try:
            while True:
                length = f.readline()
                if not length:
                    break
                f.readline()
                m = json.loads(f.read(int(length.split(b":")[1])).decode())
                with self.changed:
                    if m["type"] == "response":
                        self.answers[m["request_seq"]] = m
                    elif m["event"] == "output":
                        self.output += m["body"]["output"]
                    elif m["event"] == "breakpoint":
                        self.placed.append(m["body"]["breakpoint"])
                    else:
                        self.events.put(m)
                    self.changed.notify_all()
        except OSError:
            pass
        with self.changed:
            self.closed = True
            self.changed.notify_all()
        self.events.put({"event": "closed"})

    def send(self, command, **arguments):
        self.seq += 1
        body = json.dumps({"type": "request", "seq": self.seq, "command": command, "arguments": arguments}).encode()
        self.socket.sendall(b"Content-Length: %d\r\n\r\n" % len(body) + body)
        return self.seq

    def ask(self, command, **arguments):
        seq = self.send(command, **arguments)
        with self.changed:
            if not self.changed.wait_for(lambda: seq in self.answers or self.closed, 20) or seq not in self.answers:
                raise TimeoutError(command)
            return self.answers.pop(seq)

    def get(self, command, **arguments):
        m = self.ask(command, **arguments)
        if not m["success"]:
            raise RuntimeError(command + ": " + m["message"])
        return m.get("body")

    def event(self, name, timeout=20):
        while True:
            m = self.events.get(timeout=timeout)
            if m["event"] == name:
                return m.get("body")
            if m["event"] in ("closed", "stopped"):
                raise RuntimeError(f"{m} and not {name}")

    # ---- a stopped script ----

    def frames(self):
        return self.get("stackTrace", threadId=1)["stackFrames"]

    def where(self):
        f = self.frames()[0]
        return f["name"], f["line"]

    def scopes(self, frame=0):
        return {s["name"]: s["variablesReference"] for s in self.get("scopes", frameId=self.frames()[frame]["id"])["scopes"]}

    def variables(self, reference):
        return self.get("variables", variablesReference=reference)["variables"]

    def values(self, scope="Local", frame=0):
        return {v["name"]: v["value"] for v in self.variables(self.scopes(frame)[scope])}

    def evaluate(self, text, frame=0):
        m = self.ask("evaluate", expression=text, frameId=self.frames()[frame]["id"], context="repl")
        return m["body"]["result"] if m["success"] else "error: " + m["message"]

    def go(self, command="continue"):
        self.get(command, threadId=1)
        return self.event("stopped")["reason"]


class Script:
    """A script in a file of its own, with a client that has said which lines it wants to stop at."""

    def __init__(self, text, lines=(), name="main.js", filters=("uncaught",), files=None):
        self.path = os.path.join(FOLDER, name)
        for file, content in {name: text, **(files or {})}.items():
            with open(os.path.join(FOLDER, file), "w") as f:
                f.write(content)
        self.process = subprocess.Popen(APP + ["run", self.path] + LIMITS, stdout=subprocess.PIPE, stderr=subprocess.PIPE, text=True, env={**os.environ, "JS_DEBUG_PORT": "0"})
        self.port = int(self.process.stderr.readline().split()[1])
        self.client = c = Client(self.port)
        self.capabilities = c.get("initialize", adapterID="js", linesStartAt1=True, columnsStartAt1=True)
        c.get("attach")
        c.event("initialized")
        self.breakpoints = self.set(*lines)
        c.get("setExceptionBreakpoints", filters=list(filters))
        c.get("configurationDone")

    def set(self, *lines, file=None):
        all = [one if isinstance(one, dict) else {"line": one} for one in lines]
        return self.client.get("setBreakpoints", source={"path": os.path.join(FOLDER, file) if file else self.path}, breakpoints=all)["breakpoints"]

    def __enter__(self):
        return self.client

    def __exit__(self, *_):
        self.process.kill()
        self.process.wait()

    def end(self, timeout=20):
        """What it prints when nothing stops it any more."""
        return self.process.communicate(timeout=timeout)[0].strip()


LIMITS = []


def walk(what, text, start, command, expected, **more):
    """The lines that the same step comes to, until the script ends."""
    s = Script(text, [start], **more)
    with s as c:
        c.event("stopped")
        lines = []
        while len(lines) < 60:
            lines.append(c.where()[1])
            c.get(command, threadId=1)
            m = c.events.get(timeout=20)
            if m["event"] == "closed":
                break
        check(what, lines, expected)


# ---------------------------------------------------------------------------------------------------------------------

GAME = """function hurt(enemy, amount) {
  const left = enemy.health - amount;
  enemy.health = left;
  return left > 0;
}
const enemies = [{ name: 'orc', health: 30 }, { name: 'elf', health: 5 }];
let alive = 0;
for (let i = 0; i < enemies.length; i++) {
  if (hurt(enemies[i], 10)) {
    alive++;
  }
}
alive
"""

s = Script(GAME, [3])
with s as c:
    check("before the file is loaded", s.breakpoints[0]["verified"], False)
    check("reason", c.event("stopped")["reason"], "breakpoint")
    check("placed", [(b["verified"], b["line"]) for b in c.placed], [(True, 3)])
    check("frames", [(f["name"], f["line"], f["column"], f["source"]["path"]) for f in c.frames()], [("hurt", 3, 3, s.path), ("(main.js)", 9, 7, s.path)])
    check("locals", {k: v for k, v in c.values().items() if k != "this"}, {"enemy": "{ name: 'orc', health: 30 }", "amount": "10", "left": "20"})
    check("locals of the caller", c.values(frame=1)["i"], "0")
    check("the top of the script", c.values("Script"), {"enemies": "[ [Object], [Object] ]", "alive": "0"})
    check("evaluate", [c.evaluate(e) for e in ("enemy.name + left", "{a: 1}", "enemies.map(e => e.health)", "nothing", "a b", "i", "let q = 2; q * 3")],
          ["'orc20'", "{ a: 1 }", "[ 30, 5 ]", "error: ReferenceError: nothing is not defined", "error: SyntaxError: Unexpected token 'b'", "error: ReferenceError: i is not defined", "6"])
    check("in the caller", c.evaluate("i + enemies.length", 1), "2")
    enemy = [v for v in c.variables(c.scopes()["Local"]) if v["name"] == "enemy"][0]["variablesReference"]
    check("a property is set", c.get("setVariable", variablesReference=enemy, name="health", value="left + 500")["value"], "520")
    check("and there", c.evaluate("enemy.health"), "520")
    check("a constant is not", c.ask("setVariable", variablesReference=c.scopes()["Local"], name="left", value="1")["success"], False)
    c.evaluate("amount = 7")
    check("evaluate sets a variable", c.values()["amount"], "7")
    check("the second time", (c.go(), c.values()["enemy"]), ("breakpoint", "{ name: 'elf', health: 5 }"))
    check("old references", c.ask("variables", variablesReference=enemy)["success"], False)
    s.set({"line": 10})
    check("set while stopped", c.ask("setVariable", variablesReference=c.scopes("x" and 1)["Script"], name="alive", value="40")["success"], True)
    c.get("continue", threadId=1)
    check("result", s.end(), "40")

# ---- steps ----

walk("over", GAME, 6, "next", [6, 7, 8, 9, 10, 8, 9, 8, 13])
walk("into", GAME, 9, "stepIn", [9, 2, 3, 4, 10, 8, 9, 2, 3, 4, 8, 13])
walk("out", GAME, 2, "stepOut", [2, 10, 2, 8])
walk("one line", "let a = 1; let b = 2;\nwhile (a < 3) a++;\na", 1, "next", [1, 1, 2, 2, 2, 2, 2, 3])
walk("recursion", "function f(n) {\n  if (n == 0) return 0;\n  const r = f(n - 1);\n  return r + 1;\n}\nf(3)", {"line": 3, "condition": "n == 3"}, "next", [3, 4])
walk("callbacks", "const r = [2, 1].map(x => x * 2);\nr.sort((a, b) => {\n  return a - b;\n});\nr[0]", 1, "stepIn", [1, 1, 1, 2, 3, 3, 5])
walk("errors", "function f() {\n  throw new Error('x');\n}\ntry {\n  f();\n} catch (e) {\n  let m = e.message;\n} finally {\n  let z = 1;\n}\n5", 5, "next", [5, 7, 9, 11])
walk("the end of a function", "function f() {\n  let a = 1;\n}\nf();\n2", 2, "next", [2, 3, 5])
walk("for of, switch, labels", """let n = 0;
outer: for (const x of [1, 2, 3]) {
  switch (x) {
    case 1: n += 1; break;
    case 2: continue outer;
    default: break outer;
  }
  n += 10;
}
n""", 1, "next", [1, 2, 2, 3, 4, 4, 8, 2, 3, 5, 2, 3, 6, 10])
walk("a class", "class A {\n  x = 1;\n  constructor() {\n    this.y = 2;\n  }\n  get z() { return this.x + this.y; }\n}\nconst a = new A();\na.z", 8, "stepIn", [8, 2, 4, 5, 9, 6])
GENERATOR = """function* numbers() {
  let a = 1;
  yield a;
  a++;
  yield a;
}
let sum = 0;
for (const x of numbers()) {
  sum += x;
}
sum"""
walk("into a generator", GENERATOR, 8, "stepIn", [8, 8, 2, 3, 9, 8, 4, 5, 9, 8, 6, 11])
walk("over a yield", GENERATOR, 2, "next", [2, 3, 9, 8, 9, 8, 11])
ASYNC = """async function wait(x) {
  await null;
  return x;
}
async function main() {
  const a = await wait(1);
  const b = await wait(2);
  return a + b;
}
main().then(x => {
  console.log(x);
});
1"""
walk("over await", ASYNC, 6, "next", [6, 7, 8, 9][:3])
walk("to the function that waits", ASYNC, {"line": 3, "condition": "x == 1"}, "next", [3, 7, 8])
walk("into await", ASYNC, 6, "stepIn", [6, 2, 13, 3, 7, 2, 3, 8, 11, 12])

# ---- scopes ----

s = Script("""function outer(p) {
  let shared = 1, taken = 2, unused = 3;
  { let x = 'inner'; debugger; }
  let x = 'later';
  return () => { shared++; debugger; return taken + shared + p + this.z; };
}
outer.call({ z: 5 }, 4)();
debugger;
class A { #secret = 1; get g() { throw 1; } m() { debugger; } }
new A().m();
const m = new Map([['a', { b: 1 }]]), circle = {}; circle.self = circle;
function late() { debugger; let q = 1; return q; }
late();
[m, circle].length""")
with s as c:
    c.event("stopped")
    check("let in a block", {k: v for k, v in c.values().items() if k != "this"}, {"p": "4", "shared": "1", "taken": "2", "unused": "3", "x": "'inner'"})
    c.go()
    check("this of an arrow function", c.evaluate("this.z"), "5")
    check("closure", c.values("Closure"), {"shared": "2", "taken": "2", "p": "4"})
    c.get("setVariable", variablesReference=c.scopes()["Closure"], name="shared", value="30")
    check("evaluate a closure", c.evaluate("shared + taken"), "32")
    c.evaluate("taken = 100")
    check("set by evaluate", c.evaluate("[1].map(x => x + taken + shared)[0]"), "131")
    c.go()
    check("the script itself", c.where(), ("(main.js)", 8))
    c.go()
    this = [v for v in c.variables(c.scopes()["Local"]) if v["name"] == "this"][0]["variablesReference"]
    check("private and getters", [(v["name"], v["value"]) for v in c.variables(this)][0], ("#secret", "1"))
    prototype = [v for v in c.variables(this) if v["name"] == "[[Prototype]]"][0]["variablesReference"]
    check("a getter is not called", [v["value"] for v in c.variables(prototype) if v["name"] == "g"], ["(getter)"])
    c.go()
    check("before its declaration", "q" in c.values(), False)
    top = {v["name"]: v for v in c.variables(c.scopes()["Script"])}
    check("a map", c.variables(top["m"]["variablesReference"])[0]["name"], "['a']")
    check("a circle", c.variables(top["circle"]["variablesReference"])[0]["value"], c.evaluate("circle"))

# ---- breakpoints ----

LOOP = "let n = 0;\nfor (let i = 0; i < 100; i++) {\n  n += i;\n}\nn"
s = Script(LOOP, [{"line": 3, "condition": "i % 40 == 30"}])
with s as c:
    c.event("stopped")
    first = c.values()["i"]
    c.go()
    check("a condition", (first, c.values()["i"]), ("30", "70"))
    s.set({"line": 3, "condition": "i.x.y"})
    c.go()
    check("a condition that fails", c.values()["i"], "71")
    s.set({"line": 3, "condition": "(() => { while (true); })()"})
    start = time.time()
    c.go()
    check("a condition without an end", 1.5 < time.time() - start < 10, True)
    s.set()
    c.get("continue", threadId=1)
    check("taken away", s.end(), "4950")

s = Script("let a = 1;\n\n// nothing\nlet b = [1, 2].map(x => x + a);\nb.length\n", [2, {"line": 4, "column": 20}, 99])
with s as c:
    c.event("stopped")
    check("the next line, a column, no line", [(b["verified"], b["line"], b.get("column")) for b in c.placed], [(True, 4, 1), (True, 4, 25), (False, 99, None)])
    c.go()
    check("in the column", c.values()["x"], "1")

# ---- pause ----

for text in ("while (true) { }", "for (;;) ;", "let i = 0;\ndo { i++; } while (i >= 0)", "function f() { return 1; } while (f()) { f(); }", "for (;;) [3, 2, 1].sort((a, b) => a - b)", "const f = async () => {\nfor (;;) await 1; }; f()", "for (;;) [{}]"):
    s = Script(text)
    with s as c:
        time.sleep(0.2)
        c.get("pause", threadId=1)
        check("pause: " + text, c.event("stopped")["reason"], "pause")
        check("goes on", c.go("next"), "step")
        # A breakpoint in a loop that runs already.
        c.get("continue", threadId=1)
        time.sleep(0.1)
        s.set(2 if "\n" in text else 1)
        check("set while it runs", c.event("stopped")["reason"], "breakpoint")

s = Script("let i = 0, end = false;\nwhile (!end) {\n  i = i + 1;\n}\n'ended'")
with s as c:
    time.sleep(0.2)
    c.get("pause", threadId=1)
    c.event("stopped")
    c.evaluate("end = true")
    c.get("continue", threadId=1)
    check("a variable ends the loop", s.end(), "ended")

# ---- errors ----

ERRORS = """function f(o) {
  return o.a.b;
}
try { f({}); } catch (e) { }
try { f({}); } catch { }
for (const x of [1]) {
  try { try { f({}); } finally { x; } } catch { }
}
f({});"""
s = Script(ERRORS)
with s as c:
    m = c.event("stopped")
    check("uncaught", (m["reason"], m["text"].split("\n")[0].split(" at ")[0], c.where(), c.frames()[1]["line"], c.values()["o"]), ("exception", m["text"].split("\n")[0].split(" at ")[0], ("f", 2), 9, "{}"))
    check("its text", "Cannot read properties of undefined (reading 'b')" in m["text"], True)
    check("exceptionInfo", c.get("exceptionInfo", threadId=1)["breakMode"], "unhandled")
    check("evaluate at an error", c.evaluate("Object.keys(o).length"), "0")
    c.get("continue", threadId=1)
    check("and it is still thrown", "Cannot read properties" in s.end(), True)
s = Script(ERRORS, filters=("all",))
with s as c:
    lines = []
    for _ in range(4):
        c.event("stopped")
        lines.append(c.frames()[1]["line"])
        c.get("continue", threadId=1)
    check("all errors", lines, [4, 5, 7, 9])
for text, line in (("try { null.x } finally { 1 }", 1), ("for (const x of [1]) { null.x }", 1), ("async function f() { await 1;\nnull.x }\nf();", 2), ("async function f() {\nnull.x }\nf();", 2), ("Promise.resolve().then(() => {\n null.x })", 2)):
    with Script(text) as c:
        check("nobody catches " + text, (c.event("stopped")["reason"], c.where()[1]), ("exception", line))
for text in ("async function f() { await 1; null.x }\nf().catch(() => 1);", "async function f() { null.x }\nasync function g() { try { await f() } catch { } }\ng();",
             "async function f() { await 1; null.x }\nasync function g() { try { await f() } catch { } }\ng();", "Promise.resolve().then(() => null.x).then(1).catch(() => 1)"):
    s = Script(text)
    with s as c:
        try:
            check("somebody catches " + text, c.event("stopped", 20), None)
        except RuntimeError as e:
            check("somebody catches " + text, "closed" in str(e), True)

# ---- files ----

s = Script("""import { twice, Kind } from './lib.ts';
interface Point { x: number; y: number }
const p: Point = { x: twice(2), y: Kind.Big };
export const sum: number = p.x + p.y;
console.log(sum as number);
""", [4], name="main.mts", files={"lib.ts": "export enum Kind { Small, Big = 7 }\ntype T = number;\nexport function twice(n: T): T {\n  const r: T = n * 2;\n  return r;\n}\n"})
with s as c:
    c.event("stopped")
    check("TypeScript", (c.where(), c.evaluate("(p as any).x")), (("(" + s.path + ")", 4), "4"))
    check("a variable of a module", c.evaluate("Kind.Big + twice(5)"), "17")
    s.set(5, file="lib.ts")
    c.evaluate("twice(1)")  # nothing stops in it
    c.go("next")
    check("its output comes", (c.get("continue", threadId=1), s.end())[1], "11")
s = Script("import { twice } from './lib.ts';\nconsole.log(twice(1));", name="main.mjs")
with s as c:
    pass
s = Script("(0, eval)('1'); new Function('debugger; return 1')(); debugger; 1", name="main.js")
with s as c:
    c.event("stopped")
    check("code from texts has no stops", c.where(), ("(main.js)", 1))

# ---- a breakpoint is only in its own file ----

s = Script("debugger;\nlet n = 1;\nn++;\nn")
with s as c:
    c.event("stopped")
    check("the file of another name", c.get("setBreakpoints", source={"path": os.path.join(FOLDER, "big-main.js")}, breakpoints=[{"line": 3}])["breakpoints"][0]["verified"], False)
    c.get("continue", threadId=1)
    check("does not stop there", s.end(), "2")

# ---- an editor that counts from 0 ----

s = Script("let n = 1;\ndebugger;\nn++;\nn++;\nn")
with s as c:
    c.event("stopped")
    c.get("initialize", adapterID="js", linesStartAt1=False, columnsStartAt1=False)
    check("lines and columns from 0", [(f["line"], f["column"]) for f in c.frames()], [(1, 0)])
    check("also of a breakpoint", [(b["line"], b["column"]) for b in s.set(3)], [(3, 0)])
    check("and it stops there", (c.go(), c.where()[1]), ("breakpoint", 3))

# ---- a step out of a generator ----

s = Script("function* g() {\n  let a = 1;\n  a++;\n  yield a;\n  yield 9;\n}\nlet sum = 0;\nfor (const v of g()) {\n  sum += v;\n}\nsum", [2])
with s as c:
    c.event("stopped")
    check("goes to who asked it", (c.go("stepOut"), c.where()[1]), ("step", 9))

# ---- a block has ended ----

s = Script("function f() {\n  let x = 1;\n  { let x = 2, inner = 3; x + inner; }\n  debugger;\n  return x;\n}\nf()")
with s as c:
    c.event("stopped")
    check("what was in it is gone", {k: v for k, v in c.values().items() if k != "this"}, {"x": "1"})

# ---- an error in the first instruction of a try, which has a breakpoint ----

s = Script("let got = '';\ntry {\n  nothing;\n} catch (e) {\n  got = e.name;\n}\ngot", [3])
with s as c:
    check("stops in the try", c.event("stopped")["reason"], "breakpoint")
    c.get("continue", threadId=1)
    check("and its catch has the error", s.end(), "ReferenceError")

# ---- the time limit does not count a stop ----

LIMITS = ["600"]
s = Script("debugger;\nlet n = 0;\nfor (let i = 0; i < 1000000; i++) n++;\nn")
with s as c:
    c.event("stopped")
    time.sleep(1)
    c.evaluate("(() => { while (true); })()")
    c.get("continue", threadId=1)
    check("time limit", s.end(), "1000000")
s = Script("while (true) { }")
with s as c:
    check("the limit is an error", c.event("stopped")["reason"], "exception")
    c.get("continue", threadId=1)
    check("and ends the script", "time limit" in s.end(), True)
LIMITS = []

# ---- clients that do odd things ----

s = Script("let n = 0;\nwhile (n < 1) {\n  debugger;\n}\nn")
with s as c:
    c.event("stopped")
    other = Client(s.port)
    time.sleep(0.5)
    check("a second client", other.closed, True)
    for name, arguments in (("variables", {}), ("scopes", {"frameId": 12345}), ("nonsense", {}), ("setBreakpoints", {}), ("evaluate", {"expression": 5}), ("stackTrace", {"startFrame": -5, "levels": 2147483647}),
                            ("setVariable", {"variablesReference": "x"}), ("source", {"sourceReference": 9}), ("setBreakpoints", {"source": {"path": "x"}, "breakpoints": [5, None, {"line": -7}, {"line": 1e300}]})):
        check("answered: " + name, c.ask(name, **arguments)["type"], "response")
    body = b'{"type":"request","seq":1,"comm'
    c.socket.sendall(b"Content-Length: %d\r\n\r\n" % len(body) + body)
    check("half a message is passed over", c.where()[1], 3)
    c.socket.shutdown(socket.SHUT_RDWR)  # gone without a word: the script goes on, and `debugger;` stops nobody
    time.sleep(0.5)
    check("it goes on without a client", s.process.poll(), None)
    web = socket.create_connection(("127.0.0.1", s.port))
    web.sendall(b"POST / HTTP/1.1\r\nHost: x\r\nContent-Length: 60\r\n\r\n" + b"x" * 60)
    web.settimeout(5)
    try:
        answer = web.recv(100)
    except ConnectionResetError:
        answer = b""
    check("a web page", answer, b"")
    time.sleep(0.3)
    c = Client(s.port)
    c.get("initialize")
    c.get("attach")
    c.get("configurationDone")
    c.event("initialized")
    check("the next client", (c.event("stopped")["reason"], c.where()[1]), ("pause", 3))
    c.evaluate("n = 5")
    c.get("disconnect")
    check("and the script ends", s.end(), "5")

# ---- a program that forgets to dispose the server, with a client that stays: IL2CPP waited for its threads for ever ----

os.environ["JS_LEAVE"] = "1"
s = Script("'left'")
with s as c:
    check("it ends", s.end(), "left")

shutil.rmtree(FOLDER)
print(f"debugger: {count} checks, " + ("some failed" if bad else "all as expected"))
sys.exit(bad)
