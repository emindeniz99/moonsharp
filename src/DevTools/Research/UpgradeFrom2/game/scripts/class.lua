return function(base)
  local c = {} c.__index = c
  return setmetatable(c, { __index = base, __call = function(_, ...) local o = setmetatable({}, c) if o.init then o:init(...) end return o end })
end
