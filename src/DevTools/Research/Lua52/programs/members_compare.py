# usage: members_compare.py LUA_OUTPUT OUTPUT PROGRAMS SHOW: the programs of members.py whose output differs. Exit 1 when one does.
# A message of the language itself counts as equal to any other: compare.py looks at those.
import re,sys
def parts(f):
    t='\n'+open(f,errors='replace').read(); return [x.split('\n',1)[-1] for x in re.split(r'\n#(?=\d+\n)',t)[1:]]
def norm(s):
    s=re.sub(r'c:(\d+|\([\d,-]+\)): ','',s)
    # messages of the language, not of the classes, are worded by each on its own
    return re.sub(r'(false|ERROR) (?!bad|nil|true|false|node|-?\d)[^\n]*',r'\1 MSG',s)
A,B,P=parts(sys.argv[1]),parts(sys.argv[2]),open(sys.argv[3]).read().split('\n--@@@\n'); bad=0; msgs={}
for i,(a,b) in enumerate(zip(A,B)):
    x,y=norm(a).split('\n'),norm(b).split('\n')
    if x!=y:
        bad+=1
        if bad<=int(sys.argv[4]):
            k=next((k for k,(u,v) in enumerate(zip(x,y)) if u!=v),min(len(x),len(y)))
            print(f'== {i+1} line {k+1}\n  lua  {(a.split(chr(10))+["-"])[min(k,len(x)-1)][:200]}\n  here {(b.split(chr(10))+["-"])[min(k,len(y)-1)][:200]}')
print(len(A),len(B),'programs,',bad,'differ')
sys.exit(bad > 0 or len(A) != len(B))
