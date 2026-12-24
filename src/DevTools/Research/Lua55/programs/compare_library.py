"""compare_library.py CALLS LUA_OUTPUT OUTPUT [SHOW]: groups the calls whose results differ, by function."""
import sys,re,collections
k=int(sys.argv[4]) if len(sys.argv)>4 else 3
P=open(sys.argv[1]).read().split('\n'); A,B=[dict((l.split(' ',1)+[''])[:2] for l in open(x,encoding='latin1').read().split('\n') if l) for x in sys.argv[2:4]]
def norm(x):
    x=re.sub(r"to '\w+\.(\w+)'",r"to '\1'",x); x=re.sub(r"(function|table|thread|userdata|builtin): ?(builtin: )?[0-9a-fA-Fx]+",r"\1: ADDR",x)
    x=x.replace('coroutine expected','thread expected').replace('got coroutine','got thread').replace('got N)','got table)'); x=re.sub(r'(module .[^ ]*. not found).*',r'\1',x); x=re.sub(r'(stack traceback).*',r'\1',x); x=re.sub(r'near .*','near',x)
    return x
def loose(x): return re.sub(r'"[^"]*"','ERR',x,1) if x.startswith('false ') else x
g=collections.defaultdict(list); n=0
for i,q in enumerate(P,1):
    a,b=A.get(str(i)),B.get(str(i))
    if a is None and b is None: continue
    a,b=norm(a or 'MISSING'),norm(b or 'MISSING')
    if a=='MISSING' and 'x' not in g: g['x']; print('LUA STOPS AT',q); break
    if a!=b: n+=1; kind='MSG' if a.startswith('false') and b.startswith('false') else 'RES'; g[kind+' '+q.split(',')[0]].append((q,a,b))
print(len(P)-1,'calls,',n,'differ')
g.pop('x',0)
for key,l in sorted(g.items(),key=lambda x:(x[0][:3]=='MSG',-len(x[1]))):
    print('==',key,len(l))
    for q,a,b in l[:k if key[:3]=='RES' else 1]: print('  ',q[:150],'\n      lua',a[:170],'\n      ms ',b[:170])
