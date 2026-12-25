-- numeric.lua: the seven workloads that docs/research/register-vm-spike.md compared the register VM on, in the
-- form of ops.lua (run with OPS=numeric.lua). numeric_loop and nbody are Lua-CSharp's:
--
-- Lua benchmark scripts copied from Lua-CSharp (https://github.com/nuskey8/Lua-CSharp, commit
-- a8d84c7c5e858a6118e2a9747f08856f5224793a): the "numeric-loop" source and the repeated block of the
-- "control-flow" source from sandbox/Benchmark/ComparisonWorkloads.cs, and sandbox/Benchmark/n-body.lua,
-- unchanged. Only the Lua scripts are copied, under Lua-CSharp's licence:
-- 
-- MIT License
-- 
-- Copyright (c) 2025 Yusuke Nakada
-- 
-- Permission is hereby granted, free of charge, to any person obtaining a copy
-- of this software and associated documentation files (the "Software"), to deal
-- in the Software without restriction, including without limitation the rights
-- to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
-- copies of the Software, and to permit persons to whom the Software is
-- furnished to do so, subject to the following conditions:
-- 
-- The above copyright notice and this permission notice shall be included in all
-- copies or substantial portions of the Software.
-- 
-- THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
-- IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
-- FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
-- AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
-- LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
-- OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
-- SOFTWARE.

local filter = arg and arg[1]
local REPS = tonumber(arg and arg[2]) or 5
local scale = tonumber(arg and arg[3]) or 1
local clock = os.clock
local function sel(n) for w in filter:gmatch("[^,]+") do if n:find(w) then return true end end end
local cases = {}
local function case(name, n, f) cases[#cases+1] = {name, n, f} end

case("empty_loop", 300000, function(n) for i = 1, n do end end)
case("int_math", 100000, function(n) local x = 1 for i = 1, n do x = (x * 31 + i) % 1000003 end return x end)
case("float_math", 50000, function(n) local x, y = 0.5, 0.25 for i = 1, n do x = x * 0.5 + y * 0.25 y = y * 0.5 + x / 3.0 + 0.001 end return x + y end)
local function f(a) return a + 1 end
case("function_call", 50000, function(n) local x = 0 for i = 1, n do x = f(x) end return x end)
local function fib(n) if n < 2 then return n end return fib(n - 1) + fib(n - 2) end
case("fib_recursive", 60, function(n) local s = 0 for i = 1, n do s = s + fib(12) end return s end)
case("numeric_loop", 10, function(n) local r for k = 1, n do local s=0 for i=1,20000 do s=s+i end r = s end return r end)

do
sun = {}
jupiter = {}
saturn = {}
uranus = {}
neptune = {}

local sqrt = math.sqrt

local PI = 3.141592653589793
local SOLAR_MASS = 4 * PI * PI
local DAYS_PER_YEAR = 365.24
sun.x = 0.0
sun.y = 0.0
sun.z = 0.0
sun.vx = 0.0
sun.vy = 0.0
sun.vz = 0.0
sun.mass = SOLAR_MASS
jupiter.x = 4.84143144246472090e+00
jupiter.y = -1.16032004402742839e+00
jupiter.z = -1.03622044471123109e-01
jupiter.vx = 1.66007664274403694e-03 * DAYS_PER_YEAR
jupiter.vy = 7.69901118419740425e-03 * DAYS_PER_YEAR
jupiter.vz = -6.90460016972063023e-05 * DAYS_PER_YEAR
jupiter.mass = 9.54791938424326609e-04 * SOLAR_MASS
saturn.x = 8.34336671824457987e+00
saturn.y = 4.12479856412430479e+00
saturn.z = -4.03523417114321381e-01
saturn.vx = -2.76742510726862411e-03 * DAYS_PER_YEAR
saturn.vy = 4.99852801234917238e-03 * DAYS_PER_YEAR
saturn.vz = 2.30417297573763929e-05 * DAYS_PER_YEAR
saturn.mass = 2.85885980666130812e-04 * SOLAR_MASS
uranus.x = 1.28943695621391310e+01
uranus.y = -1.51111514016986312e+01
uranus.z = -2.23307578892655734e-01
uranus.vx = 2.96460137564761618e-03 * DAYS_PER_YEAR
uranus.vy = 2.37847173959480950e-03 * DAYS_PER_YEAR
uranus.vz = -2.96589568540237556e-05 * DAYS_PER_YEAR
uranus.mass = 4.36624404335156298e-05 * SOLAR_MASS
neptune.x = 1.53796971148509165e+01
neptune.y = -2.59193146099879641e+01
neptune.z = 1.79258772950371181e-01
neptune.vx = 2.68067772490389322e-03 * DAYS_PER_YEAR
neptune.vy = 1.62824170038242295e-03 * DAYS_PER_YEAR
neptune.vz = -9.51592254519715870e-05 * DAYS_PER_YEAR
neptune.mass = 5.15138902046611451e-05 * SOLAR_MASS

local bodies = { sun, jupiter, saturn, uranus, neptune }

local function advance(bodies, nbody, dt)
    for i = 1, nbody do
        local bi = bodies[i]
        local bix, biy, biz, bimass = bi.x, bi.y, bi.z, bi.mass
        local bivx, bivy, bivz = bi.vx, bi.vy, bi.vz
        for j = i + 1, nbody do
            local bj = bodies[j]
            local dx, dy, dz = bix - bj.x, biy - bj.y, biz - bj.z
            local dist2 = dx * dx + dy * dy + dz * dz
            local mag = sqrt(dist2)
            mag = dt / (mag * dist2)
            local bm = bj.mass * mag
            bivx = bivx - (dx * bm)
            bivy = bivy - (dy * bm)
            bivz = bivz - (dz * bm)
            bm = bimass * mag
            bj.vx = bj.vx + (dx * bm)
            bj.vy = bj.vy + (dy * bm)
            bj.vz = bj.vz + (dz * bm)
        end
        bi.vx = bivx
        bi.vy = bivy
        bi.vz = bivz
        bi.x = bix + dt * bivx
        bi.y = biy + dt * bivy
        bi.z = biz + dt * bivz
    end
end

local function energy(bodies, nbody)
    local e = 0
    for i = 1, nbody do
        local bi = bodies[i]
        local vx, vy, vz, bim = bi.vx, bi.vy, bi.vz, bi.mass
        e = e + (0.5 * bim * (vx * vx + vy * vy + vz * vz))
        for j = i + 1, nbody do
            local bj = bodies[j]
            local dx, dy, dz = bi.x - bj.x, bi.y - bj.y, bi.z - bj.z
            local distance = sqrt(dx * dx + dy * dy + dz * dz)
            e = e - ((bim * bj.mass) / distance)
        end
    end
    return e
end

local function offsetMomentum(b, nbody)
    local px, py, pz = 0, 0, 0
    for i = 1, nbody do
        local bi = b[i]
        local bim = bi.mass
        px = px + (bi.vx * bim)
        py = py + (bi.vy * bim)
        pz = pz + (bi.vz * bim)
    end
    b[1].vx = -px / SOLAR_MASS
    b[1].vy = -py / SOLAR_MASS
    b[1].vz = -pz / SOLAR_MASS
end

offsetMomentum(bodies, #bodies)
case("nbody", 200, function(n) for i = 1, n do advance(bodies, #bodies, 0.01) end return energy(bodies, #bodies) end)
end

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
