-- loads.lua PROGRAMS: what loads/ writes, by the Lua that runs it.
local f = assert(io.open(arg[1], "rb")) local all = f:read("a") or f:read("*a") f:close()
local sep, at, n = "\n--@@@\n", 1, 0
repeat
  local from, to = all:find(sep, at, true)
  local text = all:sub(at, (from or 0) - 1)
  n = n + 1
  local ok, message = load(text, "=c")
  print(((n .. " " .. (ok and "ok" or message)):gsub("[^\32-\126]", function(c) return "\\" .. c:byte() end)))
  at = to and to + 1
until not at
