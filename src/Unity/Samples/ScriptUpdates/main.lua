-- The app starts with this file. Publish another version of it, and the next start shows it: docs/script-updates.md.

local text = require "text"

-- ScriptUpdates.cs calls this once and shows the result.
---@return string
function greeting()
    return text.welcome .. " A sword costs " .. 10 * 3 .. " gold."
end
