"""patterns.py SEED COUNT: a Lua program of random patterns, broken ones too, on random texts, in the calls that a game makes:
s:find, s:match, a loop over s:gmatch and s:gsub, with constants of the call and variables. It runs in Lua 5.2 and later and
in MoonSharp; every engine must print the same, but for the version the program is run as:

    python3 patterns.py 1 20000 > /tmp/p.lua && lua /tmp/p.lua > /tmp/a && moonsharp /tmp/p.lua > /tmp/b && cmp /tmp/a /tmp/b
"""
import random, sys

r = random.Random(int(sys.argv[1]))
c = r.choice


def quoted(s):
    return '"' + ''.join('\\%03d' % ord(x) if ord(x) < 32 or x in '"\\' or ord(x) > 126 else x for x in s) + '"'


def single():
    k = r.random()
    if k < .4: return c('aabbc1 ,=;-]')
    if k < .6: return '%' + c('aaddwwssplugxcADSWPUzZ.%-]([')
    if k < .7: return '.'
    return '[' + c(['', '', '^']) + ''.join(c(['a', 'b', '1', ' ', 'a-c', '0-9', '%a', '%s', '%d', '%W', '%]', '%-', '-', ']', '^', '.', ',', 'c-a', '%', '']) for _ in range(c([1, 1, 2, 3]))) + c([']', ']', ']', ']', ']', ']', ']', ']', ''])


def pattern():
    p, opened = c(['', '', '', '^']), 0
    for _ in range(c([1, 2, 2, 3, 3, 4, 5, 6])):
        k = r.random()
        if k < .16: p += '('; opened += 1
        elif k < .32 and (opened or r.random() < .1): p += ')'; opened -= 1
        elif k < .36: p += '()'
        elif k < .39: p += '%b' + c(['()', 'ab', '[]', 'aa', '(', ''])
        elif k < .43: p += '%f' + c([single(), '[%w]', '[^%w]', '[a]'])
        elif k < .46: p += '%' + c('1120')
        elif k < .52: p += c(['ab', 'abc', 'b1', 'a, b'])
        elif k < .53: p += '$'
        else: p += single() + c(['', '', '', '*', '+', '-', '?'])
    if r.random() < .93: p += ')' * max(0, opened)
    return p + c(['', '', '', '$'])


def subject():
    return ''.join(c(['a', 'a', 'b', 'c', 'ab', 'abc', '1', '12', ' ', ',', '=', ';', '-', '(', ')', ']', 'A', '\0', '\n', '.', '%']) for _ in range(c([0, 1, 3, 6, 10, 20])))


print('''local function show(...)
  local t = table.pack(...)
  for i = 1, t.n do t[i] = tostring(t[i]):gsub("^[^ ]-:%(?(%d+)[,%-%d]*%)?: ", "%1: "):gsub("[%c]", "?"):gsub("%.0$", "") end
  return table.concat(t, "|")
end
local calls = {
  function(s, p, i, r) local a, b, x, y, z = s:find(p, i) return a, b, x, y, z end,
  function(s, p, i, r) local a, b, x, y = s:match(p, i) return a, b, x, y end,
  function(s, p, i, r) local n = 0 for a, b in s:gmatch(p) do n = n + 1 if n > 30 then break end r = r .. show(a, b) .. ";" end return n, r end,
  function(s, p, i, r) local a, b = s:gsub(p, r) return a, b end,
  function(s, p, i, r) local a, b = s:find(p, i, true) return a, b, (s:find(p)) end,
  function(s, p, i, r) return s:match(p), s:sub(i, i + 2), s:byte(i), #s end,
  function(s, p, i, r) return (s:gsub(p, function(a, b) return b or a end, 3)) end,
}
local function T(k, s, p, i, r) print(k, show(pcall(calls[k], s, p, i, r))) end''')

print('do')
for n in range(int(sys.argv[2])):
    if n % 200 == 199: print('end do')
    print('T(%d, %s, %s, %d, %s)' % (r.randint(1, 7), quoted(subject()), quoted(pattern()), c([1, 1, 1, 2, 3, -1, -4, 0, 9, 40]), quoted(c(['x', '<%0>', '%1', '%%', '%2', '%', '']))))
print('end')
