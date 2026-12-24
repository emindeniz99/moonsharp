# compare.py LUA.out MOONSHARP.out programs.txt [examples]: the first line of each program where the two differ, grouped by
# what it is about. Names in messages count only with NAMES=1: Lua 5.5 writes "number (local 'x') has no" and 'math.ult'.
import collections,os,re,sys
def load(f):
    d={}; k=None
    for l in open(f,encoding='latin1').read().split('\n'):
        if re.fullmatch(r'#\d+',l): k=int(l[1:]); d[k]=[]
        elif k: d[k].append(l)
    return d
def norm(l):
    if not os.environ.get('NAMES'): l=re.sub(r" to '\w+\.(\w+)'",r" to '\1'",re.sub(r" \((?:local|global|field|upvalue|constant|method) '[^']*'\)",'',l))
    return l.replace('got nil)','got no value)').replace('-nan','nan') # the sign of a NaN is the processor's
a,b=load(sys.argv[1]),load(sys.argv[2]); src=open(sys.argv[3],encoding='latin1').read().split('\n--@@@\n'); show=int(sys.argv[4]) if len(sys.argv)>4 else 1
groups=collections.defaultdict(list)
for i in a:
    x,y=[norm(l) for l in a[i]],[norm(l) for l in b.get(i,['MISSING'])]
    if x!=y:
        k=next((k for k in range(min(len(x),len(y))) if x[k]!=y[k]),min(len(x),len(y)))
        u,v=(x+['-'])[k],(y+['-'])[k]
        groups[(re.sub(r"[-\d.e+]+",'N',u)[:70],re.sub(r"[-\d.e+]+",'N',v)[:70])].append((len(src[i-1]),i,k,u,v))
print(len(a),'programs,',sum(map(len,groups.values())),'differ,',sum(l.startswith('SYNTAX') for o in a.values() for l in o),'syntax')
for g in sorted(groups.values(),key=len,reverse=True):
    print('==',len(g))
    for n,i,k,u,v in sorted(g)[:show]: print(f'#{i} line {k+1}\n  lua {u[:200]}\n  ms  {v[:200]}')
sys.exit(1 if groups else 0)
