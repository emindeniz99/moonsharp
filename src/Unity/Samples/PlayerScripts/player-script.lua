-- A player wrote this. It can compute and call print; it has no files, no network and no part of the game.

---@param n integer
---@return integer
local function fib(n)
    if n < 2 then return n end
    return fib(n - 1) + fib(n - 2)
end

for i = 1, 5 do
    print("fib(" .. i * 4 .. ") = " .. fib(i * 4))
end
