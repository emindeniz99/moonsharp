-- Functions that run over many frames. Each one reads from top to bottom; wait and wait_until end its part of
-- the frame, and routines.lua runs it on when the time has come. Nothing here is called in each frame.

-- Counts the seconds for as long as the game runs.
local function clock()
    while true do
        wait(1)
        board.Seconds = board.Seconds + 1
    end
end

-- Says something when there are three lamps, each time.
local function three() return board.Lamps >= 3 end
local function fewer() return board.Lamps < 3 end

local function announce()
    while true do
        wait_until(three)
        board.Message = board.Newest.Name .. " makes three!"
        wait(2)
        board.Message = ""
        wait_until(fewer)
    end
end

routines.start(clock)
routines.start(announce)

-- Routines.cs starts this for each lamp and stops it when the lamp is destroyed. All lamps blink side by side.
---@param lamp MoonSharp.Samples.Lamp
function blink(lamp)
    while true do
        lamp.On = true
        wait(lamp.Seconds)
        lamp.On = false
        wait(lamp.Seconds)
    end
end
