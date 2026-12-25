items.bomb = { name = "Bomb", price = 10, weight = 1, tags = { "weapon" } }
for k, v in pairs(items) do count = (count or 0) + 1 end
print("mod sees", count)
