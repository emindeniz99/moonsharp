-- Design review probe 3: one noisy spot check of speed, this fork on .NET 8 (JIT) against lua5.2.
-- One run on a shared 4-core machine: fork 0.45/0.30/0.37/0.17/0.41/0.34 s, Lua 5.2.4 0.23/0.13/0.12/0.44/0.36/0.17 s.
-- It shows only that "10 to 20 times slower than native Lua" (docs/ROADMAP.md, "Next: the VM") is out of date.
local c=os.clock
local t=c() local x=0 for i=1,2e7 do x=x+i%7 end print("loop", c()-t)
t=c() local function fib(n) if n<2 then return n end return fib(n-1)+fib(n-2) end fib(30) print("fib30", c()-t)
t=c() local tb={} for i=1,2e6 do tb[i]=i end local s=0 for i=1,#tb do s=s+tb[i] end print("array", c()-t)
t=c() local o={} for i=1,2e5 do o["k"..i]=i end local n=0 for k,v in pairs(o) do n=n+v end print("hash+concat", c()-t)
t=c() local P={} P.__index=P function P.new(x) return setmetatable({x=x},P) end function P:get() return self.x end local p=P.new(1) local z=0 for i=1,5e6 do z=z+p:get() end print("method", c()-t)
t=c() for i=1,2e5 do local s=string.format("%d:%s", i, "a"):gsub("%d","x") end print("string", c()-t)
