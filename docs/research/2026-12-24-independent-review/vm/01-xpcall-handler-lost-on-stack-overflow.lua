-- Shows: an xpcall message handler written in Lua does not run for a "stack overflow" error.
-- The handler needs a frame and stack slots of its own, the stacks are full, so its call fails and the
-- script gets "error in error handling" instead of the handler's result. The original message is lost.
-- A C# handler (tostring) and pcall still give the message. Lua 5.2 keeps spare stack for the handler.
--
-- Expected (Lua 5.2.4):
--   false   handled: <file>:15: stack overflow
--   false   handled: <file>:18: stack overflow
--   false   <file>:15: stack overflow            (tostring as handler)
-- Actual (this fork):
--   false   error in error handling
--   false   error in error handling
--   false   <file>:(15,21-37): stack overflow

local function inf() return 1 + inf() end                       -- fills the call stack
print(xpcall(inf, function(m) return "handled: " .. tostring(m) end))

local function infv(...) return 1 + infv(1, 2, 3, 4, 5, 6, 7, 8, 9, 10, ...) end  -- fills the value stack
print(xpcall(infv, function(m) return "handled: " .. tostring(m) end))

print(xpcall(inf, tostring))
