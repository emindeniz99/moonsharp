-- library.lua [filter]: one call of a library function in a loop, for count.sh (OPS=.../library.lua). "loop" and "lua_call" are to compare with.
local filter=arg and arg[1] or ""
local function sel(n) for w in filter:gmatch("[^,]+") do if n:find(w) then return true end end end
local cases={}
local toint=math.tointeger
local function case(name,n,f) cases[#cases+1]={name,n,function(n) return f(toint and toint(n) or n) end} end
case("loop",50000,function(n) local s for i=1,n do s=i end return s end)
case("rawequal",50000,function(n) local f=rawequal local s for i=1,n do s=f(i,5) end return s end)
case("rawequal_field",50000,function(n) local o={rawequal=rawequal} local s for i=1,n do s=o.rawequal(i,5) end return s end)
case("sin",50000,function(n) local f=math.sin local s for i=1,n do s=f(1.5) end return s end)
case("fmod",50000,function(n) local f=math.fmod local s for i=1,n do s=f(i,7) end return s end)
case("tostring_s",50000,function(n) local f=tostring local s for i=1,n do s=f("a") end return s end)
case("tostring_i",50000,function(n) local f=tostring local s for i=1,n do s=f(i) end return s end)
case("upper",50000,function(n) local a="hello" local s for i=1,n do s=a:upper() end return s end)
case("char",50000,function(n) local f=string.char local s for i=1,n do s=f(65) end return s end)
case("rep",50000,function(n) local a="ab" local s for i=1,n do s=a:rep(3) end return s end)
case("concat3",50000,function(n) local f=table.concat local t={"a","b","c"} local s for i=1,n do s=f(t,",") end return s end)
case("format_d",50000,function(n) local f=string.format local s for i=1,n do s=f("%d/%d",i,100) end return s end)
case("format_s",50000,function(n) local f=string.format local s for i=1,n do s=f("%s: %s","name","x") end return s end)
case("gsub",30000,function(n) local a="hello world" local s for i=1,n do s=a:gsub("o","0") end return s end)
case("insert2",50000,function(n) local f=table.insert local t={} for i=1,n do f(t,i) end return #t end)
case("remove",50000,function(n) local f,g=table.remove,table.insert local t={} for i=1,n do g(t,i) f(t) end return #t end)
case("floor",50000,function(n) local f=math.floor local s for i=1,n do s=f(2.5) end return s end)
case("lua_call",50000,function(n) local function f(a,b) return a end local s for i=1,n do s=f(i,5) end return s end)
for _,c in ipairs(cases) do
  if CASE then if filter=="" or sel(c[1]) then CASE(c[1],c[3],c[2]) end
  elseif filter=="" or sel(c[1]) then
    if BYTES then BYTES(c[3],c[2]) end
    local t=os.clock() c[3](c[2]) t=os.clock()-t
    print(string.format("%s\t%.2f\t%s",c[1],t/c[2]*1e9,BYTES and string.format("%.1f",BYTES(c[3],c[2])/c[2]) or ""))
  end
end
