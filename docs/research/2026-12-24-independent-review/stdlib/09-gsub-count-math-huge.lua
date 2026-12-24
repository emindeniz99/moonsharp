-- string.gsub with a count of math.huge, 2^63 or more, or a negative count replaces nothing.
-- Lua 5.2 reads the count as an unsigned size, so all of these replace every match.
-- docs/ROADMAP.md says a count of 2^31 or more replaces every match; that holds only up to 2^63.
-- Expected (Lua 5.2.4):  b.b.b 3   b.b.b 3   b.b.b 3   b.b.b 3
-- Actual (this fork):    a.a.a 0   a.a.a 0   a.a.a 0   b.b.b 3
print(("a.a.a"):gsub("a", "b", math.huge))
print(("a.a.a"):gsub("a", "b", 2^63))
print(("a.a.a"):gsub("a", "b", -1))
print(("a.a.a"):gsub("a", "b", 2^53))
