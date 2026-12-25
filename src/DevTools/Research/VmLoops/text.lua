local filter = arg and arg[1]
local REPS = tonumber(arg and arg[2]) or 5
local scale = tonumber(arg and arg[3]) or 1
local L = {}
local toint = math.tointeger
local function case(name, n, f) L[#L+1] = {name, n, function(n) return f(toint and toint(n) or n) end} end
local names = {"orc", "elf", "dwarf", "troll", "human", "ghost", "slime", "dragon"}
local line = "The quick brown fox jumps over the lazy dog, 42 times a day; hp=10 mp=25"
local parts = {} for i = 1, 20 do parts[i] = "item" .. i end
case("loop", 50000, function(n) local s for i = 1, n do s = i end return s end)
case("cat_int", 50000, function(n) local s for i = 1, n do s = "hp " .. i end return s end)
case("cat_str", 50000, function(n) local s for i = 1, n do s = "name " .. names[i % 8 + 1] end return s end)
case("cat_hud", 30000, function(n) local s for i = 1, n do s = "HP: " .. i .. "/" .. 100 .. " " .. names[i % 8 + 1] end return s end)
case("cat_float", 20000, function(n) local s for i = 1, n do s = "t " .. i * 0.25 end return s end)
case("cat_grow", 300, function(n) local s for i = 1, n do s = "" for j = 1, 100 do s = s .. "x" end end return #s end)
case("fmt_d", 30000, function(n) local f = string.format local s for i = 1, n do s = f("%d/%d", i, 100) end return s end)
case("fmt_hud", 20000, function(n) local f = string.format local s for i = 1, n do s = f("%s HP: %d/%d", names[i % 8 + 1], i, 100) end return s end)
case("fmt_2f", 20000, function(n) local f = string.format local s for i = 1, n do s = f("%.2f", i * 0.37) end return s end)
case("fmt_time", 20000, function(n) local f = string.format local s for i = 1, n do s = f("%02d:%02d", i // 60 % 60, i % 60) end return s end)
case("fmt_5d", 20000, function(n) local f = string.format local s for i = 1, n do s = f("%5d|%-8s|", i, "ab") end return s end)
case("tostr_int", 50000, function(n) local s for i = 1, n do s = tostring(i) end return s end)
case("tostr_flt", 20000, function(n) local s for i = 1, n do s = tostring(i * 0.25) end return s end)
case("tostr_flt17", 20000, function(n) local s for i = 1, n do s = tostring(i / 7) end return s end)
case("tonum_int", 50000, function(n) local s for i = 1, n do s = tonumber("1234") end return s end)
case("tonum_flt", 30000, function(n) local s for i = 1, n do s = tonumber("12.75") end return s end)
case("sub_3", 50000, function(n) local s for i = 1, n do local k = i % 40 + 1 s = line:sub(k, k + 2) end return s end)
case("sub_1", 50000, function(n) local s for i = 1, n do local k = i % 40 + 1 s = line:sub(k, k) end return s end)
case("sub_rest", 50000, function(n) local s for i = 1, n do s = line:sub(i % 40 + 1) end return s end)
case("byte", 50000, function(n) local s = 0 for i = 1, n do s = s + line:byte(i % 40 + 1) end return s end)
case("char", 50000, function(n) local f = string.char local s for i = 1, n do s = f(65 + i % 26) end return s end)
case("len", 50000, function(n) local s = 0 for i = 1, n do s = s + #names[i % 8 + 1] end return s end)
case("upper", 30000, function(n) local s for i = 1, n do s = names[i % 8 + 1]:upper() end return s end)
case("rep", 30000, function(n) local s for i = 1, n do s = ("ab"):rep(10) end return s end)
case("find_plain", 30000, function(n) local s = 0 for i = 1, n do s = s + line:find("lazy", 1, true) end return s end)
case("find_word", 30000, function(n) local s = 0 for i = 1, n do s = s + line:find("lazy") end return s end)
case("find_miss", 30000, function(n) local s = 0 for i = 1, n do if not line:find("wolf") then s = s + 1 end end return s end)
case("find_digits", 20000, function(n) local s = 0 for i = 1, n do s = s + line:find("%d+") end return s end)
case("match_kv", 20000, function(n) local s for i = 1, n do local k, v = ("speed=125"):match("(%w+)=(%w+)") s = k end return s end)
case("gmatch_words", 3000, function(n) local s = 0 for i = 1, n do for w in line:gmatch("%a+") do s = s + 1 end end return s end)
case("gsub_plain", 10000, function(n) local s for i = 1, n do s = line:gsub("o", "0") end return s end)
case("gsub_tmpl", 10000, function(n) local s for i = 1, n do s = ("Hello {name}, you have {n} coins"):gsub("{(%w+)}", {name = "Bob", n = 5}) end return s end)
case("gsub_fn", 5000, function(n) local s for i = 1, n do s = line:gsub("%w+", function(w) return w end) end return s end)
case("trim", 20000, function(n) local s for i = 1, n do s = ("  hello world  "):match("^%s*(.-)%s*$") end return s end)
case("split", 5000, function(n) local c for i = 1, n do c = 0 local t = {} for w in ("a,bb,ccc,dddd,eeeee,ffffff"):gmatch("[^,]+") do t[#t + 1] = w end c = #t end return c end)
case("concat_20", 10000, function(n) local s for i = 1, n do s = table.concat(parts, ", ") end return #s end)
case("concat_new", 5000, function(n) local s for i = 1, n do local t = {} for j = 1, 20 do t[#t + 1] = names[j % 8 + 1] end s = table.concat(t) end return #s end)
case("eq", 50000, function(n) local c = 0 for i = 1, n do if names[i % 8 + 1] == "troll" then c = c + 1 end end return c end)
case("less", 50000, function(n) local c = 0 for i = 1, n do if names[i % 8 + 1] < "h" then c = c + 1 end end return c end)
for _, c in ipairs(L) do
  local name, n, f = c[1], c[2], c[3]
  if CASE then if not filter or filter == "" or name:find(filter) then CASE(name, f, n) end
  elseif filter == "check" then print(name, f(100)) 
  elseif not filter or filter == "" or name:find(filter) then
    n = math.floor(n * scale) f(n // 4) local best = math.huge
    for r = 1, REPS do local t = os.clock() f(n) t = os.clock() - t if t < best then best = t end end
    print(string.format("%s\t%.2f", name, best / n * 1e9))
  end
end
