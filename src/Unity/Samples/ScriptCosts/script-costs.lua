-- One of these functions costs nearly all the time. The Console says which.

local enemies = {}

for i = 1, 60 do
    enemies[i] = { x = i * 7 % 50, y = i * 13 % 50 }
end

local function move(enemy, dt)
    enemy.x = (enemy.x + dt) % 50
end

local function nearest(enemy)
    local best, distance = nil, math.huge

    for _, other in ipairs(enemies) do
        local dx, dy = other.x - enemy.x, other.y - enemy.y

        if other ~= enemy and dx * dx + dy * dy < distance then
            best, distance = other, dx * dx + dy * dy
        end
    end

    return best
end

function update(dt)
    for _, enemy in ipairs(enemies) do
        move(enemy, dt)
        enemy.target = nearest(enemy)
    end
end
