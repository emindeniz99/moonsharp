import sys,collections
a=open(sys.argv[1],errors='replace').read().split('\n'); b=open(sys.argv[2],errors='replace').read().split('\n'); n=0; d=collections.Counter(); ex={}
for x,y in zip(a,b):
    if x!=y:
        n+=1; p,q=x.split(' | '),y.split(' | ')
        i=next((i for i,(u,v) in enumerate(zip(p,q)) if u!=v),min(len(p),len(q)))
        op=(p[i-1] if i else '')[:60]; k=op.split(' ')[0]+' '+p[0].split(' ')[2]
        d[k]+=1; e=(p[0][:110],op,'LUA '+(p[i] if i<len(p) else '-')[:90],'MS  '+(q[i] if i<len(q) else '-')[:90])
        if k not in ex or len(e[0])<len(ex[k][0]): ex[k]=e
print(len(a),len(b),'cases, differ',n)
for k,c in d.most_common(40): print(c,k,'\n      '+'\n      '.join(ex[k]))
