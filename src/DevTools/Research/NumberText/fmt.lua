-- The texts of one number, one line: the same function for lua5.2, lua 5.5 and MoonSharp in both versions.
-- REAL52 is set by real.lua for Lua 5.2 itself: MoonSharp writes a whole number with all its digits up to 2^53,
-- where Lua 5.2 writes "%.14g", so the line of Lua 5.2 takes "%.0f" for those.
local format, tostring, floor, concat = string.format, tostring, math.floor, table.concat
local tointeger = math.type and math.tointeger
local real52 = REAL52
local parts = {}

return function(x)
	local text = tostring(x)

	if real52 and x == floor(x) and x >= -2^53 and x <= 2^53 then
		text = format("%.0f", x)
	end

	parts[1] = text
	parts[2] = real52 and text or x .. ""
	parts[3] = real52 and ("<" .. text) or "<" .. x
	parts[4] = real52 and text or format("%s", x)
	parts[5] = format("%.14g", x)
	parts[6] = format("%.2f", x)
	parts[7] = format("%.0f", x)
	parts[8] = format("%g", x)
	parts[9] = format("%.3f", x)
	parts[10] = format("%6.1f", x)
	parts[11] = format("%.17g", x)
	parts[12] = format("%e", x)
	local n = 12

	-- Lua 5.5: the integer of a whole float has texts of its own.
	local i = tointeger and tointeger(x)

	if i then
		parts[13], parts[14], parts[15] = tostring(i), i .. "", format("%d", i)
		n = 15
	end

	return concat(parts, "\t", 1, n)
end
