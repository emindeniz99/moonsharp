-- weak_steps.lua PROGRAMS: what weak/ writes, by the Lua that runs it.
collectgarbage("stop") -- only where the host here collects
local f = assert(io.open(arg[1], "rb")) local all = f:read("*a") f:close()
local function parts(s, sep)
  local at = 1
  return function()
    if not at then return end
    local from, to = s:find(sep, at, true)
    local text = s:sub(at, (from or 0) - 1)
    at = to and to + 1
    return text
  end
end
local n = 0
for program in parts(all, "\n--@@@\n") do
  n = n + 1
  print("#" .. n)
  local env = setmetatable({ P = print }, { __index = _G })
  for step in parts(program, "\n--@@\n") do
    local ok, message = pcall(assert(load(step, "=c", "t", env)))
    if not ok then print("ERROR " .. tostring(message)) end
    collectgarbage() collectgarbage()
  end
end
