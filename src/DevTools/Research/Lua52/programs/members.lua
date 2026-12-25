-- members.lua PROGRAMS: the classes of members/Program.cs in Lua, and what the programs print with them.
local unpack, whole = table.unpack, math.tointeger or function(x) return x end
local function bad(text) error(text, 0) end
local Vec, vec = {}, nil
function Vec.Dot(a, b) return a.X * b.X + a.Y * b.Y + 0 end -- an int of C# has no -0
local vmeta = { __index = Vec, __tostring = function(v) return "<" .. v.X .. "," .. v.Y .. ">" end, __add = function(a, b) return vec(a.X + b.X, a.Y + b.Y) end,
  __unm = function(a) return vec(0 - a.X, 0 - a.Y) end, __mul = function(a, k) return vec(a.X * k + 0, a.Y * k + 0) end, __eq = function(a, b) return a.X == b.X and a.Y == b.Y end }
function vec(x, y) return setmetatable({ X = x, Y = y }, vmeta) end
local data, get, set, M = setmetatable({}, { __mode = "k" }), {}, {}, {}
for _, k in ipairs { "N", "S", "B", "Field", "Next", "Hook", "Typed" } do get[k] = function(o) return data[o][k] end set[k] = function(o, v) data[o][k] = v end end
function get.P(o) return vec(data[o].P.X, data[o].P.Y) end
function set.P(o, v) data[o].P = vec(v.X, v.Y) end
function get.Count(o) return data[o].N end
function get.Asked(o) local h = data[o].Hook if h then return (h(o, data[o].N)) end return nil end
function set.Asked(o, v) local h = data[o].Hook if h then h(o, v) end end
function get.Sent(o) local h = data[o].Typed if h then return (h(data[o].N)) end return -1 end
function get.Bad(o) bad("bad get " .. data[o].N) end
function set.Bad(o, v) bad("bad set " .. v) end
function get.Changed(o) return { add = function(f) local c = data[o].Changed c[#c + 1] = f end, remove = function(f) local c = data[o].Changed for i = #c, 1, -1 do if c[i] == f then table.remove(c, i) break end end end } end
function M.Add(o, a, b) return data[o].N + a * (b or 3) end
function M.Self(o) return o end
function M.With(o, n) data[o].N = n return o end
function M.Nothing() end
function M.Over(o, x, s) if s then return "both " .. x .. s elseif type(x) == "number" then return "int " .. x elseif type(x) == "string" then return "string " .. x end return "node " .. x.S end
function M.Sum(o, ...) local s = select("#", ...) * 1000 for _, v in ipairs { ... } do s = s + v end return s end
function M.Many(o, n) local t = {} for i = 1, n do t[i] = data[o].N + i - 1 end return unpack(t) end
function M.TryGet(o, i) return i % 2 == 0, i + data[o].N end
function M.Each(o, n, f) for i = 0, n - 1 do f(data[o].N + i) end return n end
function M.Map(o, n, f) local s = 0 for i = 0, n - 1 do s = s + f(i) end return s end
function M.Texts(o, f) return f(data[o].S, data[o].N) .. f("z", 0) end
function M.Pass(o, f, ...) return f(...) end
function M.Raise(o, n) for _, f in ipairs { unpack(data[o].Changed) } do f(n) end end
function M.Total(o, t) local s = 0 for _, v in ipairs(t) do s = s + v end return s end
function M.Size(o, t) return #t end
function M.Make(o, x, y) return vec(x, y) end
function M.Fail(o, n) bad("bad call " .. n) end
local meta = {
  __index = function(o, k)
    if type(k) == "number" then if k < 0 or k > 9 then bad("bad index " .. k) end return data[o][k] or 0 end
    if get[k] then return get[k](o) end
    return M[k]
  end,
  __newindex = function(o, k, v) if type(k) == "number" then if k < 0 or k > 9 then bad("bad index " .. k) end data[o][k] = v else set[k](o, v) end end,
  __tostring = function(o) return "node " .. data[o].N end, __len = function(o) return data[o].N end }
local function env(out)
  local e, left = setmetatable({}, { __index = _G }), 400
  function e.P(...)
    left = left - 1 if left < 0 then bad("bad: much") end
    local t = { ... } for i = 1, select("#", ...) do t[i] = tostring(t[i]) end out[#out + 1] = table.concat(t, " ")
  end
  function e.Node(n) local o = setmetatable({}, meta) data[o] = { N = n, S = "n" .. n, B = false, Field = 0, P = vec(0, 0), Changed = {} } return o end
  e.Static = { Twice = function(n) return 2 * n end }
  function e.add(a, b) return a + b end
  function e.join(a, b) return a .. "+" .. b end
  function e.apply(f, n) return (f((f(n)))) end
  function e.same(n) return n end
  function e.nothing() end
  function e.fail(n) bad("bad delegate " .. n) end
  function e.call(f, ...) return f(...) end
  e.tail = e.call
  return e
end
local f = assert(io.open(arg[1], "rb")) local all = f:read("*a") .. "\n--@@@\n" f:close()
local n = 0
for program in all:gmatch("(.-)\n%-%-@@@\n") do
  n = n + 1
  local out = {}
  local ok, e = pcall(load(program, "=c", "t", env(out)) or function() error("SYNTAX", 0) end)
  print("#" .. n) for _, l in ipairs(out) do print(l) end print(ok and "END" or "ERROR " .. tostring(e))
end
