local files = {...}
local srcs, total = {}, 0
for _, f in ipairs(files) do local h = io.open(f) local s = h:read("*a"):gsub("^#[^\n]*", "") h:close() if load(s) then srcs[#srcs+1] = s total = total + #s end end
local best = math.huge
for r = 1, 15 do local t = os.clock() for i = 1, #srcs do load(srcs[i]) end t = os.clock() - t if t < best then best = t end end
print(("lua5.2: ns per KB best %.0f; %d sources %d bytes; one load of all %.1f ms"):format(best * 1e9 / (total / 1024), #srcs, total, best * 1e3))
