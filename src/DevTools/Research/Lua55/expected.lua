-- expected.lua <cases>: prints what this Lua gives for each case of number-cases.txt, one line per case (README.md).
local out = {}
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
    print(r)
  end
end
