-- A lone carriage return (classic Mac line ending) is not a line break for this fork.
-- A line comment does not end at it, so the code after it is swallowed without an error;
-- long strings drop it; a backslash before it gives "unfinished string".
-- This file builds the sources with load so that it does not depend on its own line endings.
--
-- Expected (Lua 5.2.4):
--   1
--   3
--   1
-- Actual (this fork):
--   (empty line: the chunk returned nothing)
--   2
--   nil     =(load):(1,8-12): unfinished string near '""'
print(load("local a = 1 -- comment\rreturn a")())
print(#load("return [[a\rb]]")())
local f, e = load("return #'\\\r'")
if f then print(f()) else print(f, e) end
