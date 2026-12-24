# Writes Types.cs (random C# classes and structs), probes.lua (one expression or statement per line that uses their
# members) and Oracle.cs (calls whose result C# itself can give). usage: gen.py <seed> <types> [plain]
# "plain" leaves out accessors that are less visible than their property, which hardwired code cannot use.
import random, sys
seed=int(sys.argv[1]); R=random.Random(seed); NC=int(sys.argv[2])
# type -> list of (script, C#)
# type -> list of (lua, c#)
V={
'bool':[('true','true'),('false','false')],
'sbyte':[('-5','(sbyte)-5'),('127','(sbyte)127')],'byte':[('200','(byte)200'),('0','(byte)0')],
'short':[('-300','(short)-300')],'ushort':[('65535','(ushort)65535')],'int':[('7','7'),('-2147483648','int.MinValue'),('0','0')],'uint':[('4294967295','uint.MaxValue')],
'long':[('9007199254740992','9007199254740992L'),('-3','-3L')],'ulong':[('12','12UL')],
'float':[('1.5','1.5f'),('-2','-2f')],'double':[('2.25','2.25'),('1e300','1e300')],'decimal':[('3.5','3.5m')],
'char':[("'x'","'x'")],'string':[("'str'",'"str"'),("''",'""')],
'EI':[('EI.B','EI.B'),('5','EI.C')],'EB':[('EB.Y','EB.Y')],'EF':[('EF.P','EF.P'),('3','EF.P|EF.Q')],
'SV':[('SV.__new(4)','new SV(4)'),('sv','G.sv')],'KA':[('ka','G.ka'),('kb','G.kb')],'KB':[('kb','G.kb')],'IK':[('kb','G.kb')],
'object':[('5','5.0'),("'s'",'"s"'),('ka','G.ka'),('true','true')],
'StringBuilder':[("'sb'",'new StringBuilder("sb")')],
'int[]':[('{1,2,3}','new[]{1,2,3}'),('{}','new int[0]')],'string[]':[("{'a','b'}",'new[]{"a","b"}')],'EI[]':[('{0,1}','new[]{EI.A,EI.B}')],
'List<int>':[('{4,5}','new List<int>{4,5}')],'List<EI>':[('{1}','new List<EI>{EI.B}')],'IList<string>':[("{'q'}",'new List<string>{"q"}')],'IEnumerable<int>':[('{9}','new List<int>{9}')],
'Dictionary<string,int>':[('{a=1}','new Dictionary<string,int>{{"a",1}}')],'Dictionary<EB,string>':[("{[1]='z'}",'new Dictionary<EB,string>{{EB.Y,"z"}}')],
'List<SV>':[('{sv}','new List<SV>{G.sv}')],
}
for t in 'bool int byte long double float decimal char EI EB SV ulong'.split(): V[t+'?']=V[t]+[('nil','(%s?)null'%t)]
for t in ['string','object','KA','KB','IK','int[]','List<int>']: V[t]=V[t]+[('nil','(%s)null'%t)]
LUAONLY={'DynValue':['3',"'d'",'nil','{}'],'Table':['{1}','nil'],'Closure':['fn','nil'],'Func<int,int>':['fn','nil'],'Action<string>':['fn'],'Func<string>':['fs']}
ALL=list(V)+list(LUAONLY)
VT='bool sbyte byte short ushort int uint long ulong float double decimal char EI EB EF'.split()
CONST={t:V[t][0][1] for t in VT}; CONST['string']='"def"'
BAD=['nil','true','3','1.5','-1','300','1e30',"'x'","'12'","'long'",'{}','{1,2}','ka','kb','sv','EI.B','EB.Y','fn','KA','print',"{a='x'}",'0/0','70000','{sv,ka}']
def pick(): return R.choice(ALL if R.random()<0.6 else VT+['string','EI','SV','KA','object','int?','EI?'])
def lua(t): return R.choice(V[t])[0] if t in V else R.choice(LUAONLY[t])
def default(t):
    b=t.rstrip('?')
    if b in CONST and (t[-1]!='?' or R.random()<.7): return R.choice([CONST[b],'default(%s)'%t] if t[-1]!='?' else [CONST[b]])
    return 'default(%s)'%t
attrs=lambda: R.choice(['']*14+['[MoonSharpHidden] ','[MoonSharpVisible(true)] ','[MoonSharpVisible(false)] '])
vis=lambda: R.choice(['public']*12+['internal','protected','private','protected internal'])
class M: pass
def params():
    n=R.choice([0,1,1,1,2,2,3,4]); ps=[]; opt=False
    for i in range(n):
        t=pick(); p=M(); p.t=t; p.mod=''; p.d=None
        r=R.random()
        if not opt and r<.08 : p.mod='ref '
        elif not opt and r<.16: p.mod='out '
        elif not opt and r<.18: p.mod='in '
        elif opt or (r<.4): opt=True; p.d=default(t)
        if i==n-1 and not opt and R.random()<.2: p.mod='params '; p.t=R.choice(['int[]','string[]','EI[]','object[]','double[]']); p.d=None
        ps.append(p)
    return ps
def sig(ps): return ', '.join('%s%s a%d%s'%(p.mod,p.t,i,' = '+p.d if p.d else '') for i,p in enumerate(ps))
def key(ps): return tuple(((p.mod.strip() in('ref','out','in')),p.t) for p in ps)
out=[]; probes=[]; types=[]; oracle=[]
def body(tag,ps,ret):
    s=''.join('a%d = %s; '%(i,(V[p.t][0][1] if p.t in V else 'null')) for i,p in enumerate(ps) if p.mod=='out ')
    s+='G.Log("%s"%s); '%(tag,''.join(', a%d'%i for i in range(len(ps))))
    if R.random()<.03: s+='if (G.T) throw new InvalidOperationException("%s"); '%tag
    s+=''.join('a%d = %s; '%(i,(V[p.t][-1][1] if p.t in V else 'null')) for i,p in enumerate(ps) if p.mod=='ref ')
    if ret!='void':
        same=[i for i,p in enumerate(ps) if p.t==ret and p.mod!='out ']
        s+='return %s;'%('a%d'%same[0] if same else (V[ret][0][1] if ret in V else 'null'))
    return s
classes=[]
GT=['int','string','EI','SV','KA','double','long']
gbases=[]
for gi in range(max(1,NC//5)):
    st=R.random()<.3 # T : struct, so T? is a nullable
    T=[t for t in GT if not st or t in('int','EI','SV','double','long')]
    ms=[]; L=[]
    for i,nm in enumerate(R.sample(['Alpha','Beta','Gamma','delta','Eps_x','Get','Zeta','count'],R.randint(3,6))):
        k=R.randrange(9 if st else 7); v=R.choice(['','virtual '])
        if k==0: L.append('public %sT %s(T a) { G.Log("G%d.%s", a); return a; }'%(v,nm,gi,nm)); ms.append((nm,'m',['T'],'T',v))
        if k==1: L.append('public %sList<T> %s(T a, List<T> b = null) { G.Log("G%d.%s", a, b); return b; }'%(v,nm,gi,nm)); ms.append((nm,'m',['T','List<T>'],'List<T>',v))
        if k==2: L.append('public %sT %s { get; set; }'%(v,nm)); ms.append((nm,'p','T',None,v))
        if k==3: L.append('public T %s;'%nm); ms.append((nm,'p','T',None,''))
        if k==4: L.append('public static T[] %s = new T[2];'%nm); ms.append((nm,'p','T[]',None,''))
        if k==5: L.append('public %sstring %s(params T[] a) { G.Log("G%d.%s", a); return "g"; } public string %s(string s) { G.Log("G%d.%sS", s); return s; }'%(v,nm,gi,nm,nm,gi,nm)); ms.append((nm,'m',['T','T'],'string',''))
        if k==6: L.append('public static void %s(ref T a, out T b) { G.Log("G%d.%s", a); b = a; }'%(nm,gi,nm)); ms.append((nm,'m',['T'],'void',''))
        if k==7: L.append('public %sT? %s(T? a = null, T b = default(T)) { G.Log("G%d.%s", a, b); return a; }'%(v,nm,gi,nm)); ms.append((nm,'m',['T?','T'],'T?',v))
        if k==8: L.append('public T? %s { get; set; }'%nm); ms.append((nm,'p','T?',None,''))
    if R.random()<.4: L.append('public T this[int i] { get { G.Log("G%d.ix", i); return default(T); } set { G.Log("G%d.ixs", i, value); } }'%(gi,gi))
    if R.random()<.3: L.append('protected GB%d() { }'%gi)
    a='abstract ' if L[-1].startswith('prot') else ''
    out.append('\tpublic %sclass GB%d<T>%s\n\t{\n%s\n\t}\n'%(a,gi,' where T : struct' if st else '',''.join('\t\t%s\n'%l for l in L)))
    gbases.append((gi,ms,T))
def sub(x,t): return x.replace('T',t) if 'T' in x else x
def glua(x,t):
    if x=='T' or (x=='T?' and R.random()<.7): return R.choice(V[t])[0]
    if x=='T?': return 'nil'
    if x=='List<T>' or x=='T[]': return '{%s}'%', '.join(R.choice([v for v in V[t] if v[0]!='nil'])[0] for _ in range(R.randrange(3)))
    return '1'
for ci in range(NC):
    c=M(); c.n='C%d'%ci; c.kind=R.choice(['class']*5+['struct','struct']); c.partial=R.random()<.4
    c.base=None
    if c.kind=='class' and R.random()<.5:
        cand=[b for b in classes if b.kind=='class']
        if cand: c.base=R.choice(cand)
    c.gen=c.kind=='class' and c.base is None and R.random()<.12
    gb=''; g=None
    if c.kind=='class' and not c.base and R.random()<.5: g=R.choice(gbases); gt=R.choice(g[2]); gb=' : GB%d<%s>'%(g[0],gt)
    c.names={}; c.virt=[]; c.vprops=[]
    L=[]; names=R.sample(['Alpha','Beta','Gamma','delta','Eps_x','Get','set_y','ToStr','Zeta','count'],6)
    if c.base: names=names[:3]+R.sample([n for n in 'Alpha Beta Gamma delta Eps_x Get set_y ToStr Zeta count'.split() if n not in names[:3]],3)
    own={}   # name -> kind
    sigs=set()
    st=c.kind=='struct'
    mid=0
    # overrides
    chain=[]; b=c.base
    while b: chain.append(b); b=b.base
    inh=[]; seen=set()
    for b in chain:
        for v in b.virt:
            k=(v[0],key(v[1]))
            if k not in seen: seen.add(k); inh.append(v)
    for (nm,ps,ret,acc) in inh:
        if R.random()<.4 and (nm,key(ps)) not in sigs and own.get(nm,'m')=='m' and not any(n==nm and kd!='m' for b in chain for n,kd in b.own.items()):
            L.append('%s%s override %s %s(%s) { %s }'%(attrs(),acc,ret,nm,sig(ps),body(c.n+'.ov.'+nm,ps,ret))); sigs.add((nm,key(ps))); own[nm]='m'; c.names.setdefault(nm,[]).append(('m',ps,ret,'ov',acc,L[-1].startswith('[')))
    if g:
        for (nm,k,ps,ret,v) in g[1]:
            if v and R.random()<.5 and nm not in own:
                if k=='p': L.append('public override %s %s { %s }'%(sub(ps,gt),nm,R.choice(['get { G.Log("o.%s"); return base.%s; }'%(nm,nm),'set { G.Log("o.%s", value); base.%s = value; }'%(nm,nm)])))
                elif ps==['T']: L.append('public override %s %s(%s a) { G.Log("o.%s", a); return base.%s(a); }'%(sub(ret,gt),nm,gt,nm,nm))
                own[nm]='gen'
    for i in range(R.randint(5,14)):
        nm=R.choice(names); k=own.get(nm)
        r=R.random()
        if k=='m' or (k is None and r<.55):
            ps=params(); 
            if (nm,key(ps)) in sigs or (nm,tuple(x[1] for x in key(ps))) in [(a,tuple(x[1] for x in b)) for a,b in sigs]: continue
            own[nm]='m'; sigs.add((nm,key(ps)))
            ret=R.choice(['void','string','int']+[pick() for _ in range(4)])
            a=vis(); 
            if st and 'protected' in a: a='private'
            mod=R.choice(['','','','static ']+([] if st else ['virtual ']))
            if a=='private' and mod=='virtual ': mod=''
            L.append('%s%s %s%s%s %s(%s) { %s }'%(attrs(),a,'new ' if c.base else '',mod,ret,nm,sig(ps),body(c.n+'.'+nm+'#%d'%i,ps,ret)))
            if mod=='virtual ' and a!='internal': c.virt.append((nm,ps,ret,a if a!='protected internal' else 'protected internal'))
            c.names.setdefault(nm,[]).append(('m',ps,ret,mod,a,L[-1].startswith('[')))
        elif k is None and r<.78:
            t=pick(); own[nm]='p'; a=vis(); 
            if st and 'protected' in a: a='private'
            s='static ' if R.random()<.2 else ('virtual ' if not st and a in('public','protected') and R.random()<.3 else '')
            form=R.choice(['{ get; set; }']*4+['{ get { return %s; } }'%(V[t][0][1] if t in V else 'null'),'{ set { G.Log("%s.%s", value); } }'%(c.n,nm)]+(['{ get; private set; }','{ private get; set; }'] if a!='private' and s!='virtual ' and len(sys.argv)<4 else []))
            L.append('%s%s %s%s%s %s %s'%(attrs(),a,'new ' if c.base else '',s,t,nm,form)); c.names[nm]=[('p',t,s,a,form)]
            if s=='virtual ': c.vprops.append((nm,t,a,form))
        elif k is None and r<.93:
            t=pick(); own[nm]='f'; a=vis()
            if st and 'protected' in a: a='private'
            s=R.choice(['','','','static ','readonly ','static readonly ']+(['const '] if t in CONST and t!='decimal' else []))
            init=' = '+(CONST[t] if t in CONST else (V[t][0][1] if t in V else 'null')) if (not st or 'static' in s or 'const' in s) and (R.random()<.6 or 'const' in s) else ''
            L.append('%s%s %s%s%s %s%s;'%(attrs(),a,'new ' if c.base else '',s,t,nm,init)); c.names[nm]=[('f',t,s,a,'')]
        elif k is None and r<.96 and not st:
            own[nm]='e'; L.append('public %s%sevent Action<string,KA> %s; public void Raise%s() { if (%s != null) %s("e%d", G.ka); }'%('new ' if c.base else '',R.choice(['','static ']),nm,nm+c.n,nm,nm,i)); c.names[nm]=[('e',nm+c.n)]
    for b in chain[:1]:
        for (nm,t,a,form) in b.vprops:
            if nm not in own and R.random()<.6:
                acc=[]
                if 'get' in form: acc.append('get { G.Log("%s.get"); return base.%s; }'%(c.n+'.'+nm,nm))
                if 'set' in form: acc.append('set { G.Log("%s.set", value); base.%s = value; }'%(c.n+'.'+nm,nm))
                if len(acc)==2 and R.random()<.5: acc=[R.choice(acc)]
                own[nm]='p'; L.append('%s%s override %s %s { %s }'%(attrs(),a,t,nm,' '.join(acc))); c.names[nm]=[('p',t,'ov',a,form)]
    # indexers
    ix=set()
    for i in range(R.choice([0,0,1,2,3])):
        ks=[R.choice(['int','string','EI','long','double','KA','bool','object','SV']) for _ in range(R.choice([1,1,1,2]))]
        if tuple(ks) in ix: continue
        ix.add(tuple(ks)); t=R.choice(['string','int','EI','SV','double?'])
        L.append('public %s%s this[%s] { get { G.Log("%s.ix%d", %s); return %s; } set { G.Log("%s.ixset%d", %s, value); } }'%('new ' if c.base else '',t,', '.join('%s k%d'%(k,j) for j,k in enumerate(ks)),c.n,i,', '.join('k%d'%j for j in range(len(ks))),V[t][0][1],c.n,i,', '.join('k%d'%j for j in range(len(ks)))))
    c.ix=ix
    # operators
    c.ops=[]
    for op in R.sample(['+','-','*','/','%','&'],R.choice([0,0,1,2])):
        for o in R.sample([c.n,'int','string','double','EI','SV'],R.choice([1,2])):
            left=R.random()<.6 or o==c.n
            L.append('public static %s operator %s(%s a, %s b) { G.Log("%s.op%s%s", b is %s); return %s; }'%('string',op,c.n if left else o,o if left else c.n,c.n,op,o,c.n,'"%s"'%(op+o)))
            c.ops.append((op,o,left))
    if R.random()<.15: L.append('public static implicit operator int(%s x) { return 42; }'%c.n); 
    if R.random()<.1: L.append('public static explicit operator string(%s x) { return "exp"; }'%c.n)
    if R.random()<.15: L.append('public static %s operator -(%s x) { G.Log("neg"); return x; }'%(c.n,c.n))
    if R.random()<.15: L.append('[MoonSharpUserDataMetamethod("__call")] public string DoCall(int a, string b = "z") { return "call" + a + b; }')
    if R.random()<.1: L.append('[MoonSharpUserDataMetamethod("__concat")] public static string DoCat(object a, object b) { return "cat"; }')
    if R.random()<.15: L.append('public override string ToString() { return "%s!"; }'%c.n)
    if R.random()<.15: L.append('public int Length { get { return 5; } }') if 'Length' not in own else 0
    # ctors
    cs=set(); c.ctors=[]
    if not st: L.append('public %s() { }'%c.n); cs.add(()); c.ctors.append([])
    for i in range(R.choice([0,0,1,2])):
        ps=params(); kk=tuple(x[1] for x in key(ps))
        if kk in cs or (st and not ps): continue
        cs.add(kk); c.ctors.append(ps)
        L.append('public %s(%s)%s { %s }'%(c.n,sig(ps),' : this()' if st else '',body(c.n+'.ctor%d'%i,ps,'void')))
    nested=R.random()<.1
    if nested: L.append('public class Nest { public int N = 3; public string Hi(EI e = EI.B) { return "nest" + e; } }'); L.append('public enum NE { U, W = 4 } public NE Ne(NE x) { return x; }')
    c.own=own; c.L=L; c.g=g
    at='[MoonSharpHideMember("%s")] '%R.choice(names) if R.random()<.1 else ''
    c.at=at
    out.append('\t%s%spublic %s%s %s%s\n\t{\n%s\n\t}\n'%('[MoonSharpUserData] ',at,'partial ' if c.partial else '',c.kind,c.n,' : '+c.base.n if c.base else gb,''.join('\t\t%s\n'%l for l in L)))
    classes.append(c); types.append(c.n)
    # ---- probes
    o='o'+c.n
    if g:
        for (nm,k,ps,ret,v) in g[1]:
            for _ in range(5):
                bad=lambda x: x if R.random()<.8 else R.choice(BAD)
                if k=='p': probes.append('%s.%s'%(o,nm)); probes.append('!%s.%s = %s return %s.%s'%(o,nm,bad(glua(ps,gt)),o,nm))
                else: probes.append('%s:%s(%s)'%(o,nm,', '.join(bad(glua(x,gt)) for x in ps[:R.randint(0,len(ps))])))
        probes.append('%s[1]'%o); probes.append('!%s[1] = %s'%(o,glua('T',gt)))
    allnames={}
    for b in [c]+chain:
        for nm,ms in b.names.items(): allnames.setdefault(nm,[]).extend([(b,m) for m in ms])
    def P(x): probes.append(x)
    for nm,ms in allnames.items():
        for (b,m) in ms:
            if m[0]=='m':
                _,ps,ret,mod,a=m[:5]
                for _ in range(4):
                    tgt=R.choice([o+':',o+':',o+':',c.n+'.',o+'.',o+':'])
                    vals=[]
                    for p in ps:
                        if p.mod=='params ':
                            e={'int[]':'int','string[]':'string','EI[]':'EI','object[]':'object','double[]':'double'}[p.t]
                            if R.random()<.3 and p.t in V: vals.append(lua(p.t))
                            else: vals+= [lua(e) for _ in range(R.choice([0,1,2,3]))]
                        else: vals.append(lua(p.t))
                    r=R.random()
                    if r<.15 and vals: vals=vals[:-1]
                    elif r<.3 and vals: vals[R.randrange(len(vals))]=R.choice(BAD)
                    elif r<.35: vals.append(R.choice(BAD))
                    if tgt[-1]=='.' and R.random()<.5: vals=[o]+vals
                    P('%s%s(%s)'%(tgt,nm,', '.join(vals)))
            elif m[0] in 'pf':
                t=m[1]
                P('%s.%s'%(o,nm)); P('%s.%s'%(c.n,nm))
                for _ in range(3):
                    v=lua(t) if R.random()<.7 else R.choice(BAD); q=R.choice([o,o,c.n])
                    P('!%s.%s = %s return %s.%s'%(q,nm,v,q,nm))
            else:
                P('!local n = 0 local function h(a, b, ...) n = n + 1 return a end %s.%s.add(h) %s:Raise%s() %s.%s.remove(h) %s:Raise%s() return n'%(o,nm,o,m[1],o,nm,o,m[1]))
        if R.random()<.3: P('%s.%s'%(o,nm.lower())); P('%s.%s'%(o,nm[0].upper()+nm[1:]))
    if not any('MoonSharpHideMember' in x for x in [at]+[b.at for b in chain]):
      for nm,ms in allnames.items():
        if any(b.g and nm in [x[0] for x in b.g[1]] for b in [c]+chain): continue # a generic base has other overloads
        if all(m[0]=='m' for b,m in ms) and len(set(key(m[1]) for b,m in ms))==1 and all(m[4]=='public' and not m[5] for b,m in ms):
            ps=ms[0][1][1]; stat=ms[0][1][3]=='static '
            if any(p.mod or p.t not in V for p in ps): continue
            for _ in range(3):
                vs=[R.choice(V[p.t]) for p in ps]
                k=len(vs)
                while k and ps[k-1].d and R.random()<.5: k-=1
                oracle.append('T("%s", "%s:%s(%s)", o => { %s.%s(%s); });'%(c.n,'o',nm,', '.join(v[0] for v in vs[:k]),c.n if stat else '((%s)o)'%c.n,nm,', '.join(v[1] for v in vs[:k])))
        elif ms[0][1][0] in 'pf' and nm in own and ms[0][1][3]=='public' and 'const' not in ms[0][1][2] and 'readonly' not in ms[0][1][2] and '{ get {' not in ms[0][1][4] and 'private' not in ms[0][1][4] and not any((x.startswith('[') and ' '+nm in x) for x in L) and not any(' '+nm in x and x.startswith('[') for b in chain for x in b.L):
            t=ms[0][1][1]; stat='static' in ms[0][1][2]
            if t not in V: continue
            for v in V[t]:
                ob=c.n if stat else '((%s)o)'%c.n
                if st and not stat: continue
                oracle.append('T("%s", "o.%s = %s", o => { %s.%s = %s; }%s);'%(c.n,nm,v[0],ob,nm,v[1],'' if '{ set {' in ms[0][1][4] else ', o => G.S(%s.%s)'%(ob,nm)))
    for b in [c]+chain:
        for ks in sorted(b.ix):
            P('%s[%s]'%(o,', '.join(lua(k) for k in ks))); P('!%s[%s] = %s'%(o,', '.join(lua(k) for k in ks),R.choice(["'v'",'1','nil','EI.B']))); P('%s[%s]'%(o,R.choice(BAD)))
        for (op,oo,left) in b.ops:
            y=o if oo==b.n else lua(oo)
            P(('%s %s %s'%(o,op,y)) if left else '%s %s %s'%(y,op,o)); P('%s %s %s'%(y,op,o)); P('%s %s %s'%(o,op,R.choice(BAD)))
    for ps in c.ctors:
        for _ in range(2): P('%s.__new(%s)'%(c.n,', '.join(lua(p.t) if p.t in V or p.t in LUAONLY else '1' for p in ps)))
    if st: P('%s.__new()'%c.n)
    for x in ['#%s','-%s','%s(3)','%s(3, 4)','%s == '+o,'%s < '+o,'%s .. "x"','tostring(%s)','%s:ToString()','%s.nosuch','!%s.nosuch = 1','%s.GetType','%s:Equals('+o+')']: P(x%o)
    if nested: P('%s.Nest.__new():Hi()'%c.n); P('%s.Nest.__new():Hi(0)'%c.n); P('%s:Ne(4)'%o); P('%s:Ne(%s.NE.W)'%(o,c.n))
open('Types.cs','w').write('''using System; using System.Collections.Generic; using System.Text; using MoonSharp.Interpreter; using MoonSharp.Interpreter.Interop;
namespace Rnd {
%s
	static partial class Table1 { public static readonly Type[] Types = { %s }; }
}
'''%('\n'.join(out),', '.join('typeof(%s)'%t for t in types)))
open('Oracle.cs','w').write('''using System; using System.Collections.Generic; using System.Text; using MoonSharp.Interpreter;
namespace Rnd { static class Oracle {
	public static Func<Script> New; static int n, bad;
	static string Do(Action a) { G.L.Clear(); string r = ""; try { a(); } catch (Exception e) { r = e.GetType().Name + (e is ScriptRuntimeException ? " " + e.Message : ""); } return string.Join(";", G.L.ToArray()) + r; }
	static void T(string type, string lua, Action<object> cs, Func<object, string> read = null) {
		n++; Type t = Type.GetType("Rnd." + type);
		object o1 = Activator.CreateInstance(t), o2 = Activator.CreateInstance(t);
		string x = Do(() => cs(o1)) + (read == null ? "" : read(o1));
		Script s = New(); s.Globals["o"] = UserData.Create(o2);
		for (int i = 0; i < 2; i++) { string y = Do(() => s.DoString(lua)) + (read == null ? "" : read(o2)); if (x != y) { bad++; Console.WriteLine(type + " " + lua + "\\n    C#  " + x + "\\n    Lua " + y); break; } }
	}
	public static void Run() {
		%s
		Console.WriteLine(n + " checked with C#, " + bad + " differ");
	}
} }
'''%'\n\t\t'.join(oracle))
open('probes.lua','w').write('\n'.join(probes)+'\n')
print(len(types),'types',len(probes),'probes')
