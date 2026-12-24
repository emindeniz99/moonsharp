local t = { 3, 1, 2 } local ok, e = pcall(table.sort, t, function(a, b) return get(a) < get(b) end) return ok, e
----
local ok, e = pcall(string.gsub, 'abc', '%a', function(c) return get(c):upper() end) return ok, e
----
local ok, e = pcall(callback, function() return get(1) end) return ok, e
----
local ok, e = pcall(function() return ('x'):gsub('x', function() return get('y') end) end) local after = get('after') return ok, e, after
----
local t = { 3, 1, 2 } local ok = pcall(table.sort, t, function(a, b) return get(a) < get(b) end) return ok, get('still runs'), add(1, 2)
