-- os.time returns nil for every date before 1970, while os.date accepts negative times.
-- Expected (Lua 5.2.4, TZ=UTC):
--   -144676800
--   -2208988800
--   1969-12-31 23:59:59
-- Actual (this fork):
--   nil
--   nil
--   1969-12-31 23:59:59
print(os.time({year = 1965, month = 6, day = 1}))
print(os.time({year = 1900, month = 1, day = 1, hour = 0}))
print(os.date("!%Y-%m-%d %H:%M:%S", -1))
