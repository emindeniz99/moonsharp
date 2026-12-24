-- game_vectors of ops.lua alone: with it, a collector has only this code to mark, not that of 147 functions.
-- vectors.lua [filter]  [repetitions] [scale]: one small loop per common operation. Prints the name, ns per
-- operation (best repetition) and, on .NET, bytes per operation. Runs in Lua 5.2 too.
local filter = arg and arg[1]
local REPS = tonumber(arg and arg[2]) or 5
local scale = tonumber(arg and arg[3]) or 1
local clock = os.clock
local function sel(n) for w in filter:gmatch("[^,]+") do if n:find(w) then return true end end end
local cases = {}
local function case(name, n, f) cases[#cases+1] = {name, n, f} end

local Vec = {} Vec.__index = Vec
function Vec.new(x, y) return setmetatable({x = x, y = y}, Vec) end
function Vec:add(o) return Vec.new(self.x + o.x, self.y + o.y) end
function Vec:scale(k) return Vec.new(self.x * k, self.y * k) end
function Vec:len2() return self.x * self.x + self.y * self.y end


case("game_vectors", 5000, function(n)
  local p, v = Vec.new(0, 0), Vec.new(1, 2)
  for i = 1, n do
    p = p:add(v:scale(0.016))
    if p:len2() > 100 then p = Vec.new(0, 0) end
  end
  return p.x
end)

for _,c in ipairs(cases) do
  if CASE then -- count.sh
    if filter=="" or sel(c[1]) then CASE(c[1], c[3], c[2]) end
  elseif not filter or filter=="" or sel(c[1]) then
    local n = math.max(1, math.floor(c[2]*scale))
    local best = math.huge
    if WARM then WARM(c[3], n) end
    if BYTES then
      local b = BYTES(c[3], n)
      for r=1,REPS do local t=clock() c[3](n) t=clock()-t if t<best then best=t end end
      print(string.format("%s\t%.2f\t%.1f", c[1], best/n*1e9, b/n))
    else
      for r=1,REPS do local t=clock() c[3](n) t=clock()-t if t<best then best=t end end
      print(string.format("%s\t%.2f", c[1], best/n*1e9))
    end
  end
end
