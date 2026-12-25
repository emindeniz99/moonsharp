-- Stand-ins for the classes that the game has in C#: where there is no game, a table with the methods that the rules call.
local Player = {}
Player.__index = Player

function Player:IsAlive() return self.Health > 0 end

function Player:Heal(amount)
  self.Health = math.min(self.Health + amount, self.MaxHealth or 100)
  return true
end

return { player = function(values) return setmetatable(values, Player) end }
