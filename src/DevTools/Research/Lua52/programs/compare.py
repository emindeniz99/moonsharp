import sys,re,os
def load(f):
    d={};cur=None
    for l in open(f,encoding='latin1',newline='\n'):
        l=l.rstrip('\n')
        m=re.match(r'#(\d+)$',l)
        if m: cur=int(m[1]); d[cur]=[]
        elif cur is not None: d[cur].append(l)
    return d
num=re.compile(r'(?<![\w.])-?(?:\d+\.?\d*(?:[eE][+-]?\d+)?)')
def nn(l):
    def f(m):
        try: return '%.10g'%float(m[0])
        except: return m[0]
    l=num.sub(f,l)
    if os.environ.get('NOSYN') and l.startswith('SYNTAX'): l=re.sub(r'^(SYNTAX .*?:[\d.e+]+:).*',r'\1',l)
    l=l.replace('-nan','nan')
    return l
import os
STRICT=os.environ.get('STRICT')
def norm(l):
    if os.environ.get('NOLINES'): l=re.sub(r'\bc:\d+: ','c: ',l)
    if not STRICT:
        l=l.replace(" near 'for..in'",'').replace('CLR-call','C-call')
        l=re.sub(r':\d+: attempt to compare',': attempt to compare',l)
        l=l.replace("near '<eof>'",'near <eof>')
        l=re.sub(r" \(to close '.*?' at line \d+\)",'',l)
        l=re.sub(r"to '(?:table|string|math|coroutine|bit32|debug|_G)\.(\w+)'",r"to '\1'",l)
        if os.environ.get('NONAMES'):
            l=re.sub(r"(?:local|global|upvalue|field|method|constant) '[^']*' \(a (.*?) value\)",r'a \1 value',l)
    return nn(l)
if __name__=='__main__':
    a,b=load(sys.argv[1]),load(sys.argv[2]); src=open(sys.argv[3]).read().split('\n--@@@\n')
    show=int(sys.argv[4]) if len(sys.argv)>4 else 5
    bad=[i for i in a if 'LUACRASH' not in a[i] and 'HOOKTIME' not in a[i] and [norm(x) for x in a[i]]!=[norm(x) for x in b.get(i,['MISSING'])]]
    lines=sum(len(v) for v in a.values()); err=sum(1 for v in a.values() if v and v[-1].startswith('END false')); syn=sum(1 for v in a.values() if v and v[0].startswith('SYNTAX'))
    print(f'{len(a)} programs, {lines} lines, {err} end in error, {syn} syntax; {len(bad)} differ',len(b))
    bad.sort(key=lambda i:len(src[i-1]))
    for i in bad[:show]:
        x,y=[norm(l) for l in a[i]],[norm(l) for l in b.get(i,['MISSING'])]
        k=next((j for j in range(max(len(x),len(y))) if j>=len(x) or j>=len(y) or x[j]!=y[j]),0)
        print(f'--- #{i} len {len(src[i-1])}\n  lua: {x[k] if k<len(x) else "-"}\n  ms : {y[k] if k<len(y) else "-"}')
