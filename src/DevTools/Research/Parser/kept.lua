local texts,n={},0
for i=1,#arg do local f=io.open(arg[i],"rb") local s=f:read("*a") f:close() s=s:gsub("^#[^\n]*","") if load(s,"@"..arg[i]) then texts[#texts+1]=s n=n+#s end end
local keep={} for i=1,#texts do keep[i]=false end
collectgarbage() collectgarbage() local b=collectgarbage("count")
for i=1,#texts do keep[i]=load(texts[i],"@"..i) end
collectgarbage() collectgarbage() print(_VERSION,#texts,n,string.format("%.0f bytes per KB",(collectgarbage("count")-b)*1024/(n/1024)))
