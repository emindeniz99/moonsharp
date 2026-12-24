# chars.py <dump> <map> [top]: calls of string's indexer per operation in one dump of count.sh, by the method that
# makes them. For a dump of Mono run with MONO_ENV_OPTIONS="-O=-intrins,-inline", where the indexer is a method
# as it is in il2cpp's C++; a JIT inlines it otherwise and the count is 0.
import sys,re,bisect,collections
out,mp=sys.argv[1:3]; top=int(sys.argv[3]) if len(sys.argv)>3 else 12
syms=[]
for l in open(mp):
    p=l.rstrip().split(' ',2)
    if len(p)==3: syms.append((int(p[0],16),int(p[1],16),p[2]))
syms.sort(); starts=[s[0] for s in syms]
names={}; cur=None; cfn=None; addr=0; pending=0; by=collections.Counter(); iters=1.0
for l in open(out):
    if l.startswith('desc: Trigger: Client Request: '): iters=float(l.split()[-1])
    elif l.startswith('fn='):
        m=re.match(r'fn=\((\d+)\)(?: (.*))?',l)
        if m.group(2): names[m.group(1)]=m.group(2).strip()
        cur=names[m.group(1)]
    elif l.startswith('cfn='):
        m=re.match(r'cfn=\((\d+)\)(?: (.*))?',l)
        if m.group(2): names[m.group(1)]=m.group(2).strip()
        cfn=names[m.group(1)]
    elif l.startswith('calls='):
        pending=int(l[6:].split()[0]) if cfn and 'string_get_Chars' in cfn else 0
        cfn=None
    elif l[0] in '0123456789+-*':
        a=l.split()[0]
        if a[0]=='+': addr+=int(a[1:],0)
        elif a[0]=='-': addr-=int(a[1:],0)
        elif a!='*': addr=int(a,16)
        if pending:
            n=cur; i=bisect.bisect_right(starts,addr)-1
            if i>=0 and addr<starts[i]+syms[i][1]: n=syms[i][2]
            by[n]+=pending; pending=0
print('%.1f calls of the indexer per operation'%(sum(by.values())/iters))
for n,c in by.most_common(top): print('%9.1f  %s'%(c/iters,n[:120]))
