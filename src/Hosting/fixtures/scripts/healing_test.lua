-- What the cases of healing.suite.json call: JSON in, JSON out.
local healing, standins = require("healing"), require("healing_standins")
local M = {}

function M.help(values, fight)
  local player = standins.player(values)
  local healed = healing.help(player, fight)
  return { healed = healed, health = player.Health }
end

return M
