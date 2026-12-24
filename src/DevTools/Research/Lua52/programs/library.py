"""Random calls of the standard library, for a comparison with Lua 5.2.4.

  library.py gen SEED COUNT [kind,...]            print a Lua file with COUNT cases
  library.py run LUA MSRUN SEED COUNT [kind,...]  generate, run on both interpreters, show what differs
  library.py diff LUA.out OTHER.out FILE.lua      compare two outputs of one generated file

MSRUN is msrun.dll (run with dotnet) or msrun.exe (run with mono). Environment: OUT is the folder for the files
of `run` (default: the current one), SHOW the number of differences to print of each kind (default 5), ALL=1
turns off the filters for the differences that the documentation lists.
"""
import collections, os, random, re, subprocess, sys

PREAMBLE = r'''
os.setlocale("C")
local fmt, floor, next, type, rawget, pcall, load, select = string.format, math.floor, next, type, rawget, pcall, load, select
local concat, sort, byte, write, gsub = table.concat, table.sort, string.byte, io.write, string.gsub
local getmt, digits = debug.getmetatable, "%.17g"
local function quote(s)
  if #s > 300 then
    local h = 0
    for i = 1, #s do h = (h * 31 + byte(s, i)) % 4294967296 end
    return "string of " .. #s .. " " .. h
  end
  local o = {}
  for i = 1, #s do
    local b = byte(s, i)
    o[i] = (b < 32 or b > 126 or b == 92) and "\\" .. b .. ";" or s:sub(i, i)
  end
  return '"' .. concat(o) .. '"'
end
local function show(v, d)
  local t = type(v)
  if t == "number" then return v ~= v and "nan" or (fmt(digits, v)) end
  if t == "string" then return quote(v) end
  if t == "table" then
    if d > 3 then return "{..}" end
    local ks, n = {}, 0
    for k in next, v do n = n + 1; ks[n] = { type(k) == "number" and fmt("%40.10f", k) or type(k) .. (type(k) == "string" and k or ""), k } end
    sort(ks, function(a, b) return a[1] < b[1] end)
    local o = {}
    for i = 1, n do o[i] = (type(ks[i][2]) == "table" and "T" or show(ks[i][2], d + 1)) .. "=" .. show(rawget(v, ks[i][2]), d + 1) end
    return "{" .. concat(o, ",") .. "}"
  end
  if v == nil or t == "boolean" then return v == nil and "nil" or v and "true" or "false" end
  return "<" .. t .. ">"
end
NAN, INF = 0/0, 1/0
function ERR() error("E", 0) end
function L(n) return setmetatable({ 1, 2, 3 }, { __len = function() return n end }) end
function TS(v) return setmetatable({}, { __tostring = function() return v end }) end
function ALL(s, p) -- the results of gmatch
  local r, n = {}, 0
  for a, b, c in string.gmatch(s, p) do n = n + 1; r[n] = { a, b, c }; if n > 40 then break end end
  return r
end
local function finish(...)
  local o = {}
  for i = 1, select("#", ...) do o[i] = show((select(i, ...)), 0) end
  write(concat(o, " "), "\n")
end
local id = 0
function T(kind, src)
  id = id + 1
  digits = kind == "math" and "%.14g" or "%.17g"
  write("#", id, " ", kind, " ")
  local f, e = load(src, "=c")
  if f then finish(pcall(f)) else write("SYNTAX ", quote(e), "\n") end
end
'''

R = random.Random()
pick = R.choice


def chance(p): return R.random() < p


HIGH = True  # characters above 127 in text()


def lua_str(s):
    """A Lua literal for a string of characters 0 to 255."""
    return '"' + ''.join(c if 32 <= ord(c) < 127 and c not in '"\\' else '\\%03d' % ord(c) for c in s) + '"'


SMALL = [str(i) for i in range(-6, 13)]
EDGE = ['0', '-0', '-1', '31', '32', '33', '255', '256', '1e9', '2^31-1', '2^31', '-2^31', '-2^31+1', '2^32-1', '2^32', '2^32+1',
        '-2^32', '2^52+0.5', '2^53', '2^53+2', '-2^53', '2^62', '2^63', '-2^63', '2^63-1024', '2^64', '-2^64', '1e15', '1e16', '1e100',
        '-1e100', '1e308', '1.7976931348623157e308', '5e-324', '2.2250738585072014e-308', '1e-310', 'INF', '-INF', 'NAN',
        '0.1', '1/3', '-1e-5']
HALF = ['0.5', '-0.5', '1.5', '-1.5', '2.5', '-2.5', '3.5', '0.999999', '1.0000001', '2.9', '-2.9']
NUMSTR = ['"1"', '"2"', '"-1"', '" 3 "', '"0x2"', '"1e0"', '"2.5"', '"0"', '"1\\0"', '""', '"x"', '"1 2"', '"nan"', '"inf"', '"0x"', '"-0x3"']
OTHER = ['nil', 'true', 'false', '{}', 'print', '"abc"']


def num(small=0.6):
    r = R.random()
    if r < small: return pick(SMALL)
    if r < small + 0.12: return pick(HALF)
    if r < 0.93: return pick(EDGE)
    return repr(R.uniform(-1, 1) * 10.0 ** R.randint(-20, 25))


def fits(x):
    """No number that this interpreter reads in another way on purpose (docs/research has the list)."""
    return not re.match(r'-?2\^(3[2-9]|[4-9]\d)|-?1e1\d|-?1\.79|-?1e100|-?1e308|-?INF|NAN|-?\d.*e\+\d\d|-?\d{9}', x)


def small():
    """A number within 32 bits."""
    while True:
        x = num()
        if fits(x) and x[:4] not in ('2^31', '2^32'): return x


def count():
    """Not negative: gsub replaces everything for a negative count in Lua 5.2 and nothing in 5.1 and 5.3."""
    while True:
        x = num(0.8)
        if x[0] != '-' and x != 'NAN': return x


def odd(good, p=0.1):
    """The given argument, or with probability p one of another type."""
    r = R.random()
    if r < p / 2: return pick(NUMSTR)
    if r < p: return pick(OTHER)
    return good


def text(alphabet='aab1 .-', n=12):
    """Also a character above 127, which belongs to no class in the C locale: patterns and upper do without it."""
    s = ''.join(pick(alphabet) for _ in range(R.randint(0, n)))
    if chance(0.1): s += pick(['\0', '\n', '\t', '%', '[', ']', '^', '$', '"', '\\', '\r', 'Z', '_', '\x7f', '\x0b'] + ['é', '\xff', '\x80', '\xa0'] * HIGH) + s[:3]
    return s


def string():
    """An expression for a string argument: also numbers that both interpreters write the same."""
    r = R.random()
    if r < 0.05: return pick(['0', '12', '-7', '1.5', '0.25', '1e3'])
    if r < 0.08: return 'string.rep(%s, %d)' % (lua_str(text(n=5)), R.randint(0, 80))
    return lua_str(text())


def args(*a):
    a = list(a)
    if chance(0.04) and a: a.pop()
    if chance(0.02): a.append(pick(['nil', '1', 'true']))
    return a


def call(lib, name, a):
    """The same call as a script writes it, as a method of a string and from pcall, which takes another path."""
    r = R.random()
    full = lib + '.' + name if lib else name
    if lib == 'string' and a and r < 0.3 and a[0][0] in '"s': return 'return (%s):%s(%s)' % (a[0], name, ', '.join(a[1:]))
    if r < 0.4: return 'return pcall(%s)' % ', '.join([full] + a)
    if r < 0.5: return 'local r = {%s(%s)} return r' % (full, ', '.join(a))
    return 'return %s(%s)' % (full, ', '.join(a))


# string.format ------------------------------------------------------------------------------------------------------

def spec():
    if chance(0.03): return pick(['%', '%y', '%l', '%5', '%.', '%-', '%n', '%0', '%hd', '%p', '%D', '%123d', '%.123f', '%-------d', '%\0', '%*d', '%.-1d'])
    s = '%' + ''.join(R.sample('-+ #0', pick([0, 0, 0, 1, 1, 2, 3])))
    if chance(0.4): s += str(pick([1, 3, 5, 8, 12, 20, 25, 99]))
    if chance(0.4): s += '.' + pick(['', '0', '1', '2', '3', '5', '10', '14', '17', '20', '30', '99'])
    return s + pick('ddiuxXocsssqeEfgGgfaA')


def k_format():
    f, a = '', []
    for _ in range(pick([1, 1, 1, 2, 3])):
        s = spec()
        f += pick(['', '', 'x', '%%', '|']) + s
        c = s[-1]
        if c in 'diuxXoc': a.append(odd(pick(SMALL + ['65', '255', '4095'] * (c != 'c') + ['1e9', '-1e9'] * (c != 'c') + ['7']) if chance(0.6) else num(0) if c != 'c' else str(R.randint(0, 255))))
        elif c in 'sq': a.append(pick([string(), string(), string(), 'nil', 'true', 'TS("t")', 'TS(1)', '"a\\0b"', '"a\\n\\r\\t\\0001"']) if c == 's' else odd(string(), 0.05))
        elif s != '%%': a.append(odd(num(0.2)))
    return call('string', 'format', args(lua_str(f), *a))


# Patterns -----------------------------------------------------------------------------------------------------------

def single():
    r = R.random()
    if r < 0.4: return pick('aab1 ')
    if r < 0.5: return '.'
    if r < 0.7: return '%' + pick('adlswuxpcgADLSWUXPCG')
    if r < 0.75: return '%' + pick('.%-[]()^$*+?aZz_"')
    if r < 0.8: return pick('-.*+?^$]')
    if chance(0.06): return pick(['[', '[a', '[^', '[]', '[^]', '[a-', '[%', '[%]', '[a-]', '[]-a]', '[%a-z]', '[a-%%]', '[^^]', '[z-a]', '[--a]', '[]]', '[^]a]'])
    items = [pick(['a', 'b', '1', 'a-b', '0-9', '%a', '%d', '%s', '%W', '.', '%-', '-', ' ', '^', '%]', '\\0', 'a-', 'b-1', '%z']) for _ in range(R.randint(1, 3))]
    return '[' + pick(['', '', '^']) + ''.join(items) + ']'


def pattern(depth=0):
    p = ''
    for _ in range(R.randint(1, 4)):
        r = R.random()
        if r < 0.7: p += single() + pick(['', '', '', '*', '+', '-', '?'])
        elif r < 0.85 and depth < 3: p += '(' + (pattern(depth + 1) if chance(0.8) else '') + ')'
        elif r < 0.89: p += '%b' + pick(['ab', '()', 'aa', '1 ', 'a', '', '%a'])
        elif r < 0.94: p += '%f' + pick(['[%a]', '[%w]', '[^a]', '[%z]', '[%s1]', 'a', '', '['])
        elif r < 0.96: p += '%' + pick('0123')
        elif r < 0.965: p += '%'
    if depth: return p
    if chance(0.15): p = '^' + p
    if chance(0.12): p += '$'
    if chance(0.05) and p:  # one character less, more or doubled
        i = R.randrange(len(p))
        p = pick([p[:i] + p[i + 1:], p[:i] + p[i] + p[i:], p[:i] + pick('%()[]^$*-') + p[i:]])
    return p


def pat_expr():
    if chance(0.01): return 'string.rep(%s, %d)' % (lua_str(pick(['a?', 'a', '(a)', 'a-', '()', '(', 'a*'])), pick([10, 31, 32, 33, 150, 210, 300]))
    return lua_str(pattern().replace('\\0', '\0'))


def subject():
    if chance(0.03): return 'string.rep(%s, %d)' % (lua_str(pick(['a', 'ab', 'a ', 'a1b '])), pick([20, 100, 250]))
    return string()


def value():
    return pick(['"x"', '"%1"', '""', '7', '1.5', 'nil', 'false', 'true', '{}', 'print'])


def k_pattern():
    s, p = odd(subject(), 0.02), odd(pat_expr(), 0.02)
    f = pick(['find', 'find', 'match', 'match', 'gmatch', 'gsub', 'gsub', 'gsub'])
    if f == 'gmatch': return 'return ALL(%s, %s)' % (s, p)
    if f == 'find': return call('string', f, args(*[s, p] + ([odd(num(0.85))] if chance(0.4) else []) + ([pick(['true', 'nil', 'false', '1'])] if chance(0.2) else [])))
    if f == 'match': return call('string', f, args(*[s, p] + ([odd(num(0.85))] if chance(0.4) else [])))
    r = R.random()
    if r < 0.5: repl = lua_str(''.join(pick(['x', '%0', '%1', '%2', '%%', '-', '', '%3' if chance(0.2) else 'y', pick(['%', '%x', '%9', '%-']) if chance(0.15) else '<']) for _ in range(R.randint(0, 4))))
    elif r < 0.7: repl = '{a = %s, b = %s, ab = %s, ["1"] = %s, [1] = %s, [" "] = %s}' % tuple(value() for _ in range(6))
    elif r < 0.75: repl = 'setmetatable({}, {__index = function(t, k) return %s end})' % pick(['"<" .. k .. ">"', 'type(k)', 'nil', 'k'])
    elif r < 0.95: repl = pick(['string.upper', 'function(...) return ... end', 'function(a, b) return b end', 'function(...) return "[" .. select("#", ...) .. "]" end', 'function() end',
                                'function() return %s end' % value(), 'type', 'function() return true end', 'ERR', 'function(a) if a == "a" then return "%1" end end'])
    else: repl = pick(OTHER + ['5'])
    return call('string', f, args(*[s, p, repl] + ([count() if chance(0.95) else pick(OTHER)] if chance(0.3) else [])))


# Other string functions ---------------------------------------------------------------------------------------------

def k_string():
    f = pick(['rep', 'sub', 'sub', 'sub', 'byte', 'byte', 'char', 'reverse', 'len', 'upper', 'lower', 'op'])
    s = odd(string(), 0.06)
    if f == 'op':
        a, b = lua_str(text()), lua_str(text())
        return 'return %s < %s, %s <= %s, %s == %s, #%s, %s .. %s' % (a, b, a, b, a, b, a, a, b)
    if f == 'rep':
        n = pick(SMALL + HALF + ['-1e100', '-2^31', 'NAN', '-INF', '1000'])
        return call('string', f, args(*[s, odd(n)] + ([odd(string(), 0.06)] if chance(0.5) else [])))
    if f in ('sub', 'byte'): return call('string', f, args(*[s] + [odd(num(0.75)) for _ in range(pick([1, 2, 2]) if f == 'sub' else pick([0, 1, 2, 2]))]))
    if f in ('upper', 'lower'): s = re.sub(r'\\(12[89]|1[3-9]\d|2\d\d)', '', s)
    if f == 'char': return call('string', f, args(*[odd(pick(['0', '65', '97.9', '255', '10', '127', '128', '200', '-0', '0.5', '-0.5']), 0.03) for _ in range(R.randint(0, 4))]))
    return call('string', f, args(s))


# Numbers ------------------------------------------------------------------------------------------------------------

def digits(base10=True, n=None):
    n = n or pick([1, 1, 2, 3, 5, 17, 20, 40, 400])
    return ''.join(pick('0123456789' if base10 else '0123456789abcdefABCDEF') for _ in range(n))


def numeral(hex_only=False):
    r = R.random()
    if r < 0.12:  # halfway between two doubles, and one digit more or less
        m, e = R.getrandbits(52) | 1 << 52, R.randint(-1074, 960)
        v = 2 * m + 1
        if e >= 1: return '%d' % ((v << (e - 1)) + pick([0, 0, 1, -1]))
        d = 1 - e
        n = str(v * 5 ** d + pick([0, 0, 1, -1]))
        return n + 'e-%d' % d
    if r < 0.2: return pick(['4.9e-324', '2.4703282292062327e-324', '2.4703282292062328e-324', '2.5e-324', '1.7976931348623157e308', '1.7976931348623158e308', '1.7976931348623159e308',
                             '1e309', '1e-400', '9007199254740993', '9007199254740992.5', '18446744073709551615', '0x1p-1074', '0x1p-1075', '0x1.8p-1075', '0x1.8p1023', '0x1p1024',
                             '0x1fffffffffffff', '0x3fffffffffffff', '0x20000000000001', '0x7fffffffffffffff', '0xffffffffffffffff', '0x10000000000000000', '0e99999999999', '1e99999999999',
                             '1e-99999999999', '0x0p99999999999', '0x1p99999999999', '0x1p-99999999999', '2.2250738585072011e-308', '0.' + '0' * 330 + '1e331', '1' + '0' * 330 + 'e-330', '0x.' + '0' * 300 + '1p1204'])
    if r < 0.55:
        s = digits() + (pick(['.', '.' + digits()]) if chance(0.5) else '')
        if chance(0.1): s = '.' + digits()
        if chance(0.4): s += pick('eE') + pick(['', '+', '-']) + pick(['0', '1', '5', '22', '23', '100', '300', '308', '324', '007'])
    else:
        s = pick(['0x', '0X']) + digits(False) + (pick(['.', '.' + digits(False)]) if chance(0.4) else '')
        if chance(0.05): s = '0x.' + digits(False)
        if chance(0.4): s += pick('pP') + pick(['', '+', '-']) + pick(['0', '1', '4', '10', '52', '1000', '1022', '1074', '1100', '1600'])
    return s


def broken(s):
    i = R.randint(0, len(s))
    r = R.random()
    if r < 0.4: return s[:i] + pick(['x', 'p', 'e', '.', ' ', '-', '+', '\0', 'g', '_', 'inf', 'nan', 'E', '\n', 'é', '\xa0', ',']) + s[i:]
    return s[:i] + s[i + 1:]


SPACE = [' ', '\t', '\n', '\r', '\v', '\f', '  \n']


def k_tonumber():
    s = numeral()
    if chance(0.3): s = pick('-+') + s
    if chance(0.25): s = broken(s)
    if chance(0.25): s = pick(SPACE) + s
    if chance(0.25): s += pick(SPACE + ['\0', '\0 ', '\xa0', '\x85'])
    r = R.random()
    if r < 0.45: return 'return tonumber(%s)' % lua_str(s)
    if r < 0.6: return 'return %s + 0, -%s, %s * 1' % ((lua_str(s),) * 3)
    if r < 0.65: return call('', 'tonumber', args(odd(string(), 0.5)))
    base = pick([2, 3, 8, 10, 16, 36, 7, 35])
    d = ''.join(pick('0123456789abcdefghijklmnopqrstuvwxyzABCXYZ'[:base if chance(0.95) else 40]) for _ in range(pick([1, 2, 5, 11, 12, 20, 60, 500])))
    if chance(0.2): d = pick('-+') + d
    if chance(0.15): d = broken(d)
    if chance(0.2): d = pick(SPACE) + d
    if chance(0.2): d += pick(SPACE + ['\0'])
    b = str(base) if chance(0.85) else odd(pick(['1', '0', '37', '-2', '10.9', '16.5', '1.9', '36.9', '2^31', 'NAN', 'INF', '1e100', '-1e100', 'nil']))
    return call('', 'tonumber', args(odd(lua_str(d), 0.08), odd(b, 0.03)))


def k_literal():
    if chance(0.25):
        body = ''.join(pick(['a', 'b1', ' ', '\\n', '\\065', '\\10', '\\9', '\\0', '\\x41', '\\xfF', '\\z  ', '\\z\n \t', '\\\n', '\\"', "\\'", "'", '\\\\', '\\a\\b\\f\\v\\r\\t', '\\255', '\\128x',
                             pick(['\\256', '\\300', '\\q', '\\xg1', '\\x1', '\n', '\\', '\\999']) if chance(0.15) else 'c']) for _ in range(R.randint(1, 6)))
        if chance(0.3):
            eq = '=' * R.randint(0, 2)
            return 'return [%s[%s]%s]' % (eq, pick(['', '\n', '\n\n', ']', ']=', '\\n', '--']) + body.replace('\\\n', '\n') + pick(['', '\n']), eq)
        return 'return "%s"' % body
    n = [numeral() for _ in range(3)]
    if chance(0.1): n[0] = re.sub('[\n\xa0é]', ' ', broken(n[0]))  # a character above 127 is a letter or a space here
    return 'return ' + pick([', '.join(n), '-%s, - -%s, -%s' % tuple(n), '%s-1, %s ^ 1, 2 * %s' % tuple(n), '{%s;%s,%s}' % tuple(n)])


def k_tostring():
    v = pick(['nil', 'true', 'false', '0', '-0', '1', '-1', '100', '1.5', '-0.25', '123456', '1e13', 'INF', '-INF', '2^40', '1e-4', '"a"', '"a\\0b"', 'TS("x")', 'TS(5)', 'TS(nil)', 'TS({})', 'TS(true)', ''])
    return pick(['return tostring(%s)' % v, 'return type(%s)' % v, 'local v = %s return type(tostring(v)), v == v' % (v or 'nil'), 'return pcall(tostring%s)' % (', ' + v if v else ''), 'return "" .. %s' % (v or '1')])


# math and bit32 -----------------------------------------------------------------------------------------------------

def k_math():
    one = ['abs', 'acos', 'asin', 'atan', 'ceil', 'cos', 'cosh', 'deg', 'exp', 'floor', 'frexp', 'log10', 'modf', 'rad', 'sin', 'sinh', 'sqrt', 'tan', 'tanh', 'log']
    two = ['atan2', 'fmod', 'ldexp', 'pow', 'log', 'ldexp', 'fmod', 'pow']
    r = R.random()
    if r < 0.45: return call('math', pick(one), args(odd(num(0.3))))
    if r < 0.8:
        f = pick(two)
        a, b = num(0.4), num(0.4)
        if f == 'ldexp': b = str(pick([R.randint(-60, 60), R.randint(-2200, 2200), num(0.3)]))
        return call('math', f, args(odd(a), odd(b)))
    if r < 0.9: return call('math', pick(['max', 'min']), args(*[odd(num(0.4), 0.05) for _ in range(R.randint(0, 4))]))
    if r < 0.93: return 'local x = %s return x %% %s, x ^ %s, x / %s, -x' % (num(0.3), num(0.3), num(0.3), num(0.3))
    m, n = pick(SMALL + ['NAN']), pick(SMALL + ['NAN'])
    a, b = odd(m), odd(n)
    if a != m or b != n: return 'return type(math.random(%s, %s))' % (a, b)
    if chance(0.5): return 'local r = math.random(%s) return r >= 1 and r <= (%s)' % (m, m)
    return 'local r = math.random(%s, %s) return r >= (%s) and r <= (%s)' % (m, n, m, n)


def bits():
    while True:  # Lua's conversion loses the low bits of a number above 2^51; bit32 here computes modulo 2^32
        x = num(0.3)
        if fits(x) or x in ('2^32', '2^32+1', '-2^32', 'INF', '-INF', 'NAN'): return x


def k_bit32():
    v = lambda: odd(pick(['0xDEADBEEF', '0x80000000', '0xFFFFFFFF', '0x7FFFFFFF', '1', '0x12345678']) if chance(0.4) else bits(), 0.05)
    n = lambda: odd(str(R.randint(-34, 34)) if chance(0.7) else bits(), 0.05)
    f = pick(['band', 'bor', 'bxor', 'btest', 'bnot', 'lshift', 'rshift', 'arshift', 'lrotate', 'rrotate', 'extract', 'replace', 'extract', 'replace'])
    if f in ('band', 'bor', 'bxor', 'btest'): a = [v() for _ in range(R.randint(0, 4))]
    elif f == 'bnot': a = [v()]
    elif f == 'extract': a = [v()] + [n() for _ in range(pick([1, 2, 2]))]
    elif f == 'replace': a = [v(), v()] + [n() for _ in range(pick([1, 2, 2]))]
    else: a = [v(), n()]
    return call('bit32', f, args(*a))


# Tables -------------------------------------------------------------------------------------------------------------

def element(): return pick(['1', '2', '3', '4', '5', '-1', '1.5', '"a"', '"b"', '"10"', '""']) if chance(0.95) else pick(['nil', 'true', '{}'])


def table():
    r = R.random()
    if r < 0.1: return 'L(%s)' % odd(pick(SMALL + HALF + ['"2"', '2^32+2']), 0.2)
    if r < 0.15: return 'setmetatable({%s}, {__index = function(t, k) return "i" .. k end, __newindex = function(t, k, v) rawset(t, "n" .. k, v) end})' % element()
    s = [element() for _ in range(R.randint(0, 7))]
    if chance(0.1): s.append('[%s] = %s' % (pick(['0', '-1', '20', '2.5', '"k"', '2^53', '1e100', '-2^31', '2^31']), element()))
    return '{' + ', '.join(s) + '}'


COMPARE = ['nil', 'nil', 'function(a, b) return a > b end', 'function(a, b) return a < b end', 'function() return true end', 'function() return false end', 'function() end', 'function(a, b) return a <= b end',
           'function(a, b) return tostring(a) < tostring(b) end', 'math.max', 'ERR', 'type', '{}', '1', 'setmetatable({}, {__call = function(_, a, b) return a < b end})', 'function(a, b) return a % 3 < b % 3 end',
           'function(a, b) return math.fmod(a * 7, 5) > b end']


def k_table():
    r = R.random()
    t = odd(table(), 0.04)
    if r < 0.2: return 'return table.concat(%s)' % ', '.join(args(*[t] + [odd(pick(['","', '""', '", "', '1', 'nil']), 0.05)] + [odd(num(0.8)) for _ in range(pick([0, 1, 2]))]))
    if r < 0.38: return 'local t = %s return t, pcall(table.insert, %s)' % (t, ', '.join(args(*['t'] + ([odd(num(0.8))] if chance(0.6) else []) + [element()])))
    if r < 0.53: return 'local t = %s return t, pcall(table.remove, %s)' % (t, ', '.join(args(*['t'] + ([odd(num(0.8))] if chance(0.7) else []))))
    if r < 0.7:
        lo = R.randint(-2, 6)
        a = pick([[], [num(0.8)], [str(lo), str(lo + R.randint(-3, 9))], [pick(EDGE), pick(EDGE)] if chance(0.3) else ['1', num()]])
        a = [odd(x, 0.05) for x in a]
        a = ', '.join([t] + a)
        if re.search(r'\^|e|INF|\d{4}', a): return 'return pcall(function() return (select("#", table.unpack(%s))) end)' % a  # maybe many results
        return 'return select("#", table.unpack(%s)), pcall(table.unpack, %s)' % (a, a)
    if r < 0.75: return 'return table.pack(%s)' % ', '.join(element() for _ in range(R.randint(0, 5)))
    if r < 0.9:
        if chance(0.6): t = '{' + ', '.join(pick(['%d' % R.randint(-20, 20), '%d' % R.randint(0, 3)]) for _ in range(pick([2, 3, 5, 9, 30]))) + '}'
        return 'local t = %s local n = 0 local r = {pcall(table.sort, %s)} return t, r' % (t, ', '.join(args('t', pick(COMPARE))))
    if r < 0.93: return 'return pcall(table.maxn, %s)' % t
    ops = ''.join(' r[#r + 1] = {pcall(table.%s)}' % pick(['insert, t, %s' % pick(['1', '2', '"x"']), 'insert, t, %d, "p"' % R.randint(0, 5), 'remove, t', 'remove, t, %d' % R.randint(0, 5), 'concat, t, ","', 'sort, t']) for _ in range(R.randint(2, 8)))
    return 'local t, r = {%s}, {}%s return t, r, #t' % (', '.join(str(R.randint(0, 9)) for _ in range(R.randint(0, 5))), ops)


# Base library -------------------------------------------------------------------------------------------------------

def k_base():
    any_ = lambda: pick([pick(SMALL + HALF), pick(['NAN', '2^31', 'INF']), string(), 'nil', 'true', '{}', '{1, 2}', 'L(3)', 'type', '"#"'])
    f = pick(['select', 'select', 'select', 'rawlen', 'rawequal', 'rawget', 'rawset', 'next', 'next', 'type', 'ipairs', 'pairs', 'getmetatable', 'setmetatable', 'assert', 'error', 'os', 'loop', 'unpack', 'pcall', 'tostring'])
    if f == 'select': return call('', f, args(odd(small(), 0.15) if chance(0.8) else '"#"', *[pick(['1', '"b"', 'nil', '{}']) for _ in range(R.randint(0, 5))]))
    if f in ('rawlen', 'type', 'ipairs', 'pairs', 'getmetatable'): return 'return (pcall(%s)), select("#", pcall(%s)), select(2, pcall(%s))' % ((', '.join([f] + args(any_())),) * 3)
    if f == 'rawequal': return call('', f, args(any_(), any_()))
    if f == 'rawget': return call('', f, args(any_(), any_()))
    if f == 'rawset': return call('', f, args(pick(['{}', '{1, 2}', any_()]), any_(), any_()))
    if f == 'next': return 'local t = %s return pcall(next, %s)' % (pick(['{1, 2, 3}', '{}', '{a = 1}', '{1, nil, 3}', any_()]), ', '.join(args('t', pick(['nil', '1', '3', '4', '0', '"a"', '"b"', '1.5', '-1', '{}', 'NAN', '2^53', 'true', '"1"']))))
    if f == 'setmetatable': return 'return pcall(%s)' % ', '.join([f] + args(pick(['{}', 'setmetatable({}, {__metatable = 1})', any_()]), pick(['nil', '{}', any_()])))
    if f == 'assert': return call('', f, args(any_(), pick([string(), 'nil', '"m"'])))
    if f == 'error': return 'return pcall(%s)' % ', '.join([f] + args(any_(), pick(['0', '1', '2', any_()])))
    if f == 'loop': return 'local n, s = 0, 0 for i = %s, %s, %s do n = n + 1 s = s + i if n > 50 then break end end return n, s' % (odd(pick(SMALL), 0.05), odd(pick(SMALL), 0.05), odd(pick(SMALL), 0.05))
    if f == 'os': return 'return pcall(os.difftime, %s)' % ', '.join(args(pick(SMALL), pick(SMALL + OTHER)))
    if f == 'unpack': return call('', f, args(table(), str(R.randint(-3, 5)), str(R.randint(-3, 9))))
    if f == 'pcall': return 'return pcall(%s)' % ', '.join(args(pick(['ERR', 'pcall', 'type', 'select']), any_()))
    return 'return pcall(tostring%s)' % pick(['', ', nil', ', 5', ', TS("z")', ', TS(false)'])


# os.date and os.time ------------------------------------------------------------------------------------------------

def k_os():
    if chance(0.55):
        when = pick([str(R.randint(0, 4102444800)), str(R.randint(0, 2000000000)), pick(['0', '951782400', '951868799', '1230768000', '1e9', '1.5', '86399.9', '2^31', '253402200000', '-1', '-86400', '-1e9', 'NAN', '1e100']), odd('0', 1)])
        f = pick(['%' + pick('aAbBcdHIjmMpSUwWxXyYz'), '%' + pick('CDeFgGhnrRtTuVz'), '%' + pick(['Ec', 'EC', 'Ey', 'Od', 'OH', 'Ez', 'Oy', 'Q', '', 'E', 'O', '5', 'k', 's', '-d']) if chance(0.4) else '*t', '*t', '%Y-%m-%d %H:%M:%S', '%x %X %p', 'x%%', '', '*T'])
        return 'return pcall(%s)' % ', '.join(['os.date', lua_str(pick(['!', '!', '']) + f), 'true' if when == 'nil' else when])  # not the current time
    v = lambda lo, hi: pick(['%d' % R.randint(lo, hi)] * 6 + ['"%d"' % R.randint(lo, hi), '%d.7' % R.randint(max(lo, 0), hi), '%d' % R.randint(-40, 400), odd('1', 1)])
    parts = ['year = ' + pick(['%d', '%d', '"%d"', '%d.5']) % R.randint(1971, 2300), 'month = ' + v(1, 12), 'day = ' + v(1, 31)]
    if chance(0.05): parts.pop(R.randrange(3))
    parts += [x for x in ('hour = ' + v(0, 23), 'min = ' + v(0, 59), 'sec = ' + v(0, 60), 'isdst = ' + pick(['false', 'nil'])) if chance(0.6)]
    return 'return pcall(os.time, {%s})' % ', '.join(parts)


# Nested calls: callbacks that use the library again, errors out of a callback, results as arguments ----------------------

def str_expr(d, names):
    if d == 0: return pick(names) if names and chance(0.5) else lua_str(text(n=6))
    s, n = lambda: str_expr(d - 1, names), lambda: num_expr(d - 1, names)
    return pick([lambda: '(%s):sub(%s, %s)' % (s(), n(), n()), lambda: '(%s):rep(%s %% 4)' % (s(), n()), lambda: '((%s):gsub(%s, %s))' % (s(), pat_expr(), repl_expr(d - 1, names)),
                 lambda: '((%s):gsub(%s, %s))' % (s(), pat_expr(), repl_expr(d - 1, names)), lambda: 'string.format("%%%d.%ds|%%d", %s, %s)' % (R.randint(1, 9), R.randint(0, 9), s(), n()),
                 lambda: 'table.concat({%s, %s, %s}, %s)' % (s(), n(), s(), s()), lambda: '(%s .. %s)' % (s(), s()), lambda: '((%s):match(%s) or %s)' % (s(), pat_expr(), s()), lambda: '(%s):reverse()' % s(),
                 lambda: '(%s):upper()' % s(), lambda: 'tostring(%s)' % n(), lambda: 'tostring(select(2, pcall(string.find, %s, %s)))' % (s(), s()),
                 lambda: 'coroutine.wrap(function(...) return (%s):gsub(".", coroutine.yield) end)()' % s() if chance(0.1) else s()])()


def num_expr(d, names):
    if d == 0: return str(R.randint(-3, 9))
    s, n = lambda: str_expr(d - 1, names), lambda: num_expr(d - 1, names)
    return pick([lambda: '#(%s)' % s(), lambda: '((%s):find(%s) or %s)' % (s(), pat_expr(), n()), lambda: '((%s):byte(%s) or %s)' % (s(), n(), n()), lambda: 'math.max(%s, %s)' % (n(), n()),
                 lambda: 'select(2, (%s):gsub(%s, %s))' % (s(), pat_expr(), repl_expr(d - 1, names)), lambda: 'bit32.bxor(%s %% 2^31, %s %% 2^31)' % (n(), n()), lambda: '(tonumber(%s) or %s)' % (s(), n()),
                 lambda: 'math.floor(%s / 2)' % n(), lambda: 'select("#", table.unpack({%s, %s}, %s %% 5))' % (n(), s(), n()), lambda: '(%s - %s)' % (n(), n()), lambda: '#ALL(%s, %s)' % (s(), pat_expr())])()


def repl_expr(d, names):
    if d <= 0 or chance(0.2): return lua_str(pick(['', '<%0>', '%1%1', 'x', '%%']))
    if chance(0.15): return '{a = %s, b = %s, ["1"] = %s}' % (str_expr(d - 1, names), str_expr(d - 1, names), num_expr(d - 1, names))
    a = 'abcdefgh'[len(names)] if len(names) < 8 else 'h'
    return 'function(%s) %s return %s end' % (a, 'if %s == "b" then error(%s, 0) end' % (a, str_expr(0, names + [a])) if chance(0.08) else '', str_expr(d - 1, names + [a]))


def k_nested():
    r = R.random()
    if r < 0.4: return 'return %s' % str_expr(R.randint(2, 4), [])
    if r < 0.6: return 'return %s, %s' % (num_expr(R.randint(2, 3), []), str_expr(2, []))
    if r < 0.8:  # two iterators at a time
        return 'local r = {} for a, b in string.gmatch(%s, %s) do for c in string.gmatch(%s, %s) do r[#r + 1] = %s if #r > 30 then return r end end end return r' % (
            string(), pat_expr(), pick(['a', string()]), pat_expr(), str_expr(1, ['a', 'c']))
    t = '{%s}' % ', '.join(lua_str(text(n=4)) for _ in range(R.randint(2, 9)))
    return 'local t = %s return pcall(table.sort, t, function(a, b) return %s < %s end), t' % (t, num_expr(2, ['a']).replace('"b"', 'b') if chance(0.5) else '#a', '#b' if chance(0.7) else num_expr(1, ['b']))


KINDS = {'format': (k_format, 5), 'pattern': (k_pattern, 7), 'string': (k_string, 3), 'tonumber': (k_tonumber, 4), 'literal': (k_literal, 3), 'tostring': (k_tostring, 1), 'math': (k_math, 4), 'bit32': (k_bit32, 2),
         'table': (k_table, 5), 'base': (k_base, 3), 'os': (k_os, 2), 'nested': (k_nested, 4)}


def generate(seed, count, kinds):
    R.seed(seed)
    names = kinds or list(KINDS)
    out = [PREAMBLE]
    global HIGH
    for name in R.choices(names, [KINDS[n][1] for n in names], k=count):
        HIGH = name in ('string', 'format', 'tonumber')
        src = KINDS[name][0]()
        out.append('T("%s", %s)' % (name, lua_str(src)))
    return '\n'.join(out) + '\n'


# Comparison ---------------------------------------------------------------------------------------------------------

def read(path):
    d = {}
    for line in open(path, encoding='latin1', newline='\n'):
        m = re.match(r'#(\d+) (\w+) (.*)', line)
        if m: d[int(m[1])] = (m[2], m[3])
    return d


def norm(s):
    s = re.sub(r" *-nan|(?<![A-Za-z]) +nan", 'nan', s)
    if os.environ.get('ALL'): return s
    s = re.sub(r"to '(?:string|table|math|bit32|os|_G)\.(\w+)'", r"to '\1'", s)
    s = re.sub(r"(table or string expected), got [a-z ]+\)", r"\1)", s).replace('CLR-call', 'C-call')
    return s


CLOSE = {'math'}  # the kinds whose numbers may differ in the last digits
MONO = False
NUMBER = re.compile(r'-?\d+(?:\.\d+)?(?:e[+-]\d+)?|-?inf|nan')


def close(a, b):
    """Equal apart from the last digits of the numbers: the math functions of two C libraries differ there."""
    if NUMBER.sub('#', a) != NUMBER.sub('#', b): return False
    for x, y in zip(NUMBER.findall(a), NUMBER.findall(b)):
        x, y = float(x), float(y)
        if x != y and x == x and not abs(x - y) <= max(1e-12 * max(abs(x), abs(y)), 1e-323): return False
    return True


def documented(kind, src, a, b):
    if os.environ.get('ALL'): return False
    if a.startswith('SYNTAX') and b.startswith('SYNTAX'): return True  # the text of syntax errors
    if a.startswith('SYNTAX') and 'malformed number' in a: return True  # "3x" and "1..2" load
    if b.replace('#1', '#2').split('(')[0] == a.split('(')[0] and '#2' in a and '#1' in b: return True  # the C compiler picks which one of two wrong arguments is reported
    if "calling 'char' on bad self" in a: return True
    if 'getmetatable' in src and '"__index"={' in a: return True  # the string library
    if 'length is not a number' in a and ('bad argument #2' in b or 'wrong number' in b): return True  # two mistakes, another order
    if "'for' initial" in a and "'for' " in b or kind == 'tonumber' and '#1' in a and '#2' in b: return True
    if "to 'char' (value out of range)" in a: return True
    if MONO and re.search(r'math\.(sin|cos|tan)\(', src.replace(', ', '(')): return True  # of large numbers
    if 'stack overflow' in b and 'table.unpack' in src: return True  # more than about 130,000 results as arguments
    if 'assert(' in src and '\\0;' in b: return True  # C cuts the message at the NUL
    if 'non-existent bits' in b and '2^31-1' in src: return True  # position + width overflows an int
    if kind == 'os' and re.match(r'true true -\d+$', a) and b == 'true true nil': return True  # os.time before 1970
    return False


def diff(lua, other, path):
    a, b = read(lua), read(other)
    src = [(k, re.sub(r'\\(\d{3})', lambda m: chr(int(m[1])), t)) for k, t in re.findall(r'^T\("(\w+)", "(.*)"\)$', open(path).read(), re.M)]
    bad, known = collections.defaultdict(list), collections.Counter()
    for i, (kind, text_) in enumerate(src, 1):
        x, y = norm(a.get(i, ('', 'MISSING'))[1]), norm(b.get(i, ('', 'MISSING'))[1])
        if x == y or kind in CLOSE and close(x, y): continue
        if documented(kind, text_, x, y): known[kind] += 1
        else: bad[kind].append((len(text_), i, text_, x, y))
    errors = sum(' "c:1: ' in v[1] or v[1].startswith('false') or v[1].startswith('SYNTAX') for v in a.values())
    print('%d cases (%d end in an error): %d differ, %d more are documented' % (len(src), errors, sum(map(len, bad.values())), sum(known.values())))
    for kind, cases in sorted(bad.items()):
        print('== %s: %d' % (kind, len(cases)))
        for _, i, text_, x, y in sorted(cases)[:int(os.environ.get('SHOW', 5))]:
            print('#%d %s\n  lua: %s\n  ms:  %s' % (i, text_[:400], x[:400], y[:400]))
    return bool(bad)


def run(lua, msrun, seed, count, kinds):
    global MONO
    MONO = msrun.endswith('.exe')
    if MONO: CLOSE.update(('literal', 'tonumber'))  # Mono rounds some long and some tiny numerals to the double next to the nearest
    base = os.path.join(os.environ.get('OUT', '.'), 'library-%d' % seed)
    with open(base + '.lua', 'w', encoding='utf-8') as f: f.write(generate(seed, count, kinds))
    env = dict(os.environ, LUA_LOCATIONS='1', DOTNET_GCHeapHardLimit='0x80000000', TZ='UTC', LC_ALL='C.UTF-8')
    host = ['mono' if MONO else 'dotnet', msrun]
    for name, command in (('lua', ['bash', '-c', 'ulimit -v 2000000; exec "$0" "$1"', lua]), ('ms', host)):
        with open('%s.%s.out' % (base, name), 'wb') as f:
            try: code = subprocess.run(command + [base + '.lua'], stdout=f, env=env, timeout=600).returncode
            except subprocess.TimeoutExpired: code = 'timeout'
        if code: print('%s: exit %s' % (name, code))
    return diff(base + '.lua.out', base + '.ms.out', base + '.lua')


def main(a):
    if len(a) < 3 or a[0] not in ('gen', 'run', 'diff'): sys.exit(__doc__)
    if a[0] == 'diff': return diff(*a[1:4])
    n = 1 if a[0] == 'gen' else 3
    seed, count, kinds = int(a[n]), int(a[n + 1]), a[n + 2].split(',') if len(a) > n + 2 else None
    if a[0] == 'gen': sys.stdout.write(generate(seed, count, kinds))
    else: return run(a[1], a[2], seed, count, kinds)


if __name__ == '__main__': sys.exit(main(sys.argv[1:]))
