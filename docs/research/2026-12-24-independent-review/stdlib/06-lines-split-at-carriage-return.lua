-- Reading lines treats a lone "\r" as an end of line and drops every "\r" at the end of a line,
-- also for a file opened in binary mode ("rb"). Lua on Linux and macOS ends a line only at "\n".
-- Expected (Lua 5.2.4):  4 lines   a\r|b\rc\r\r||d\r   position 9
-- Actual (this fork):    6 lines   a|b|c|||d           position 5
local name = os.tmpname()
local f = assert(io.open(name, "wb")) f:write("a\r\nb\rc\r\r\n\nd\r") f:close()
local lines = {}
for line in io.lines(name) do lines[#lines + 1] = (line:gsub("\r", "\\r")) end
f = io.open(name, "rb") f:read(3) f:read("*l") local pos = f:seek() f:close()
print(#lines .. " lines", table.concat(lines, "|"), "position " .. pos)
os.remove(name)
