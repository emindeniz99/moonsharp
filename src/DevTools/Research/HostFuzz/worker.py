"""worker.py <moonsharp-host.dll>: sends the worker requests that no careful client sends, and scripts that no careful
author writes, and prints each answer. The worker must answer every line, in order, and stay alive."""
import json, os, subprocess, sys, threading, time


class Worker:
    def __init__(self, dll, env=None):
        self.process = subprocess.Popen(
            ["dotnet", dll, "worker"], stdin=subprocess.PIPE, stdout=subprocess.PIPE, stderr=subprocess.PIPE,
            env={**os.environ, "DOTNET_GCHeapHardLimit": "0x40000000", **(env or {})})

    def send(self, line, seconds=30):
        self.process.stdin.write((line + "\n").encode("utf-8"))
        self.process.stdin.flush()
        answer = [b""]
        reader = threading.Thread(target=lambda: answer.__setitem__(0, self.process.stdout.readline()), daemon=True)
        reader.start()
        reader.join(seconds)
        if reader.is_alive():
            return "NO ANSWER"
        return answer[0].decode("utf-8", "replace").rstrip("\n") or f"EXITED {self.process.wait(5)} {self.process.stderr.read()[:300]!r}"

    def call(self, seconds=30, **request):
        return self.send(json.dumps(request, ensure_ascii=False), seconds)

    def close(self):
        self.process.stdin.close()
        try:
            self.process.wait(5)
        except subprocess.TimeoutExpired:
            self.process.kill()


REQUESTS = ['null', '5', '[1]', '{}', '"x"', '{', '{"id":1,"id":2,"op":"version"}', '{"id":3,"op":"version","op":"x"}',
            '{"id":{"a":[1]},"op":"version"}', '{"id":4,"op":5}', '{"id":5,"op":"run","context":5,"source":"return 1"}',
            '{"id":6,"op":"run"}', '{"id":7,"op":"load","source":"return 1"}', '{"id":8,"op":"unload"}', '{"id":9,"op":"validate"}',
            '{"id":10,"op":"create","instructionLimit":"5"}', '{"id":11,"op":"create","instructionLimit":-5,"timeLimitMs":-1}',
            '{"id":12,"op":"create","timeLimitMs":1.5}', '{"id":13,"op":"create","timeLimitMs":99999999999}',
            '{"id":15,"op":"invoke","module":"m","function":"f","args":null}', '   {"id":16,"op":"version"}   ',
            '{"id":17,"op":"run","source":"return \'\\ud800\'"}', '\ufeff{"id":19,"op":"version"}', '\r{"id":20,"op":"version"}']

SPOIL = ["require = nil", "package = nil", "package.loaded = 5", "getmetatable('').__index = nil", "for k in pairs(_G) do _G[k] = nil end",
         "setmetatable(_G, {__index = function() error('x') end, __newindex = function() end})"]

SCRIPTS = ["local t = {} t.t = t return t", "local t = {} for i = 1, 1000 do t = {t} end return t",
           "local t = {} for i = 1, 60 do t = {t, t} end return t", "return 0/0", "return {f = print}", "return {[{}] = 1}",
           "return {[1] = 'a', ['1'] = 'b'}", "error({code = 5})", "error()", "error(('👋'):sub(1, 1))",
           "error(setmetatable({}, {__tostring = function() while true do end end}))",
           "return setmetatable({a = 1}, {__pairs = function() while true do end end})",
           "local k = ('k'):rep(1e6) local t = {} for i = 1, 3e4 do t[i] = i end return {[k] = t}",
           "print(('x'):rep(3e7)) return 1", "while true do print('xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx') end",
           "local t = {} while true do t[#t + 1] = ('x'):rep(1e6) .. #t end", "coroutine.wrap(function() while true do pcall(error) end end)()",
           "local function f() return pcall(f) end return f()", "os.exit(3)"]

if __name__ == "__main__":
    dll = sys.argv[1]
    show = lambda name, answer: print(f"{name[:70]:70} {answer[:230]}", flush=True)
    worker = Worker(dll)
    for line in REQUESTS:
        show(line, worker.send(line))
    show("still in step?", worker.call(id=99, op="version"))
    worker.call(id=1, op="load", module="m", source="return {echo = function(x) return x end}")
    for depth in (62, 63, 128, 1100, 100000):
        show(f"args {depth} deep", worker.send('{"id":%d,"op":"invoke","module":"m","function":"echo","args":[%s1%s]}' % (depth, "[" * depth, "]" * depth)))
    for i, source in enumerate(SPOIL):
        worker.call(id=1, op="run", context=str(i), source=source)
        worker.call(id=2, op="load", context=str(i), module="z", source="return {f = function() return 1 end}")
        show(source, worker.call(id=3, op="invoke", context=str(i), module="z", function="f"))
    for source in SCRIPTS:
        worker.call(id=1, op="create", context="L", timeLimitMs=1000)
        start = time.time()
        answer = worker.call(60, id=2, op="run", context="L", source=source)
        show(f"{time.time() - start:.1f} s {source}", answer)
        if answer.startswith(("NO ANSWER", "EXITED")):
            worker.process.kill()
            worker = Worker(dll)
    worker.close()
    for locale in ("C", "en_US.ISO-8859-1", "tr_TR.ISO-8859-9", "en_US.UTF-16"):
        worker = Worker(dll, {"LC_ALL": locale})
        show("LC_ALL=" + locale, worker.call(10, id=1, op="run", source="return {'şğü é 日本 👋', #'é'}"))
        worker.process.kill()
