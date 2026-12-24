-- What it shows: a failed coroutine.resume of a coroutine that is not suspended marks it dead.
-- Expected (Lua 5.2.4):
--   true    running
--   false   cannot resume non-suspended coroutine
--   true    running
--   false   attempt to yield from outside a coroutine
--   in b: status a  normal
--   false   cannot resume non-suspended coroutine
--   in b: status a  normal
--   in a: status a  running
--   false   cannot resume non-suspended coroutine
--   in a: status a  running
-- Actual (this fork): after the first failed resume the main coroutine is "dead" and no longer
-- "main" (false dead), yield in main reports "attempt to yield across a CLR-call boundary",
-- and coroutine a reads "dead" from b and from itself while it runs; the second resume of a
-- from itself says "cannot resume dead coroutine".
local co, ismain = coroutine.running()
print(ismain, coroutine.status(co))
print(coroutine.resume(co))
print(select(2, coroutine.running()), coroutine.status(co))
print(pcall(coroutine.yield))
local a
a = coroutine.create(function()
  local b = coroutine.create(function()
    print("in b: status a", coroutine.status(a))
    print(coroutine.resume(a))
    print("in b: status a", coroutine.status(a))
  end)
  coroutine.resume(b)
  print("in a: status a", coroutine.status(a))
  print(coroutine.resume(a))
  print("in a: status a", coroutine.status(a))
end)
coroutine.resume(a)
