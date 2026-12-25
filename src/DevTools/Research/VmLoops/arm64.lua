local which, n = arg[1], tonumber(arg[2])
local F = {}
function F.empty(n) for i=1,n do end end
function F.f_add(n) local a,b=1.5,2.5 local x for i=1,n do x=a+b end return x end
function F.f_mul_k(n) local a=1.5 local x for i=1,n do x=a*2.5 end return x end
function F.f_sub(n) local a,b=1.5,2.5 local x for i=1,n do x=a-b end return x end
function F.i_add(n) local x=0 for i=1,n do x=i+1 end return x end
function F.f_lt(n) local a,b=1.5,2.5 local x for i=1,n do if a<b then x=a end end return x end
function F.f_lt_k(n) local a=1.5 local x for i=1,n do if a<2.5 then x=a end end return x end
function F.eq(n) local a,b=1.5,2.5 local x for i=1,n do if a==b then x=a end end return x end
function F.move(n) local a=1.5 local x,y for i=1,n do x=a y=x end return y end
function F.get(n) local t={x=1.5} local x for i=1,n do x=t.x end return x end
function F.set(n) local t={x=1.5} for i=1,n do t.x=2.5 end return t end
function F.aget(n) local t={1.5,2.5} local x for i=1,n do x=t[2] end return x end
function F.aseti(n) local t={1.5,2.5} for i=1,n do t[1]=2.5 end return t end
function F.upv(n) local u=1.5 local function f() local x for i=1,n do x=u end return x end return f(),u end
function F.call(n) local function f(a) return a end local x for i=1,n do x=f(1.5) end return x end
function F.self(n) local o={f=function(self) return 1 end} local x for i=1,n do x=o:f() end return x end
function F.vec(n) local a,b={x=1,y=2,z=3},{x=1,y=2,z=3} local x for i=1,n do x=a.x*b.x+a.y*b.y+a.z*b.z end return x end
F[which](n)
