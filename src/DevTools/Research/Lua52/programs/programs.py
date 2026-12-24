import random,sys
class Fn:
    def __init__(s,parent,vararg,depth): s.parent=parent; s.vararg=vararg; s.impure=False; s.loops=0; s.co=parent.co if parent else False; s.depth=depth; s.rett=None
class Var:
    __slots__=('n','t','fn','ro','impure','ret')
    def __init__(s,n,t,fn,ro=False,impure=False,ret='n'): s.n=n;s.t=t;s.fn=fn;s.ro=ro;s.impure=impure;s.ret=ret
NAMES='a b c d e x y z i j k v w u'.split()
class G:
    def __init__(s,seed):
        s.r=random.Random(seed); s.c=s.r.choice; s.p=lambda q:s.r.random()<q
        s.scopes=[]; s.fn=None; s.lab=0; s.uid=0; s.budget=60
    # scope
    def push(s): s.scopes.append([])
    def pop(s): s.scopes.pop()
    def visible(s):
        seen=set(); o=[]
        for sc in reversed(s.scopes):
            for v in reversed(sc):
                if v.n not in seen: seen.add(v.n); o.append(v)
        return o
    def vars(s,t=None,impure=None):
        o=[v for v in s.visible() if (t is None or v.t in t) and v.t!='hidden']
        if impure is not None: o=[v for v in o if v.impure==impure]
        return o
    def name(s):
        # shadowing on purpose, few names
        return s.c(NAMES)+(str(s.r.randint(1,3)) if s.p(.3) else '')
    def add(s,n,t,ro=False,impure=False,ret='n'):
        v=Var(n,t,s.fn,ro,impure,ret); s.scopes[-1].append(v); return v
    def label(s): s.lab+=1; return 'L%d'%s.lab
    # expressions
    def num(s,d=0,pure_leaf=False):
        r=s.r.random()
        vs=s.vars('n')
        if d>2 or r<.35:
            if vs and s.p(.65): return s.c(vs).n
            return s.c(['0','1','2','3','4','5','7','10','-1','-2','0.5','1.5','2.25','0x10','1e2','.5','3.','0xA.8','100'])
        if r<.62:
            a=s.num(d+1); b=s.num(d+1); op=s.c(['+','-','*','+','-','*','%','/','^'])
            if '(' in b and not a.startswith('('): # calls on the right: avoid reading a bare local on the left
                a='('+a+'+0)'
            if op=='^': b=s.c(['2','3','0.5','2','1','0']); 
            if op=='/': b=s.c(['2','4','8','-2'])
            if op=='%': b=s.c(['3','4','7','-3','5'])
            e=f'{a} {op} {b}'
            return e if s.p(.4) else f'({e})'
        if r<.67: return '-'+s.num(d+1) if s.p(.5) else f'(-({s.num(d+1)}))'
        if r<.72:
            A=s.vars('A')
            if A: a=s.c(A).n; return s.c([f'#{a}',f'({a}[{s.r.randint(1,3)}] or 0)',f'({a}[#{a}] or 1)'])
            return '#'+s.strlit()
        if r<.77:
            T=s.vars('t')
            if T: return f'({s.c(T).n}.{s.c("pqr")} or {s.r.randint(0,9)})'
            return '#"abc"'
        if r<.87:
            f=[v for v in s.vars('f',False) if v.ret in('n','m')]
            if f: return s.call(s.c(f),d+1)
            return str(s.r.randint(0,20))
        if r<.90: return f'({s.boolx(d+1)} and {s.num(d+1)} or {s.num(d+1)})'
        if r<.92 and s.fn.vararg: return "select('#', ...)"
        if r<.94: return f'math.{s.c(["floor","abs","max"])}({s.num(d+1)})'
        if r<.97:
            o=s.vars('o')
            if o:
                o=s.c(o).n; return s.c([f'#{o}',f'-{o}',f'({o} + {s.num(d+1)})',f'({s.num(d+1)} - {o})',f'{o}({s.num(d+1)})',f'{o}:m({s.num(d+1)})',f'{o}.q',f'({o} * {o})',f'{o}.zz'])
        if s.p(.5): return f'tonumber({s.c([chr(34)+"12"+chr(34),chr(34)+"0x1F"+chr(34),chr(34)+" 7 "+chr(34)])})'
        return f'("5" + {s.num(d+1)})'
    def strlit(s): return s.c(['"a"','"bc"',"'q'",'""','[[long]]','"x\\ny"','"10"','[==[]]]==]','"\\65\\x42\\z  c"',"'\\''"])
    def strx(s,d=0):
        r=s.r.random(); vs=s.vars('s')
        if d>2 or r<.4:
            return s.c(vs).n if vs and s.p(.5) else s.strlit()
        if r<.7:
            a=s.c([s.strx,s.num,s.strx])(d+1); b=s.c([s.strx,s.num])(d+1)
            return f'({a} .. {b})' if s.p(.5) else f'({a}) .. ({b}) .. {s.strlit()}'
        if r<.8: return f'tostring({s.c([s.num,s.boolx,s.anyx])(d+1)})'
        if r<.87: return f'type({s.anyx(d+1)})'
        if r<.93: return f'({s.strx(d+1)}):{s.c(["upper()","rep(2)","sub(2)","reverse()","sub(-1)"])}'
        o=s.vars('o')
        if o: o=s.c(o).n; return s.c([f'({o} .. {s.strx(d+1)})',f'({s.num(d+1)} .. {o})',f'({o} .. {o})',f'tostring({o})'])
        return s.strlit()
    def boolx(s,d=0):
        r=s.r.random()
        if d>2 or r<.25:
            vs=s.vars('b'); 
            return s.c(vs).n if vs and s.p(.6) else s.c(['true','false'])
        if r<.6:
            a,b=s.num(d+1),s.num(d+1)
            if '(' in b: a='('+a+'+0)'
            return f'({a} {s.c(["<",">","<=",">=","==","~="])} {b})'
        if r<.7: return f'({s.strx(d+1)} {s.c(["<","==","~=",">="])} {s.strx(d+1)})'
        if r<.8: return f'(not {s.anyx(d+1)})'
        if r<.92: return f'({s.boolx(d+1)} {s.c(["and","or"])} {s.boolx(d+1)})'
        o=s.vars('o')
        if o: a,b=s.c(o).n,s.c(o).n; return f'({a} {s.c(["<","==","~=",">=","<=",">"])} {b})'
        return '(1 == 1)'
    def anyx(s,d=0):
        r=s.r.random()
        if r<.2:
            vs=s.vars(('x','x','n','s','b','t','A','f','o'))
            if vs: return s.c(vs).n
        if r<.25: return 'nil'
        if r<.45: return s.num(d)
        if r<.55: return s.strx(d)
        if r<.65: return s.boolx(d)
        if r<.7 and s.fn.vararg: return '(...)'
        if r<.76: return s.tablex(d+1) if d<3 else '{}'
        if r<.86: return f'({s.anyx(d+1)} {s.c(["and","or"])} {s.anyx(d+1)})' if d<3 else 'nil'
        if r<.9:
            T=s.vars('t')
            if T: return s.c(T).n+s.c(['.p','.zz','["q"]','[1]','.sub','[nil]'])
        if r<.94:
            f=s.vars('f',False)
            if f: return s.call(s.c(f),d+1)
        if r<.96 and d<2 and s.budget>0: return s.funcx(d+1)[0]
        return s.c(['nil','false','0','""'])
    def multi(s,d=0,impure=False):
        "expression that may give several values, for the last position"
        r=s.r.random()
        if r<.35 and s.fn.vararg: return '...'
        fs=s.vars('f') if impure else s.vars('f',False)
        if fs and r<.8:
            return s.call(s.c(fs),d+1)
        return s.c(['(function() return 7, nil, "k" end)()',f'select(2, {s.args(1,3)})',f'table.unpack({{{s.args(0,3)}}})',f'table.unpack({{1, nil, 3}}, 1, 3)',f'pcall({s.fnname()})','(function() end)()','("a-b"):gsub("%a", "z")','("k=v"):match("(%w)=(%w)")'])
    def fnname(s):
        f=s.vars('f',False)
        return s.c(f).n if f else 'error'
    def args(s,lo,hi,impure=False):
        n=s.r.randint(lo,hi); a=[s.anyx(1) for _ in range(n)]
        if n and s.p(.35): a[-1]=s.multi(1,impure)
        return ', '.join(a)
    def call(s,v,d=0):
        if v.impure: s.fn.impure=True
        n=s.r.randint(0,3); a=[s.anyx(d+1) if s.p(.3) else s.num(d+1) for _ in range(n)]
        if n and s.p(.2) and d<3: a[-1]=s.multi(d+1)
        return f'{v.n}({", ".join(a)})'
    def tablex(s,d=0):
        o=[]
        for _ in range(s.r.randint(0,4)):
            o.append(s.c([lambda:s.anyx(d+1),lambda:f'{s.c("pqr")} = {s.num(d+1)}',lambda:f'[{s.c([chr(34)+"q"+chr(34),"10","2.5","true","-1"])}] = {s.anyx(d+1)}'])())
        if o and s.p(.3): o.append(s.multi(d+1))
        return '{'+s.c([', ','; ',', ']).join(o)+(s.c([',',';','']) if o else '')+'}'
    # functions
    def funcx(s,d=0,params=None,co=False,pre='',ret=None,nst=None,selfp=False):
        "returns text of function(...) body end and its Fn"
        s.budget-=3
        f=Fn(s.fn,False,(s.fn.depth if s.fn else 0)+1); f.co=co
        old=s.fn; ps=[]
        n=s.r.randint(0,3) if params is None else params
        s.push()
        s.fn=f
        for _ in range(n): ps.append(s.name())
        ps=list(dict.fromkeys(ps))
        f.vararg=s.p(.35)
        pre2=[]
        for p in ps:
            if s.p(.6): pre2.append(f'{p} = tonumber({p}) or {s.r.randint(0,5)}'); s.add(p,'n')
            else: s.add(p,'x')
        if selfp: s.scopes[-1].append(Var('self','hidden',f))
        rt=ret or s.c(['n','n','m','x'])
        f.rett=rt
        body=['B()']+([pre] if pre else [])+pre2+s.block(s.r.randint(0,3) if nst is None else nst,d+1)
        body.append(s.ret(rt))
        s.pop(); s.fn=old
        if f.impure and False: old.impure=True
        txt=f'function({", ".join(ps+(["..."] if f.vararg else []))})\n'+'\n'.join(body)+'\nend'
        return txt,f
    def ret(s,rt=None):
        rt=rt or s.fn.rett
        if rt=='n': return 'return '+s.num(1)
        if rt=='m': return 'return '+s.num(1)+', '+s.args(1,3)
        if rt=='main': return 'return '+s.args(0,3)
        # any, including tail calls and nothing
        return s.c([lambda:'return',lambda:'return '+s.args(1,3),lambda:'return '+s.multi(1),lambda:'return ('+s.multi(1)+')',lambda:'return '+s.anyx(1)+';'])()
    def marks(s,fn,v):
        pass
    # statements
    def block(s,n,d):
        out=[]
        for _ in range(n):
            if s.budget<=0: break
            s.budget-=1
            out.append(s.stmt(d))
        return out
    def scoped(s,n,d,binds=()):
        s.push()
        for b in binds: s.add(*b)
        o=s.block(n,d); s.pop(); return o
    def assignable(s):
        return [v for v in s.visible() if v.t in('n','s','b','x') and not v.ro]
    def texpr(s,t): return {'n':s.num,'s':s.strx,'b':s.boolx,'x':s.anyx}[t](1)
    def setvar(s,v):
        if v.fn is not s.fn: s.fn.impure=True
        return v.n
    def stmt(s,d):
        deep=d>4
        r=s.r.random()
        L=[]
        if r<.13:
            t=s.c('nsbxn'); e=s.texpr(t); n=s.name(); s.add(n,t); return f'local {n} = {e}'
        if r<.18:
            k=s.r.randint(2,4); ns=[s.name() for _ in range(k)]; e=s.args(1,k+1,True)
            for n in ns: s.add(n,'x')
            return f'local {", ".join(ns)} = {e}'
        if r<.22:
            n=s.name(); e=s.tablex(1); 
            if s.p(.5): e='{'+', '.join(str(s.r.randint(0,9)) for _ in range(s.r.randint(0,5)))+'}'; s.add(n,'A')
            else: s.add(n,'t')
            return f'local {n} = {e}'
        if r<.31:
            v=s.assignable()
            if v: v=s.c(v); e=s.texpr(v.t); return f'{s.setvar(v)} = {e}'
        if r<.36:
            v=s.assignable(); T=s.vars('t')
            k=s.r.randint(2,3); L=[]; E=[]
            for _ in range(k):
                if T and s.p(.5): 
                    L.append(s.c(T).n+s.c(['.p','.q',f'[{s.num(2)}]'])); E.append(s.num(1))
                elif v:
                    w=s.c(v); E.append(s.texpr(w.t)); L.append(s.setvar(w))
            if L: return ', '.join(L)+' = '+', '.join(E)
        if r<.40:
            T=s.vars('t')
            if T: return f'{s.c(T).n}{s.c([".p",".q",".r"])} = {s.num(1)}'
        if r<.43:
            A=s.vars('A')
            if A: a=s.c(A).n; return s.c([f'{a}[#{a} + 1] = {s.num(1)}',f'table.insert({a}, {s.num(1)})',f'table.remove({a})',f'table.insert({a}, 1, {s.num(1)})',f'table.sort({a})'])
        if r<.50: return f'P({s.args(1,4,True)})'
        if r<.56 and not deep:
            o=f'if {s.c([s.boolx,s.anyx])(1)} then\n'+'\n'.join(s.scoped(s.r.randint(0,3),d+1))
            for _ in range(s.c([0,0,1,2])): o+=f'\nelseif {s.boolx(1)} then\n'+'\n'.join(s.scoped(s.r.randint(0,2),d+1))
            if s.p(.5): o+='\nelse\n'+'\n'.join(s.scoped(s.r.randint(0,2),d+1))
            return o+'\nend'
        if r<.62 and not deep: return s.numfor(d)
        if r<.66 and not deep: return s.genfor(d)
        if r<.70 and not deep: return s.whileloop(d)
        if r<.74 and not deep: return s.repeatloop(d)
        if r<.77 and not deep: return s.gotoblk(d)
        if r<.84 and not deep:
            n=s.name()
            if s.p(.7):
                t,f=s.funcx(d); v=s.add(n,'f',True,f.impure,f.rett); 
                return f'local function {n}'+t[8:] if s.p(.6) else f'local {n} = {t}'
            T=s.vars('t')
            if T:
                T=s.c(T).n; t,f=s.funcx(d,selfp=True); return f'function {T}{s.c([".f",":f"])}'+t[8:]+f'\nP(pcall({T}.f, {s.args(1,2)}))' if not f.impure else 'P(1)'
        if r<.87 and not deep:
            return 'do\n'+'\n'.join(s.scoped(s.r.randint(1,3),d+1))+'\nend'
        if r<.92 and not deep:
            t,f=s.funcx(d,ret=s.c(['x','m']))
            if f.impure: s.fn.impure=True
            if s.p(.7): return f'P(pcall({t}{", " if 1 else ""}{s.args(1,2)}))'
            return f'P(xpcall({t}, {s.c(["function(m) return type(m), m end","function(m) P(m) return {m} end","type","tostring","function(...) return select(\'#\', ...) end"])}, {s.args(1,2)}))'
        if r<.945 and not deep: return s.corout(d)
        if r<.965: return f'if {s.boolx(1)} then error({s.c([s.strx,s.anyx,s.strx])(1)}{s.c(["",", 2",", 0",", 1",", 3"])}) end'
        if r<.98 and not deep: return s.objdef(d)
        if r<.99: 
            return f'P(pcall(function() return {s.anyx(1)} {s.c(["+","..","<","-","%","<="])} {s.anyx(1)} end))'
        f=s.vars('f')
        if f: v=s.c(f); return s.call(v)
        return 'P(...)' if s.fn.vararg else 'P()'
    def capture(s,vs,d):
        if not s.p(.35): return []
        T=[v for v in s.vars('t')]
        v=s.c(vs)
        n=self_n=s.name()
        return []
    def closurestore(s,names):
        "store closures over loop variables, called after the loop"
        s.uid+=1; h=f'H{s.uid}'
        nm=s.c(names)
        s.fn.impure=s.fn.impure
        return f'local {h} = {{}}\n', f'{h}[#{h} + 1] = function(q) B() if q then {nm} = q end return {", ".join(names)} end', f'\nfor h1 = 1, #{h} do P({h}[h1](), {h}[h1](h1 * 10), {h}[h1]()) end'
    def loopbody(s,d,binds,names,cont=True):
        pre=post=''; mid=[]
        if names and s.p(.4): pre,m,post=s.closurestore(names); mid=[m]
        s.push()
        for b in binds: s.add(*b)
        ol=s.fn.loops; s.fn.loops=1
        body=['B()']+mid+s.block(s.r.randint(1,3),d+1)
        lab=None
        if s.p(.3):
            lab=s.label(); body.insert(s.r.randint(1,len(body)),f'if {s.boolx(1) if False else s.c(["#tostring(P(1)) == 2"," 1 > 2","B() == nil"])} then goto {lab} end')
        if s.p(.25): body.append(f'if {s.boolx(1)} then break end')
        body+=s.block(s.r.randint(0,2),d+1)
        # captured locals inside body
        s.fn.loops=ol
        return pre,body,post,lab
    def numfor(s,d):
        i=s.name()
        a,b,st=s.c([('1','3',''),('1','4',''),('3','1',', -1'),('0','1',', 0.25'),('1','0',''),('10','4',', -2'),('1','2.5',''),('-1','1',''),('5','5',''),('1','3',', 1')])
        if s.p(.2): a=s.num(1)
        if s.p(.15): b=s.num(1)
        pre,body,post,lab=s.loopbody(d,[(i,'n')],[i]); s.pop()
        # wrap body in do..end so a label at the end is legal after locals
        if lab: body=['do']+body+['end',f'::{lab}::']
        return self_do(pre,f'for {i} = {a}, {b}{st} do\n'+'\n'.join(body)+'\nend',post)
    def genfor(s,d):
        k,v=s.name(),s.name()
        r=s.r.random()
        if r<.3: it=f'ipairs({{{s.args(1,3)}}})'; b=[(k,'n'),(v,'x')]
        elif r<.45: it=f'pairs({{{s.anyx(1)}}})'; b=[(k,'n'),(v,'x')]
        elif r<.6: it='next, {'+f'q = {s.num(1)}'+'}'; b=[(k,'s'),(v,'n')]
        elif r<.75: it=f'(function(l) return function(st, c) B() if c < l then return c + 1, st end end, "st", 0 end)({s.r.randint(0,4)})'; b=[(k,'n'),(v,'s')]
        elif r<.9: it=f'coroutine.wrap(function() for h2 = 1, {s.r.randint(0,4)} do coroutine.yield(h2, h2 * 2) end end)'; b=[(k,'n'),(v,'n')]
        else: it='("a,b,c"):gmatch("(%w)(.?)")'; b=[(k,'s'),(v,'s')]
        if k==v: k,v=k,k+'9'; b=[(k,b[0][1]),(v,b[1][1])]
        pre,body,post,lab=s.loopbody(d,b,[k,v]); s.pop()
        if lab: body=['do']+body+['end',f'::{lab}::']
        return self_do(pre,f'for {k}, {v} in {it} do\n'+'\n'.join(body)+'\nend',post)
    def whileloop(s,d):
        s.uid+=1; w=f'W{s.uid}'
        pre,body,post,lab=s.loopbody(d,[],[w]); s.pop()
        if lab: body=['do']+body+['end',f'::{lab}::']
        return f'do local {w} = 0\n{pre}while {w} < {s.r.randint(1,4)} do\n{w} = {w} + 1\n'+'\n'.join(body)+f'\nend{post}\nend'
    def repeatloop(s,d):
        s.uid+=1; w=f'W{s.uid}'; z=f'Z{s.uid}'
        pre,body,post,lab=s.loopbody(d,[(z,'n')],[z,w])
        if lab: body=['do']+body+['end',f'::{lab}::']
        cond=s.c([f'{z} > {s.r.randint(1,4)}',f'{w} >= 3 or {s.boolx(1) if not lab else "false"}',f'(function() B() {z} = {z} + 1 return {z} > 3 end)()',f'not ({z} < 3)'])
        s.pop()
        return f'do local {w} = 0\n{pre}repeat\n{w} = {w} + 1 local {z} = {w}\n'+'\n'.join(body)+f'\nuntil {cond}{post}\nend'
    def gotoblk(s,d):
        s.uid+=1; w=f'W{s.uid}'; L=s.label(); M=s.label()
        k=s.r.random()
        if k<.5: # backward with fresh local captured
            z=f'Z{s.uid}'
            pre,mid,post=s.closurestore([z])
            s.push(); s.add(z,'n'); b=s.block(s.r.randint(0,2),d+1); s.pop()
            return f'do local {w} = 0\n{pre}::{L}::\nB() {w} = {w} + 1\n'+s.c(['do ',''])*0+f'do local {z} = {w}\n{mid}\n'+'\n'.join(b)+f'\nend\nif {w} < {s.r.randint(1,4)} then goto {L} end{post}\nend' if s.p(.5) else \
             f'do local {w} = 0\n{pre}::{L}::\nB() {w} = {w} + 1\nlocal {z} = {w} * 2\n{mid}\n'+'\n'.join(b)+f'\nif {w} < {s.r.randint(1,4)} then goto {L} end{post}\nend'
        if k<.8: # nested loop exit
            s.push(); s.add('m1','n'); s.add('m2','n'); b=s.block(s.r.randint(1,2),d+1); cond=s.boolx(1); s.pop()
            return f'for m1 = 1, 3 do\nfor m2 = 1, 3 do\nB()\n'+'\n'.join(b)+f'\nif m1 * m2 == {s.r.randint(1,6)} or {cond} then goto {L} end\nend\nend\n::{L}::'+' P("out")'*(s.p(.5))
        b=s.scoped(s.r.randint(1,2),d+1)
        return f'do goto {L}\n::{M}:: P("M") goto {L}2\n::{L}:: P("L")\ndo\n'+'\n'.join(b)+f'\ngoto {M} end\n::{L}2:: end'
    def corout(s,d):
        s.uid+=1; c=f'C{s.uid}'
        inner=[]
        s.push()
        old=s.fn; f=Fn(old,True,old.depth+1); s.fn=f
        s.add('p1','x'); body=['B()']
        for _ in range(s.r.randint(1,4)):
            body.append(s.c([
              lambda:f'P("in", coroutine.yield({s.args(0,3)}))',
              lambda:f'local {s.nm("x")} = coroutine.yield({s.args(0,2)})',
              lambda:s.stmt(d+1),lambda:s.stmt(d+1),
              lambda:f'P(pcall(function(...) coroutine.yield({s.args(0,2)}) {s.c(["error("+s.anyx(1)+")","return ...","local q = nil + 1"])} end, {s.args(1,2)}))',
              lambda:f'for h3 = 1, 2 do coroutine.yield(h3, {s.num(1)}) end',
              lambda:f'P(#setmetatable({{}}, {{__len = function() return (coroutine.yield("len")) end}}))',
              lambda:f'P(setmetatable({{}}, {{__index = function(t, k) return coroutine.yield(k) end}}).foo)',
              lambda:f'P(setmetatable({{}}, {{__add = function(t, k) return coroutine.yield("add") end}}) + 1)',
              lambda:f'if setmetatable({{}}, {{__lt = function(t, k) return coroutine.yield("lt") end}}) < setmetatable({{}}, {{}}) then P("lt") else P("nlt") end',
              lambda:f'P(setmetatable({{}}, {{__concat = function(t, k) return coroutine.yield("cc") end}}) .. "x" .. "y")',
              lambda:f'P(coroutine.status(coroutine.running()))',
              lambda:f'P(coroutine.wrap(function(...) coroutine.yield({s.args(0,2)}) end)({s.args(0,2)}))',
              lambda:f'P(xpcall(function() coroutine.yield("xp") error("in xp") end, function(m) return "H" .. tostring(m) end))',
              lambda:f'for h4, h5 in function(st, c) return coroutine.yield("it") end, 1, 2 do P("it", h4, h5) break end',
            ])())
        body.append(s.c([s.ret('x'),'return coroutine.yield("last")',f'error({s.anyx(1)})','return ...']))
        s.pop(); s.fn=old
        if f.impure: s.fn.impure=True
        txt='function(p1, ...)\n'+'\n'.join(body)+'\nend'
        if s.p(.65):
            return f'do local {c} = coroutine.create({txt})\nfor h6 = 1, {s.r.randint(2,7)} do B() P(coroutine.status({c}), coroutine.resume({c}, h6, {s.args(1,2)})) end\nP(coroutine.status({c})) end'
        return f'do local {c} = coroutine.wrap({txt})\nfor h6 = 1, {s.r.randint(2,6)} do B() P(pcall({c}, h6, {s.args(1,2)})) end end'
    def nm(s,t): n=s.name(); s.add(n,t); return n
    def objdef(s,d):
        s.uid+=1; n=f'O{s.uid}'
        log=lambda t:f'P("{t}", type(a), type(b))' if s.p(.4) else ''
        def fn(tag,body): return f'__{tag} = function(a, b, ...) B() {log(tag) if tag not in("len","unm") else ""} {body} end'
        k=s.r.randint(1,9)
        ms=[fn('add',f'return {k}'),fn('sub',f'return {k}, 2'),fn('mul',f'return {k} * 2'),fn('unm',f'return {-k}'),fn('len',f'return {k}'),
            fn('concat',f'return "<" .. (type(a) == "table" and "O" or a) .. (type(b) == "table" and "O" or b) .. ">"'),
            fn('eq',f'return {s.c(["true","false","nil","1"])}'),fn('lt',f'return {s.c(["true","false","nil","1"])}'),
            fn('call',f'return (tonumber(b) or 0) + {k}, select("#", ...)'),fn('tostring',f'return "obj{k}"')]
        if s.p(.5): ms.append(fn('le',f'return {s.c(["true","false","nil","1"])}'))
        idx=f'{{q = {k}, zz = 1, m = function(self, x, ...) B() return (tonumber(x) or 0) + {k}, ... end}}'
        idx=s.c([idx,f'setmetatable({{zz = 2}}, {{__index = {idx}}})',f'function(t, key) B() if key == "m" then return function(self, x) return {k} end end return {k + 1}, 2 end'])
        ms.append('__index = '+idx)
        if s.p(.4): ms.append(s.c(['__newindex = function(t, k, v) B() P("ni", k, v) rawset(t, k, v) end','__newindex = {}']))
        if s.p(.2): ms=[m for m in ms if s.p(.7)]
        s.add(n,'o')
        extra=s.c(['',f'\n{n}.q = {s.num(1)}',f'\nP({n}.q, {n}.zz, rawget({n}, "q"))',f'\nP({n} == setmetatable({{}}, getmetatable({n})), {n} <= {n}, {n} > {n})',f'\nP(("a" .. "b") .. {n} .. "c" .. 1)',f'\nP({n}(1, 2, 3))'])
        return f'local {n} = setmetatable({{}}, {{'+',\n'.join(ms)+'})'+extra
    def program(s):
        s.fn=Fn(None,True,0); s.push(); s.fn.rett='main'
        b=s.block(s.r.randint(4,12),0)
        b.append(s.ret('main'))
        return '\n'.join(b)
def self_do(pre,loop,post):
    return f'do {pre}{loop}{post}\nend' if pre else loop
if __name__=='__main__':
    a,n=int(sys.argv[1]),int(sys.argv[2])
    print('\n--@@@\n'.join(G(i).program() for i in range(a,a+n)))
