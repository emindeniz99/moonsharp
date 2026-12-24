local class = require 'middleclass'
local Animal = class('Animal')
function Animal:initialize(name) self.name = name end
function Animal:speak() return self.name .. ' makes a sound' end
local Dog = class('Dog', Animal)
function Dog:initialize(name, tricks) Animal.initialize(self, name) self.tricks = tricks end
function Dog:speak() return self.name .. ' barks, knows ' .. #self.tricks .. ' tricks' end
Dog.__tostring = function(d) return 'Dog<' .. d.name .. '>' end
local d = Dog:new('Rex', { 'sit', 'roll' })
Dog:include({ fetch = function(self, what) return self.name .. ' fetches the ' .. what end })
print(d:speak(), tostring(d), d:fetch('ball'))
print(tostring(Dog), Dog.name, Dog.super == Animal, d.class == Dog, d:isInstanceOf(Animal), Dog:isSubclassOf(Animal))
print(Animal:new('Cat'):speak(), pcall(function() return Animal:new('x'):fetch('y') end) == false)
