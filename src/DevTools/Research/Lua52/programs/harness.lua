-- usage: harness.lua cases.txt [bc]   cases separated by lines "--@@@"
local fh=assert(io.open(arg[1],"rb")); local all=fh:read("*a"); fh:close()
local BC=arg[2]=="bc"
local only=tonumber(arg[3])
local sfmt,pcall,type,tostring,concat,next,error,select,rawget,floor=string.format,pcall,type,tostring,table.concat,next,error,select,rawget,math.floor
local real_tostring=tostring
local sort,getmt,rawlen=table.sort,debug.getmetatable,rawlen
local out,fuel,seen
local function show(v,d)
  local t=type(v)
  if t=="number" then if v~=v then return "nan" end return sfmt("%.14g",v)
  elseif t=="string" then if #v>200 then v=v:sub(1,200).."<cut>" end return '"'..v:gsub("[%c\\]",function(x) return "\\"..x:byte().."," end)..'"'
  elseif t=="table" then
    if d>2 or seen[v] then return "{..}" end
    seen[v]=true
    local ks,n={},0
    for k in next,v do n=n+1; ks[n]={(type(k)=="number" and sfmt("%25.3f",k) or type(k)=="string" and k or type(k)..tostring(type(k)=="boolean" and k)),k} end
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
local function copy(t) local r={} for k,v in next,t do r[k]=v end return r end
local base=_G
local function newenv()
  local e={P=P,B=B}
  for _,n in ipairs{"assert","error","getmetatable","ipairs","load","next","pairs","pcall","rawequal","rawget","rawlen","rawset","select","setmetatable","tonumber","type","xpcall"} do e[n]=base[n] end
  for _,n in ipairs{"string","table","math","coroutine","bit32"} do e[n]=copy(base[n]) end
  e.debug={traceback=debug.traceback,getinfo=debug.getinfo}
  e.tostring=function(v) local t=type(v) if (t=="table" and not (getmt(v) and getmt(v).__tostring)) or t=="function" or t=="thread" then return "<"..t..">" end return real_tostring(v) end
  e._G=e
  e.loadbc=function(s,n,m,...) local f,er=load(s,n,m,...) if not f then return f,er end if BC then return load(string.dump(f),n,nil,...) end return f end
  return e
end
local id=0
for src in (all.."--@@@\n"):gmatch("(.-)%-%-@@@\n") do
  id=id+1
  if not only or only==id then
  out={} fuel=400 seen={}
  local env=newenv()
  local f,e=load(src,"=c","t",env)
  if f and BC then f,e=load(string.dump(f),"=c","b",env) end
  io.write("#",id,"\n")
  if not f then io.write("SYNTAX ",(e:gsub("%c","?")),"\n")
  else
    local hooked
    if debug.sethook then
      local function h() hooked=true debug.sethook(h,"",1) error("HOOKTIME",0) end
      debug.sethook(h,"",300000)
    end
    local r=table.pack(pcall(f,"A",2,nil,"z"))
    if debug.sethook then debug.sethook() end
    if hooked then out={"HOOKTIME"} r={n=0} end
    seen={}
    for i=1,r.n do r[i]=show(r[i],0) end
    for i=1,#out do io.write(out[i],"\n") end
    io.write("END ",concat(r," ",1,r.n),"\n")
  end
  end
end
