-- Shows: coroutine.resume on a coroutine that is running (itself) or normal (it resumed the caller)
-- fails, as it must, but also marks that coroutine dead. It keeps running, yet coroutine.status
-- says "dead" until its next yield, and a second resume reports "cannot resume dead coroutine".
-- For a host, Coroutine.State reads Dead while the coroutine still runs.
--
-- Expected (Lua 5.2.4):
--   false   cannot resume non-suspended coroutine
--   running
--   normal
--   false   cannot resume non-suspended coroutine
--   running
--   true    y
-- Actual (this fork):
--   false   cannot resume non-suspended coroutine
--   dead
--   dead
--   false   cannot resume dead coroutine
--   dead
--   true    y

local co
co = coroutine.create(function()
  print(coroutine.resume(co))          -- resume itself: an error value, nothing else
  print(coroutine.status(co))          -- still running
  local inner = coroutine.create(function()
    print(coroutine.status(co))        -- normal: it waits for inner
    print(coroutine.resume(co))
  end)
  coroutine.resume(inner)
  print(coroutine.status(co))
  coroutine.yield("y")
end)
print(coroutine.resume(co))
