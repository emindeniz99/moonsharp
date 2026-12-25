-- strings.lua: what a game does with text, one program per operation, run as ops.lua is (OPS=.../strings.lua).
-- An operation is what a game would do in a frame or for a small file. Each returns a checksum; `lua strings.lua check`
-- prints them, which must be the same in every engine.
local filter = arg and arg[1]
local REPS = tonumber(arg and arg[2]) or 5
local scale = tonumber(arg and arg[3]) or 1
local clock = os.clock
local cases = {}
local toint = math.tointeger
local function case(name, n, f) cases[#cases+1] = {name, n, function(n) return f(toint and toint(n) or n) end} end
local function sel(n) for w in filter:gmatch("[^,]+") do if n:find(w) then return true end end end

-- "key=value;" as in ops.lua.
case("game_parse", 1000, function(n)
  local text = "hp=10;name=bob;speed=2.5"
  local c = 0
  for i = 1, n do
    local t = {}
    for k, v in text:gmatch("(%w+)=([^;]+)") do t[k] = tonumber(v) or v end
    if t.hp == 10 and t.name:sub(1, 1) == "b" then c = c + #t.name:upper() end
  end
  return c
end)

-- A table of items: 8 lines of 6 cells.
case("text_csv", 100, function(n)
  local lines = {}
  for i = 1, 8 do lines[i] = ("sword_%d,Iron Sword,weapon,%d,%d,true"):format(i, 100 + i, i * 25) end
  local csv = table.concat(lines, "\n") .. "\n"
  local c = 0
  for i = 1, n do
    local rows = {}
    for line in csv:gmatch("([^\n]*)\n") do
      local row = {}
      for cell in line:gmatch("[^,]+") do row[#row + 1] = cell end
      rows[#rows + 1] = row
    end
    c = c + #rows + #rows[8][1] + tonumber(rows[3][4])
  end
  return c
end)

-- Lines of a dialogue: speaker, text, choices, commands, comments.
case("text_dialogue", 100, function(n)
  local file = [[
# the smith at the gate
@label start
Smith: Good morning, traveller. The road is long.
Hero: I need a sword.
* Buy the iron sword -> buy
* Leave -> stop
@set gold 25
@label buy
Smith: That will be {gold} coins.
@label stop
]]
  local c = 0
  for i = 1, n do
    local nodes, labels = {}, {}
    for raw in file:gmatch("[^\r\n]+") do
      local line = raw:match("^%s*(.-)%s*$")
      if line:sub(1, 1) == "#" or line == "" then
      elseif line:sub(1, 1) == "@" then
        local command, rest = line:match("^@(%a+)%s*(.*)$")
        if command == "label" then labels[rest] = #nodes + 1 else nodes[#nodes + 1] = { command, rest } end
      elseif line:find("^%*") then
        local text, target = line:match("^%*%s*(.-)%s*%->%s*(%w+)$")
        nodes[#nodes + 1] = { "choice", text, target }
      else
        local who, text = line:match("^(%w+):%s*(.+)$")
        nodes[#nodes + 1] = { "say", who, (text:gsub("{(%w+)}", "25")) }
      end
    end
    c = c + #nodes + labels.buy + #nodes[6][3]
  end
  return c
end)

-- The texts of a screen, made anew each frame.
case("text_hud", 1000, function(n)
  local c = 0
  for i = 1, n do
    local score = string.format("Score: %06d", i * 10)
    local time = string.format("%02d:%02d", math.floor(i / 60) % 60, i % 60)
    local health = string.format("%s  HP %d/%d", "Hero", i % 100, 100)
    local speed = string.format("%.1f m/s", (i % 50) / 4)
    c = c + #score + #time + #health + #speed
  end
  return c
end)

-- Texts put together: .. in a loop, and table.concat.
case("text_concat", 300, function(n)
  local names = { "sword", "shield", "potion", "bow", "arrow", "helmet", "boots", "ring" }
  local c = 0
  for i = 1, n do
    local list = ""
    for k = 1, #names do list = list .. k .. ". " .. names[k] .. "\n" end
    local parts = {}
    for k = 1, #names do parts[#parts + 1] = "[" .. names[k] .. "]" end
    c = c + #list + #table.concat(parts, ", ")
  end
  return c
end)

-- A reader of JSON as rxi's: find for blanks and ends, sub and byte for one character.
case("text_json", 100, function(n)
  local text = [[{ "name": "goblin", "hp": 35, "speed": 1.5, "drops": ["gold", "dagger", "say \"hi\""],
  "boss": false, "at": { "x": 10, "y": -4 }, "next": null }]]
  local value
  local function skip(s, i) return s:find("[^ \t\r\n]", i) or #s + 1 end
  local function str(s, i)
    local from, parts = i + 1, ""
    local j = from
    while j <= #s do
      local b = s:byte(j)
      if b == 92 then
        parts = parts .. s:sub(from, j - 1) .. s:sub(j + 1, j + 1)
        j = j + 1
        from = j + 1
      elseif b == 34 then
        return parts .. s:sub(from, j - 1), j + 1
      end
      j = j + 1
    end
    error("no end of a string")
  end
  local function word(s, i)
    local e = s:find("[ \t\r\n%]},]", i) or #s + 1
    local w = s:sub(i, e - 1)
    if w == "true" then return true, e elseif w == "false" then return false, e elseif w == "null" then return nil, e end
    return tonumber(w), e
  end
  function value(s, i)
    local ch = s:sub(i, i)
    if ch == '"' then return str(s, i) end
    if ch == "[" then
      local list, k = {}, 1
      i = i + 1
      while true do
        i = skip(s, i)
        if s:sub(i, i) == "]" then return list, i + 1 end
        list[k], i = value(s, i)
        k = k + 1
        i = skip(s, i)
        local next = s:sub(i, i)
        i = i + 1
        if next == "]" then return list, i end
      end
    end
    if ch == "{" then
      local object = {}
      i = i + 1
      while true do
        local key
        i = skip(s, i)
        key, i = str(s, i)
        i = skip(s, i)
        i = skip(s, i + 1)
        object[key], i = value(s, i)
        i = skip(s, i)
        local next = s:sub(i, i)
        i = i + 1
        if next == "}" then return object, i end
      end
    end
    return word(s, i)
  end
  local c = 0
  for i = 1, n do
    local o = value(text, 1)
    c = c + o.hp + o.speed + #o.drops[3] + o.at.y
  end
  return c
end)

-- A long text: split at a plain separator with find and sub, and a search for words.
case("text_find_sub", 30, function(n)
  local parts = {}
  for i = 1, 60 do parts[i] = "chapter " .. i .. " the dragon sleeps" end
  local text = table.concat(parts, "; ")
  local c = 0
  for i = 1, n do
    local from, count = 1, 0
    while true do
      local a, b = text:find("; ", from, true)
      if not a then break end
      c = c + #text:sub(from, a - 1)
      count = count + 1
      from = b + 1
    end
    c = c + count + text:find("chapter 60")
  end
  return c
end)

-- Character by character: a checksum with byte, a word wrap with sub, char back into a text.
case("text_bytes", 100, function(n)
  local text = "The quick brown fox jumps over the lazy dog, twice."
  local c = 0
  for i = 1, n do
    local hash = 0
    for k = 1, #text do hash = (hash * 31 + text:byte(k)) % 65521 end
    local spaces = 0
    for k = 1, #text do if text:sub(k, k) == " " then spaces = spaces + 1 end end
    local out = {}
    for k = 1, 16 do out[k] = string.char(97 + (text:byte(k) + 3) % 26) end
    c = c + hash + spaces + #table.concat(out)
  end
  return c
end)

if filter == "check" then
  for _, c in ipairs(cases) do print(c[1], ("%.4f"):format(c[3](7))) end
  return
end

for _, c in ipairs(cases) do
  if CASE then -- count.sh
    if filter == "" or sel(c[1]) then CASE(c[1], c[3], c[2]) end
  elseif not filter or filter == "" or sel(c[1]) then
    local n = math.max(1, math.floor(c[2] * scale))
    local best = math.huge
    if WARM then WARM(c[3], n) end
    local b = BYTES and BYTES(c[3], n)
    for r = 1, REPS do local t = clock() c[3](n) t = clock() - t if t < best then best = t end end
    print(b and string.format("%s\t%.2f\t%.1f", c[1], best / n * 1e9, b / n) or string.format("%s\t%.2f", c[1], best / n * 1e9))
  end
end
