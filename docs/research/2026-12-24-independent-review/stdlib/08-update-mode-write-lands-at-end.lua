-- In "r+" mode a write that follows a read (or a read that follows a write) without a seek in between
-- puts the text at the end of the file: the reader has buffered the whole file and moved the stream.
-- C leaves this order undefined, but Lua 5.2 on glibc writes at the position the script is at.
-- With f:seek("cur", 0) between the two the fork is right. "a+" also starts reading at the end, not at 0.
-- Expected (Lua 5.2.4):  heXYo world   XYllo world   abc
-- Actual (this fork):    hello worldXY hello worldXY (empty)
local name = os.tmpname()
local function put(s) local f = assert(io.open(name, "wb")) f:write(s) f:close() end
local function get() local f = assert(io.open(name, "rb")) local s = f:read("*a") f:close() return s end
put("hello world") local f = io.open(name, "r+") f:read(2) f:write("XY") f:close() local a = get()
put("hello world") f = io.open(name, "r+") f:write("XY") f:read(2) f:close() local b = get()
put("abc") f = io.open(name, "a+") local c = f:read("*a") f:close()
print(a, b, c)
os.remove(name)
