# Makes a program that differs between modes smaller: shrink.py MODES.DLL PROGRAMS NUMBER MODE [ROUNDS]
# Cuts tokens out, a few hundred candidates in one run of modes, and goes on with the smallest that still differs in MODE.
import os,re,subprocess,sys,tempfile
from split import TOKEN
dll,file,number,mode=sys.argv[1:5]; rounds=int(sys.argv[5]) if len(sys.argv)>5 else 40
here=os.path.dirname(os.path.abspath(__file__)); work=tempfile.mkdtemp()
def tokens(s): return [m.group(0) for m in TOKEN.finditer(s) if not m.group(0).startswith('--')]
def differing(programs):
    "the indexes of the programs that differ in the mode"
    f=os.path.join(work,'p'); open(f,'w',encoding='latin1',newline='\n').write('\n--@@@\n'.join(programs))
    o=subprocess.run(['dotnet',dll,os.path.join(here,'harness.lua'),f,f+'.o',str(100000),'7'],capture_output=True).stdout.decode('utf8','replace')
    return {int(n)-1 for n,m in re.findall(r'^--- #(\d+) (\w+?)\d*(?: at \d+)?,',o,re.M) if m==mode}
def candidates(t):
    out=[]; n=len(t); size=max(1,n//3)
    while size:
        for i in range(0,n,max(1,size//2)): out.append(t[:i]+t[i+size:])
        size//=2
    # whole bracketed or block parts, and a part in the place of what holds it
    stack=[]
    for i,x in enumerate(t):
        if x in ('(','{','[','function','do','then','repeat','if'): stack.append((x,i))
        elif x in (')','}',']','end') and stack:
            y,j=stack.pop()
            if y=='then' and stack and stack[-1][0]=='if': y,j=stack.pop()
            out+= [t[:j]+t[i+1:],t[:j]+t[j+1:i]+t[i+1:],t[:j]+['nil']+t[i+1:],t[:j+1]+t[i:]]
    return out
best=tokens(open(file,encoding='latin1').read().split('\n--@@@\n')[int(number)-1])
for _ in range(rounds):
    seen=set(); c=[]
    for x in candidates(best):
        s=''.join(x)
        if s not in seen and len(s)<len(''.join(best)): seen.add(s); c.append(x)
    c.sort(key=lambda x:len(''.join(x))); found=None
    for i in range(0,len(c),400):
        d=differing([''.join(x) for x in c[i:i+400]])
        if d: found=c[i+min(d)]; break
    if found is None: break
    best=found
print(''.join(best))
