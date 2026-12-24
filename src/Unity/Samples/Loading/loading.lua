-- Each call of loader that takes time is a wait: the script stops in that line, the game goes on, and the script
-- continues with the result in the frame in which C# has it.

loader:Show("Loading...")

local text = loader:Text("moonsharp-sample-level")
loader:Show(text)
loader:Wait(2)

-- A task that fails is an error in this line, which pcall catches.
local found, problem = pcall(function() return loader:Text("moonsharp-sample-nothing") end)
if not found then
    loader:Show("Not loaded: " .. tostring(problem))
    loader:Wait(2)
end

for seconds = 3, 1, -1 do
    loader:Show("Starts in " .. seconds)
    loader:Wait(1)
end

loader:Show("Go!")
