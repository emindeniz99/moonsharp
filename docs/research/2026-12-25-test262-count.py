# Counts the test files of a checkout of tc39/test262 by folder and by the features line of each file.
# Usage: python3 2026-12-25-test262-count.py <path to the checkout>
import os,re,collections,sys
root=sys.argv[1]
G={'intl402 folder or Intl feature':lambda p,f:'/intl402/' in p or any(x.startswith('Intl') for x in f),
'Temporal (folder or feature)':lambda p,f:'Temporal' in f or '/Temporal/' in p,
'annexB folder':lambda p,f:'/test/annexB/' in p,
'staging folder':lambda p,f:'/test/staging/' in p,
'with statement (folder)':lambda p,f:'/statements/with/' in p,
'SharedArrayBuffer or Atomics':lambda p,f:'SharedArrayBuffer' in f or 'Atomics' in f or '/Atomics/' in p or '/SharedArrayBuffer/' in p or 'Atomics.waitAsync' in f,
'ShadowRealm':lambda p,f:'ShadowRealm' in f or '/ShadowRealm/' in p,
'tail-call-optimization':lambda p,f:'tail-call-optimization' in f,
'decorators':lambda p,f:'decorators' in f,
'import-defer, source-phase-imports':lambda p,f:'import-defer' in f or any(x.startswith('source-phase') for x in f),
'explicit-resource-management':lambda p,f:'explicit-resource-management' in f,
'legacy-regexp':lambda p,f:'legacy-regexp' in f,
'IsHTMLDDA':lambda p,f:'IsHTMLDDA' in f,
'cross-realm':lambda p,f:'cross-realm' in f,
'Proxy or Reflect':lambda p,f:'Proxy' in f or any(x.startswith('Reflect') for x in f) or '/Proxy/' in p or '/Reflect/' in p,
'BigInt':lambda p,f:'BigInt' in f or '/BigInt/' in p,
'TypedArray, ArrayBuffer, DataView (folders)':lambda p,f:any(s in p for s in('/TypedArray','/ArrayBuffer/','/DataView/','/Uint8Array/')),
'RegExp (built-ins and literals)':lambda p,f:'/RegExp/' in p or '/literals/regexp/' in p,
'RegExp property escapes, generated':lambda p,f:'/property-escapes/generated/' in p,
'class (statements and expressions folders)':lambda p,f:'/statements/class/' in p or '/expressions/class/' in p,
'generators, async functions, async iteration (features)':lambda p,f:'async-iteration' in f or 'async-functions' in f or 'generators' in f or 'top-level-await' in f,
'modules and dynamic import':lambda p,f:'/dynamic-import/' in p or '/module-code/' in p or '/language/import/' in p or '/language/export/' in p,
'eval-code folder':lambda p,f:'/eval-code/' in p,
'Date folder':lambda p,f:'/built-ins/Date/' in p,
'WeakRef, FinalizationRegistry':lambda p,f:'WeakRef' in f or 'FinalizationRegistry' in f,
'Array.fromAsync, iterator helpers and other 2025+ library':lambda p,f:any(x in f for x in('Array.fromAsync','iterator-helpers','set-methods','promise-try','Math.sumPrecise','uint8array-base64','RegExp.escape','upsert','iterator-sequencing','joint-iteration','json-parse-with-source','Error.isError'))}
out=['intl402 folder or Intl feature','Temporal (folder or feature)','annexB folder','staging folder','SharedArrayBuffer or Atomics','ShadowRealm','tail-call-optimization','decorators','import-defer, source-phase-imports','legacy-regexp','IsHTMLDDA','cross-realm']
cnt=collections.Counter(); tot=0; outc=0; feat=collections.Counter(); ns=0; os_=0; mod=0; raw=0; withany=0
for r,_,fs in os.walk(os.path.join(root,'test')):
    for n in fs:
        if not n.endswith('.js') or '_FIXTURE' in n: continue
        p=os.path.join(r,n).replace('\\','/')
        if '/test/harness/' in p: continue
        s=open(p,encoding='utf-8',errors='replace').read()
        m=re.search(r'/\*---(.*?)---\*/',s,re.S); meta=m.group(1) if m else ''
        fm=re.search(r'features:\s*\[(.*?)\]',meta,re.S)
        if fm: f=[x.strip() for x in fm.group(1).split(',')]
        else:
            fm=re.search(r'features:\s*\n((?:\s+-\s+.*\n?)+)',meta); f=[x.strip()[1:].strip() for x in fm.group(1).splitlines()] if fm else []
        gm=re.search(r'flags:\s*\[(.*?)\]',meta); g=[x.strip() for x in gm.group(1).split(',')] if gm else []
        tot+=1; hit=False
        for k,fn in G.items():
            if fn(p,f):
                cnt[k]+=1
                if k in out: hit=True
        if hit: outc+=1
        if 'noStrict' in g: ns+=1
        if 'onlyStrict' in g: os_+=1
        if 'module' in g: mod+=1
        if 'raw' in g: raw+=1
        if re.search(r'\bwith\s*\(',s[m.end() if m else 0:]): withany+=1
        for x in f: feat[x]+=1
print('total',tot)
for k,v in sorted(cnt.items(),key=lambda x:-x[1]): print(f'{v:6d} {100*v/tot:5.1f}%  {k}')
print('union of the left-out groups',outc,f'{100*outc/tot:.1f}%')
print('flags: noStrict',ns,'onlyStrict',os_,'module',mod,'raw',raw,'; files with a with( in the code',withany)
