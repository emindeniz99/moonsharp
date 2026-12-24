-- Runs harness.lua on the real luau, for a host with load(text, name), write(text), and the programs in INPUT.
-- HARNESS is the text of harness.lua.
local compile=load
function load(s,name,_,env) local f,e=compile(s,name) if f and env then setfenv(f,env) end return f,e end
rawlen=rawlen or function(t) return #t end
HOST=function() end
local h=assert(load(HARNESS,"=harness.lua"))()
local id=0
for src in (INPUT.."--@@@\n"):gmatch("(.-)%-%-@@@\n") do id=id+1 write("#"..id.."\n"..h.run(src)) end
