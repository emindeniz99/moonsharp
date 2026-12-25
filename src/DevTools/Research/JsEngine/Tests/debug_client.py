"""A code editor as the debug server sees it: the Debug Adapter Protocol over a socket. For debugger.py and the tests of the modules."""
import json, queue, socket, threading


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

