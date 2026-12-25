// Rest parameters: one that is only spread into calls has no array, and must not show it.
(function(){ const o=[]; const j=(...a)=>a.length+":"+a.join(",");
function f1(...a){ return j(...a); } function f2(x,...a){ return x+"|"+j(x,...a)+"|"+j(...a); } function f3(...a){ return a.length+j(...a); }
function f4(...a){ var a; return j(...a); } function f5(...a){ var a = [7,8]; return j(...a); } function f6(...a){ function a(){} return typeof a; }
function f7(...a){ const g=()=>j(...a); return g(); } function f8(...a){ a=[1]; return j(...a); } function f9(...a){ return arguments.length+j(...a); }
function f10(x=5,...a){ return x+j(...a); } function f11(...[p,q]){ return p+q; } function f12(...a){ return j(...a,1)+j(1,...a,...a); }
function f13(n,...a){ return n===0?j(...a):f13(n-1,n,...a); } function f14(...a){ { let a=[3]; o.push(j(...a)); } return j(...a); }
function f15(...a){ let r=""; for (let i=0;i<3;i++) { r+=j(i,...a); } return r; } function f16(...a){ try { throw 1; } catch(e) { return e+j(...a); } }
class A { constructor(...a){ this.v=j(...a); } m(...a){ return this.v+j(...a); } } class B extends A {} class C extends A { constructor(...a){ super(9,...a); } m(...a){ return super.m(...a); } }
for (const f of [f1,f2,f3,f4,f5,f6,f7,f8,f9,f10,f11,f12,f14,f15,f16]) for (const l of [[],[1],[1,2],[1,2,3,4,5]]) o.push(f.name+" "+f(...l));
o.push(f13(6,"x"), f13(40), new B(1,2,3).m(4,5), new B().m(), new C(1,2).m(6), f1.length, f2.length, j(...f1.name));
const big=[]; for(let i=0;i<3000;i++) big.push(i); o.push(f1(...big).length, f2(...big).length, new B(...big).v.length, f1.call(5,1,2));
return o.join("\n"); })()
