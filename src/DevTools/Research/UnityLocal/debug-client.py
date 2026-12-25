#!/usr/bin/env python3
"""Attaches to a program built from il2cpp/DebuggedGame.cs, as an editor does, and stops, steps and pauses in its script.

    debug-client.py PROGRAM [arguments...]     starts PROGRAM with a file for its port; exit code 1 when a check fails
    debug-client.py PROGRAM leave              the program ends without disposing its server, and the client stays connected
"""
import json, os, socket, subprocess, sys, tempfile, time

failed = 0


def check(name, seen, expected):
    global failed
    ok = seen == expected
    failed += not ok
    print('%s  %s%s' % ('ok  ' if ok else 'FAIL', name, '' if ok else ': expected %r, got %r' % (expected, seen)))


class Client:
    def __init__(self, port):
        self.socket = socket.create_connection(('127.0.0.1', port), timeout=60)
        self.stream, self.seq, self.events = self.socket.makefile('rb'), 0, []

    def read(self):
        length = 0
        while True:
            line = self.stream.readline()
            if not line:
                raise EOFError('the server closed the connection')
            if line == b'\r\n':
                return json.loads(self.stream.read(length))
            if line.startswith(b'Content-Length:'):
                length = int(line.split(b':')[1])

    def request(self, command, **arguments):
        self.seq += 1
        body = json.dumps({'seq': self.seq, 'type': 'request', 'command': command, 'arguments': arguments}).encode()
        self.socket.sendall(b'Content-Length: %d\r\n\r\n' % len(body) + body)
        while True:
            message = self.read()
            if message['type'] == 'event':
                self.events.append(message)
            elif message['request_seq'] == self.seq:
                if not message['success']:
                    raise RuntimeError('%s: %s' % (command, message.get('message')))
                return message.get('body') or {}

    def event(self, name):
        while True:
            for e in self.events:
                if e['event'] == name:
                    self.events.remove(e)
                    return e.get('body') or {}
            message = self.read()
            if message['type'] == 'event':
                self.events.append(message)

    def breakpoints(self, *lines):
        points = [l if isinstance(l, dict) else {'line': l} for l in lines]
        return self.request('setBreakpoints', source={'name': 'game.lua', 'path': '/work/game.lua'}, breakpoints=points)['breakpoints']

    def go(self, command):
        self.request(command, threadId=1)

    def stop(self):
        return self.event('stopped')['reason']

    def frames(self):
        return self.request('stackTrace', threadId=1)['stackFrames']

    def where(self):
        return ' '.join('%s:%d' % (f['name'], f['line']) for f in self.frames() if f.get('source'))

    def variables(self, scope):
        scopes = self.request('scopes', frameId=self.frames()[0]['id'])['scopes']
        ref = next(s['variablesReference'] for s in scopes if s['name'] == scope)
        return {v['name']: v for v in self.request('variables', variablesReference=ref)['variables']}

    def set(self, name, value):
        scopes = self.request('scopes', frameId=self.frames()[0]['id'])['scopes']
        ref = next(s['variablesReference'] for s in scopes if s['name'] == 'Global')
        self.request('setVariable', variablesReference=ref, name=name, value=value)

    def evaluate(self, text):
        return self.request('evaluate', expression=text, frameId=self.frames()[0]['id'], context='repl')['result']


def debug(c):
    c.request('initialize', adapterID='moonsharp-lua', linesStartAt1=True, columnsStartAt1=True, pathFormat='path')
    c.request('attach')
    c.event('initialized')
    check('a breakpoint has its line', [(b['verified'], b['line']) for b in c.breakpoints(4)], [(True, 4)])
    c.request('setExceptionBreakpoints', filters=['uncaught'])
    c.request('configurationDone')
    check('it stops there', (c.stop(), c.where()), ('breakpoint', 'add (local):4 frame:10'))
    local = c.variables('Local')
    check('locals', (local['b']['value'], int(local['a']['value']) >= 0), ('1', True))
    first = int(local['a']['value'])
    check('evaluate', c.evaluate('a + b'), str(first + 1))
    c.go('next')
    check('step over', (c.stop(), c.where()), ('step', 'add (local):5 frame:10'))
    c.go('stepOut')
    check('step out', (c.stop(), c.where()), ('step', 'frame:11'))
    table = c.variables('Local')['t']
    fields = c.request('variables', variablesReference=table['variablesReference'])['variables']
    check('the fields of a table', sorted(v['name'] for v in fields), ['deep', 'x'])
    c.go('continue')
    check('the next frame stops too', (c.stop(), c.where(), int(c.variables('Local')['a']['value'])), ('breakpoint', 'add (local):4 frame:10', first + 1))
    c.breakpoints(10)
    c.go('continue')
    check('a line with a call', (c.stop(), c.where()), ('breakpoint', 'frame:10'))
    c.go('stepIn')
    check('step in', (c.stop(), c.where()), ('step', 'add (local):4 frame:10'))
    c.breakpoints({'line': 11, 'condition': 'r >= %d' % (first + 20)})
    c.go('continue')
    check('a condition', (c.stop(), c.variables('Local')['r']['value']), ('breakpoint', str(first + 20)))
    c.set('wanted', '"busy"')
    c.breakpoints()
    c.go('continue')
    time.sleep(0.5)
    c.go('pause')
    check('pause in a loop without an end', (c.stop(), c.where().split(':')[0]), ('pause', 'busy'))
    check('in the loop', c.frames()[0]['line'] in (17, 18, 19), True)
    c.go('next')
    check('step in the loop', (c.stop(), c.where().split(':')[0]), ('step', 'busy'))
    c.set('free', 'true')
    c.set('wanted', '"allocate"')
    c.go('continue')
    # The collector of IL2CPP can keep a thread that needs memory waiting as long as a script allocates without a pause.
    time.sleep(0.5)
    slowest, end = 0, time.time() + 15
    while time.time() < end:
        start = time.time()
        c.breakpoints({'line': 27, 'condition': 'n < 0'})
        slowest = max(slowest, time.time() - start)
        time.sleep(0.01)
    check('an answer within a second while a script allocates', slowest < 1 or round(slowest, 1), True)
    c.breakpoints()
    c.go('pause')
    check('pause while it allocates', (c.stop(), c.where().split(':')[0]), ('pause', 'allocate'))
    c.set('enough', 'true')
    c.set('wanted', '"fail"')
    c.go('continue')
    check('an error stops where it happens', (c.stop(), c.where()), ('exception', 'error:33 fail:33'))
    c.set('over', 'true')
    if 'leave' not in sys.argv:
        c.request('disconnect')
    else:
        c.go('continue')  # and the client stays


def main():
    if len(sys.argv) < 2:
        sys.exit(__doc__)
    with tempfile.TemporaryDirectory() as folder:
        port = os.path.join(folder, 'port')
        program = subprocess.Popen(sys.argv[1:] + [port], stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True)
        try:
            for _ in range(200):
                if program.poll() is not None or os.path.exists(port) and open(port).read():
                    break
                time.sleep(0.05)
            debug(Client(int(open(port).read())))
            check('the program ends by itself', program.wait(timeout=20), 0)
        except Exception as e:
            check('no problem on the way', '%s: %s' % (type(e).__name__, e), '')
            program.kill()
        print(program.stdout.read().rstrip())
    print('DEBUG %s' % ('FAIL: %d' % failed if failed else 'PASS'))
    return 1 if failed else 0


if __name__ == '__main__':
    sys.exit(main())
