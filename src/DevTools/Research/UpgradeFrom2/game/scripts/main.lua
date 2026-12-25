local class = require "class"
items = {
  potion = { name = "Potion", price = 25, weight = 0.5, tags = { "heal", "drink" }, stack = 10 },
  sword  = { name = "Sword", price = 100 / 4 * 5, weight = "3.5", tags = { "weapon" } },
  shield = { name = "Shield", price = 2 ^ 6, weight = 7, tags = {} },
}
levels = { 100, 200 * 1.5, 900 / 2 }
state = { gold = 120, day = 1, party = { "Ann", "Bob" }, flags = { met_king = true } }

local Skill = class()
function Skill:init(name, power) self.name, self.power = name, power end
function Skill:use(from, to)
  local damage = math.floor(self.power * from.Speed)
  to:Damage(damage)
  ui("damage", damage)
  return damage
end
local Fire = class(Skill)
function Fire:use(from, to)
  local d = Skill.use(self, from, to)
  if to.Weak == Element.Fire then to:Damage(d / 2) d = d + d / 2 end
  return d
end

function fight(a, b)
  local skills, total = { Skill("hit", 4), Fire("fire", 6) }, 0
  for i, s in ipairs(skills) do total = total + s:use(a, b) end
  a.Hp = a.Hp - rnd(3, 6)
  a.Hp = a.Hp * 0.9
  ui("total", total) ui("percent", total / b.MaxHp * 100)
  print(string.format("%s dealt %d damage, %d%% of %s", a.Name, total, total / b.MaxHp * 100, b.Name))
  print("slot" .. total / 5, #skills, total)
  return total > 10 and "win" or "lose", total
end
function rest(u) for i = 1, 3 do u:Heal(u.MaxHp / 8) end end
function talk(hero)
  local a = say("King", "Welcome, " .. hero.Name)
  local b = say("King", "You have " .. state.gold .. " gold and answered " .. a)
  if b > 1 then say("King", ("%5.1f|%-5s|%03d"):format(state.gold / 7, "x", state.day)) end
  return b * 2
end
local function dump(v)
  if type(v) == "table" then
    local keys, out = {}, {}
    for k in pairs(v) do keys[#keys + 1] = k end
    table.sort(keys, function(x, y) return tostring(x) < tostring(y) end)
    for _, k in ipairs(keys) do out[#out + 1] = (type(k) == "number" and "[" .. k .. "]" or k) .. "=" .. dump(v[k]) end
    return "{" .. table.concat(out, ",") .. "}"
  end
  return type(v) == "string" and string.format("%q", v) or tostring(v)
end
function save() state.day = state.day + 1 state.ratio = state.gold / 7 state.half = state.gold / 2 return "return " .. dump(state) end
function load_save(text) local s = load(text)() return s.gold, s.half, #s.party, s.flags.met_king, s.ratio == state.ratio end
print(os.time() > 0, os.date("%Y") + 0 > 2000, unpack and "unpack" or "no unpack", _VERSION)
