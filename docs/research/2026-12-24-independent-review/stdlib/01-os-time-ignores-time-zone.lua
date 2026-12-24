-- os.time(table) reads the table as UTC, but os.date("*t") and os.date(format) give local time.
-- So os.time(os.date("*t", t)) is not t, and a time built with os.time prints shifted by the UTC offset.
-- Run with a zone that is not UTC, for example: TZ=America/New_York
-- Expected (Lua 5.2.4, TZ=America/New_York):
--   roundtrip offset   0
--   noon local         1577898000
--   prints             2020-03-15 08:30:00
-- Actual (this fork, TZ=America/New_York):
--   roundtrip offset   -18000
--   noon local         1577880000
--   prints             2020-03-15 04:30:00
local t0 = 1577880000
print("roundtrip offset", os.time(os.date("*t", t0)) - t0)
print("noon local", os.time({year = 2020, month = 1, day = 1, hour = 12}))
print("prints", os.date("%Y-%m-%d %H:%M:%S", os.time({year = 2020, month = 3, day = 15, hour = 8, min = 30})))
