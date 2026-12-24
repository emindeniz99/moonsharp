print("Hello from Lua")

local turned = 0

-- FirstScript.cs calls this in every frame. turner is the C# object that it gave to the script.
---@param seconds number
function update(seconds)
    local degrees = 90 * seconds
    turner:Turn(degrees)

    turned = turned + degrees
    if turned >= 360 then
        turned = turned - 360
        print("Once around")
    end
end
