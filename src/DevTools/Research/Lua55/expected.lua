-- expected.lua <cases> [loose]: prints what this Lua gives for each case of number-cases.txt, one line per case
-- (README.md). "loose", for generated programs, leaves out what differs by design: the position and the variable
-- name in a message, addresses, and the sign that the C library prints for a NaN.
local loose = arg[2] == "loose"
for line in io.lines(arg[1]) do
  if line ~= "" and line:sub(1, 1) ~= "#" then
    local f, err = load(line, "=c")
    local r
    if not f then r = "syntax: " .. err:gsub("^c:%d+: ", "")
    else
      local res = table.pack(pcall(f))
      if not res[1] then r = "error: " .. tostring(res[2]):gsub("^c:%d+: ", "")
      else local p = {} for i = 2, res.n do p[#p + 1] = tostring(res[i]) end r = table.concat(p, " ") end
    end
    if loose then
      r = r:gsub("=?c:%(?[%d,%-]+%)?: ", ""):gsub(" %(%a+ '[^']*'%)", ""):gsub("(%a+: )0?x?%x%x%x%x+", "%1addr"):gsub("%-nan", "nan")
    end
    print(r)
  end
end
