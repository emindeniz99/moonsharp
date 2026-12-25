-- One case a line: what it is, then Lua that gives values. Each runs in a script of its own.
division|return 10 / 2, 7 / 2, 2 ^ 2, 1 / 3
division as text|return tostring(10 / 2), 10 / 2 .. '', tostring(7 / 2), tostring(100 * 1.1), tostring(1 / 3)
large number as text|return tostring(2 ^ 53), tostring(1e15), tostring(1e20), tostring(1 / 0), tostring(0 / 0 ~= 0 / 0), tostring(123456789 * 1000)
whole number as text|return tostring(5), tostring(5.0), 5.0 .. '', table.concat({ 1, 2.0, 2.5 }, ' ')
sqrt and floor as text|return tostring(math.sqrt(16)), tostring(math.floor(3.7)), tostring(math.abs(-3)), tostring(math.max(1, 2.0))
large whole numbers|return 9007199254740993, 2 ^ 53 + 1, 9223372036854775807 + 1, 999999999999 * 999999999999
modulo|return 5 % 3, -5 % 3, 5 % -3, -5 % -3, 5.5 % 2, -1 % 360, 5 % math.huge, -5 % math.huge
modulo by zero|return pcall(function() return 5 % 0 end)
fmod modf|return math.fmod(-5, 3), math.fmod(5, -3), math.modf(-2.5)
modf of infinity|return math.modf(1 / 0)
power and sign|return -2 ^ 2, 2 ^ -1, 2 ^ 3 ^ 2, -3 ^ 2 * 2, not 1 == 2
random with a seed|math.randomseed(42) return math.random(1, 100), math.random(1, 100), math.random(1, 100)
random with a seed, twice the same|math.randomseed(7) local a = math.random(1000) math.randomseed(7) return a == math.random(1000)
compare text|return 'Z' < 'a', 'a' < 'B', '_x' < 'a', 'a-b' < 'ab', 'é' < 'f', '10' < '9'
sort text|local t = { 'b', 'A', '_x', 'a', 'B', 'item10', 'item2' } table.sort(t) return table.concat(t, ' ')
length with nil inside|return #{ 1, 2, nil, 4 }, #{ nil, 2 }, #{ nil, nil, 3 }, #{ 1, nil }, select('#', table.unpack({ 1, nil, 3 }))
length after a hole|local t = { 1, 2, 3, 4, 5 } t[3] = nil return #t
length after a hole at the end|local t = { 1, 2, 3 } t[5] = 5 t[3] = nil return #t
ipairs over a hole|local n = 0 for _ in ipairs({ 1, 2, nil, 4 }) do n = n + 1 end return n
unpack with nil inside|return table.unpack({ 1, 2, nil, 4 })
pack|local t = table.pack(1, nil, nil) return t.n, #t
pairs order|local s = '' for k in pairs({ 10, 20, x = 1, y = 2, [5] = 3, z = 4 }) do s = s .. tostring(k) .. ' ' end return s
pairs order after a removal|local t = { a = 1, b = 2, c = 3 } t.a = nil t.b = nil t.d = 4 t.b = 5 t.a = 6 local s = '' for k in pairs(t) do s = s .. k end return s
pairs while clearing|local t, n = { a = 1, b = 2, c = 3, 4, 5 }, 0 for k in pairs(t) do t[k] = nil n = n + 1 end return n, next(t)
next at the end|return select('#', next({}))
remove and insert|local t = { 1, 2, 3 } local a = table.remove(t) local b = table.remove(t, 1) table.insert(t, 1, 9) return a, b, #t, t[1], t[2]
remove from an empty table|return select('#', table.remove({}))
insert nil|local t = { 1, 2 } table.insert(t, nil) return #t
concat with numbers|return table.concat({ 1, 2, 3 }, ', '), table.concat({ 1.5, 'x' }), table.concat({})
sort numbers|local t = { 3, 1, 2 } table.sort(t, function(a, b) return a > b end) return t[1], t[2], t[3]
format numbers|return ('%5.1f|%d|%i|%05d|%x|%X|%o'):format(3.14159, 42, 7, 42, 255, 255, 8)
format %g %e|return ('%g %g %g %e'):format(0.1, 1e20, 100000, 12345.678)
format %d of a fraction|return ('%d'):format(3.7), ('%d'):format(-3.7)
fractions for whole numbers in the library|return ('x'):rep(2.5)
fraction for math.random|return math.random(1.5)
fraction as a position|return ('hello'):sub(1.5, 3)
fraction for select|return select(1.5, 'a', 'b')
fraction in table.concat|return table.concat({ 1, 2 }, ',', 1.5)
fraction as a character|return string.char(72.5)
names that are gone, unpack|return unpack({ 1 })
names that are gone, loadstring|return loadstring and loadstring('return 1')()
names that are gone, math.pow|return math.pow(2, 3)
names that are gone, bit32|return bit32.band(1, 3)
format %x of a negative number|return ('%x'):format(-1)
format %s|return ('%s %s %10s|%-10s|%.2s'):format(1, true, 'a', 'b', 'xyz')
format %s of a float|return ('%s'):format(10 / 2), ('%s'):format(0.1)
format %q|return ('%q'):format('a\nb"c\\')
format %c|return ('%c%c'):format(72, 105)
format of nil|return pcall(string.format, '%s', nil)
tonumber|return tonumber('10'), tonumber(' 10 '), tonumber('0x1F'), tonumber('1e2'), tonumber(''), tonumber('10a'), tonumber('.5'), tonumber('5.')
tonumber with a comma|return tonumber('1,000'), tonumber('1,5'), tonumber('(5)'), tonumber('+5'), tonumber('5-')
tonumber words|return tonumber('nan'), tonumber('inf'), tonumber('Infinity'), tonumber('NaN')
tonumber with a base|return tonumber('ff', 16), tonumber('101', 2), tonumber('77', 8)
tonumber with a base 36|return tonumber('zz', 36)
text in arithmetic|return '10' + 5, '3' * '4', 10 .. 20, '0x10' + 0, ' 5 ' + 1
text in arithmetic with a comma|return pcall(function() return '1,000' + 1 end)
sub|return ('hello'):sub(2, 3), ('hello'):sub(-3), ('hello'):sub(0), ('hello'):sub(2, 100), ('hello'):sub(4, 2)
rep|return ('ab'):rep(3), ('ab'):rep(0), ('ab'):rep(2, '-')
upper lower|return ('Straße é'):upper(), ('ÀB'):lower(), ('i'):upper()
length of text|return #'é', #'日本', #'😀', ('é'):byte(), ('日'):byte()
char|return string.char(72, 200):byte(1, -1)
char beyond a byte|return string.char(233), string.char(255)
reverse|return ('abc'):reverse()
escapes|return '\65\x42\u{43}', '\z   x', #'\0a'
find|return ('hello world'):find('o w'), ('a.b'):find('.', 1, true), ('a.b'):find('%.')
find an empty text|return ('abc'):find(''), ('abc'):find('', 10), ('abc'):find('', 4)
find with a position beyond|return ('abc'):find('c', -1), ('abc'):find('a', -10)
match|return ('key = value'):match('^(%w+)%s*=%s*(%w+)$'), ('2020-01-02'):match('(%d+)-(%d+)-(%d+)'), ('x'):match('()')
frontier and balance|return ('THE (quick) fox'):find('%f[%a]%a+%f[%A]'), ('f(a(b)c)d'):match('%b()')
class of letters|return ('é1_'):match('%a'), ('é'):match('%w'), ('é'):find('%l')
class of spaces|return ('a\160b'):find('%s'), ('a b'):find('%s')
class of punctuation|return ('a+b'):match('%p'), ('a$b'):match('%p'), ('a<b'):match('%p')
gsub|return ('hello'):gsub('l', 'L'), ('hello'):gsub('l', 'L', 1), ('abc'):gsub('%w', '%0%0'), ('$name'):gsub('%$(%w+)', { name = 'Bob' })
gsub of empty matches|return ('abc'):gsub('', '-'), ('abc'):gsub('%w*', '-'), ('a b'):gsub('x*', '-')
gsub with a function|return ('abc'):gsub('%w', function(c) if c == 'b' then return nil end return c:upper() end)
gsub with a wrong escape|return pcall(string.gsub, 'abc', 'b', '%x')
gmatch|local s = '' for k, v in ('a=1, b=2'):gmatch('(%w+)=(%w+)') do s = s .. k .. v end return s
gmatch with an anchor|local n = 0 for _ in ('aaa'):gmatch('^a') do n = n + 1 end return n
split|local t = {} for w in ('a,b,,c'):gmatch('([^,]*)') do t[#t + 1] = '<' .. w .. '>' end return table.concat(t)
starts and ends|return string.startsWith and string.startsWith('Hello', 'He'), string.endsWith and string.endsWith('Hello', 'lo'), string.contains and string.contains('Hello', 'ell')
unicode sub|return string.unicode and string.unicode('a'), ('日本語'):sub(2, 2)
and or with several values|local function f() return 1, 2 end return select('#', f() or 3), select('#', (f())), select('#', f() and f())
call before nothing|local function f() end return select('#', f()), select('#', 1, f()), select('#', (f()))
nothing in a table|local function f() end return #{ f() }, #{ 1, f() }, tostring(({ f() })[1])
argument of nothing|local function f() end return pcall(tostring, f()), type(pcall(type, f()))
varargs with nil|local function f(...) return select('#', ...), (...) end return f(nil, nil)
varargs in a table|local function f(...) local t = { ... } return #t end return f(1, 2, 3), f()
assignment order|local i, t = 1, {} i, t[i] = i + 1, 20 return i, t[1], t[2]
assignment to a place that the value changes|local log = {} local function f() log[#log + 1] = 'inner' return 'outer' end log[#log + 1] = f() return #log, log[1], log[2]
assignment with a global counter|t, n = {}, 1 function take() n = n + 1 return 'x' end t[n] = take() return n, t[1], t[2]
assignment with a local counter|local t, n = {}, 1 local function take() n = n + 1 return 'x' end t[n] = take() return n, t[1], t[2]
assignment to a field of a table that the value replaces|local a = { x = 0 } local old = a local function f() a = { x = 0 } return 5 end a.x = f() return old.x, a.x
swap|local a, b = 1, 2 a, b = b, a return a, b
local without a value|local a for i = 1, 2 do local b if i == 1 then b = 5 end a = b end return a
closures in a loop|local t = {} for i = 1, 3 do t[i] = function() i = i + 1 return i end end return t[1](), t[1](), t[2]()
closures in while|local t, i = {}, 1 while i <= 3 do local j = i t[i] = function() return j end i = i + 1 end return t[1](), t[3]()
goto continue|local s = '' for i = 1, 4 do if i % 2 == 0 then goto continue end s = s .. i ::continue:: end return s
for with fractions|local n, last = 0 for x = 0, 1, 0.1 do n = n + 1 last = x end return n, last
for backwards|local s = '' for i = 3, 1, -1 do s = s .. i end return s
for with a float start|local s = '' for i = 1.0, 3 do s = s .. i .. ' ' end return s
for changes its variable|local n = 0 for i = 1, 5 do n = n + 1 i = i + 10 end return n
for with step 0|return pcall(load('local n = 0 for i = 1, 3, 0 do n = n + 1 if n > 5 then break end end return n'))
keys|local t = {} t[1] = 'a' t[1.0] = 'b' t['1'] = 'c' t[2 ^ 53] = 'd' return t[1], t['1'], #t, t[9007199254740992]
key of a computed number as text|local t = {} t['slot' .. 4 / 2] = 1 return t.slot2, next(t)
math functions|return math.floor(-3.5), math.ceil(-3.5), math.max(3, 1.5), math.min(3, 1.5), math.abs(-2)
math.log|return math.log(8, 2), math.log(100, 10), math.exp(0)
math.pow and others|return math.pow and math.pow(2, 3), math.log10 and math.log10(100), math.ldexp and math.ldexp(1, 3)
math.random range|local ok = true for i = 1, 1000 do local r = math.random(3) if r < 1 or r > 3 or r ~= math.floor(r) then ok = false end end return ok
math.random of 0|local ok, r = pcall(math.random, 0) return ok, type(r)
bit32|if not bit32 then return 'none' end return bit32.band(-1, 0xFF), bit32.bnot(0), bit32.lshift(1, 31), bit32.rshift(256, 4), bit32.bxor(5, 3)
bit32 beyond 32|if not bit32 then return 'none' end return bit32.lshift(1, 32), bit32.arshift(-8, 1), bit32.lrotate(1, 33), bit32.band(2 ^ 32 + 5, 7)
bit32 of a fraction|if not bit32 then return 'none' end return pcall(bit32.band, 1.5, 3)
integer cast by or|local x = 7 / 2 x = x - x % 1 return x, tostring(x)
eq metamethods|local a = setmetatable({}, { __eq = function() return true end }) local b = setmetatable({}, { __eq = function() return true end }) return a == b, a ~= b, a == {}
eq with one metatable|local m = { __eq = function() return true end } return setmetatable({}, m) == setmetatable({}, m)
lt and le|local m = { __lt = function(a, b) return a.v < b.v end } local a, b = setmetatable({ v = 1 }, m), setmetatable({ v = 2 }, m) return a < b, pcall(function() return a <= b end)
len and unm|local m = setmetatable({ 1, 2 }, { __len = function() return 42 end, __unm = function() return 'neg' end }) return #m, -m, rawlen(m)
concat metamethod|local m = setmetatable({}, { __concat = function(a, b) return type(a) .. type(b) end }) return m .. 'x', 1 .. m
concat of three|local m = setmetatable({}, { __concat = function(a, b) return (type(a) == 'table' and 'T' or a) .. (type(b) == 'table' and 'T' or b) end }) return 'a' .. 'b' .. m, m .. 'a' .. 'b'
call metamethod|local m = setmetatable({}, { __call = function(self, a, b) return a, b end }) return m(1, 2)
index chain|local a = setmetatable({}, { __index = setmetatable({}, { __index = function(_, k) return k .. '!' end }) }) return a.x, rawget(a, 'x')
newindex|local log = {} local t = setmetatable({}, { __newindex = function(t, k, v) rawset(t, k, v * 2) end }) t.a = 1 t.a = 5 return t.a
pairs metamethod|local n = 0 for k, v in pairs(setmetatable({}, { __pairs = function(t) return function(_, k) if not k then return 1, 2 end end, t, nil end })) do n = n + v end return n
ipairs metamethod|local n = 0 for i, v in ipairs(setmetatable({}, { __ipairs = function(t) return function(_, i) if i < 3 then return i + 1, i end end, t, 0 end })) do n = n + 1 end return n
ipairs through index|local n = 0 for i, v in ipairs(setmetatable({}, { __index = function(_, i) if i < 4 then return i end end })) do n = n + 1 end return n
tostring metamethod|return tostring(setmetatable({}, { __tostring = function() return 'me' end }))
metatable field|return getmetatable(setmetatable({}, { __metatable = 'locked' }))
metatable of text|return getmetatable('') ~= nil, ('x').len ~= nil, ('x').y
unm of text|return -'2', -'-3'
not equal types|return 1 == '1', 0 == false, nil == false
pcall|return pcall(function() return 1, 2, 3 end)
pcall of error with a table|local ok, e = pcall(error, { code = 7 }) return ok, type(e), type(e) == 'table' and e.code
error without position|return pcall(error, 'msg', 0)
error with a number|local ok, e = pcall(error, 5) return ok, type(e), e
error with nil|local ok, e = pcall(error) return ok, type(e)
error thrown again|local ok, e = pcall(function() local ok, e = pcall(error, 'a', 0) error(e, 0) end) return e
error position|local ok, e = pcall(function() error('boom') end) return e
runtime error text|local ok, e = pcall(function() local t return t.x end) return e
error text cut by a pattern|local ok, e = pcall(function() error('boom') end) return e:match(':%d+: (.*)$'), e:match('^.*: (.*)$')
assert|return pcall(assert, false, 'why'), select('#', assert(1, 2, 3)), pcall(assert, nil)
assert with a table|local ok, e = pcall(assert, false, { code = 1 }) return ok, type(e)
xpcall|return xpcall(function() error('x', 0) end, function(m) return 'h:' .. m end)
xpcall with arguments|return xpcall(function(a, b) return a + b end, print, 1, 2)
coroutine|local co = coroutine.create(function(a) local b = coroutine.yield(a + 1) return b * 2 end) local _, x = coroutine.resume(co, 1) local _, y = coroutine.resume(co, 10) return x, y, coroutine.status(co)
coroutine that failed|local co = coroutine.create(function() error('x', 0) end) local ok, e = coroutine.resume(co) return ok, e, coroutine.status(co)
coroutine that is dead|local co = coroutine.create(function() end) coroutine.resume(co) return coroutine.resume(co)
coroutine running|local co, main = coroutine.running() return type(co), main
wrap in for|local s = 0 for v in coroutine.wrap(function() for i = 1, 3 do coroutine.yield(i) end end) do s = s + v end return s
wrap past its end|local f = coroutine.wrap(function() return 1 end) f() return pcall(f)
yield across pcall|local co = coroutine.wrap(function() local ok, v = pcall(function() return coroutine.yield(1) + 1 end) return ok, v end) co() return co(5)
os.time of a table|return os.time({ year = 2020, month = 1, day = 1, hour = 12 }), os.time({ year = 2020, month = 1, day = 1, hour = 0 })
os.time without an hour|return os.time({ year = 2020, month = 6, day = 1 })
os.time out of range|return pcall(os.time, { year = 2020, month = 14, day = -3, hour = 1 })
os.date|return os.date('!%Y-%m-%d %H:%M:%S', 86400), os.date('!%A %B %j %p', 0), os.date('!%y %a %b %I', 0)
os.date c x X|return os.date('!%c', 0), os.date('!%x', 0), os.date('!%X', 0)
os.date in local time|return os.date('%Y-%m-%d %H:%M:%S', 86400)
os.date table|local d = os.date('!*t', 86400) return d.year, d.month, d.day, d.hour, d.wday, d.yday, d.isdst
os.difftime|return os.difftime(10, 5)
os.clock and time|return type(os.clock()), os.time() == math.floor(os.time())
load|return load('return 1 + 1')(), load('x x'), loadstring and loadstring('return 2')()
load with env|local e = { y = 5 } return load('return y', 'c', 't', e)(), load('z = 1', 'c', 't', e)(), e.z
load of a dump|local f = load(string.dump(function() return 5 end)) return f and f()
io and os|return type(io), type(os.getenv), type(os.exit), type(os.remove), type(os.tmpname), type(os.time)
io in a condition|if io then return 'writes the file' end return 'skips the file'
names of the library|return type(unpack), type(loadstring), type(math.pow), type(bit32), type(table.move), type(utf8), type(setfenv), type(debug), type(json), type(dynamic)
unpack or table.unpack|local unpack = unpack or table.unpack return unpack({ 1, 2 })
version|return _VERSION, _MOONSHARP and _MOONSHARP.luacompat
json.parse|local t = json.parse('{"a":[1,2.5,null],"b":[],"c":{},"s":"x\\n\\u00e9"}') return t.a[1], t.a[2], json.isnull(t.a[3]), #t.b, t.s
json.parse nested lists|local t = json.parse('[[1,2],[3,4]]') return #t, type(t[1]) == 'table' and #t[1], type(t[2]) == 'table' and t[2][2]
json.serialize|return json.serialize({ x = 1 }), json.serialize({ 1, 2.5, 'a', true }), json.serialize({ a = { 1 } })
json.serialize of a quotient|return json.serialize({ x = 10 / 2 })
json.serialize of an empty table|return json.serialize({})
json.serialize of a removed key|local t = { a = 1, b = 2 } t.b = nil return json.serialize(t)
json.serialize of a mixed table|return json.serialize({ 1, 2, x = 3 })
json.serialize of a list with a hole|return json.serialize({ 1, nil, 3 })
json.serialize of control characters|return json.serialize({ 'a\nb\tc"\\/' })
json.serialize of text|return json.serialize({ 'é' })
dynamic.eval|return dynamic.eval('1 + 2 * 3'), dynamic.eval('2 ^ 3'), dynamic.eval('7 / 2')
tostring of nil and booleans|return tostring(nil), tostring(true), tostring(false)
tostring of a table|return (tostring({}):gsub('%x+$', 'N'))
tostring of a function|return (tostring(print):gsub('%x+$', 'N'))
select from the end|return select(-1, 1, 2, 3), select(2, 'a', 'b')
rawequal rawlen|return rawequal('a', 'a'), rawlen({ 1, 2 }), rawlen('abc')
collectgarbage|return type(collectgarbage('count')), type(collectgarbage())
long text|return [[
x]], [==[a]]b]==]
comments|return 1 --[[ no ]] + 1 -- 5
method on a number text|return ('5'):rep(2) + 1
integer division text|return math.floor(7 / 2) .. '', math.floor(10 / 2) * 2 .. ''
percent text|return math.floor(0.35 * 100) .. '%', 0.35 * 100 .. '%'
rounding|return math.floor(2.5 + 0.5), ('%.0f'):format(0.5), ('%.0f'):format(1.5), ('%.0f'):format(2.5), ('%.2f'):format(1.005), ('%.1f'):format(0.25)
