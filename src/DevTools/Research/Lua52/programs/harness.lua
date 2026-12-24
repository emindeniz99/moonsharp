-- usage: harness.lua cases.txt [bc|source] [first case]   cases separated by lines "--@@@"
-- With HOST set, a function to call before a program starts, it returns its functions instead (modes/Program.cs).
local BC=not HOST and arg[2]=="bc"
local HOST,ENVIRONMENT=HOST,ENVIRONMENT
local sfmt,pcall,type,tostring,concat,next,error,select,rawget,floor=string.format,pcall,type,tostring,table.concat,next,error,select,rawget,math.floor
local real_tostring=tostring
local sort,getmt,rawlen=table.sort,debug.getmetatable,rawlen
local out,fuel,seen
local function show(v,d)
  local t=type(v)
  if t=="number" then if v~=v then return "nan" end if HOST and math.type then return tostring(v) end return sfmt("%.14g",v)
  elseif t=="string" then if #v>200 then v=v:sub(1,200).."<cut>" end v=v:gsub("(%a+): 0?x?%x%x%x%x%x%x%x%x+","%1: ADDR") return '"'..v:gsub("[%c\\]",function(x) return "\\"..x:byte().."," end)..'"'
  elseif t=="table" then
    if d>2 or seen[v] then return "{..}" end
    seen[v]=true
    local ks,n={},0
    -- Keys that have no text of their own go by the text of their value: next gives them in the order of their addresses.
    for k in next,v do n=n+1; local t=type(k) ks[n]={(t=="number" and sfmt("%25.3f",k) or t=="string" and k or t=="boolean" and t..tostring(k) or t..show(rawget(v,k),d+1)),k} end
    sort(ks,function(a,b) return a[1]<b[1] end)
    local o={}
    for i=1,n do if i>20 then break end local k=ks[i][2]; o[i]=(type(k)=="table" and "T" or show(k,9)).."="..show(rawget(v,k),d+1) end
    seen[v]=nil
    return "{"..concat(o,",").."}"
  elseif t=="nil" or t=="boolean" then return real_tostring(v) end
  return "<"..t..">"
end
local function P(...)
  if #out>150 then error("toomuch",0) end
  local n=select("#",...); local o={}
  for i=1,n do o[i]=show((select(i,...)),0) end
  out[#out+1]=concat(o," ")
  return ...
end
local function B() fuel=fuel-1 if fuel<0 then error("fuel",0) end end
local function copy(t) local r={} for k,v in next,t or {} do r[k]=v end return r end
local base=_G
local function newenv()
  local e={P=P,B=B}
  if WRAP then e.P,e.B=WRAP(P),WRAP(B) end
  for _,n in ipairs{"assert","error","getmetatable","ipairs","load","next","pairs","pcall","rawequal","rawget","rawlen","rawset","select","setmetatable","tonumber","type","xpcall"} do e[n]=base[n] end
  for _,n in ipairs{"string","table","math","coroutine","bit32","utf8"} do if base[n] then e[n]=copy(base[n]) end end
  if COUNTER then
    -- Every coroutine of the program gets an AutoYieldCounter, which it must not notice.
    local create,wrap,running=e.coroutine.create,e.coroutine.wrap,coroutine.running
    e.coroutine.create=function(...) local co=create(...) COUNTER(co) return co end
    e.coroutine.wrap=function(f,...) if type(f)~="function" then return wrap(f,...) end return wrap(function(...) COUNTER(running()) return f(...) end) end
  end
  e.debug={traceback=debug.traceback,getinfo=debug.getinfo}
  e.tostring=function(v) local t=type(v) if (t=="table" and not (getmt(v) and getmt(v).__tostring)) or t=="function" or t=="thread" then return "<"..t..">" end return real_tostring(v) end
  e._G=e
  if ENVIRONMENT then ENVIRONMENT(e) end
  e.loadbc=function(s,n,m,...) local f,er=load(s,n,m,...) if not f then return f,er end if BC then return load(string.dump(f),n,nil,...) end return f end
  return e
end
local function lines() return #out>0 and concat(out,"\n").."\n" or "" end
local function run(src,bc)
  local self=not HOST and debug.getinfo(1,"f").func
  if HOST then BC=bc end
  out={} fuel=400 seen={}
  local env=newenv()
  local f,e=load(src,"=c","t",env)
  if f and BC then f,e=load(string.dump(f),"=c","b",env) end
  if not f then return "SYNTAX "..e:gsub("%c","?").."\n" end
  local hooked
  if debug.sethook then
    -- Again at every instruction, until no pcall of the program is left to catch it.
    local function h() if debug.getinfo(2,"f").func==self then debug.sethook() return end hooked=true debug.sethook(h,"",1) error("HOOKTIME",0) end
    debug.sethook(h,"",300000)
  elseif HOST then HOST() end
  local r=table.pack(pcall(f,"A",2,nil,"z"))
  if debug.sethook then debug.sethook() end
  if hooked then out={"HOOKTIME"} r={n=0} end
  seen={}
  for i=1,r.n do r[i]=show(r[i],0) end
  return lines().."END "..concat(r," ",1,r.n).."\n"
end
if HOST then return {run=run,partial=lines} end
local fh=assert(io.open(arg[1],"rb")); local all=fh:read("*a"); fh:close()
local first=tonumber(arg[3]) or 1
local id=0
for src in (all.."--@@@\n"):gmatch("(.-)%-%-@@@\n") do
  id=id+1
  if id>=first then io.write("#",id,"\n",run(src)) io.flush() end
end
