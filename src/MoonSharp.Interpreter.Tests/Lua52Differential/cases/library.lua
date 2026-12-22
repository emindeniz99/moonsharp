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
