# allocs.py <report> <loads> [top] [sites]: bytes per load by type, with the largest call sites of each, from the
# text that mprof-report makes of an allocation profile of Mono (README, "Garbage of a reload").
import sys,re
rep,loads=sys.argv[1],float(sys.argv[2]); top=int(sys.argv[3]) if len(sys.argv)>3 else 40; nf=int(sys.argv[4]) if len(sys.argv)>4 else 2
types=[]; cur=None; site=None
for l in open(rep,errors='replace'):
    m=re.match(r'^\s+(\d+)\s+(\d+)\s+(\d+) (.+)$',l)
    if m and not l.startswith('\t'):
        cur=[int(m.group(1)),int(m.group(2)),m.group(4).strip(),[]]; types.append(cur); continue
    m=re.match(r'^\t(\d+) bytes from:',l)
    if m and cur: site=[int(m.group(1)),[]]; cur[3].append(site); continue
    if l.startswith('\t\t') and site is not None: site[1].append(l.strip())
tot=sum(t[0] for t in types)
print('total %.0f bytes per load'%(tot/loads))
def short(f): return re.sub(r'MoonSharp\.Interpreter\.(\w+\.)*','',f.split(' (')[0])
for t in sorted(types,key=lambda t:-t[0])[:top]:
    print('%8.0f %5.1f%% %7.1f  %s'%(t[0]/loads,100*t[0]/tot,t[1]/loads,short(t[2])))
    for s in sorted(t[3],key=lambda s:-s[0])[:nf]:
        fr=[short(f) for f in s[1] if 'wrapper' not in f and 'Array:Resize' not in f and 'List`1' not in f][-3:]
        print('           %8.0f  %s'%(s[0]/loads,' < '.join(reversed(fr))))
