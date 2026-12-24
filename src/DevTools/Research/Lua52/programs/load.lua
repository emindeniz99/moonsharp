-- usage: lua5.2 load.lua damaged.txt loads.txt [number to show]   both written by damage/
-- Compares whether each program loads with what MoonSharp said, and shows the messages of the shortest that differ.
local f=assert(io.open(arg[1],"rb")) local all=f:read("*a") f:close()
local next_line=io.lines(arg[2])
local n,bad=0,{}
for src in all:gmatch("(.-)\n%-%-@@@\n") do
  n=n+1
  local ok,e=load(src,"=c","t")
  if (ok~=nil)~=(next_line()=="1") then bad[#bad+1]={src,e or "loads"} end
end
print(n.." programs, "..#bad.." load in one only")
local kinds,seen={},{}
for _,b in ipairs(bad) do
  local k=b[2]:gsub("^c:%d+: ",""):gsub("near .*","")
  if not seen[k] then seen[k]={0,b[1],b[2]} kinds[#kinds+1]=k end
  local s=seen[k] s[1]=s[1]+1 if #b[1]<#s[2] then s[2],s[3]=b[1],b[2] end
end
table.sort(kinds,function(a,b) return seen[a][1]>seen[b][1] end)
for i=1,math.min(#kinds,tonumber(arg[3]) or 10) do local s=seen[kinds[i]] print("--- "..s[1].." times: "..s[3].."\n"..s[2]) end
