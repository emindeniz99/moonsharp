# profile.py <dump> <map> [top] [iterations]: one dump of count.sh by function; the map names Mono's JIT code.
import sys,re,bisect,collections
out,mp=sys.argv[1:3]; top=int(sys.argv[3]) if len(sys.argv)>3 else 30; iters=float(sys.argv[4]) if len(sys.argv)>4 else 1
syms=[]
for l in open(mp):
    p=l.rstrip().split(' ',2)
    if len(p)==3: syms.append((int(p[0],16),int(p[1],16),p[2]))
syms.sort(); starts=[s[0] for s in syms]
names={}; cur=None; addr=0; cost=collections.Counter(); skip=False; total=0; calls=collections.Counter()
for l in open(out):
    if l.startswith('fn='):
        m=re.match(r'fn=\((\d+)\)(?: (.*))?',l); 
        if m.group(2): names[m.group(1)]=m.group(2).strip()
        cur=names[m.group(1)]
    elif l.startswith('cfn='):
        m=re.match(r'cfn=\((\d+)\)(?: (.*))?',l)
        if m.group(2): names[m.group(1)]=m.group(2).strip()
        cfn=names[m.group(1)]
    elif l.startswith('calls='):
        skip=True; calls[cfn]+=int(l[6:].split()[0])
    elif l[0] in '0123456789+-*':
        p=l.split(); a=p[0]
        if a[0]=='+': addr+=int(a[1:],0)
        elif a[0]=='-': addr-=int(a[1:],0)
        elif a!='*': addr=int(a,16)
        if skip: skip=False; continue
        if len(p)<3: continue
        c=int(p[2]); total+=c
        n=cur
        i=bisect.bisect_right(starts,addr)-1
        if i>=0 and addr<starts[i]+syms[i][1]: n='JIT '+syms[i][2]
        cost[n]+=c
print('total',total,'per iter',total/iters)
for n,c in cost.most_common(top): print('%6.2f%% %10.1f  %s'%(100*c/total,c/iters,n[:130]))
