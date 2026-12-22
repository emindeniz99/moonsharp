-- The variable a runtime error names (ldebug.c, luaG_typeerror and getobjname).
--@@ call global
foo()
--@@ call global with arguments
foo(1, "a", {1, 2}, function() return 1 end, ...)
--@@ call global string value
foo = "s" foo()
--@@ call _ENV field
_ENV.foo()
--@@ call global through a local _ENV
local _ENV = {} foo()
--@@ call global through an _ENV parameter
return (function(_ENV) foo() end)({})
--@@ call global through an upvalue _ENV
local _ENV = {} return (function() foo() end)()
--@@ call local
local x x()
--@@ call parameter
local function f(a, b) return b(a) end f(1)
--@@ call upvalue
local u local function f() u() end f()
--@@ call upvalue two levels up
local u local function f() return function() u() end end f()()
--@@ call field
local t = {} t.x()
--@@ call field of a field
local t = {a = {}} t.a.x()
--@@ call field of a global
t = {} t.x()
--@@ call field with a string key
local t = {} t["x y"]()
--@@ call field with a parenthesized string key
local t = {} t[("x")]()
--@@ call field with a number key
local t = {} t[1]()
--@@ call field with a computed key
local t, k = {}, "x" t[k]()
--@@ call field with a global key
local t = {} t[print]()
--@@ call field with a field key
local t = {y = "x"} t[t.y]()
--@@ call field with an expression key
local t, k = {}, "x" t[k .. "y"]()
--@@ call field with a conditional key
local t, k = {}, true t[k and "y"]()
--@@ call field of a call result
local function f() return {} end f().x()
--@@ call method
local t = {} t:x()
--@@ call method with arguments
local t = {} t:x(1, {}, t.y, function() local a = 1 return a end)
--@@ call method of a field
local t = {a = {}} t.a:x()
--@@ call method of a string
("s"):x()
--@@ call method of a call result
local function f() return {} end f():x()
--@@ call string constant
("x")()
--@@ call number constant
(5)()
--@@ call parenthesized global
(foo)()
--@@ call parenthesized local
local x (x)()
--@@ call call result
local function f() end f()()
--@@ call vararg
local function f(...) (...)() end f(1)
--@@ call and
local a, b = true (a and b)()
--@@ call or
local a, b (a or b)()
--@@ call global after or in an argument
foo(a or 1, b and 2)
--@@ call field of and
local a, b = true, {} (a and b).x()
--@@ call and around a field of and
local q, a, b = true, true, {} (q and (a and b).x)()
--@@ call on the right of and
local a, b = true return a and b()
--@@ call on the right of or
local t = {} return t.a or t.b()
--@@ call global in a condition
if foo() then end
--@@ call global in a while condition
while foo() do end
--@@ call global in a repeat condition
repeat local x = 1 until foo(x)
--@@ call global after a loop
for i = 1, 3 do local x = i end foo()
--@@ call global in a loop
for i = 1, 3 do foo(i) end
--@@ call loop variable
for i = 1, 3 do i() end
--@@ call global in return
return foo()
--@@ call local in return
local x return x()
--@@ call iterator nil
for k in nil do end
--@@ call iterator local
local it for k in it do local x = k end
--@@ call result adjusted
local x = {foo(), 1}
--@@ call in table constructor
local x = {a = 1, 2, 3, b = foo()}
--@@ call table value
local t = {} t()
--@@ call boolean field
local t = {x = true} t.x()
--@@ call coroutine
local c = coroutine.create(print) c()
--@@ call shadowed local
local x = 1 do local x x() end
--@@ call local after its block
do local x = 1 end x()
--@@ call pcall of nil
return pcall(nil)
--@@ call pcall of a local
local x return pcall(x)
--@@ call __index not callable
local t = setmetatable({}, {__index = function() return 1 end}) t.x()
--@@ call __add not callable
local t = setmetatable({}, {__add = 5}) return t + 1
--@@ index global
return foo.x
--@@ index global set
foo.x = 1
--@@ index local
local a return a.x
--@@ index local set
local a a.x = 1
--@@ index local set computed
local a, k = nil, "x" a[k] = 1
--@@ index local computed
local a, k = nil, "x" return a[k]
--@@ index upvalue
local u return (function() return u.x end)()
--@@ index upvalue set
local u return (function() u.x = 1 end)()
--@@ index field
local t = {} return t.a.b
--@@ index field set
local t = {} t.a.b = 1
--@@ index field deep
local t = {a = {b = {}}} return t.a.b.c.d
--@@ index field number key
local t = {} return t[1].b
--@@ index field number key set
local t = {} t[1].b = 5
--@@ index method object
local x x:foo()
--@@ index method object field
local t = {} t.a:foo()
--@@ index method object global
bar:foo()
--@@ index call result
local function f() end return f().x
--@@ index method result
local t = {m = function() end} return t:m().x
--@@ index string constant field
return ("x").y.z
--@@ index number local
local n = 5 return n.x
--@@ index number constant
return (5).x
--@@ index vararg
return (function(...) return (...).x end)(nil)
--@@ index and
local a, b = true return (a and b).x
--@@ index multiple assignment
local t, a = {} t.x.y, a = 1, 2
--@@ index multiple assignment second
local t, u = {} t.x, u.y = 1, 2
--@@ index multiple assignment computed
local t, u, k = {}, nil, "k" t[k], u[k], k = 1, 2, 3
--@@ index multiple assignment with functions
local t, u = {} u.y, t.x = function() return 1 end, function() return t.z.y end
--@@ index function name
function foo.bar() end
--@@ index function name deep
foo = {} function foo.bar.baz() end
--@@ index function method name
local foo function foo:bar() end
--@@ index _ENV of a function
local function f() local _ENV = nil return x end f()
--@@ index _ENV upvalue
local _ENV = nil local function f() return x end f()
--@@ index _ENV chunk
_ENV = nil return x
--@@ index _ENV chunk set
_ENV = nil x = 1
--@@ index through __index number
local t = setmetatable({}, {__index = 5}) return t.x
--@@ index through __newindex number
local t = setmetatable({}, {__newindex = 5}) t.x = 1
--@@ index after a closure argument
local t = {} return t.a(function() return 1 end)
--@@ index in an argument
local t = {} print(1, t.a.b)
--@@ arith global left
return foo + 1
--@@ arith global right
return 1 + foo
--@@ arith local left
local a return a + 1
--@@ arith local right
local a return 1 + a
--@@ arith local local left
local a, b = nil, 1 return a + b
--@@ arith local local right
local a, b = 1 return a + b
--@@ arith local local both
local a, b return a + b
--@@ arith local to itself
local a a = a + 1
--@@ arith field left
local t = {} return t.x + 1
--@@ arith field right
local t = {} return 1 - t.x
--@@ arith field both
local t = {} return t.x * t.y
--@@ arith upvalue
local u return (function() return u / 2 end)()
--@@ arith upvalue assign
local u return (function() u = u + 1 end)()
--@@ arith modulo
local a return 5 % a
--@@ arith power
local a return a ^ 2
--@@ arith nested left
local a return (1 + 2) * a
--@@ arith nested right
local a return a * (1 + 2 * 3)
--@@ arith nested inner
local a, b, c = 1, nil, 2 return a * (c - b)
--@@ arith result
local t = setmetatable({}, {__add = function() end}) return (t + 1) * 2
--@@ arith call results
local function f() end return f() + 1
--@@ arith after a call
local a return tonumber("5") + a
--@@ arith number string and nil
local a return "10" + a
--@@ arith string constant left
return "abc" + 1
--@@ arith string constant right
return 1 + "abc"
--@@ arith string local
local s = "abc" return s + 1
--@@ arith string local and table
local s, t = "abc", {} return s + t
--@@ arith table and string local
local s, t = "abc", {} return t + s
--@@ arith nil constant
return nil + 1
--@@ arith table constructor
return {} + 1
--@@ arith and
local a, b = true return (a and b) + 1
--@@ arith right of and
local a, b = true return 1 + (a and b)
--@@ arith left of and
local a, b, x = true, 1 return x + (a and b)
--@@ arith in and
local a, b = true return a and b + 1
--@@ arith minus local
local a return -a
--@@ arith minus field
local t = {} return -t.x
--@@ arith minus global
return -foo
--@@ arith minus string constant
return -"abc"
--@@ arith minus string local
local s = "abc" return -s
--@@ arith minus call
local function f() end return -f()
--@@ arith in a loop
local t = {1, 2} for i = 1, 3 do local x = t[i] + 1 end
--@@ arith on a comparison
local a, b = 1, 2 return (a <= b) + 1
--@@ arith local then comparison argument
local a, b = 1, 2 return foo + (a > b and 1 or 2)
--@@ arith condition
local a, b if a + 1 < b then end
--@@ concat local left
local a return a .. "x"
--@@ concat local right
local a return "x" .. a
--@@ concat both
local a, b return a .. b
--@@ concat middle
local a = {} return "x" .. a .. "y"
--@@ concat last
local a = {} return "x" .. "y" .. a
--@@ concat first
local a return a .. "x" .. "y"
--@@ concat field
local t = {} return "x" .. t.y
--@@ concat global
return "x" .. foo .. "y"
--@@ concat upvalue
local u return (function() return u .. "" end)()
--@@ concat boolean
local b = true return "x" .. b
--@@ concat number and nil
local n return 1 .. n
--@@ concat call
local function f() end return "x" .. f()
--@@ length local
local a return #a
--@@ length global
return #foo
--@@ length field
local t = {} return #t.x
--@@ length upvalue
local u return (function() return #u end)()
--@@ length number
local n = 5 return #n
--@@ length constant
return #5
--@@ length and
local a, b = true return #(a and b)
--@@ compare locals
local a, b return a < b
--@@ compare local with number
local a return a < 1
--@@ compare field
local t = {} return t.x >= 1
--@@ name with a format character
local t = {} t["{0} %s"]()
--@@ long name
local t = {} t[("k"):rep(3)]()
--@@ sort comparator
return table.sort({3, 2, 1}, function(a, b) return a.x < b end)
--@@ gsub callback
return (string.gsub("abc", "b", function(c) return c.x.y end))
--@@ nested functions in a call
local t = {} t.a(function() if t then return 1 end return 2 end, function(...) return ... end).b()
--@@ function returned with and
local t = {} return t.f(t.g and function() return t.h or 1 end or 2)
