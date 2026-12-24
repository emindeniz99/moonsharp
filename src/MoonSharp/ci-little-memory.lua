-- Run with a small heap (DOTNET_GCHeapHardLimit, see ci.yml). A text that does not fit is an error that pcall
-- catches, not an OutOfMemoryException of the host. In a process of its own, because in one with other tests the
-- memory that they left behind decides what fits.
local s = string.rep('x', 5e6)
local many = {}
for i = 1, 60 do many[i] = s end

local function sixty(f)
	local t = {}
	for i = 1, 60 do t[i] = f(i) end
end

local cases = {
	{ "rep of a long string", function() return string.rep(s, 60) end },
	{ "rep", function() return string.rep('x', 2e8) end },
	{ "format %s", function() return string.format(string.rep('%s', 60), table.unpack(many)) end },
	{ "format %q", function() return string.format('%q', string.rep('\1', 6e7)) end },
	{ "gsub, string", function() return string.gsub(string.rep('a', 1e6), 'a', string.rep('z', 1000)) end },
	{ "gsub, function", function() return string.gsub(string.rep('a', 60), 'a', function() return s end) end },
	{ "table.concat", function() return table.concat(many) end },
	{ "table.concat, separator", function() return table.concat(many, ',') end },
	{ "json.serialize", function() return json.serialize(many) end },
	{ "load", function() return assert(load(function() return s end)) end },
	{ "..", function() sixty(function(i) return s .. i end) end },
	{ "upper", function() sixty(function() return s:upper() end) end },
	{ "lower", function() local u = s:upper() sixty(function() return u:lower() end) end },
	{ "reverse", function() sixty(function() return s:reverse() end) end },
	{ "sub", function() sixty(function() return s:sub(2) end) end },
	{ "match", function() sixty(function() return s:match('x(x+)') end) end },
	{ "os.date", function() return os.date(string.rep('%c', 1e7)) end },
}

if string.pack then -- Lua 5.5
	local indexed = setmetatable({}, { __index = many, __len = function() return 60 end })
	cases[#cases + 1] = { "table.concat, __index", function() return table.concat(indexed, ',') end }
	cases[#cases + 1] = { "pack", function() return string.pack(string.rep('s', 60), table.unpack(many)) end }
	cases[#cases + 1] = { "pack, padding", function() return string.pack('c200000000', '') end }
	cases[#cases + 1] = { "unpack", function() local p = string.pack('s', s) sixty(function() return (string.unpack('s', p)) end) end }
	cases[#cases + 1] = { "warn", function() warn('@on') warn(table.unpack(many)) end }
end

for _, case in ipairs(cases) do
	collectgarbage()
	local ok, message = pcall(case[2])
	assert(not ok, case[1] .. ": no error")
	assert(tostring(message):find("not enough memory", 1, true), case[1] .. ": " .. tostring(message))

	local n = 0
	for i = 1, 100 do n = n + i end
	assert(n == 5050)
end

print("not enough memory: " .. #cases .. " cases caught")
