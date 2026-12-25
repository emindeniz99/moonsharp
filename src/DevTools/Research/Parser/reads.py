# reads.py <dump> <map> [top]: reads of a character of a string (string's indexer) per character of source, by the
# function that reads. For a dump of count.sh on Mono run with MONO_ENV_OPTIONS="-O=-intrins,-inline", where the
# indexer is a call, as it is in il2cpp's C++; a JIT inlines it otherwise and the count is 0.
import sys,collections,re,bisect
syms=[]
for l in open(sys.argv[2]):
    p=l.rstrip().split(' ',2)
    if len(p)==3: syms.append((int(p[0],16),int(p[1],16),p[2]))
syms.sort(); starts=[s[0] for s in syms]
def name(f):
    try: a=int(f,16)
    except ValueError: return f
    i=bisect.bisect_right(starts,a)-1
    return syms[i][2] if i>=0 and a<syms[i][0]+syms[i][1] else f
by=collections.Counter(); cur=None; cfn=None; chars=1
for l in open(sys.argv[1],errors='replace'):
    if l.startswith('desc: Trigger: Client Request: load '): chars=float(l.split()[-1])
    elif l.startswith('fn='): cur=l[3:].strip()
    elif l.startswith('cfn='): cfn=l[4:].strip()
    elif l.startswith('calls=') and cfn and 'get_Chars' in cfn: by[cur]+=int(l[6:].split()[0])
tot=sum(by.values()); print('%.2f reads per character'%(tot/chars))
for k,v in by.most_common(int(sys.argv[3]) if len(sys.argv)>3 else 16): print('%6.3f  %s'%(v/chars,re.sub(r'MoonSharp\.Interpreter\.(\w+\.)*','',name(k))[:90]))
