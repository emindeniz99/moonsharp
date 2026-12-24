-- Doubling tests: each case runs at n, 2n, 4n and 8n, and the driver fits the exponent of time over n.
-- Runs in Lua 5.2 (lua5.2 cases.lua [filter] [repetitions]) and in the harness of this folder, which
-- also gives gap(): the longest time between two calls of the interrupt handler since the last gap().
--
-- A case is case(name, n, make [, options]): make(n) prepares the input and returns the function to
-- time. Options: fixed = true keeps the first n as given (the driver otherwise doubles n, at most six
-- times, until a run takes 2 ms), max = the largest n to try, moon = true for a case that only this engine can run.

local C = {}
local function case(name, n, make, opt)
	opt = opt or {}
	C[#C + 1] = { name = name, n = n, make = make, opt = opt }
end

local rep, concat, unpack = string.rep, table.concat, table.unpack
local floor = math.floor

local function seq(n) local t = {} for i = 1, n do t[i] = i end return t end

local function shuffled(n)
	local t, x = seq(n), 12345
	for i = n, 2, -1 do
		x = (x * 1103515245 + 12345) % 2147483648
		local j = x % i + 1
		t[i], t[j] = t[j], t[i]
	end
	return t
end

local function words(n)
	local t = {}
	for i = 1, n do t[i] = "w" .. (i * 7919 % 1000) end
	return concat(t, " ")
end

------------------------------------------------------------------------------------------------- tables

case("t_append_len", 20000, function(n) return function() local t = {} for i = 1, n do t[#t + 1] = i end end end)
case("t_append_insert", 20000, function(n) return function() local t = {} local ins = table.insert for i = 1, n do ins(t, i) end end end)
case("t_fill_index", 20000, function(n) return function() local t = {} for i = 1, n do t[i] = i end end end)
case("t_fill_from_2", 20000, function(n) return function() local t = {} for i = 2, n do t[i] = i end end end)
case("t_fill_from_0", 20000, function(n) return function() local t = {} for i = 0, n do t[i] = i end end end)
case("t_fill_after_field", 20000, function(n) return function() local t = { n = 0 } for i = 1, n do t[i] = i end t.n = n end end)
case("t_sieve_from_2", 20000, function(n) return function()
	local t, count = {}, 0
	for i = 2, n do t[i] = true end
	for i = 2, n do if t[i] then count = count + 1 for j = i + i, n, i do t[j] = false end end end
	return count end end)
case("t_fill_reverse", 20000, function(n) return function() local t = {} for i = n, 1, -1 do t[i] = i end return #t end end)
case("t_fill_evens_odds", 20000, function(n) return function()
	local t = {} for i = 2, n, 2 do t[i] = i end for i = 1, n, 2 do t[i] = i end return #t end end)
case("t_fill_shuffled", 20000, function(n) local p = shuffled(n) return function()
	local t = {} for i = 1, n do t[p[i]] = i end return #t end end)
case("t_read_seq", 20000, function(n) local t = seq(n) return function() local s = 0 for i = 1, n do s = s + t[i] end return s end end)
case("t_ipairs", 20000, function(n) local t = seq(n) return function() local s = 0 for _, v in ipairs(t) do s = s + v end return s end end)
case("t_pairs_array", 20000, function(n) local t = seq(n) return function() local s = 0 for _, v in pairs(t) do s = s + v end return s end end)
case("t_next_array", 20000, function(n) local t = seq(n) return function() local k = next(t) while k do k = next(t, k) end end end)
case("t_hash_int_sparse", 20000, function(n) return function() local t = {} for i = 1, n do t[i * 7919] = i end end end)
case("t_hash_float", 20000, function(n) return function() local t = {} for i = 1, n do t[i + 0.5] = i end end end)
case("t_hash_neg", 20000, function(n) return function() local t = {} for i = 1, n do t[-i] = i end end end)
case("t_hash_str_get", 20000, function(n)
	local t, keys = {}, {}
	for i = 1, n do keys[i] = "k" .. i t[keys[i]] = i end
	return function() local s = 0 for i = 1, n do s = s + t[keys[i]] end return s end end)
case("t_hash_str_set", 20000, function(n)
	local keys = {}
	for i = 1, n do keys[i] = "k" .. i end
	return function() local t = {} for i = 1, n do t[keys[i]] = i end end end)
case("t_hash_table_keys", 20000, function(n)
	local keys = {}
	for i = 1, n do keys[i] = {} end
	return function() local t = {} for i = 1, n do t[keys[i]] = i end for i = 1, n do t[keys[i]] = nil end end end)
case("t_pairs_hash", 20000, function(n)
	local t = {} for i = 1, n do t["k" .. i] = i end
	return function() local s = 0 for _, v in pairs(t) do s = s + v end return s end end)
case("t_next_hash", 20000, function(n)
	local t = {} for i = 1, n do t["k" .. i] = i end
	return function() local k = next(t) while k do k = next(t, k) end end end)
case("t_clear_pairs_hash", 20000, function(n) return function()
	local t = {} for i = 1, n do t[i * 7919] = i end
	for k in pairs(t) do t[k] = nil end end end)
case("t_clear_pairs_array", 20000, function(n) return function()
	local t = seq(n)
	for k in pairs(t) do t[k] = nil end end end)
-- next(t) from the start after each removal: quadratic in Lua 5.2 too
case("t_drain_next_hash", 2000, function(n) return function()
	local t = {} for i = 1, n do t[i * 7919] = i end
	while true do local k = next(t) if k == nil then break end t[k] = nil end end end)
case("t_drain_next_array", 2000, function(n) return function()
	local t = seq(n)
	while true do local k = next(t) if k == nil then break end t[k] = nil end end end)
case("t_queue_window", 20000, function(n) return function()
	local q, head, tail = {}, 1, 1
	for i = 1, n do
		q[tail] = i tail = tail + 1
		if tail - head > 100 then q[head] = nil head = head + 1 end
	end end end)
case("t_stack_push_pop", 20000, function(n) return function()
	local t = {}
	for r = 1, 4 do
		for i = 1, n do t[#t + 1] = i end
		for i = n, 1, -1 do t[i] = nil end
	end end end)
case("t_grow_shrink_hash", 20000, function(n) return function()
	local t = {}
	for r = 1, 4 do
		for i = 1, n do t[i * 7919 + r] = i end
		for i = 1, n do t[i * 7919 + r] = nil end
	end end end)
-- one key lives at a time, n different keys in turn
case("t_one_live_key", 20000, function(n) return function()
	local t = {}
	for i = 1, n do t[i * 7919] = true t[i * 7919] = nil end end end)
case("t_set_swap_remove", 20000, function(n) return function()
	local t, len = {}, 0
	for i = 1, n do len = len + 1 t[len] = i end
	local x = 7
	while len > 0 do
		x = (x * 1103515245 + 12345) % 2147483648
		local j = x % len + 1
		t[j] = t[len] t[len] = nil len = len - 1
	end end end)

-- 2,000 stores to one key of a table of n values: O(1) each in Lua
case("t_flip_first", 5000, function(n) local t = seq(n) return function()
	for i = 1, 1000 do t[1] = nil t[1] = 1 end end end, { fixed = true })
case("t_flip_middle", 5000, function(n) local t, m = seq(n), floor(n / 2) return function()
	for i = 1, 1000 do t[m] = nil t[m] = 1 end end end, { fixed = true })
case("t_flip_first_hash", 5000, function(n)
	local t = {} for i = n, 1, -1 do t[i] = i end
	return function() for i = 1, 1000 do t[1] = nil t[1] = 1 end end end, { fixed = true })
case("t_hole_len", 5000, function(n) local t, m = seq(n), floor(n / 2) return function()
	local s = 0 for i = 1, 1000 do t[m] = nil s = s + #t t[m] = 1 end return s end end, { fixed = true })
-- an array that loses every second value from the end while new named keys arrive
case("t_holes_from_end", 2000, function(n) return function()
	local t = seq(n)
	for i = n - 1, 1, -2 do t[i] = nil t["x" .. i] = true end end end)
case("t_holes_from_start", 2000, function(n) return function()
	local t = seq(n)
	for i = 1, n, 2 do t[i] = nil t["x" .. i] = true end end end)
case("t_holes_random", 2000, function(n) local p = shuffled(n) return function()
	local t = seq(n)
	for i = 1, n, 2 do t[p[i]] = nil t["x" .. i] = true end end end)
case("t_sparse_ids", 20000, function(n) return function()
	local objs, nextid, x = {}, 1, 99
	for i = 1, 1000 do objs[nextid] = {} nextid = nextid + 1 end
	for i = 1, n do
		x = (x * 1103515245 + 12345) % 2147483648
		local id = nextid - 1 - x % 1000
		objs[id] = nil
		objs[nextid] = true nextid = nextid + 1
	end end end)

case("t_insert_front_200", 5000, function(n) local t = seq(n) return function()
	for i = 1, 200 do table.insert(t, 1, i) end end end, { fixed = true })
case("t_remove_front_200", 5000, function(n) local t = seq(n + 200) return function()
	for i = 1, 200 do table.remove(t, 1) end end end, { fixed = true })
case("t_remove_end", 20000, function(n) return function()
	local t = seq(n) for i = 1, n do table.remove(t) end end end)
case("t_concat", 20000, function(n) local t = seq(n) return function() return #concat(t) end end)
case("t_concat_sep", 20000, function(n) local t = seq(n) return function() return #concat(t, ", ") end end)
case("t_unpack", 20000, function(n) local t = seq(n) return function() return select("#", unpack(t)) end end, { max = 160000 })
case("t_pack_unpack", 20000, function(n) local t = seq(n) return function() return #table.pack(unpack(t)) end end, { max = 160000 })
case("t_ctor_vararg", 20000, function(n) local t = seq(n) return function() return #{ unpack(t) } end end, { max = 160000 })
case("t_sort_random", 5000, function(n) return function() local t = shuffled(n) table.sort(t) end end)
case("t_sort_sorted", 5000, function(n) return function() local t = seq(n) table.sort(t) end end)
case("t_sort_reversed", 5000, function(n) return function()
	local t = {} for i = 1, n do t[i] = n - i end table.sort(t) end end)
case("t_sort_equal", 5000, function(n) return function()
	local t = {} for i = 1, n do t[i] = 7 end table.sort(t) end end)
case("t_sort_few_distinct", 5000, function(n) return function()
	local t = shuffled(n) for i = 1, n do t[i] = t[i] % 4 end table.sort(t) end end)
case("t_sort_organ_pipe", 5000, function(n) return function()
	local t = {} for i = 1, n do t[i] = (i <= n / 2) and i or (n - i) end table.sort(t) end end)
case("t_sort_sawtooth", 5000, function(n) return function()
	local t = {} for i = 1, n do t[i] = i % 16 end table.sort(t) end end)
case("t_sort_strings", 5000, function(n) return function()
	local t = shuffled(n) for i = 1, n do t[i] = "key" .. t[i] end table.sort(t) end end)
case("t_sort_cmp", 2000, function(n) return function()
	local t = shuffled(n) table.sort(t, function(a, b) return a > b end) end end)
case("t_sort_cmp_le", 2000, function(n) return function()
	local t = shuffled(n) for i = 1, n do t[i] = t[i] % 8 end
	return pcall(table.sort, t, function(a, b) return a <= b end) end end)
case("t_sort_cmp_true", 2000, function(n) return function()
	local t = shuffled(n) return pcall(table.sort, t, function(a, b) return true end) end end)
case("t_sort_cmp_false", 2000, function(n) return function()
	local t = shuffled(n) return pcall(table.sort, t, function(a, b) return false end) end end)
case("t_sort_cmp_random", 2000, function(n) return function()
	local t, x = shuffled(n), 5
	return pcall(table.sort, t, function(a, b)
		x = (x * 1103515245 + 12345) % 2147483648 return x % 2 == 0 end) end end)
case("t_objects_xy", 20000, function(n) return function()
	local t = {} for i = 1, n do t[i] = { x = i, y = i } end end end)
case("t_copy_pairs", 20000, function(n)
	local t = {} for i = 1, n do t["k" .. i] = i end
	return function() local c = {} for k, v in pairs(t) do c[k] = v end end end)

-- hostile keys: every key lands in one bucket of this engine's hash part (ordinary keys for Lua 5.2)
case("t_collide_int", 1000, function(n) return function()
	local t = {}
	for p = 1, n do
		local k = (p * 340573321) % 4294967296
		if k >= 2147483648 then k = k - 4294967296 end
		t[k] = p
	end end end, { max = 16000 })
case("t_collide_float", 1000, function(n) return function()
	local t = {}
	for p = 1, n do t[p * 4294967297 + 0.5] = p end end end, { max = 16000 })
case("t_collide_huge_int", 1000, function(n) return function()
	local t = {}
	for p = 1, n do t[p * 4294967297] = p end end end, { max = 16000 })

------------------------------------------------------------------------------------------------ strings

-- Strings with one hash on Mono 6.8, whose String.GetHashCode is Marvin with a fixed seed (12874512, read
-- from its mscorlib). A stage is four characters in two forms that leave Marvin's state the same: two
-- first blocks after which p1 is equal (one in 2^32 pairs, so found among 2^17 tries) and a second block
-- that makes p0 equal. 14 stages give 16,384 keys. Ordinary keys on .NET 8, whose seed is new in each
-- process. Characters above 255, so not for Lua 5.2.
if host then
	local stages = { { 26590, 49959, 7032, 46326, 38930, 22161, 65, 65 },
		{ 12553, 38730, 23328, 615, 50259, 42862, 65, 65 },
		{ 32767, 1088, 49544, 24836, 52198, 35341, 65, 65 },
		{ 53780, 38202, 1172, 38259, 44237, 52233, 65, 65 },
		{ 45696, 1969, 36474, 48912, 46941, 29586, 65, 65 },
		{ 12110, 23377, 45873, 38371, 18941, 25575, 65, 65 },
		{ 51321, 13080, 42416, 43938, 48624, 7266, 65, 65 },
		{ 17826, 53271, 21753, 11890, 23126, 19194, 65, 65 },
		{ 37595, 49687, 34061, 15870, 51856, 1587, 65, 65 },
		{ 26730, 47527, 54345, 19317, 1578, 12378, 65, 65 },
		{ 44387, 49799, 29992, 31006, 34453, 18945, 65, 65 },
		{ 34438, 37820, 6751, 8675, 10220, 29155, 65, 65 },
		{ 46794, 3539, 20633, 16986, 25535, 39346, 65, 65 },
		{ 41115, 30187, 8029, 47434, 18029, 47612, 65, 65 } }
	case("t_collide_string_mono", 1000, function(n)
		local keys = {}
		for i = 0, n - 1 do
			local parts, bits = {}, i
			for stage = 1, 14 do
				local s = stages[stage]
				local from = bits % 2 * 4
				bits = math.floor(bits / 2)
				parts[stage] = string.char(s[from + 1], s[from + 2], s[from + 3], s[from + 4])
			end
			keys[i + 1] = concat(parts)
		end
		return function() local t = {} for i = 1, n do t[keys[i]] = i end end end, { max = 16000, moon = true })
end

case("s_concat_loop", 2000, function(n) return function() local s = "" for i = 1, n do s = s .. "x" end return #s end end)
case("s_concat_chain_run", 20, function(n)
	local f = assert(load("local a = ... return " .. rep("a", n, " .. ")))
	local a = rep("x", 100)
	return function() for i = 1, 20 do f(a) end end end, { fixed = true, max = 160 })
case("s_rep", 100000, function(n) return function() return #rep("ab", n) end end)
case("s_rep_sep", 100000, function(n) return function() return #rep("ab", n, ",") end end)
case("s_rep_empty", 1000000, function(n) return function() return #rep("", n) end end)
case("s_upper", 100000, function(n) local s = rep("ab", n) return function() return #s:upper() end end)
case("s_reverse", 100000, function(n) local s = rep("ab", n) return function() return #s:reverse() end end)
case("s_sub_small", 20000, function(n) local s = rep("ab", n) return function()
	local c = 0 for i = 1, n do c = c + #s:sub(i, i + 9) end return c end end)
case("s_sub_large_100", 100000, function(n) local s = rep("ab", n) return function()
	local c = 0 for i = 1, 100 do c = c + #s:sub(2) end return c end end, { fixed = true })
case("s_byte_all", 20000, function(n) local s = rep("ab", n / 2) return function() return select("#", s:byte(1, -1)) end end, { max = 160000 })
case("s_byte_loop", 20000, function(n) local s = rep("ab", n / 2) return function()
	local c = 0 for i = 1, n do c = c + s:byte(i) end return c end end)
case("s_char_many", 20000, function(n) local t = {} for i = 1, n do t[i] = 65 end
	return function() return #string.char(unpack(t)) end end, { max = 160000 })
case("s_format_s_long", 100000, function(n) local s = rep("ab", n) return function() return #string.format("%s%s", s, s) end end)
case("s_format_q_long", 100000, function(n) local s = rep('a"\n', n) return function() return #string.format("%q", s) end end)
case("s_format_d_loop", 20000, function(n) return function()
	local c = 0 for i = 1, n do c = c + #string.format("%d:%5.2f", i, i) end return c end end)
case("s_format_many_args", 20000, function(n) local f, t = rep("%d", n), seq(n)
	return function() return #string.format(f, unpack(t)) end end, { max = 160000 })
case("s_find_plain_end", 100000, function(n) local s = rep("ab", n) .. "c" return function() return s:find("c", 1, true) end end)
case("s_find_plain_worst", 2000, function(n) local s, p = rep("a", n), rep("a", n / 2) .. "b"
	return function() return s:find(p, 1, true) end end)
case("s_find_plain_worst_tail", 2000, function(n) local s, p = rep("a", n), rep("a", n / 4) .. "b" .. rep("a", n / 4)
	return function() return s:find(p, 1, true) end end)
case("s_find_pattern_end", 100000, function(n) local s = rep("ab", n) .. "c" return function() return s:find("c") end end)
case("s_find_class_end", 100000, function(n) local s = rep("ab", n) .. "7" return function() return s:find("%d+") end end)
case("s_find_from_end_loop", 2000, function(n) local s = rep("ab", n) return function()
	local c = 0 for i = 1, 2 * n, 2 do c = c + s:find("a", i, true) end return c end end)
case("s_match_anchor_loop", 2000, function(n) local s = rep("ab", n) return function()
	local c = 0 for i = 1, 2 * n, 2 do if s:match("^ab", i) then c = c + 1 end end return c end end)
case("s_gmatch_words", 20000, function(n) local s = words(n) return function()
	local c = 0 for w in s:gmatch("%a+") do c = c + 1 end return c end end)
case("s_gmatch_chars", 20000, function(n) local s = rep("ab", n / 2) return function()
	local c = 0 for w in s:gmatch(".") do c = c + 1 end return c end end)
case("s_gsub_string", 20000, function(n) local s = words(n) return function() return #s:gsub("w", "xy") end end)
case("s_gsub_function", 20000, function(n) local s = words(n) return function() return #s:gsub("%d+", function(d) return d end) end end)
case("s_gsub_table", 20000, function(n) local s = words(n) return function() return #s:gsub("%d+", { ["7"] = "seven" }) end end)
case("s_gsub_captures", 20000, function(n) local s = words(n) return function() return #s:gsub("(%a)(%d+)", "%2%1") end end)
case("s_gsub_empty_pattern", 20000, function(n) local s = rep("ab", n / 2) return function() return #s:gsub("", "-") end end)
case("s_gsub_no_match", 100000, function(n) local s = rep("ab", n) return function() return #s:gsub("c", "d") end end)
case("s_split_join", 20000, function(n) local s = words(n) return function()
	local t = {} for w in s:gmatch("%S+") do t[#t + 1] = w end return #concat(t, ",") end end)
case("s_eq_long_1000", 100000, function(n)
	local a, b = rep("ab", n), rep("ab", n / 2) .. rep("ab", n / 2)
	return function() local c = 0 for i = 1, 1000 do if a == b then c = c + 1 end end return c end end, { fixed = true })
case("s_lt_long_1000", 100000, function(n)
	local a, b = rep("ab", n), rep("ab", n / 2) .. rep("ab", n / 2)
	return function() local c = 0 for i = 1, 1000 do if a < b then c = c + 1 end end return c end end, { fixed = true })
case("s_key_long_get_1000", 100000, function(n)
	local a = rep("ab", n) local t = { [a] = 1 }
	return function() local c = 0 for i = 1, 1000 do c = c + t[a] end return c end end, { fixed = true })
case("s_key_long_miss_1000", 100000, function(n)
	local a = rep("ab", n) local t = { x = 1 }
	return function() local c = 0 for i = 1, 1000 do if t[a] then c = c + 1 end end return c end end, { fixed = true })
case("s_len_1000", 100000, function(n) local a = rep("ab", n)
	return function() local c = 0 for i = 1, 1000 do c = c + #a end return c end end, { fixed = true })
case("s_tostring_loop", 20000, function(n) return function() local c = 0 for i = 1, n do c = c + #tostring(i + 0.5) end return c end end)
case("s_tonumber_digits", 2000, function(n) local s = rep("9", n) return function() return tonumber(s) end end)
case("s_tonumber_fraction", 2000, function(n) local s = "0." .. rep("3", n) return function() return tonumber(s) end end)
case("s_tonumber_hex", 2000, function(n) local s = "0x" .. rep("f", n) return function() return tonumber(s) end end)
case("s_tonumber_spaces", 20000, function(n) local s = rep(" ", n) .. "1" return function() return tonumber(s) end end)
case("s_tonumber_base", 2000, function(n) local s = rep("z", n) return function() return tonumber(s, 36) end end)
case("s_number_to_string_big", 20000, function(n) return function()
	local c = 0 for i = 1, n do c = c + #(1e300 .. "") end return c end end)
case("s_num_concat_loop", 20000, function(n) return function()
	local c = 0 for i = 1, n do c = c + #("id" .. i) end return c end end)

-- patterns that backtrack: quadratic and cubic in Lua 5.2 too
case("p_lazy_quadratic", 1000, function(n) local s = rep("a", n) return function() return s:find(".-b") end end)
case("p_two_stars_cubic", 100, function(n) local s = rep("a", n) return function() return s:find("a*a*b") end end, { max = 1600 })
case("p_class_star_quadratic", 1000, function(n) local s = rep("a", n) return function() return s:find("[%w]*b") end end)
case("p_gsub_star_tail", 1000, function(n) local s = rep("a", n) return function() return s:gsub("a*b", "") end end)
case("p_balance", 20000, function(n) local s = rep("(", n) .. rep(")", n) return function() return s:find("%b()") end end)
case("p_balance_unclosed", 1000, function(n) local s = rep("(", n) return function() return s:find("%b()") end end)
case("p_frontier", 20000, function(n) local s = words(n) return function() return #s:gsub("%f[%a]%a+", "x") end end)
case("p_anchor_no_match", 20000, function(n) local s = rep("a", n) return function() return s:find("^b") end end)
case("p_capture_position", 20000, function(n) local s = rep("ab", n / 2) return function()
	local c = 0 for p in s:gmatch("()a") do c = c + p end return c end end)

-------------------------------------------------------------------------- functions, calls, coroutines

case("f_recursion", 20000, function(n)
	local function f(i) if i == 0 then return 0 end return 1 + f(i - 1) end
	return function() return f(n) end end, { max = 160000 })
case("f_tail_calls", 20000, function(n)
	local function f(i, acc) if i == 0 then return acc end return f(i - 1, acc + 1) end
	return function() return f(n, 0) end end)
case("f_closures", 20000, function(n) return function()
	local t = {} for i = 1, n do t[i] = function() return i end end end end)
case("f_select_each", 1000, function(n) local t = seq(n) return function()
	local function sum(...) local s = 0 for i = 1, select("#", ...) do s = s + select(i, ...) end return s end
	return sum(unpack(t)) end end)
case("f_vararg_forward_100", 2000, function(n) local t = seq(n) return function()
	local function f(d, ...) if d == 0 then return select("#", ...) end return f(d - 1, ...) end
	return f(100, unpack(t)) end end, { fixed = true })
case("f_vararg_table_100", 2000, function(n) local t = seq(n) return function()
	local function f(...) local a = { ... } return #a end
	local c = 0 for i = 1, 100 do c = c + f(unpack(t)) end return c end end, { fixed = true })
case("f_return_many_100", 2000, function(n) local t = seq(n) return function()
	local function f() return unpack(t) end
	local c = 0 for i = 1, 100 do c = c + select("#", f()) end return c end end, { fixed = true })
case("f_math_max_many_100", 2000, function(n) local t = seq(n) return function()
	local c = 0 for i = 1, 100 do c = c + math.max(unpack(t)) end return c end end, { fixed = true })
case("f_pcall_error_deep_1000", 1000, function(n)
	local function f(d) if d == 0 then local c = 0 for i = 1, 1000 do if not pcall(error, "x") then c = c + 1 end end return c end
		return (f(d - 1)) end
	return function() return f(n) end end, { fixed = true, max = 100000 })
case("f_error_unwind", 20000, function(n)
	local function f(d) if d == 0 then error("x") end return (f(d - 1)) end
	return function() return pcall(f, n) end end, { max = 160000 })
case("f_error_table_unwind", 20000, function(n)
	local function f(d) if d == 0 then error({}) end return (f(d - 1)) end
	return function() return pcall(f, n) end end, { max = 160000 })
case("f_traceback_deep", 2000, function(n)
	local function f(d) if d == 0 then return #debug.traceback() end return (f(d - 1)) end
	return function() return f(n) end end, { max = 100000 })
case("f_traceback_deep_100", 2000, function(n)
	local function f(d) if d == 0 then local c = 0 for i = 1, 100 do c = c + #debug.traceback() end return c end return (f(d - 1)) end
	return function() return f(n) end end, { fixed = true, max = 100000 })
case("f_coroutine_create", 5000, function(n) return function()
	local t = {} for i = 1, n do t[i] = coroutine.create(function() end) end end end)
case("f_coroutine_run", 5000, function(n) return function()
	for i = 1, n do coroutine.wrap(function() coroutine.yield(1) end)() end end end)
case("f_coroutine_switch", 20000, function(n) return function()
	local co = coroutine.wrap(function() while true do coroutine.yield(1) end end)
	for i = 1, n do co() end end end)
case("f_coroutine_switch_deep_1000", 1000, function(n)
	local function f(d) if d == 0 then while true do coroutine.yield(1) end end return (f(d - 1)) end
	return function()
		local co = coroutine.wrap(function() f(n) end)
		for i = 1, 1000 do co() end end end, { fixed = true, max = 100000 })
case("f_coroutine_yield_many_100", 2000, function(n) local t = seq(n) return function()
	local co = coroutine.wrap(function() while true do coroutine.yield(unpack(t)) end end)
	local c = 0 for i = 1, 100 do c = c + select("#", co()) end return c end end, { fixed = true })
case("f_coroutine_chain", 20, function(n)
	local function level(d) if d == 0 then return 1 end return coroutine.wrap(function() return level(d - 1) end)() end
	return function() local c = 0 for i = 1, 200 do c = c + level(n) end return c end end, { fixed = true, max = 160 })
case("f_index_chain_1000", 10, function(n)
	local t = { x = 1 }
	for i = 1, n do t = setmetatable({}, { __index = t }) end
	return function() local c = 0 for i = 1, 1000 do c = c + t.x end return c end end, { fixed = true, max = 80 })
case("f_upvalue_levels_1000", 10, function(n)
	local src = "local x = 0 return " .. rep("function() return ", n) .. "function() x = x + 1 return x end" .. rep(" end", n)
	local f = assert(load(src))()
	for i = 1, n do f = f() end
	return function() local c = 0 for i = 1, 1000 do c = c + f() end return c end end, { fixed = true, max = 80 })
case("f_pcall_nested", 20, function(n)
	local function f(d) if d == 0 then return 1 end return pcall(f, d - 1) end
	return function() for i = 1, 200 do f(n) end end end, { fixed = true, max = 160 })

----------------------------------------------------------------------------- compiler and dump reader

local function compile(src, name) return function() return assert(load(src, name)) end end

case("c_statements", 2000, function(n) return compile("local x = 0\n" .. rep("x = x + 1\n", n)) end)
case("c_blocks", 2000, function(n) return compile(rep("do local a = 1 end\n", n)) end)
case("c_calls", 2000, function(n) return compile(rep("print(1, 'a', x)\n", n)) end)
case("c_numbers_distinct", 2000, function(n) local t = {} for i = 1, n do t[i] = "x = " .. i + 0.5 end
	return compile("local x\n" .. concat(t, "\n")) end)
case("c_strings_distinct", 2000, function(n) local t = {} for i = 1, n do t[i] = "x = 's" .. i .. "'" end
	return compile("local x\n" .. concat(t, "\n")) end)
case("c_strings_same", 2000, function(n) return compile("local x\n" .. rep("x = 'same'\n", n)) end)
case("c_globals_distinct", 2000, function(n) local t = {} for i = 1, n do t[i] = "g" .. i .. " = 1" end
	return compile(concat(t, "\n")) end)
case("c_fields_distinct", 2000, function(n) local t = {} for i = 1, n do t[i] = "t.f" .. i .. " = 1" end
	return compile("local t = {}\n" .. concat(t, "\n")) end)
case("c_add_chain", 2000, function(n) return compile("local a = 1 return " .. rep("a", n, " + ")) end)
case("c_add_chain_constants", 2000, function(n) return compile("return " .. rep("1", n, " + ")) end)
case("c_and_chain", 2000, function(n) return compile("local a = 1 return " .. rep("a", n, " and ")) end)
case("c_compare_ifs", 2000, function(n) return compile("local a = 1\n" .. rep("if a < 2 then a = 3 end\n", n)) end)
case("c_concat_chain", 25, function(n) return compile("local a = 'x' return " .. rep("a", n, " .. ")) end, { fixed = true, max = 150 })
case("c_parens", 25, function(n) return compile("return " .. rep("(", n) .. "1" .. rep(")", n)) end, { fixed = true, max = 150 })
case("c_unary_chain", 25, function(n) return compile("local a = 1 return " .. rep("- ", n) .. "a") end, { fixed = true, max = 150 })
case("c_nested_tables", 25, function(n) return compile("return " .. rep("{", n) .. rep("}", n)) end, { fixed = true, max = 150 })
case("c_nested_functions", 25, function(n)
	return compile("local x return " .. rep("function() return ", n) .. "x" .. rep(" end", n)) end, { fixed = true, max = 150 })
case("c_nested_blocks", 25, function(n) return compile(rep("do ", n) .. rep(" end", n)) end, { fixed = true, max = 150 })
case("c_nested_ifs", 25, function(n) return compile("local a " .. rep("if a then ", n) .. rep(" end", n)) end, { fixed = true, max = 150 })
case("c_index_chain", 2000, function(n) return compile("local a return a" .. rep(".b", n)) end)
case("c_call_chain", 2000, function(n) return compile("local a return a" .. rep("()", n)) end)
case("c_method_chain", 2000, function(n) return compile("local a return a" .. rep(":m()", n)) end)
case("c_long_string", 100000, function(n) return compile("return [[" .. rep("ab", n) .. "]]") end)
case("c_quoted_string", 100000, function(n) return compile("return '" .. rep("ab", n) .. "'") end)
case("c_escapes", 20000, function(n) return compile("return '" .. rep("\\65\\n\\x41", n) .. "'") end)
case("c_comment", 100000, function(n) return compile("--[[" .. rep("ab", n) .. "]] return 1") end)
case("c_line_comments", 20000, function(n) return compile(rep("-- c\n", n) .. " return 1") end)
case("c_blank_lines", 100000, function(n) return compile(rep("\n", n) .. " return 1") end)
case("c_long_line", 2000, function(n) return compile("local x = 0 " .. rep("x = x + 1 ", n)) end)
case("c_number_literal_digits", 2000, function(n) return compile("return " .. rep("9", n)) end)
case("c_number_literal_fraction", 2000, function(n) return compile("return 0." .. rep("3", n)) end)
case("c_ctor_positional", 20000, function(n) return compile("return {" .. rep("1,", n) .. "}") end)
case("c_ctor_named", 2000, function(n) local t = {} for i = 1, n do t[i] = "f" .. i .. " = 1" end
	return compile("return {" .. concat(t, ", ") .. "}") end)
case("c_ctor_strings", 2000, function(n) local t = {} for i = 1, n do t[i] = "'s" .. i .. "'" end
	return compile("return {" .. concat(t, ", ") .. "}") end)
case("c_elseif_chain", 500, function(n)
	return compile("local a = 1 if a == 0 then a = 1 " .. rep("elseif a == 2 then a = 3 ", n) .. "end") end)
case("c_functions", 2000, function(n) local t = {} for i = 1, n do t[i] = "function f" .. i .. "(a, b) return a + b end" end
	return compile(concat(t, "\n")) end)
case("c_local_functions_scoped", 2000, function(n)
	return compile(rep("do local function f(a) return a end end\n", n)) end)
case("c_locals_180_refs", 2000, function(n) local t = {} for i = 1, 180 do t[i] = "local v" .. i .. " = " .. i end
	return compile(concat(t, "\n") .. "\n" .. rep("v1 = v1 + v180\n", n)) end)
case("c_upvalue_refs", 2000, function(n)
	return compile("local x = 0 return function() " .. rep("x = x + 1 ", n) .. " end") end)
case("c_breaks", 2000, function(n)
	return compile("local a while true do " .. rep("if a then break end ", n) .. " end") end)
case("c_gotos_forward", 500, function(n)
	return compile("local a " .. rep("if a then goto done end ", n) .. " ::done::") end)
case("c_labels", 500, function(n) local t = {} for i = 1, n do t[i] = "::l" .. i .. ":: if a then goto l" .. i .. " end" end
	return compile("local a " .. concat(t, " ")) end)
case("c_while_loops", 2000, function(n) return compile("local a " .. rep("while a do a = nil end ", n)) end)
case("c_for_loops", 2000, function(n) return compile(rep("for i = 1, 2 do end ", n)) end)
case("c_closures_shared_upvalue", 2000, function(n)
	return compile("local x = 0 " .. rep("local function f() return x end ", 150) .. rep("do local function g() return x end end ", n)) end)
case("c_run_compiled_statements", 2000, function(n)
	local f = assert(load("local x = 0\n" .. rep("x = x + 1\n", n) .. "return x"))
	return function() return f() end end)
case("d_dump", 2000, function(n)
	local f = assert(load("local x = 0\n" .. rep("x = x + 1\n", n)))
	return function() return #string.dump(f) end end)
case("d_dump_strings", 2000, function(n)
	local t = {} for i = 1, n do t[i] = "x = 's" .. i .. "'" end
	local f = assert(load("local x\n" .. concat(t, "\n")))
	return function() return #string.dump(f) end end)
case("d_dump_functions", 2000, function(n)
	local t = {} for i = 1, n do t[i] = "function f" .. i .. "(a, b) return a + b end" end
	local f = assert(load(concat(t, "\n")))
	return function() return #string.dump(f) end end)
case("d_undump", 2000, function(n)
	local d = string.dump(assert(load("local x = 0\n" .. rep("x = x + 1\n", n))))
	return function() return assert(load(d, "d", "b")) end end)
case("d_undump_strings", 2000, function(n)
	local t = {} for i = 1, n do t[i] = "x = 's" .. i .. "'" end
	local d = string.dump(assert(load("local x\n" .. concat(t, "\n"))))
	return function() return assert(load(d, "d", "b")) end end)
case("d_undump_functions", 2000, function(n)
	local t = {} for i = 1, n do t[i] = "function f" .. i .. "(a, b) return a + b end" end
	local d = string.dump(assert(load(concat(t, "\n"))))
	return function() return assert(load(d, "d", "b")) end end)
case("l_load_reader_pieces", 2000, function(n)
	local piece = "x = x + 1\n"
	return function()
		local i = 0
		return assert(load(function() i = i + 1 if i <= n then return piece end end)) end end)
case("l_load_reader_chars", 20000, function(n)
	local src = rep("x = 1\n", n / 6)
	return function()
		local i = 0
		return assert(load(function() i = i + 1 if i <= #src then return src:sub(i, i) end end)) end end)

--------------------------------------------------------------------------------- this engine only

if json then
	case("j_parse_array", 20000, function(n) local s = "[" .. rep("1,", n) .. "1]" return function() return json.parse(s) end end, { moon = true })
	case("j_parse_objects", 5000, function(n) local s = "[" .. rep('{"a":1,"b":"x"},', n) .. "1]" return function() return json.parse(s) end end, { moon = true })
	case("j_parse_object_keys", 5000, function(n) local t = {} for i = 1, n do t[i] = '"k' .. i .. '":1' end
		local s = "{" .. concat(t, ",") .. "}" return function() return json.parse(s) end end, { moon = true })
	case("j_parse_string", 100000, function(n) local s = '"' .. rep("ab", n) .. '"' return function() return json.parse("[" .. s .. "]") end end, { moon = true })
	case("j_parse_escapes", 20000, function(n) local s = '"' .. rep("\\n\\u0041", n) .. '"' return function() return json.parse("[" .. s .. "]") end end, { moon = true })
	case("j_serialize_array", 20000, function(n) local t = seq(n) return function() return #json.serialize(t) end end, { moon = true })
	case("j_serialize_objects", 5000, function(n) local t = {} for i = 1, n do t[i] = { a = 1, b = "x" } end
		return function() return #json.serialize(t) end end, { moon = true })
	case("j_serialize_string", 100000, function(n) local t = { rep("ab", n) } return function() return #json.serialize(t) end end, { moon = true })
end

if host then
	for _, name in ipairs(host.names) do
		local h = host[name]
		case("h_" .. name, h.n, function(n) local state = h.make(n) return function() return h.run(state) end end, { moon = true, fixed = h.fixed })
	end
end

------------------------------------------------------------------------------------------------- driver

local clock = (host and host.clock) or os.clock
local gap = host and host.gap
local filter = arg and arg[1] or ""
local reps = tonumber(arg and arg[2]) or 3
local engine = (host and host.engine) or _VERSION

local function time(c, n)
	local best, bestgap
	for r = 1, reps do
		local ok, f = pcall(c.make, n)
		if not ok then return nil, tostring(f) end
		collectgarbage()
		if gap then gap() end
		local t0 = clock()
		local ok2, err = pcall(f)
		local dt = clock() - t0
		local g = gap and gap()
		if not ok2 then return nil, tostring(err) end
		if not best or dt < best then best = dt end
		if g and (not bestgap or g < bestgap) then bestgap = g end
		if dt > 2 then break end
	end
	return best, bestgap
end

local function slope(xs, ys)
	local k = #xs
	if k < 2 then return nil end
	local sx, sy, sxx, sxy = 0, 0, 0, 0
	for i = 1, k do
		local x, y = math.log(xs[i]), math.log(ys[i])
		sx, sy, sxx, sxy = sx + x, sy + y, sxx + x * x, sxy + x * y
	end
	return (k * sxy - sx * sy) / (k * sxx - sx * sx)
end

local function fmt(x) return x and string.format("%.3f", x * 1000) or "-" end

print("engine\tcase\tn\tms(n)\tms(2n)\tms(4n)\tms(8n)\texponent\tgap ms(8n)\tgap exponent\tnote")

local selected = {}
for word in filter:gmatch("[^,]+") do selected[#selected + 1] = word end

for _, c in ipairs(C) do
	local wanted = #selected == 0
	for _, word in ipairs(selected) do if c.name:find(word, 1, true) then wanted = true end end

	if wanted then
		local n, note = c.n, ""
		local t, g = time(c, n)

		if t and not c.opt.fixed then
			while t and t < 0.002 and (not c.opt.max or n * 16 <= c.opt.max) and n < c.n * 64 do
				n = n * 2
				t, g = time(c, n)
			end
		end

		local ns, ts, gs = {}, {}, {}
		local m = n

		for step = 1, 4 do
			if step > 1 then t, g = time(c, m) end
			if not t then note = "stopped at n = " .. m .. ": " .. tostring(g):gsub("%s+", " "):sub(1, 80) break end
			ns[#ns + 1], ts[#ts + 1], gs[#gs + 1] = m, math.max(t, 1e-7), g and math.max(g, 1e-7)
			if t > 4 then note = "stopped after n = " .. m .. ": over 4 s" break end
			if c.opt.max and m * 2 > c.opt.max then break end
			m = m * 2
		end

		local e, ge = slope(ns, ts), gap and #gs == #ns and slope(ns, gs)
		print(concat({ engine, c.name, tostring(n), fmt(ts[1]), fmt(ts[2]), fmt(ts[3]), fmt(ts[4]),
			e and string.format("%.2f", e) or "-", fmt(gs[#gs]), ge and string.format("%.2f", ge) or "-", note }, "\t"))
		if io and io.stdout then io.stdout:flush() end
	end
end
