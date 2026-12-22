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
