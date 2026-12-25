local Object = require 'classic'
local Point = Object:extend()
function Point:new(x, y) self.x, self.y = x or 0, y or 0 end
function Point:__tostring() return '(' .. self.x .. ', ' .. self.y .. ')' end
function Point.__add(a, b) return Point(a.x + b.x, a.y + b.y) end
local Rect = Point:extend()
function Rect:new(x, y, w, h) Rect.super.new(self, x, y) self.w, self.h = w, h end
function Rect:area() return self.w * self.h end
local Named = Object:extend()
function Named:describe() return 'a thing at ' .. self.x end
Rect:implement(Named)
local r = Rect(1, 2, 3, 4)
print(tostring(Point(1, 2) + Point(3, 4)), tostring(r), r:area(), r:describe())
print(r:is(Rect), r:is(Point), r:is(Named), Point(1, 1):is(Rect), getmetatable(r) == Rect)
