-- A string constant with an unpaired surrogate ("\u{D800}", which this fork accepts and documents
-- as one UTF-16 character) does not survive string.dump / load. The dump writes strings as UTF-8,
-- which has no form for a lone surrogate, so the character comes back as U+FFFD. Two different
-- constants can become the same string, so table keys collapse. Source and bytecode disagree.
-- (No Lua 5.2 run: "\u{...}" is not Lua 5.2. The reference is the same function run from source.)
--
-- Expected: the function gives the same from source and from its dump:
--   same string   true
--   keys          2   2
--   t[k1], t[k2]  1 2   1 2
-- Actual (this fork):
--   same string   false
--   keys          2   1
--   t[k1], t[k2]  1 2   2 2
local function f()
  local s = "a\u{D800}b"
  local t = { ["k\u{D800}"] = 1, ["k\u{D801}"] = 2 }
  local n = 0
  for _ in pairs(t) do n = n + 1 end
  return s, n, t["k\u{D800}"], t["k\u{D801}"]
end
local s1, n1, a1, b1 = f()
local s2, n2, a2, b2 = load(string.dump(f))()
print("same string ", s1 == s2)
print("keys        ", n1, n2)
print("t[k1], t[k2]", a1 .. " " .. b1, a2 .. " " .. b2)
