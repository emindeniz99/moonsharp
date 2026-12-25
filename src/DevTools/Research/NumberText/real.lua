-- lua5.2 real.lua <file> / lua5.5 real.lua <file>: a line of fmt.lua for each double of the file (8 bytes each,
-- little endian), as Lua itself writes it.
local path = arg[1]
REAL52 = _VERSION == "Lua 5.2"
local line = dofile((arg[0]:gsub("real%.lua$", "fmt.lua")))
local file = assert(io.open(path, "rb"))
local byte, ldexp, write = string.byte, math.ldexp, io.write
local unpack = string.unpack
local huge = math.huge

local function double(s, at)
	if unpack then return (unpack("<d", s, at)) end
	local b1, b2, b3, b4, b5, b6, b7, b8 = byte(s, at, at + 7)
	local mantissa = b1 + b2 * 2^8 + b3 * 2^16 + b4 * 2^24 + b5 * 2^32 + b6 * 2^40 + (b7 % 16) * 2^48
	local exponent = (b8 % 128) * 16 + (b7 - b7 % 16) / 16
	local x

	if exponent == 0 then x = ldexp(mantissa, -1074)
	elseif exponent == 2047 then x = huge -- the generator writes no NaN
	else x = ldexp(mantissa + 2^52, exponent - 1075) end

	return b8 >= 128 and -x or x
end

while true do
	local block = file:read(8 * 4096)
	if not block then break end

	for at = 1, #block, 8 do
		write(line(double(block, at)), "\n")
	end
end
