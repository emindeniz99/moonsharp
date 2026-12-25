local Mediator = require 'mediator'
local m = Mediator()
local seen = {}
local sub = m:subscribe({ 'game', 'score' }, function(n, who) seen[#seen + 1] = who .. '=' .. n end)
m:subscribe({ 'game' }, function(n) seen[#seen + 1] = 'game:' .. tostring(n) end, { priority = 1 })
m:publish({ 'game', 'score' }, 3, 'ann')
m:removeSubscriber(sub.id, { 'game', 'score' })
m:publish({ 'game', 'score' }, 4, 'bob')
print(table.concat(seen, ' '), m:getChannel({ 'game', 'score' }).namespace)
