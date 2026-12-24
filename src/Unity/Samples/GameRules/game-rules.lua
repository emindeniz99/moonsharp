-- The rules of the game. Change a number and save this file while the game plays in the Editor: the next click uses it.

---@class Enemy
---@field name string
---@field hp integer
---@field gold integer
---@field armor? integer

---@type Enemy[]
local enemies = {
    { name = "Slime", hp = 10, gold = 2 },
    { name = "Knight", hp = 30, gold = 15, armor = 3 },
}

local weapon = { name = "sword", damage = 8 }

---@return Enemy
local function kind()
    return enemies[(game.Wave - 1) % #enemies + 1]
end

-- GameRules.cs calls the next two: for a new enemy, and when the player clicks.
function spawn()
    game.EnemyName = kind().name
    game.EnemyHp = kind().hp
end

function hit()
    local damage = math.max(1, weapon.damage - (kind().armor or 0))
    game.EnemyHp = math.max(0, game.EnemyHp - damage)
end

-- A handler of the C# event Killed.
---@param name string
function on_killed(name)
    game.Gold = game.Gold + kind().gold
    print(name .. " is gone, " .. game.Gold .. " gold")
end
