local class = require '30log'
local Window = class { width = 100, height = 50 }
function Window:__init(w, h) self.width, self.height = w or self.width, h or self.height end
function Window:area() return self.width * self.height end
local Frame = Window:extends { color = 'black' }
function Frame:__init(w, h, color) Frame.super.__init(self, w, h) self.color = color or self.color end
function Frame:describe() return self.color .. ' frame of ' .. self:area() end
local a, b = Window:new(), Frame(10, 20, 'red')
print(a.width, a.height, a:area(), b:describe(), Frame:new():describe())
print(b.width, Frame.width, Frame.super == Window, getmetatable(b) == Frame)
