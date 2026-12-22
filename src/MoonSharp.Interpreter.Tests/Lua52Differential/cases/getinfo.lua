-- debug.getinfo as Lua 5.2 answers it (lua 5.2.4, ldblib.c db_getinfo and ldebug.c auxgetinfo).
--@@ function no parameters
local function show(i) if not i then return "none" end return i.source, i.short_src, i.what, i.linedefined, i.lastlinedefined, i.currentline, i.name, i.namewhat, i.nups, i.nparams, i.isvararg, type(i.func) end
return show(debug.getinfo(function() end))
--@@ function two parameters
local function show(i) if not i then return "none" end return i.source, i.short_src, i.what, i.linedefined, i.lastlinedefined, i.currentline, i.name, i.namewhat, i.nups, i.nparams, i.isvararg, type(i.func) end
return show(debug.getinfo(function(a, b) end))
--@@ function varargs
local function show(i) if not i then return "none" end return i.source, i.short_src, i.what, i.linedefined, i.lastlinedefined, i.currentline, i.name, i.namewhat, i.nups, i.nparams, i.isvararg, type(i.func) end
return show(debug.getinfo(function(a, ...) end))
--@@ function only varargs
local function show(i) if not i then return "none" end return i.source, i.short_src, i.what, i.linedefined, i.lastlinedefined, i.currentline, i.name, i.namewhat, i.nups, i.nparams, i.isvararg, type(i.func) end
return show(debug.getinfo(function(...) return ... end))
--@@ function over lines
local function show(i) if not i then return "none" end return i.source, i.short_src, i.what, i.linedefined, i.lastlinedefined, i.currentline, i.name, i.namewhat, i.nups, i.nparams, i.isvararg, type(i.func) end
local function f(a)
  local g = function(x, y, z) return x end
  return g
end
return show(debug.getinfo(f))
--@@ function inside one
local function show(i) if not i then return "none" end return i.source, i.short_src, i.what, i.linedefined, i.lastlinedefined, i.currentline, i.name, i.namewhat, i.nups, i.nparams, i.isvararg, type(i.func) end
local function f(a)
  return function(x, y, z)
    return a
  end
end
return show(debug.getinfo(f()))
--@@ function method
local function show(i) if not i then return "none" end return i.source, i.short_src, i.what, i.linedefined, i.lastlinedefined, i.currentline, i.name, i.namewhat, i.nups, i.nparams, i.isvararg, type(i.func) end
local t = {} function t:m(a) return self end return show(debug.getinfo(t.m))
--@@ function upvalues
local function show(i) if not i then return "none" end return i.source, i.short_src, i.what, i.linedefined, i.lastlinedefined, i.currentline, i.name, i.namewhat, i.nups, i.nparams, i.isvararg, type(i.func) end
local a, b = 1, 2 return show(debug.getinfo(function() return a + b end))
--@@ function global access
local function show(i) if not i then return "none" end return i.source, i.short_src, i.what, i.linedefined, i.lastlinedefined, i.currentline, i.name, i.namewhat, i.nups, i.nparams, i.isvararg, type(i.func) end
return show(debug.getinfo(function() return print end))
--@@ function C
local function show(i) if not i then return "none" end return i.source, i.short_src, i.what, i.linedefined, i.lastlinedefined, i.currentline, i.name, i.namewhat, i.nups, i.nparams, i.isvararg, type(i.func) end
return show(debug.getinfo(string.rep))
--@@ function C itself
local function show(i) if not i then return "none" end return i.source, i.short_src, i.what, i.linedefined, i.lastlinedefined, i.currentline, i.name, i.namewhat, i.nups, i.nparams, i.isvararg, type(i.func) end
return show(debug.getinfo(debug.getinfo))
--@@ function chunk
local function show(i) if not i then return "none" end return i.source, i.short_src, i.what, i.linedefined, i.lastlinedefined, i.currentline, i.name, i.namewhat, i.nups, i.nparams, i.isvararg, type(i.func) end
return show(debug.getinfo(load("local x\nreturn 2", "=other")))
--@@ function chunk of a file name
local function show(i) if not i then return "none" end return i.source, i.short_src, i.what, i.linedefined, i.lastlinedefined, i.currentline, i.name, i.namewhat, i.nups, i.nparams, i.isvararg, type(i.func) end
return show(debug.getinfo(load("return 1", "@dir/file.lua")))
--@@ function in a chunk
local function show(i) if not i then return "none" end return i.source, i.short_src, i.what, i.linedefined, i.lastlinedefined, i.currentline, i.name, i.namewhat, i.nups, i.nparams, i.isvararg, type(i.func) end
return show(debug.getinfo(load("\n\nreturn function(a) end", "=other")()))
--@@ func is the function
local function f() end return debug.getinfo(f).func == f, debug.getinfo(f, "f").func == f, debug.getinfo(print).func == print
--@@ func of a level
local function f() return debug.getinfo(1, "f").func end return f() == f, (f() == print)
--@@ func of level 0
local i = debug.getinfo(0, "f") return i.func == debug.getinfo
--@@ level 0
local function show(i) if not i then return "none" end return i.source, i.short_src, i.what, i.linedefined, i.lastlinedefined, i.currentline, i.name, i.namewhat, i.nups, i.nparams, i.isvararg, type(i.func) end
local i = debug.getinfo(0) return show(i)
--@@ level 1 main
local function show(i) if not i then return "none" end return i.source, i.short_src, i.what, i.linedefined, i.lastlinedefined, i.currentline, i.name, i.namewhat, i.nups, i.nparams, i.isvararg, type(i.func) end
local i = debug.getinfo(1) return show(i)
--@@ level 1 local
local function show(i) if not i then return "none" end return i.source, i.short_src, i.what, i.linedefined, i.lastlinedefined, i.currentline, i.name, i.namewhat, i.nups, i.nparams, i.isvararg, type(i.func) end
local function f(a) local i = debug.getinfo(1) return i end local i = f() return show(i)
--@@ level 1 global
local function show(i) if not i then return "none" end return i.source, i.short_src, i.what, i.linedefined, i.lastlinedefined, i.currentline, i.name, i.namewhat, i.nups, i.nparams, i.isvararg, type(i.func) end
function g(a) local i = debug.getinfo(1) return i end local i = g() return show(i)
--@@ level 1 field
local function show(i) if not i then return "none" end return i.source, i.short_src, i.what, i.linedefined, i.lastlinedefined, i.currentline, i.name, i.namewhat, i.nups, i.nparams, i.isvararg, type(i.func) end
local t = {} function t.x(a) local i = debug.getinfo(1) return i end local i = t.x() return show(i)
--@@ level 1 field of a field
local function show(i) if not i then return "none" end return i.source, i.short_src, i.what, i.linedefined, i.lastlinedefined, i.currentline, i.name, i.namewhat, i.nups, i.nparams, i.isvararg, type(i.func) end
local t = {t = {}} function t.t.x(a) local i = debug.getinfo(1) return i end local i = t.t.x(1, 2) return show(i)
--@@ level 1 computed field
local function show(i) if not i then return "none" end return i.source, i.short_src, i.what, i.linedefined, i.lastlinedefined, i.currentline, i.name, i.namewhat, i.nups, i.nparams, i.isvararg, type(i.func) end
local t = {} t[1] = function(a) local i = debug.getinfo(1) return i end local i = t[1](1, 2) return show(i)
--@@ level 1 method
local function show(i) if not i then return "none" end return i.source, i.short_src, i.what, i.linedefined, i.lastlinedefined, i.currentline, i.name, i.namewhat, i.nups, i.nparams, i.isvararg, type(i.func) end
local t = {} function t:x(a) local i = debug.getinfo(1) return i end local i = t:x() return show(i)
--@@ level 1 upvalue
local function show(i) if not i then return "none" end return i.source, i.short_src, i.what, i.linedefined, i.lastlinedefined, i.currentline, i.name, i.namewhat, i.nups, i.nparams, i.isvararg, type(i.func) end
local function f() local i = debug.getinfo(1) return i end local function g() local i = f() return i end local i = g() return show(i)
--@@ level 1 function expression
local function show(i) if not i then return "none" end return i.source, i.short_src, i.what, i.linedefined, i.lastlinedefined, i.currentline, i.name, i.namewhat, i.nups, i.nparams, i.isvararg, type(i.func) end
local i = (function() local i = debug.getinfo(1) return i end)() return show(i)
--@@ level 1 call of a call
local function show(i) if not i then return "none" end return i.source, i.short_src, i.what, i.linedefined, i.lastlinedefined, i.currentline, i.name, i.namewhat, i.nups, i.nparams, i.isvararg, type(i.func) end
local function f() return function() local i = debug.getinfo(1) return i end end local i = f()() return show(i)
--@@ level 1 and or
local function show(i) if not i then return "none" end return i.source, i.short_src, i.what, i.linedefined, i.lastlinedefined, i.currentline, i.name, i.namewhat, i.nups, i.nparams, i.isvararg, type(i.func) end
local f = function() local i = debug.getinfo(1) return i end local g local i = (g or f)() return show(i)
--@@ level 1 with call arguments
local function show(i) if not i then return "none" end return i.source, i.short_src, i.what, i.linedefined, i.lastlinedefined, i.currentline, i.name, i.namewhat, i.nups, i.nparams, i.isvararg, type(i.func) end
local function f() local i = debug.getinfo(1) return i end local i = f(tostring(1), {1, 2}, function() end, ...) return show(i)
--@@ level 2
local function show(i) if not i then return "none" end return i.source, i.short_src, i.what, i.linedefined, i.lastlinedefined, i.currentline, i.name, i.namewhat, i.nups, i.nparams, i.isvararg, type(i.func) end
local function f()
  local i = debug.getinfo(2)
  return i
end
local function g(x)
  local i = f()
  return i
end
local i = g()
return show(i)
--@@ level 3 main
local function show(i) if not i then return "none" end return i.source, i.short_src, i.what, i.linedefined, i.lastlinedefined, i.currentline, i.name, i.namewhat, i.nups, i.nparams, i.isvararg, type(i.func) end
local function f()
  local i = debug.getinfo(3)
  return i
end
local function g(x)
  local i = f()
  return i
end
local i = g()
return show(i)
--@@ the level below the chunk is pcall
local i = debug.getinfo(2) return i.what, i.short_src, i.currentline, i.nups, i.nparams, i.isvararg, i.linedefined
--@@ level past the end
return debug.getinfo(1000)
--@@ negative level
return debug.getinfo(-1)
--@@ numeric string level
return debug.getinfo("1", "l").currentline
--@@ currentline
local a = debug.getinfo(1, "l").currentline
local b = debug.getinfo(1, "l").currentline

return a, b, debug.getinfo(1, "l").currentline
--@@ currentline in a condition
local n = 0
if
  debug.getinfo(1, "l").currentline == 3 then n = 1 end
return n
--@@ currentline in a loop
local n = 0
for i = 1, 3 do
  n = n + debug.getinfo(1, "l").currentline
end
return n
--@@ currentline in a table
local t = {
  debug.getinfo(1, "l").currentline,
  debug.getinfo(1, "l").currentline,
}
return t[1], t[2]
--@@ currentline of a call over lines
local function f() local i = debug.getinfo(2, "l") return i.currentline end
local a = f(
  1,
  2)
return a
--@@ currentline of a function argument
return debug.getinfo(print, "l").currentline
--@@ traceback with getinfo
local function where() local i = debug.getinfo(2, "Sl") return i.short_src .. ":" .. i.currentline end
local a = where()
local b = where()
return a, b
--@@ metamethod index
local n, w local function f(...) local i = debug.getinfo(1, "n") n, w = i.name, i.namewhat return 1 end local o = setmetatable({}, {__index = f, __newindex = f, __eq = f, __lt = f, __le = f, __add = f, __sub = f, __mul = f, __div = f, __mod = f, __pow = f, __unm = f, __len = f, __concat = f, __call = f}) local p = setmetatable({}, getmetatable(o)) local x = o.x return n, w
--@@ metamethod index computed
local n, w local function f(...) local i = debug.getinfo(1, "n") n, w = i.name, i.namewhat return 1 end local o = setmetatable({}, {__index = f, __newindex = f, __eq = f, __lt = f, __le = f, __add = f, __sub = f, __mul = f, __div = f, __mod = f, __pow = f, __unm = f, __len = f, __concat = f, __call = f}) local p = setmetatable({}, getmetatable(o)) local x = o[p] return n, w
--@@ metamethod index method
local n, w local function f(...) local i = debug.getinfo(1, "n") n, w = i.name, i.namewhat return 1 end local o = setmetatable({}, {__index = f, __newindex = f, __eq = f, __lt = f, __le = f, __add = f, __sub = f, __mul = f, __div = f, __mod = f, __pow = f, __unm = f, __len = f, __concat = f, __call = f}) local p = setmetatable({}, getmetatable(o)) pcall(function() o:x() end) return n, w
--@@ metamethod newindex
local n, w local function f(...) local i = debug.getinfo(1, "n") n, w = i.name, i.namewhat return 1 end local o = setmetatable({}, {__index = f, __newindex = f, __eq = f, __lt = f, __le = f, __add = f, __sub = f, __mul = f, __div = f, __mod = f, __pow = f, __unm = f, __len = f, __concat = f, __call = f}) local p = setmetatable({}, getmetatable(o)) o.x = 1 return n, w
--@@ metamethod newindex computed
local n, w local function f(...) local i = debug.getinfo(1, "n") n, w = i.name, i.namewhat return 1 end local o = setmetatable({}, {__index = f, __newindex = f, __eq = f, __lt = f, __le = f, __add = f, __sub = f, __mul = f, __div = f, __mod = f, __pow = f, __unm = f, __len = f, __concat = f, __call = f}) local p = setmetatable({}, getmetatable(o)) o[p] = 1 return n, w
--@@ metamethod eq
local n, w local function f(...) local i = debug.getinfo(1, "n") n, w = i.name, i.namewhat return 1 end local o = setmetatable({}, {__index = f, __newindex = f, __eq = f, __lt = f, __le = f, __add = f, __sub = f, __mul = f, __div = f, __mod = f, __pow = f, __unm = f, __len = f, __concat = f, __call = f}) local p = setmetatable({}, getmetatable(o)) local x = o == p return n, w
--@@ metamethod ne
local n, w local function f(...) local i = debug.getinfo(1, "n") n, w = i.name, i.namewhat return 1 end local o = setmetatable({}, {__index = f, __newindex = f, __eq = f, __lt = f, __le = f, __add = f, __sub = f, __mul = f, __div = f, __mod = f, __pow = f, __unm = f, __len = f, __concat = f, __call = f}) local p = setmetatable({}, getmetatable(o)) local x = o ~= p return n, w
--@@ metamethod lt
local n, w local function f(...) local i = debug.getinfo(1, "n") n, w = i.name, i.namewhat return 1 end local o = setmetatable({}, {__index = f, __newindex = f, __eq = f, __lt = f, __le = f, __add = f, __sub = f, __mul = f, __div = f, __mod = f, __pow = f, __unm = f, __len = f, __concat = f, __call = f}) local p = setmetatable({}, getmetatable(o)) local x = o < p return n, w
--@@ metamethod gt
local n, w local function f(...) local i = debug.getinfo(1, "n") n, w = i.name, i.namewhat return 1 end local o = setmetatable({}, {__index = f, __newindex = f, __eq = f, __lt = f, __le = f, __add = f, __sub = f, __mul = f, __div = f, __mod = f, __pow = f, __unm = f, __len = f, __concat = f, __call = f}) local p = setmetatable({}, getmetatable(o)) local x = o > p return n, w
--@@ metamethod le
local n, w local function f(...) local i = debug.getinfo(1, "n") n, w = i.name, i.namewhat return 1 end local o = setmetatable({}, {__index = f, __newindex = f, __eq = f, __lt = f, __le = f, __add = f, __sub = f, __mul = f, __div = f, __mod = f, __pow = f, __unm = f, __len = f, __concat = f, __call = f}) local p = setmetatable({}, getmetatable(o)) local x = o <= p return n, w
--@@ metamethod ge
local n, w local function f(...) local i = debug.getinfo(1, "n") n, w = i.name, i.namewhat return 1 end local o = setmetatable({}, {__index = f, __newindex = f, __eq = f, __lt = f, __le = f, __add = f, __sub = f, __mul = f, __div = f, __mod = f, __pow = f, __unm = f, __len = f, __concat = f, __call = f}) local p = setmetatable({}, getmetatable(o)) local x = o >= p return n, w
--@@ metamethod if lt
local n, w local function f(...) local i = debug.getinfo(1, "n") n, w = i.name, i.namewhat return 1 end local o = setmetatable({}, {__index = f, __newindex = f, __eq = f, __lt = f, __le = f, __add = f, __sub = f, __mul = f, __div = f, __mod = f, __pow = f, __unm = f, __len = f, __concat = f, __call = f}) local p = setmetatable({}, getmetatable(o)) if o < p then end return n, w
--@@ metamethod if eq
local n, w local function f(...) local i = debug.getinfo(1, "n") n, w = i.name, i.namewhat return 1 end local o = setmetatable({}, {__index = f, __newindex = f, __eq = f, __lt = f, __le = f, __add = f, __sub = f, __mul = f, __div = f, __mod = f, __pow = f, __unm = f, __len = f, __concat = f, __call = f}) local p = setmetatable({}, getmetatable(o)) if o == p then end return n, w
--@@ metamethod if ne
local n, w local function f(...) local i = debug.getinfo(1, "n") n, w = i.name, i.namewhat return 1 end local o = setmetatable({}, {__index = f, __newindex = f, __eq = f, __lt = f, __le = f, __add = f, __sub = f, __mul = f, __div = f, __mod = f, __pow = f, __unm = f, __len = f, __concat = f, __call = f}) local p = setmetatable({}, getmetatable(o)) if o ~= p then end return n, w
--@@ metamethod if gt
local n, w local function f(...) local i = debug.getinfo(1, "n") n, w = i.name, i.namewhat return 1 end local o = setmetatable({}, {__index = f, __newindex = f, __eq = f, __lt = f, __le = f, __add = f, __sub = f, __mul = f, __div = f, __mod = f, __pow = f, __unm = f, __len = f, __concat = f, __call = f}) local p = setmetatable({}, getmetatable(o)) if o > p then end return n, w
--@@ metamethod if le
local n, w local function f(...) local i = debug.getinfo(1, "n") n, w = i.name, i.namewhat return 1 end local o = setmetatable({}, {__index = f, __newindex = f, __eq = f, __lt = f, __le = f, __add = f, __sub = f, __mul = f, __div = f, __mod = f, __pow = f, __unm = f, __len = f, __concat = f, __call = f}) local p = setmetatable({}, getmetatable(o)) if o <= p then end return n, w
--@@ metamethod if ge field
local n, w local function f(...) local i = debug.getinfo(1, "n") n, w = i.name, i.namewhat return 1 end local o = setmetatable({}, {__index = f, __newindex = f, __eq = f, __lt = f, __le = f, __add = f, __sub = f, __mul = f, __div = f, __mod = f, __pow = f, __unm = f, __len = f, __concat = f, __call = f}) local p = setmetatable({}, getmetatable(o)) local t = {p = p} if o >= t.p then end return n, w
--@@ metamethod add
local n, w local function f(...) local i = debug.getinfo(1, "n") n, w = i.name, i.namewhat return 1 end local o = setmetatable({}, {__index = f, __newindex = f, __eq = f, __lt = f, __le = f, __add = f, __sub = f, __mul = f, __div = f, __mod = f, __pow = f, __unm = f, __len = f, __concat = f, __call = f}) local p = setmetatable({}, getmetatable(o)) local x = o + 1 return n, w
--@@ metamethod add local
local n, w local function f(...) local i = debug.getinfo(1, "n") n, w = i.name, i.namewhat return 1 end local o = setmetatable({}, {__index = f, __newindex = f, __eq = f, __lt = f, __le = f, __add = f, __sub = f, __mul = f, __div = f, __mod = f, __pow = f, __unm = f, __len = f, __concat = f, __call = f}) local p = setmetatable({}, getmetatable(o)) local y = 1 local x = o + y return n, w
--@@ metamethod add assigned
local n, w local function f(...) local i = debug.getinfo(1, "n") n, w = i.name, i.namewhat return 1 end local o = setmetatable({}, {__index = f, __newindex = f, __eq = f, __lt = f, __le = f, __add = f, __sub = f, __mul = f, __div = f, __mod = f, __pow = f, __unm = f, __len = f, __concat = f, __call = f}) local p = setmetatable({}, getmetatable(o)) local y = 1 y = o + y return n, w
--@@ metamethod sub
local n, w local function f(...) local i = debug.getinfo(1, "n") n, w = i.name, i.namewhat return 1 end local o = setmetatable({}, {__index = f, __newindex = f, __eq = f, __lt = f, __le = f, __add = f, __sub = f, __mul = f, __div = f, __mod = f, __pow = f, __unm = f, __len = f, __concat = f, __call = f}) local p = setmetatable({}, getmetatable(o)) local x = 1 - o return n, w
--@@ metamethod mul
local n, w local function f(...) local i = debug.getinfo(1, "n") n, w = i.name, i.namewhat return 1 end local o = setmetatable({}, {__index = f, __newindex = f, __eq = f, __lt = f, __le = f, __add = f, __sub = f, __mul = f, __div = f, __mod = f, __pow = f, __unm = f, __len = f, __concat = f, __call = f}) local p = setmetatable({}, getmetatable(o)) local x = o * p return n, w
--@@ metamethod div
local n, w local function f(...) local i = debug.getinfo(1, "n") n, w = i.name, i.namewhat return 1 end local o = setmetatable({}, {__index = f, __newindex = f, __eq = f, __lt = f, __le = f, __add = f, __sub = f, __mul = f, __div = f, __mod = f, __pow = f, __unm = f, __len = f, __concat = f, __call = f}) local p = setmetatable({}, getmetatable(o)) local x = o / 2 return n, w
--@@ metamethod mod
local n, w local function f(...) local i = debug.getinfo(1, "n") n, w = i.name, i.namewhat return 1 end local o = setmetatable({}, {__index = f, __newindex = f, __eq = f, __lt = f, __le = f, __add = f, __sub = f, __mul = f, __div = f, __mod = f, __pow = f, __unm = f, __len = f, __concat = f, __call = f}) local p = setmetatable({}, getmetatable(o)) local x = o % 2 return n, w
--@@ metamethod pow
local n, w local function f(...) local i = debug.getinfo(1, "n") n, w = i.name, i.namewhat return 1 end local o = setmetatable({}, {__index = f, __newindex = f, __eq = f, __lt = f, __le = f, __add = f, __sub = f, __mul = f, __div = f, __mod = f, __pow = f, __unm = f, __len = f, __concat = f, __call = f}) local p = setmetatable({}, getmetatable(o)) local x = o ^ 2 return n, w
--@@ metamethod unm
local n, w local function f(...) local i = debug.getinfo(1, "n") n, w = i.name, i.namewhat return 1 end local o = setmetatable({}, {__index = f, __newindex = f, __eq = f, __lt = f, __le = f, __add = f, __sub = f, __mul = f, __div = f, __mod = f, __pow = f, __unm = f, __len = f, __concat = f, __call = f}) local p = setmetatable({}, getmetatable(o)) local x = -o return n, w
--@@ metamethod len
local n, w local function f(...) local i = debug.getinfo(1, "n") n, w = i.name, i.namewhat return 1 end local o = setmetatable({}, {__index = f, __newindex = f, __eq = f, __lt = f, __le = f, __add = f, __sub = f, __mul = f, __div = f, __mod = f, __pow = f, __unm = f, __len = f, __concat = f, __call = f}) local p = setmetatable({}, getmetatable(o)) local x = #o return n, w
--@@ metamethod concat
local n, w local function f(...) local i = debug.getinfo(1, "n") n, w = i.name, i.namewhat return 1 end local o = setmetatable({}, {__index = f, __newindex = f, __eq = f, __lt = f, __le = f, __add = f, __sub = f, __mul = f, __div = f, __mod = f, __pow = f, __unm = f, __len = f, __concat = f, __call = f}) local p = setmetatable({}, getmetatable(o)) local x = o .. "a" return n, w
--@@ metamethod concat right
local n, w local function f(...) local i = debug.getinfo(1, "n") n, w = i.name, i.namewhat return 1 end local o = setmetatable({}, {__index = f, __newindex = f, __eq = f, __lt = f, __le = f, __add = f, __sub = f, __mul = f, __div = f, __mod = f, __pow = f, __unm = f, __len = f, __concat = f, __call = f}) local p = setmetatable({}, getmetatable(o)) local x = "a" .. o return n, w
--@@ metamethod call
local n, w local function f(...) local i = debug.getinfo(1, "n") n, w = i.name, i.namewhat return 1 end local o = setmetatable({}, {__index = f, __newindex = f, __eq = f, __lt = f, __le = f, __add = f, __sub = f, __mul = f, __div = f, __mod = f, __pow = f, __unm = f, __len = f, __concat = f, __call = f}) local p = setmetatable({}, getmetatable(o)) o() return n, w
--@@ metamethod call field
local n, w local function f(...) local i = debug.getinfo(1, "n") n, w = i.name, i.namewhat return 1 end local o = setmetatable({}, {__index = f, __newindex = f, __eq = f, __lt = f, __le = f, __add = f, __sub = f, __mul = f, __div = f, __mod = f, __pow = f, __unm = f, __len = f, __concat = f, __call = f}) local p = setmetatable({}, getmetatable(o)) local t = {o = o} t.o() return n, w
--@@ for iterator
local n, w for x in function() local i = debug.getinfo(1, "n") n, w = i.name, i.namewhat end do end return n, w
--@@ for iterator second level
local n, w local function it() local function f() local i = debug.getinfo(2, "n") n, w = i.name, i.namewhat end f() end for x in it do end return n, w
--@@ called by pcall
local n, w pcall(function() local i = debug.getinfo(1, "n") n, w = i.name, i.namewhat end) return n, w
--@@ pcall level
local a, b, c, d pcall(function() local i = debug.getinfo(2, "nSl") a, b, c, d = i.name, i.namewhat, i.what, i.currentline end) return a, b, c, d
--@@ below pcall
local a, b
pcall(function()
  local i = debug.getinfo(3, "Sl") a, b = i.what, i.currentline end)
return a, b
--@@ xpcall level
local a, b, c xpcall(function() local i = debug.getinfo(2, "nS") a, b, c = i.name, i.namewhat, i.what end, print) return a, b, c
--@@ pcall of getinfo
local ok, i = pcall(debug.getinfo, 1, "nS") return ok, i.name, i.namewhat, i.what
--@@ pcall of getinfo level 2
local ok, i = pcall(debug.getinfo, 2, "Sl") return ok, i.what, i.currentline
--@@ called by gsub
local n, w ("x"):gsub("x", function() local i = debug.getinfo(1, "n") n, w = i.name, i.namewhat end) return n, w
--@@ gsub level
local n, w, h ("x"):gsub("x", function() local i = debug.getinfo(2, "nS") n, w, h = i.name, i.namewhat, i.what end) return n, w, h
--@@ below gsub
local w, l
;("x"):gsub("x", function() local i = debug.getinfo(3, "Sl") w, l = i.what, i.currentline end)
return w, l
--@@ called by sort
local n, w, h table.sort({2, 1}, function(a, b) local i = debug.getinfo(2, "nS") n, w, h = i.name, i.namewhat, i.what return a < b end) return n, w, h
--@@ called by tostring
local n, w, h, m local o = setmetatable({}, {__tostring = function() local i = debug.getinfo(2, "nS") n, w, h = i.name, i.namewhat, i.what m = debug.getinfo(1, "n").namewhat return "s" end}) local s = tostring(o) return n, w, h, m
--@@ message handler
local a, b
xpcall(function()
  local x = nil + 1
end, function(m) local i = debug.getinfo(2, "Sl") a, b = i.what, i.currentline end)
return a, b
--@@ message handler of error()
local a, b, c
xpcall(function()
  error("x")
end, function(m) local i = debug.getinfo(2, "nS") a, b, c = i.name, i.namewhat, i.what end)
return a, b, c
--@@ message handler below error()
local a, b
xpcall(function()
  error("x")
end, function(m) local i = debug.getinfo(3, "Sl") a, b = i.what, i.currentline end)
return a, b
--@@ coroutine own levels
local co = coroutine.wrap(function() local a = debug.getinfo(1, "S").what local b = debug.getinfo(2) return a, b end) return co()
--@@ coroutine body has no name
local co = coroutine.wrap(function() return debug.getinfo(1, "n").namewhat, debug.getinfo(1, "n").name end) return co()
--@@ coroutine not started
return debug.getinfo(coroutine.create(function() end), 0)
--@@ coroutine finished
local co = coroutine.create(function() end) coroutine.resume(co) return debug.getinfo(co, 0)
--@@ coroutine suspended levels
local function f(co) local r = {} for l = 0, 5 do local i = debug.getinfo(co, l, "Sln") if not i then break end if i.what ~= "C" then r[#r + 1] = i.what .. i.currentline .. (i.name or "-") .. i.namewhat end end return table.concat(r, " ") end
local co = coroutine.create(function()
  local function g()
    coroutine.yield()
  end
  g()
end)
coroutine.resume(co)
return f(co)
--@@ coroutine dead by error
local co = coroutine.create(function()
  local function g()
    error("x")
  end
  g()
end)
coroutine.resume(co)
local r = {} for l = 0, 5 do local i = debug.getinfo(co, l, "Sln") if not i then break end if i.what ~= "C" then r[#r + 1] = i.what .. i.currentline .. (i.name or "-") .. i.namewhat end end return table.concat(r, " ")
--@@ coroutine that resumed this one
local co co = coroutine.create(function()
  local r coroutine.wrap(function() r = {debug.getinfo(co, 0, "Sn"), debug.getinfo(co, 1, "Sl")} end)()
  return r[1].what, r[2].what, r[2].currentline end) local ok, a, b, c = coroutine.resume(co) return a, b, c
--@@ coroutine and a function
local co = coroutine.create(print) local i = debug.getinfo(co, function(a, b) end, "u") return i.nparams, i.isvararg
--@@ what S
local r = {} for k in pairs(debug.getinfo(1, "S")) do r[#r + 1] = k end table.sort(r) return table.concat(r, " ")
--@@ what l
local r = {} for k in pairs(debug.getinfo(1, "l")) do r[#r + 1] = k end table.sort(r) return table.concat(r, " ")
--@@ what n
local function f() local r = {} for k in pairs(debug.getinfo(1, "n")) do r[#r + 1] = k end table.sort(r) return table.concat(r, " ") end local s = f() return s
--@@ what u
local r = {} for k in pairs(debug.getinfo(1, "u")) do r[#r + 1] = k end table.sort(r) return table.concat(r, " ")
--@@ what t
local r = {} for k in pairs(debug.getinfo(1, "t")) do r[#r + 1] = k end table.sort(r) return table.concat(r, " ")
--@@ what f
local r = {} for k in pairs(debug.getinfo(1, "f")) do r[#r + 1] = k end table.sort(r) return table.concat(r, " ")
--@@ what default
local function f() local r = {} for k in pairs(debug.getinfo(1)) do r[#r + 1] = k end table.sort(r) return table.concat(r, " ") end local s = f() return s
--@@ what empty
return next(debug.getinfo(1, ""))
--@@ activelines
return type(debug.getinfo(1, "L").activelines)
--@@ istailcall
local function f() return debug.getinfo(1, "t").istailcall end local a = f() return a
--@@ istailcall of a tail call
local function f() local i = debug.getinfo(1, "tn") return i end local function g() return f() end local i = g() return i.istailcall, i.name, i.namewhat
--@@ caller of a tail call
local function f() local i = debug.getinfo(2, "S") return i end local function g() return f() end local i = g() return i.what
--@@ bad option
debug.getinfo(1, "X")
--@@ bad option after good ones
debug.getinfo(1, "SlX")
--@@ bad option with a thread
debug.getinfo(coroutine.create(print), print, "X")
--@@ no argument
debug.getinfo()
--@@ bad level nil
debug.getinfo(nil)
--@@ bad level string
debug.getinfo("bad")
--@@ bad level table
debug.getinfo({})
--@@ bad level with a thread
debug.getinfo(coroutine.create(print), "bad")
--@@ bad what
debug.getinfo(1, {})
