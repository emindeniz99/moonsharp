-- io.tmpfile() opens the file for writing only: what was written cannot be read back.
-- Expected (Lua 5.2.4):  tmp
-- Actual (this fork):    nil   Bad file descriptor   9
local f = io.tmpfile()
f:write("tmp")
f:seek("set")
print(f:read("*a"))
f:close()
