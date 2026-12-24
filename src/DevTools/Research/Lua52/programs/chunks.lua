-- chunks.lua <programs of chunks.py> [split]: runs them, "split" with every function in its own chunk. Compare split
-- with split: one chunk and many differ in some error texts. TAIL_CALLS=20 is the depth from which frames of tail calls go.
local progs, split = dofile(arg[1]), arg[2] == "split"
for n, fs in ipairs(progs) do
  local lines = {}
  local env = setmetatable({ x = 0 }, { __index = _G })
  local budget = 0
  function env.out(...) budget = budget + 1; if budget > 300 then error("budget", 0) end
    local t = table.pack(...) for i = 1, t.n do local v = t[i] t[i] = type(v) == "table" and "table" or type(v) == "function" and "function" or type(v) == "thread" and "thread" or tostring(v) end lines[#lines + 1] = table.concat(t, ",") end
  function env.h(e) env.out("h", type(e) == "table" and "table" or (split and tostring(e) or tostring(e):gsub("^[^:]*:[^ ]* ", ""))) return e end
  if split then for k, f in ipairs(fs) do local g, e = load(f, "=p" .. k, "t", env) if not g then lines[#lines+1] = "SYNTAX" break end g() end
  else local ok = true for k, f in ipairs(fs) do if not load(f, "=p", "t", env) then ok = false lines[#lines+1] = "SYNTAX" break end end
    -- one chunk; functions up to the first bad one exist in the split run too
    if ok then load(table.concat(fs, "\n"), "=p", "t", env)() end end
  if lines[1] ~= "SYNTAX" then
    for k = 0, #fs - 1 do local r = table.pack(pcall(env["f" .. k], k, "s", 2.5)) for i = 1, r.n do if type(r[i]) == "string" and not split then r[i] = r[i]:gsub("^p:[^ ]* ", ""):gsub("p:%([^)]*%)", "p") end end pcall(env.out, table.unpack(r, 1, r.n)) end
  end
  print(n .. ": " .. table.concat(lines, ";"))
end
