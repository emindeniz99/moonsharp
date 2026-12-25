-- Errors that a script catches, one loop each: docs/research/2026-12-25-caught-errors.md. As ops.lua: arguments filter, repetitions, scale.
local filter = arg and arg[1]
local REPS = tonumber(arg and arg[2]) or 5
local scale = tonumber(arg and arg[3]) or 1
local C = {}
local function case(name, n, f) C[#C+1] = {name, n, f} end
case("pcall_error", 3000, function(n) local pcall,error=pcall,error local e for i=1,n do local ok,m=pcall(error,"x") e=m end return e end)
case("pcall_err", 3000, function(n) local function f(a) error("x") end local ok,v for i=1,n do ok,v=pcall(f,i) end return v end)
case("err_table", 3000, function(n) local t={} local function f(a) error(t) end local ok,v for i=1,n do ok,v=pcall(f,i) end return v end)
case("err_level0", 3000, function(n) local function f(a) error("x", 0) end local ok,v for i=1,n do ok,v=pcall(f,i) end return v end)
case("err_deep5", 3000, function(n) local function f(k) if k == 0 then error("x") end f(k-1) return 1 end local ok,v for i=1,n do ok,v=pcall(f,5) end return v end)
case("err_vm", 3000, function(n) local function f(a) return a.x.y end local ok,v local t = {} for i=1,n do ok,v=pcall(f,t) end return v end)
case("err_lib", 3000, function(n) local rep=string.rep local function f(a) return rep() end local ok,v for i=1,n do ok,v=pcall(f,i) end return v end)
case("err_assert", 3000, function(n) local function f(a) assert(false, "x") end local ok,v for i=1,n do ok,v=pcall(f,i) end return v end)
case("pcall_ok", 3000, function(n) local function f(a) return a end local ok,v for i=1,n do ok,v=pcall(f,i) end return v end)
case("err_xpcall", 3000, function(n) local function f(a) error("x") end local function h(m) return m end local ok,v for i=1,n do ok,v=xpcall(f,h,i) end return v end)
for _, c in ipairs(C) do
  local name, n, f = c[1], c[2], c[3]
  if CASE then CASE(name, f, n) elseif not filter or filter == "" or name:find(filter) then
    f(n // 4) local best = math.huge
    for r = 1, REPS do local t = os.clock() f(math.floor(n * scale)) t = os.clock() - t if t < best then best = t end end
    print(string.format("%s\t%.2f", name, best / math.floor(n * scale) * 1e9))
  end
end
