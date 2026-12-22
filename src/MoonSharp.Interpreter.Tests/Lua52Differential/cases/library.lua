--@@ pairs values
local t = {} local f, s, i = pairs(t) return type(f), s == t, i, select("#", pairs(t))
--@@ pairs of nil names pairs
local ok, e = pcall(function() for k in pairs(nil) do end end) return (e:gsub("^[^ ]* ", ""))
--@@ pairs without argument
local ok, e = pcall(function() pairs() end) return (e:gsub("^[^ ]* ", ""))
--@@ ipairs of a string names ipairs
local ok, e = pcall(function() for i in ipairs("abc") do end end) return (e:gsub("^[^ ]* ", ""))
--@@ __pairs gets the table alone
local n local t = setmetatable({}, {__pairs = function(...) n = select("#", ...) end}) local c = select("#", pairs(t, 1, 2)) return n, c
--@@ __pairs with one result
local t = setmetatable({}, {__pairs = function() return next end}) return select("#", pairs(t))
--@@ __pairs through pcall
local t = setmetatable({}, {__pairs = function() return 1, 2, 3, 4 end}) return pcall(pairs, t)
--@@ __ipairs result count
local t = setmetatable({}, {__ipairs = function() return 1, 2, 3, 4 end}) return ipairs(t)
--@@ tostring gives the first result of __tostring
local t = setmetatable({}, {__tostring = function() return true, 2 end}) return tostring(t)
--@@ tostring gives a table __tostring returns
local r = {} return tostring(setmetatable({}, {__tostring = function() return r end})) == r
--@@ tostring through pcall
return pcall(tostring, setmetatable({}, {__tostring = function() end}))
--@@ print takes a number from __tostring
return (pcall(print, setmetatable({}, {__tostring = function() return 1 end})))
--@@ print of a boolean from __tostring
return pcall(print, setmetatable({}, {__tostring = function() return true end}))
--@@ messages name the function as called
local t = {} local function m(f, ...) return (select(2, pcall(f, ...)):gsub("^[^ ]* ", "")) end
return m(function() table.insert(nil, 1) end), m(function() table.remove(5) end), m(function() table.insert({}, {}, 1) end)
--@@ messages of optional arguments
local function m(f, ...) return (select(2, pcall(f, ...)):gsub("^[^ ]* ", "")) end
return m(function() table.sort({}, 1) end), m(function() table.concat({}, {}) end), m(function() setmetatable({}, 1) end), m(function() debug.setmetatable({}, 1) end)
--@@ colon calls do not count the object
local function m(f, ...) return (select(2, pcall(f, ...)):gsub("^[^ ]* ", "")) end
local s, t = "x", setmetatable({}, {__index = table})
return m(function() s:rep({}) end), m(function() s:sub({}) end), m(function() s:sub(1, {}) end), m(function() s:byte({}) end), m(function() s:find({}) end), m(function() s:gsub("a", nil) end), m(function() t:concat({}) end), m(function() t:insert({}, 1) end)
--@@ colon call of string.format
local function m(f, ...) return (select(2, pcall(f, ...)):gsub("^[^ ]* ", "")) end
local d = "%d" return m(function() d:format("x") end), m(function() d:format() end), m(function() d:format(2^70) end), m(function() string.format("%d", "x") end)
--@@ loadfile mode
local n = os.tmpname() local f = io.open(n, "wb") f:write("return 7") f:close()
local r = {select("#", loadfile(n, "b")), select(2, loadfile(n, "b")), loadfile(n, "t")(), loadfile(n, "bt")(), loadfile(n)()}
f = io.open(n, "wb") f:write(string.dump(function() return 8 end)) f:close()
local bad, e = loadfile(n, "t") r[#r + 1] = e r[#r + 1] = loadfile(n, "b")()
os.remove(n) return table.unpack(r)
--@@ loadfile mode of the wrong type
local ok, e = pcall(function() loadfile("this-file-does-not-exist", {}) end) return (e:gsub("^[^ ]* ", ""))
--@@ io.open failure
local a, b, c = io.open("this-file-does-not-exist") local d, e, f = io.open("/this-dir-does-not-exist/x", "w") return a, b, c, d, e, f
--@@ file:seek reports what was read
local n = os.tmpname() local f = io.open(n, "w") for i = 1, 500 do f:write("line " .. i .. "\n") end
local w = f:seek() f:close() f = io.open(n)
local r = {w, f:seek()} f:read() r[#r + 1] = f:seek() f:read(3) r[#r + 1] = f:seek("cur") r[#r + 1] = f:read()
for i = 1, 200 do f:read() end r[#r + 1] = f:seek() r[#r + 1] = f:seek("cur", -4) r[#r + 1] = f:read() r[#r + 1] = f:seek("cur", 9) r[#r + 1] = f:read()
r[#r + 1] = f:seek("end", -4) r[#r + 1] = f:read("*n") r[#r + 1] = f:seek() f:close() os.remove(n) return table.unpack(r)
--@@ file:seek relative and before the start
local n = os.tmpname() local f = io.open(n, "wb") f:write("abc\n\200\255def") f:close() f = io.open(n, "rb")
local r = {f:read(2)} local a, b, c = f:seek("cur", -3) r[#r + 1] = b r[#r + 1] = c r[#r + 1] = f:read(1) r[#r + 1] = f:read() f:read(1) r[#r + 1] = f:seek() r[#r + 1] = f:read(1) == "\255"
f:close() os.remove(n) return table.unpack(r)
--@@ file:seek past characters of several bytes
local n = os.tmpname() local f = io.open(n, "wb") f:write("a" .. ("\195\169"):rep(3000) .. "\nend") f:close() f = io.open(n) f:read(1)
local r = {f:seek()} f:read() r[2] = f:seek() r[3] = f:read() r[4] = f:seek() f:close() os.remove(n) return table.unpack(r)
--@@ file:read *n stops behind the number
local n = os.tmpname() local f = io.open(n, "w") f:write(" 12 34\n5 x") f:close() f = io.open(n)
local a, b, c, d = f:read("*n"), f:read("*n"), f:read("*n"), f:read(1) f:close() os.remove(n) return a, b, c, d
--@@ sort makes the same comparisons
local r = {}
for _, n in ipairs{0, 1, 2, 3, 4, 10, 33} do
  local t, calls = {}, 0
  for i = 1, n do t[i] = {(i * 7) % 5, i} end
  local h = 0
  table.sort(t, function(a, b) calls = calls + 1 h = (h * 31 + a[2] * 40 + b[2]) % 1000003 return a[1] < b[1] end)
  local s = {} for i = 1, n do s[i] = t[i][2] end
  r[#r + 1] = calls .. ":" .. h .. ":" .. table.concat(s, " ")
end
return table.concat(r, "\n")
--@@ sort with an inconsistent function
local function try(f, n) local t = {} for i = 1, n do t[i] = i end local ok, e = pcall(table.sort, t, f) return ok, (tostring(e):gsub("^[^ ]* ", "")), table.concat(t, " ") end
local a, b, c = try(function() return true end, 5) local d, e, f = try(function(x, y) return x <= y end, 12) return a, b, c, d, e, f
--@@ sort stops at an error with what it has done
local t, n = {5, 4, 3, 2, 1}, 0 local ok, e = pcall(table.sort, t, function(a, b) n = n + 1 if n == 3 then error("stop", 0) end return a < b end) return ok, e, table.concat(t, " ")
--@@ sort sees the table the comparator changes
local t = {3, 1, 2} table.sort(t, function(a, b) t[4] = "x" return a < b end) return table.unpack(t)
--@@ sort with __lt
local mt = {__lt = function(a, b) return a.v > b.v end} local t = {} for i = 1, 6 do t[i] = setmetatable({v = i * 5 % 7}, mt) end table.sort(t) local r = {} for i = 1, 6 do r[i] = t[i].v end return table.concat(r, " ")
--@@ sort nan
local t = {3, 0/0, 1, 2} table.sort(t) return #t, select("#", table.sort({}))
--@@ insert position text and result
local t = {1, 2} local n = select("#", table.insert(t, "2", 9)) local m = select("#", table.insert(t, 7)) return n, m, table.concat(t, " ")
--@@ insert and sort give no value
local t = {} return select("#", table.insert(t, 1)), select("#", table.sort(t)), select("#", (table.insert(t, 1)))
--@@ gsub table with an __index chain
local base = setmetatable({}, {__index = function(t, k) return k ~= "c" and k:upper() end})
local t = setmetatable({a = "1"}, {__index = base}) return ("a b c"):gsub("%a", t)
--@@ log with a base
return math.log(8, 2), math.log(1000, 10), math.log(2, 1), math.log(1, 1/0), math.log(100, "10")
--@@ number with an exponent then a sign
return 1e15+0.5, 1e2-1, 1E+2+1, 1e-2-.01, .5e1+1, 0x1p4+1, 0x.8p1-1, 0xe+1
--@@ number with an exponent and no digits
return load("return 1e+") == nil, load("return 1e") == nil, load("return 1e+-1") == nil, load("return 1e5e5") == nil, load("return 0x1p-") == nil
