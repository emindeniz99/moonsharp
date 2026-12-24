-- os.time() without arguments returns a number with a fraction; Lua returns whole seconds.
-- Text built from it ("save_" .. os.time()) gets a dot and 7 digits; os.time() % 60 is not a whole number.
-- Expected (Lua 5.2.4):  true   (and a name such as save_1798089041)
-- Actual (this fork):    false  (and a name such as save_1798089041.8189204)
local now = os.time()
print(now == math.floor(now))
print("save_" .. now)
