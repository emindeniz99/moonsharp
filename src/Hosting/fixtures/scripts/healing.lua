-- A rule of a made-up game, where a player is an object of C#.
-- Sample.Player is a type that moonsharp-luacats writes.
local M = {}

---Heals a player who is low, once, and says by how much.
---@param player Sample.Player
---@param fight string
---@return number
function M.help(player, fight)
  if not player:IsAlive() or player.Health >= 50 then return 0 end
  local before = player.Health
  player:Heal(fight == "boss" and 40 or 20)
  return player.Health - before
end

return M
