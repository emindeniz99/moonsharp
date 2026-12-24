-- The "*L" read format (keep the end of line) adds "\n" to a last line that has none,
-- so a copy made line by line is one byte longer than the file. It also turns "\r\n" into "\n".
-- Expected (Lua 5.2.4):  two   3   true   7
-- Actual (this fork):    two\n 4   false  8     (the first value is shown with \n written out)
local name = os.tmpname()
local f = assert(io.open(name, "wb")) f:write("one\ntwo") f:close()
f = io.open(name, "rb") f:read("*L") local last = f:read("*L") f:close()
local copy = {}
for line in io.lines(name, "*L") do copy[#copy + 1] = line end
copy = table.concat(copy)
print((last:gsub("\n", "\\n")), #last, copy == "one\ntwo", #copy)
os.remove(name)
