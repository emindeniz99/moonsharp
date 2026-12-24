-- usage: lua harness.lua cases.txt    cases separated by lines "--@@@"; with HOST set it returns its function instead
local type, mtype, fmt, tostring, select, concat, pcall, load, byte = type, math.type, string.format, tostring, select, table.concat, pcall, load, string.byte
local function show(v)
  local t = mtype(v)
  if t == "integer" then return fmt("%d", v) .. "i" .. (tostring(v) == fmt("%d", v) and "" or tostring(v)) end
  if t == "float" then return v ~= v and "nan" or fmt("%.17g", v) .. "f" .. tostring(v) end
  if type(v) == "string" then return '"' .. v:gsub("(%a+): 0?x?%x%x%x%x%x%x%x%x+", "%1: ADDR"):gsub("[^\32-\126]", function(x) return "\\" .. byte(x) .. "," end) .. '"' end
  return (v == nil or type(v) == "boolean") and tostring(v) or "<" .. type(v) .. ">"
end
local function run(src)
  local out = {}
  local env = setmetatable({F = function() end, P = function(...)
    if #out > 80 then error("toomuch", 0) end
    local o = {}
    for i = 1, select("#", ...) do o[i] = show((select(i, ...))) end
    out[#out + 1] = concat(o, " ")
  end}, {__index = _G})
  local f, e = load(src, "=c", "t", env)
  if not f then return "SYNTAX " .. e .. "\n" end
  local ok, e = pcall(f)
  out[#out + 1] = "END " .. show(ok) .. " " .. show(e)
  return concat(out, "\n") .. "\n"
end
if HOST then return run end
local n = 0
for src in (io.open(arg[1]):read("a") .. "\n--@@@\n"):gmatch("(.-)\n%-%-@@@\n") do n = n + 1 io.write("#", n, "\n", run(src)) end
