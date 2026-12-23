-- ops.lua [filter,filter..] [repetitions] [scale]: one small loop per common operation. Prints the name, ns per
-- operation (best repetition) and, on .NET, bytes per operation. Runs in Lua 5.2 too.
local filter = arg and arg[1]
local REPS = tonumber(arg and arg[2]) or 5
local scale = tonumber(arg and arg[3]) or 1
local clock = os.clock
local function sel(n) for w in filter:gmatch("[^,]+") do if n:find(w) then return true end end end
local cases = {}
local function case(name, n, f) cases[#cases+1] = {name, n, f} end

case("empty_for", 300000, function(n) for i=1,n do end end)
case("add_mul_local", 100000, function(n) local s=0 for i=1,n do s = s + i*2 end return s end)
case("div_mod", 100000, function(n) local s=0 for i=1,n do s = s + (i%7)/3 end return s end)
case("floor_pow", 50000, function(n) local s=0 local floor=math.floor for i=1,n do s = s + floor(i^2) end return s end)
case("compare_if", 100000, function(n) local s=0 for i=1,n do if i<500 then s=1 elseif i==700 then s=2 else s=3 end end return s end)
case("and_or_not", 100000, function(n) local s local a,b=false,5 for i=1,n do s = a and 1 or b; s = not s end return s end)
case("while_loop", 100000, function(n) local i=0 while i<n do i=i+1 end return i end)
case("upvalue_rw", 100000, (function() local c=0 return function(n) for i=1,n do c=c+1 end end end)())
case("global_rw", 50000, function(n) G=0 for i=1,n do G=G+1 end end)
case("math_builtin", 50000, function(n) local s=0 for i=1,n do s=s+math.max(i,5)+math.abs(-i) end return s end)
case("math_random", 50000, function(n) local s=0 for i=1,n do s=s+math.random(1,10) end return s end)
case("call_0", 50000, function(n) local function f() end for i=1,n do f() end end)
case("call_2_ret1", 50000, function(n) local function f(a,b) return a+b end local s=0 for i=1,n do s=f(s,i) end return s end)
case("call_ret3", 50000, function(n) local function f(a) return a,a,a end local x,y,z for i=1,n do x,y,z=f(i) end return z end)
case("tailcall", 50000, function(n) local function g(a) return a end local function f(a) return g(a) end local x for i=1,n do x=f(i) end return x end)
case("fib18", 2, function(n) local function fib(k) if k<2 then return k end return fib(k-1)+fib(k-2) end for i=1,n do fib(18) end end)
case("closure_new", 50000, function(n) local f for i=1,n do f=function() return i end end return f end)
case("vararg_select", 30000, function(n) local function f(...) return select('#',...) + select(2,...) end local s=0 for i=1,n do s=s+f(i,2,3) end return s end)
case("vararg_table", 30000, function(n) local function f(...) local t={...} return #t end local s=0 for i=1,n do s=s+f(i,2,3) end return s end)
case("vararg_pass", 30000, function(n) local function g(a,b) return b end local function f(...) return g(...) end local s=0 for i=1,n do s=s+f(i,2) end return s end)
case("unpack3", 30000, function(n) local t={1,2,3} local u=table.unpack local a,b,c for i=1,n do a,b,c=u(t) end return c end)
case("field_get", 50000, function(n) local t={x=1,y=2,z=3} local s=0 for i=1,n do s=s+t.x+t.y+t.z end return s end)
case("field_set", 50000, function(n) local t={x=1,y=2} for i=1,n do t.x=i t.y=i end return t end)
case("field_add", 50000, function(n) local t={x=1} for i=1,n do t.x=t.x+1 end return t end)
case("nested_field", 50000, function(n) local t={p={x=1}} local s=0 for i=1,n do s=s+t.p.x end return s end)
case("dyn_key_get", 50000, function(n) local t={a=1,b=2,c=3} local k={"a","b","c"} local s=0 for i=1,n do s=s+t[k[i%3+1]] end return s end)
case("array_read", 50000, function(n) local t={} for i=1,100 do t[i]=i end local s=0 for i=1,n do s=s+t[i%100+1] end return s end)
case("array_write", 50000, function(n) local t={} for i=1,100 do t[i]=i end for i=1,n do t[i%100+1]=i end return t end)
case("grid2d_read", 50000, function(n) local g={} for y=1,10 do g[y]={} for x=1,10 do g[y][x]=x end end local s=0 for i=1,n do s=s+g[i%10+1][3] end return s end)
case("array_append", 300, function(n) for i=1,n do local t={} for j=1,100 do t[#t+1]=j end end end)
case("new_xyz", 30000, function(n) local t for i=1,n do t={x=i,y=2,z=3} end return t end)
case("new_empty", 50000, function(n) local t for i=1,n do t={} end return t end)
case("new_arr3", 30000, function(n) local t for i=1,n do t={i,2,3} end return t end)
case("ipairs100", 500, function(n) local t={} for i=1,100 do t[i]=i end local s=0 for i=1,n do for _,v in ipairs(t) do s=s+v end end return s end)
case("pairs20", 2000, function(n) local t={} for i=1,20 do t["k"..i]=i end local s=0 for i=1,n do for k,v in pairs(t) do s=s+v end end return s end)
case("next_while20", 1000, function(n) local t={} for i=1,20 do t["k"..i]=i end local s=0 for i=1,n do local k,v=next(t) while k do s=s+v k,v=next(t,k) end end return s end)
case("numfor_len", 500, function(n) local t={} for i=1,100 do t[i]=i end local s=0 for i=1,n do for j=1,#t do s=s+t[j] end end return s end)
case("closure_iter", 500, function(n) local function it(t) local i=0 return function() i=i+1 return t[i] end end local t={} for i=1,100 do t[i]=i end local s=0 for i=1,n do for v in it(t) do s=s+v end end return s end)
local C={} C.__index=C function C.new(x) return setmetatable({x=x},C) end function C:get() return self.x end function C:add(d) self.x=self.x+d end
local D=setmetatable({},{__index=C}) D.__index=D
case("method_get", 50000, function(n) local o=C.new(1) local s=0 for i=1,n do s=s+o:get() end return s end)
case("method_add", 50000, function(n) local o=C.new(1) for i=1,n do o:add(1) end return o end)
case("method_inherit", 50000, function(n) local o=setmetatable({x=1},D) local s=0 for i=1,n do s=s+o:get() end return s end)
case("object_new", 20000, function(n) local o for i=1,n do o=C.new(i) end return o end)
local V={} V.__index=V V.__add=function(a,b) return setmetatable({x=a.x+b.x},V) end V.__eq=function(a,b) return a.x==b.x end V.__lt=function(a,b) return a.x<b.x end
case("meta_add", 20000, function(n) local a,b=setmetatable({x=1},V),setmetatable({x=2},V) local c for i=1,n do c=a+b end return c end)
case("meta_lt", 30000, function(n) local a,b=setmetatable({x=1},V),setmetatable({x=2},V) local c for i=1,n do c=a<b end return c end)
case("meta_index_fn", 30000, function(n) local a=setmetatable({},{__index=function(t,k) return 1 end}) local s=0 for i=1,n do s=s+a.foo end return s end)
case("meta_call", 30000, function(n) local a=setmetatable({},{__call=function(self,x) return x end}) local s=0 for i=1,n do s=s+a(i) end return s end)
case("pcall_ok", 30000, function(n) local function f(a) return a end local ok,v for i=1,n do ok,v=pcall(f,i) end return v end)
case("pcall_err", 1000, function(n) local function f(a) error("x") end local ok,v for i=1,n do ok,v=pcall(f,i) end return v end)
case("assert_ok", 50000, function(n) local v for i=1,n do v=assert(i) end return v end)
case("coro_switch", 20000, function(n) local co=coroutine.wrap(function() while true do coroutine.yield(1) end end) for i=1,n do co() end end)
case("coro_resume", 20000, function(n) local co=coroutine.create(function() while true do coroutine.yield(1) end end) for i=1,n do coroutine.resume(co) end end)
case("coro_create", 2000, function(n) for i=1,n do local co=coroutine.wrap(function() return 1 end) co() end end)
case("concat2", 50000, function(n) local s for i=1,n do s="hello".."world" end return s end)
case("concat_num", 30000, function(n) local s for i=1,n do s="hp: "..i.."/"..100 end return s end)
case("concat_float", 20000, function(n) local s for i=1,n do s="v"..(i+0.25) end return s end)
case("str_eq", 50000, function(n) local a,b=("ab"):rep(3),("aba"):rep(2) local c=0 for i=1,n do if a==b then c=c+1 end if a=="ababab" then c=c+1 end end return c end)
case("str_len", 50000, function(n) local a="hello" local s=0 for i=1,n do s=s+#a end return s end)
case("str_sub", 50000, function(n) local a="hello world" local s for i=1,n do s=a:sub(2,5) end return s end)
case("str_byte_char", 30000, function(n) local a="hello" local s for i=1,n do s=string.char(a:byte(2)) end return s end)
case("str_upper", 30000, function(n) local a="hello" local s for i=1,n do s=a:upper() end return s end)
case("str_find_plain", 30000, function(n) local a="hello world foo" local s for i=1,n do s=a:find("foo",1,true) end return s end)
case("str_find_pat", 30000, function(n) local a="hello world 42" local s for i=1,n do s=a:find("%d+") end return s end)
case("str_match", 20000, function(n) local a="key=value" local k,v for i=1,n do k,v=a:match("(%w+)=(%w+)") end return v end)
case("str_gmatch", 5000, function(n) local a="one two three four" local c=0 for i=1,n do for w in a:gmatch("%a+") do c=c+1 end end return c end)
case("str_gsub", 10000, function(n) local a="hello world" local s for i=1,n do s=a:gsub("o","0") end return s end)
case("str_rep", 30000, function(n) local s for i=1,n do s=("ab"):rep(10) end return s end)
case("str_format_d", 20000, function(n) local s for i=1,n do s=string.format("%d/%d",i,100) end return s end)
case("str_format_s", 20000, function(n) local s for i=1,n do s=string.format("%s: %s","name",i) end return s end)
case("str_format_f", 20000, function(n) local s for i=1,n do s=string.format("%.2f",i/3) end return s end)
case("str_format_05d", 20000, function(n) local s for i=1,n do s=string.format("%02d:%02d",i%60,7) end return s end)
case("tostring_int", 30000, function(n) local s for i=1,n do s=tostring(i) end return s end)
case("tostring_flt", 20000, function(n) local s for i=1,n do s=tostring(i+0.5) end return s end)
case("tonumber_str", 30000, function(n) local s for i=1,n do s=tonumber("123") end return s end)
case("type_check", 50000, function(n) local c=0 for i=1,n do if type(i)=="number" then c=c+1 end end return c end)
case("tinsert", 300, function(n) for i=1,n do local t={} for j=1,100 do table.insert(t,j) end end end)
case("tinsert_front", 500, function(n) for i=1,n do local t={} for j=1,20 do table.insert(t,1,j) end end end)
case("tremove", 300, function(n) for i=1,n do local t={} for j=1,100 do t[j]=j end for j=1,100 do table.remove(t) end end end)
case("tconcat100", 1000, function(n) local t={} for i=1,100 do t[i]="item"..i end local s for i=1,n do s=table.concat(t,",") end return s end)
case("tconcat_num", 300, function(n) local t={} for i=1,100 do t[i]=i end local s for i=1,n do s=table.concat(t,",") end return s end)
local function shuffled(m) local t,x={},7 for i=1,m do x=(x*16807)%2147483647 t[i]=x end return t end
case("tsort100", 100, function(n) for i=1,n do table.sort(shuffled(100)) end end)
case("tsort_cmp100", 50, function(n) for i=1,n do table.sort(shuffled(100),function(a,b) return a>b end) end end)
case("tsort_str100", 50, function(n) for i=1,n do local t=shuffled(100) for j=1,100 do t[j]="k"..t[j] end table.sort(t) end end)

for _,c in ipairs(cases) do
  if CASE then -- count.sh
    if filter=="" or sel(c[1]) then CASE(c[1], c[3], c[2]) end
  elseif not filter or filter=="" or sel(c[1]) then
    local n = math.max(1, math.floor(c[2]*scale))
    local best = math.huge
    if WARM then WARM(c[3], n) end
    if BYTES then
      local b = BYTES(c[3], n)
      for r=1,REPS do local t=clock() c[3](n) t=clock()-t if t<best then best=t end end
      print(string.format("%s\t%.2f\t%.1f", c[1], best/n*1e9, b/n))
    else
      for r=1,REPS do local t=clock() c[3](n) t=clock()-t if t<best then best=t end end
      print(string.format("%s\t%.2f", c[1], best/n*1e9))
    end
  end
end
