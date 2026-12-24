"""Random use of the io library and of os.rename and os.remove, for a comparison with Lua 5.2.4.

  files.py run LUA MSRUN SEED COUNT [kind,...]   generate, run on both interpreters, show what differs

Every case has a file of its own. What the calls return, the error messages and the bytes that the files hold in the
end are compared. MSRUN is msrun.dll (run with dotnet) or msrun.exe (run with mono). Environment: OUT is the folder
for the files (default: the current one), SHOW the number of differences to print of each kind (default 5).

Contents with "\\r", a byte order mark or a byte above 127 are read and written in binary mode only: in text mode
MoonSharp reads UTF-8 and "\\r\\n" as one line end.
"""
import collections, os, random, re, shutil, subprocess, sys

PREAMBLE = r'''
local type, pcall, byte, concat, select, next = type, pcall, string.byte, table.concat, select, next
local format, sort, rawget, load = string.format, table.sort, rawget, load
local stdout, stdin = io.stdout, io.stdin
local function quote(s)
  if #s > 200 then
    local h = 0
    for i = 1, #s do h = (h * 31 + byte(s, i)) % 4294967296 end
    return "string of " .. #s .. " " .. h
  end
  return '"' .. s:gsub("[%z\1-\31\92\127-\255]", function(c) return "\\" .. byte(c) .. ";" end) .. '"'
end
local function show(v)
  local t = type(v)
  if t == "number" then return v ~= v and "nan" or format("%.17g", v) end
  if t == "string" then return quote(v) end
  if t == "userdata" then return io.type(v) or "userdata" end
  if t == "nil" or t == "boolean" then return v == nil and "nil" or v and "true" or "false" end
  return "<" .. t .. ">"
end
local id, out, handles = 0
local open, tmpfile = io.open, io.tmpfile
function P(...)
  local o = {}
  for i = 1, select("#", ...) do o[i] = show((select(i, ...))) end
  out[#out + 1] = concat(o, " ")
end
function Q(f) P(pcall(f)) end
function H(h, ...) -- keeps a file to close it at the end
  P(h, ...)
  handles[#handles + 1] = h
  return h
end
function PUT(s)
  local f = open(F, "wb") f:write(s) f:close()
end
function GET(name)
  local f = open(name or F, "rb")
  if not f then return nil end
  local s = f:read("*a") f:close()
  return s
end
function T(kind, src)
  id = id + 1
  F = "f" .. id
  out, handles = {}, {}
  local f, e = load(src, "=c")
  if not f then out[1] = "SYNTAX " .. e else P(pcall(f)) end
  io.output(stdout) io.input(stdin)
  for i = 1, #handles do pcall(handles[i].close, handles[i]) end
  stdout:write("#", id, " ", kind, " ", concat(out, " | "), "\n")
end
'''

R = random.Random()
pick = R.choice


NULS = False  # Lua 5.2 cuts a line at a NUL, so a case has NULs or reads lines


def chance(p): return R.random() < p


def lua_str(s): return '"' + ''.join(c if 32 <= ord(c) < 127 and c not in '"\\' else '\\%03d' % ord(c) for c in s) + '"'


NUMBERS = ['1', '-2', '+3', '0', '007', '1.5', '.5', '5.', '.', '-', '+', '- 1', '1e5', '1e', '1e+', '1E-2', '1e2.5', '0x10', '0X1F', '0x', '0xg', '0x.8', '0x1p4', '0x1p', '0x1p+', '0x1.8p-1', '1x', '12abc',
           '1..2', '1.2.3', '--1', '+-1', '1e999', '-1e999', '1e-999', '123456789012345678901234567890', '0.1', '1,2', '1_0', 'e5', 'x', '0e', '00x1', '-0', '-.5', '-0x1', '0x-1', '9007199254740993', '1' * 60]
LONG = [1023, 1024, 1025, 2047, 2048, 4094, 4095, 4096, 4097, 8191, 8192, 8193]


def line(binary):
    r = R.random()
    if r < 0.45: return pick(['', 'a', 'ab', 'abc def', ' ', '\t x ', 'word', '-', '*l'] + ['\0', 'a\0b', '\0\0'] * (3 * NULS))
    if r < 0.8: return pick(['', ' ', '  \t', '\v']) + pick(NUMBERS) + pick(['', '', ' ', ' ' + pick(NUMBERS), ';'])
    if r < 0.88: return pick('xyz') * (pick(LONG if chance(0.9) else [65535, 65536, 65537]) - pick([0, 0, 1, 2]))
    if binary: return pick(['é', '\xff\xfe', '\xc3\xa9', '\xc3', '\xe2\x82', '\xe2\x82\xac', '\xf0\x9f\x98\x80', '\x80', '\xa0', '\x85', 'a\rb', '\r', '\r\r', '\x1a', '\xef\xbb\xbf'])
    return pick(['fed', '\x1a', '\f', '~'])  # no 'i' or 'n', of which C's scanf makes inf and nan


def content(binary):
    if chance(0.08): return ''
    s = pick(['\xef\xbb\xbf', '\xff\xfe', '\xfe\xff']) if binary and chance(0.1) else ''
    for _ in range(R.randint(1, 5)): s += line(binary) + (pick(['\n', '\n', '\r\n', '\r', '\n\r']) if binary else '\n')
    return s.rstrip('\r\n') if chance(0.4) else s


def fmt():
    r = R.uniform(0.32, 0.95) if NULS else R.random()
    if r < 0.2: return '"*l"'
    if r < 0.32: return '"*L"'
    if r < 0.57: return '"*n"'
    if r < 0.67: return '"*a"'
    if r < 0.95: return pick(['0', '0', '1', '2', '3', '5', '10', '100', str(pick(LONG)), '1.9', '0.5', '1e6', '-0'])
    return pick(['"*x"', '"l"', '""', '"*"', '"*line"', '"*number"', '"*all"', '"n"', '"5"', '{}', 'true', 'nil', 'print'])


def fmts(): return ', '.join(fmt() for _ in range(pick([NULS + 0, 1, 1, 1, 1, 2, 2, 3])))


def data(binary):
    r = R.random()
    if r < 0.12: return pick(['1', '-2', '1.5', '0', '100', '1e3'])
    if r < 0.17: return pick(['nil', 'true', '{}', 'print'])
    if r < 0.27: return '("%s"):rep(%d)' % (pick(['x', 'ab', 'q\\n']), pick(LONG))
    return lua_str(line(binary) + pick(['', '', '\n']))


def offset():
    r = R.random()
    if r < 0.55: return str(R.randint(-6, 12))
    if r < 0.8: return pick(['0', '-1', '100', '4096', '5000', '-4096', '65536'])
    return pick(['1.5', '-0.5', '"2"', '" 1 "', '"0x1"', '"x"', '""', '{}', 'nil', 'true', '1e10', '-1e10', '2^31', '-2^31', '1e100', '2^63', '-2^63', '1/0', '0/0', '-0'])


def seek():
    r = R.random()
    if r < 0.1: return ''
    if r < 0.2: return pick(['"cur"', '"set"', '"end"'])
    if r < 0.92: return '%s, %s' % (pick(['"set"', '"set"', '"cur"', '"end"']), offset())
    return pick(['"x"', '""', 'nil', 'nil, 2', '3', '{}', '"SET", 1', '"set", nil', 'true'])


def vbuf(): return pick(['"no"', '"full"', '"line"', '"full", 10', '"full", 1024', '"line", 100', '"full", 0', '"no", 5', '"x"', '', 'nil', '{}', '"full", "x"', '"full", "16"', '"full", {}', '1'])


def call(h, name, a): return 'Q(function() return %s:%s(%s) end)' % (h, name, a)


MODES = ['r', 'r', 'r+', 'r+', 'r+', 'w', 'w+', 'w+', 'a', 'a+', 'a+']


def operations(h, mode, binary, n):
    """Calls on an open file. C wants a seek between a read and a write of one file, so there is always one."""
    s, last = [], None
    for _ in range(n):
        r = R.random()
        can_read, can_write = mode[0] == 'r' or '+' in mode, mode != 'r'
        wrong = chance(0.04)
        if r < 0.33 and (can_read or wrong):
            if last == 'w': s.append('%s:seek("cur")' % h)
            s.append(call(h, 'read', fmts() if can_read else '"*l"'))
            last = 'r'
        elif r < 0.6 and (can_write or wrong):
            if last == 'r': s.append('%s:seek("cur")' % h)
            s.append(call(h, 'write', '"x"' if not can_write else ', '.join(data(binary) for _ in range(pick([0, 1, 1, 1, 2, 3])))))
            last = 'w'
        elif r < 0.8:
            a = seek()
            s.append(call(h, 'seek', a) + (' %s:seek("set", 3)' % h if re.search(r'1e10|2\^', a) else ''))  # a write there would make a file of gigabytes
        elif r < 0.85 and can_read and not NULS:
            if last == 'w': s.append('%s:seek("cur")' % h)
            v = pick(['l', 'a, b'])
            s.append('Q(function() local n = 0 for %s in %s:lines(%s) do P(%s) n = n + 1 if n > %d then break end%s end end)' % (
                v, h, fmts(), v, R.randint(0, 5), pick(['', '', '', ' P(%s:read(%s))' % (h, fmts()), ' for m in %s:lines() do P(m) break end' % h, ' P(%s:seek())' % h])))
            last = 'r'
        elif r < 0.9: s.append(call(h, 'flush', ''))
        elif r < 0.94 and last is None: s.append(call(h, 'setvbuf', vbuf()))
        elif r < 0.96: s.append('P(io.type(%s), tostring(%s):sub(1, 6))' % (h, h))
        elif r < 0.965: s.append(call(h, 'close', ''))
        elif r < 0.99 and can_write: s.append('%s:flush() P(GET())' % h)
    return s


def with_mode():
    binary = chance(0.6)
    mode = pick(MODES)
    text = mode + 'b' if binary else mode
    s = ['PUT(%s)' % lua_str(content(binary))] if mode[0] == 'r' or chance(0.7) else []
    s.append('local h = H(io.open(F, "%s"))' % text)
    if mode[0] == 'a': s.append('h:seek("set")')  # where an append file starts to read is left open by C
    return binary, mode, s


def k_file():
    binary, mode, s = with_mode()
    s += operations('h', mode, binary, R.randint(1, 12))
    s.append(pick(['P(h:close())', 'P(io.close(h))', 'h:close()']))
    if chance(0.15): s.append(pick(['Q(function() return h:read() end)', 'Q(function() return h:write("x") end)', 'Q(function() return h:close() end)', 'Q(function() return h:seek() end)', 'Q(function() return h:lines() end)',
                                    'Q(function() return h:flush() end)', 'Q(function() return h:setvbuf("no") end)', 'P(io.type(h), tostring(h))', 'Q(function() return io.close(h) end)', 'Q(function() return io.output(h) end)']))
    return s


def k_two():
    """Two files at once on one name. What one writes is flushed, and the other reads what it has not read before."""
    s = ['PUT(%s)' % lua_str(content(True))]
    modes = [pick(['r+b', 'ab', 'a+b']), pick(['r+b', 'ab', 'a+b'])]
    s += ['local a, b = H(io.open(F, "%s")), H(io.open(F, "%s"))' % tuple(modes)]
    for _ in range(R.randint(2, 8)):
        h = pick('ab')
        if chance(0.4): s.append(call(h, 'seek', '"%s", %d' % (pick(['set', 'end']), R.randint(0, 9))))
        s.append(call(h, 'write', data(True)))
        s.append('%s:flush() P(GET())' % h)
    return s + ['P(a:close(), b:close())']


def k_default():
    s = ['PUT(%s)' % lua_str(content(False)), pick(['P(io.input(F))', 'P(io.input(F))', 'P(io.input(H(io.open(F))))', 'P(io.type(io.input()))'])]
    if 'io.type' in s[1]: s[1] = 'P(io.input(F))'
    s.append(pick(['P(io.output(F .. "b"))', 'P(io.output(H(io.open(F .. "b", "w"))))']))
    for _ in range(R.randint(1, 9)):
        s.append(pick([lambda: 'Q(function() return io.read(%s) end)' % fmts(), lambda: 'Q(function() return io.read(%s) end)' % fmts(), lambda: 'Q(function() return io.write(%s) end)' % ', '.join(data(False) for _ in range(R.randint(0, 3))),
                       lambda: 'Q(function() local n = 0 for l, m in io.lines(%s) do P(l, m) n = n + 1 if n > %d then break end end end)' % (
                           ', '.join([pick(['F', 'F', 'nil', 'F .. "x"', '{}', '""'])] + ([fmts() or 'nil'] if chance(0.4) else [])) if chance(0.8) else '', R.randint(0, 5)),
                       lambda: 'Q(function() local it = io.lines(F%s) local n = 0 while it() and n < 60 do n = n + 1 end P(n) return it() end)' % pick(['', '', ', "*n"', ', 4096', ', "*L"', ', 1']),
                       lambda: 'P(io.type(io.input()), io.type(io.output()))', lambda: 'Q(function() return io.flush() end)', lambda: 'Q(function() return io.output():seek("cur") end)',
                       lambda: 'Q(function() return io.input():seek("set", %d) end)' % R.randint(0, 9), lambda: 'Q(io.close)' if chance(0.4) else 'Q(function() return io.input():close() end)',
                       lambda: 'Q(function() return io.%s(%s) end)' % (pick(['input', 'output', 'close', 'type', 'lines']), pick(['nil', '{}', 'true', '"no/such"', '""', '12e0 .. "/x"', 'F .. "zz/a"']))])())
    return s + ['Q(function() io.flush() end)', 'P(pcall(io.close))', 'P(GET(F .. "b"))']


def k_open():
    m = pick(['r', 'w', 'a', 'r+', 'w+', 'a+', 'rb', 'wb', 'ab', 'r+b', 'w+b', 'a+b', 'rb+', 'wb+', 'ab+', '', 'x', 'rw', '+', 'b', 'br', 'r++', 'rbb', 'r+bb', 'R', 'r ', ' r', 'rt', 'w+x', 'wx', 'e', 're'])
    a = [pick(['F', 'F', 'F', 'F .. "/x"', '"no/such"', '""', 'nil', '{}', '5e0 .. "/a"'])] + ([lua_str(m) if chance(0.95) else pick(['nil', '{}', '5'])] if chance(0.95) else [])
    s = ['PUT(%s)' % lua_str(content(False))] if chance(0.7) else []
    return s + ['Q(function() local h = H(io.open(%s)) if h then P(io.type(h)) h:seek("set") P(h:read(0)) P(h:write("x")) P(h:close()) end end)' % ', '.join(a), 'P(GET())']


def k_tmpfile():
    s = ['local h = H(io.tmpfile())'] + operations('h', 'w+', False, R.randint(2, 10))
    return s + ['Q(function() h:seek("set") return h:read("*a") end)', 'Q(function() return h:close() end)']


def k_os():
    name = lambda: pick(['F', 'F', 'F .. "b"', 'F .. "b"', 'F .. "c"', 'F .. "/x"', 'F .. "zz/x"', '""', '"no"', '"./" .. F'] + (['nil', '{}', 'true', '5'] if chance(0.2) else []))
    s = ['PUT(%s)' % lua_str(content(True))]
    for _ in range(R.randint(1, 7)):
        s.append(pick([lambda: 'Q(function() return os.rename(%s, %s) end)' % (name(), name()), lambda: 'Q(function() return os.rename(%s, %s) end)' % (name(), name()), lambda: 'Q(function() return os.remove(%s) end)' % name(),
                       lambda: 'do local h = H(io.open(%s, "%s")) if h then h:write(%s) %send end' % (pick(['F', 'F .. "b"', 'F .. "c"']), pick(['wb', 'ab', 'r+b']), lua_str(line(True)), pick(['h:close() ', 'h:close() ', 'h:flush() '])),
                       lambda: 'P(GET(), GET(F .. "b"), GET(F .. "c"))', lambda: 'Q(function() return os.%s(%s) end)' % (pick(['getenv', 'remove', 'rename']), pick(['', 'nil', '{}', '"NO_SUCH"', '"TZ"', '""', '1'])),
                       lambda: 'do local n = os.tmpname() P(type(n), GET(n), os.remove(n)) P(GET(n)) end'])())
    return s + ['P(GET(), GET(F .. "b"), GET(F .. "c"))']


KINDS = {'file': (k_file, 8), 'two': (k_two, 1), 'default': (k_default, 3), 'open': (k_open, 2), 'tmpfile': (k_tmpfile, 1), 'os': (k_os, 2)}


def one(kind):
    global NULS
    NULS = kind == 'tmpfile' or kind in ('file', 'two') and chance(0.15)
    return '\n'.join(KINDS[kind][0]())


def generate(seed, count, kinds):
    R.seed(seed)
    names = kinds or list(KINDS)
    return PREAMBLE + ''.join('T("%s", %s)\n' % (k, lua_str(one(k))) for k in R.choices(names, [KINDS[n][1] for n in names], k=count))


# Comparison ---------------------------------------------------------------------------------------------------------

def read(path):
    d = {}
    for l in open(path, encoding='latin1', newline='\n'):
        m = re.match(r'#(\d+) (\w+) (.*)', l)
        if m: d[int(m[1])] = m[3]
    return d


def norm(s):
    # .NET does not tell a missing folder from a file in the place of one.
    s = re.sub(r"#\d to '(for iterator|it|read)'", "to 'read'", s).replace('Not a directory)', 'No such file or directory)').replace('FILE* expected', 'userdata expected')
    return re.sub(r'Not a directory" \d+', 'No such file or directory" 2', s)


def files(folder):
    d = collections.defaultdict(list)
    for name in sorted(os.listdir(folder)):
        with open(os.path.join(folder, name), 'rb') as f: d[int(re.match(r'f(\d+)', name)[1]) if name[0] == 'f' else 0].append((name, f.read()))
    return d


def run(lua, msrun, seed, count, kinds):
    base = os.path.abspath(os.path.join(os.environ.get('OUT', '.'), 'files-%d' % seed))
    with open(base + '.lua', 'w', encoding='utf-8') as f: f.write(generate(seed, count, kinds))
    env = dict(os.environ, LUA_LOCATIONS='1', DOTNET_GCHeapHardLimit='0x80000000', TZ='UTC', LC_ALL='C.UTF-8')
    host = ['mono' if msrun.endswith('.exe') else 'dotnet', os.path.abspath(msrun)]
    for name, command in (('lua', ['bash', '-c', 'ulimit -v 2000000; exec "$0" "$1"', os.path.abspath(lua)]), ('ms', host)):
        shutil.rmtree(base + '-' + name, ignore_errors=True)
        os.mkdir(base + '-' + name)
        with open('%s.%s.out' % (base, name), 'wb') as f:
            try: code = subprocess.run(command + [base + '.lua'], stdout=f, stdin=subprocess.DEVNULL, env=env, cwd=base + '-' + name, timeout=600).returncode
            except subprocess.TimeoutExpired: code = 'timeout'
        if code: print('%s: exit %s' % (name, code))
    a, b, fa, fb = read(base + '.lua.out'), read(base + '.ms.out'), files(base + '-lua'), files(base + '-ms')
    src = [(k, re.sub(r'\\(\d{3})', lambda m: chr(int(m[1])), t)) for k, t in re.findall(r'^T\("(\w+)", "(.*)"\)$', open(base + '.lua').read(), re.M)]
    bad = collections.defaultdict(list)
    for i, (kind, text) in enumerate(src, 1):
        x, y = norm(a.get(i, 'MISSING')), norm(b.get(i, 'MISSING'))
        if any(b'\0' in c for _, c in fa[i] + fb[i]) and re.search(r'"\*[lL]|lines|read\(\)', text): continue  # a seek past the end made NULs, where Lua 5.2 cuts a line
        if x != y or fa[i] != fb[i]: bad[kind].append((len(text), i, text, x, y))
    print('%d cases, %d calls: %d differ' % (len(src), sum(v.count(' | ') + 1 for v in a.values()), sum(map(len, bad.values()))))
    for kind, cases in sorted(bad.items()):
        print('== %s: %d' % (kind, len(cases)))
        for _, i, text, x, y in sorted(cases)[:int(os.environ.get('SHOW', 5))]:
            print('#%d %s' % (i, text[:1500]))
            p, q = x.split(' | '), y.split(' | ')
            k = next((k for k in range(max(len(p), len(q))) if p[k:k + 1] != q[k:k + 1]), None)
            if k is None: print('  files: %r\n         %r' % ([(n, c[:200]) for n, c in fa[i]], [(n, c[:200]) for n, c in fb[i]]))
            else: print('  result %d\n  lua: %s\n  ms:  %s' % (k + 1, ' '.join(p[k:k + 1])[:300], ' '.join(q[k:k + 1])[:300]))
    if not os.environ.get('KEEP'):
        for name in ('lua', 'ms'): shutil.rmtree(base + '-' + name)
    return bool(bad)


def main(a):
    if len(a) < 5 or a[0] != 'run': sys.exit(__doc__)
    return run(a[1], a[2], int(a[3]), int(a[4]), a[5].split(',') if len(a) > 5 else None)


if __name__ == '__main__': sys.exit(main(sys.argv[1:]))
