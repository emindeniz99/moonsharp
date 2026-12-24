# Compares the outputs in out/ line by line with those of Reflection on the same runtime, and Mono with .NET.
import os, re
def load(f):
    d={}; k=None
    for l in open(f,encoding='utf-8',errors='replace'):
        l=l.rstrip('\n')
        if l.startswith('    '): d[k]+='\n      '+l.strip()
        else: k=l; d[k]=''
    return d
def norm(v):
    v=re.sub(r'(userdata|table|function): [0-9A-Fa-f]+','ud',v or ' MISSING')
    return re.sub(r', [\w.]+, Version=[^\]]*?PublicKeyToken=\w+','',v)
for r in 'net','mono':
    if not os.path.exists('out/%s.Reflection'%r): continue
    base=load('out/%s.Reflection'%r)
    for m in ['LazyOptimized','Preoptimized','gen','hw','mono']:
        f='out/mono.Reflection' if m=='mono' and r=='net' else 'out/%s.%s'%(r,m)
        if not os.path.exists(f): continue
        x=load(f); ks=[k for k in base if norm(x.get(k))!=norm(base[k])]
        # Hardwire has no events and no members that are not public.
        if m=='hw': ks=[k for k in ks if 'cannot access field' not in norm(x.get(k)) and 'EventFacade' not in base[k]]
        print('##',r,m,len(ks),'of',len(base))
        for k in ks[:8]: print('   ',k[:140],'\n      R',norm(base[k])[:300],'\n      X',norm(x.get(k))[:300])
