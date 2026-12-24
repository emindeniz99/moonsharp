#!/usr/bin/env python3
"""fuzz.py vscode|remote FIRST_SEED COUNT [SECONDS]

Random requests, pauses, breakpoints, lost connections and broken messages from one client after another, while
scripts run whose results are known. Prints one line per seed; exit 1 when a result was wrong, the host ended or
something took too long. MONO=1 runs the host on Mono.
"""
import random,sys
from dap import *

CODE="""local up = {n = 0}
local function leaf(x, ...) local t = {x, ...}; up.n = up.n + 1; return #t end
local sq = |x| x * x
function gen(n) for i = 1, n do coroutine.yield(sq(i)) end end
function work(k)
  local s = 0
  for i = 1, k do
    s = s + leaf(i, i, i)
    local ok, e = pcall(function(z)
      if z % 3 == 0 then error({z}) end
      return z
    end, i)
    if not ok then s = s + e[1] end
    if i % 5 == 0 then
      for v in coroutine.wrap(function() gen(4) end) do s = s + v end
    end
    if i % 7 == 0 then s = s + cs_call(function(q) local w = q * 2; return w end, i) end
    local m = setmetatable({}, {__index = function(t, key) return key end, __add = function(a, b) return 1 end})
    s = s + m[i] + (m + m)
    local st = string.gsub('abc', '%w', function(c) return c .. c end)
    s = s + #st
    local co = coroutine.create(function(a) local b = coroutine.yield(a); error('x' .. b) end)
    coroutine.resume(co, 1); local r, msg = coroutine.resume(co, 2)
    if r then s = -1 end
  end
  return s
end
function go() return work(400) end"""
def fuzz(h,seed,secs=14):
    R=random.Random(seed); h.server(); ids=['1','2']
    for i in ids: h.script(i); h.result(h.run(CODE,'/work/main.lua',i))
    want=h.result(h.call('go')); jobs={i:None for i in ids}; bad=[]; runs=0; end=time.time()+secs; clients=0; reqs=0; errs={}
    lines=CODE.count('\n')+1
    while time.time()<end:
        d=Dap(h.port,timeout=15); clients+=1
        try: d.attach(filters=R.choice([[],['all'],['uncaught']]))
        except Exception as e:
            if 'closed' in str(e): time.sleep(.02); continue
            raise
        refs=[0,1]; frames=[0]; th=[x['id'] for x in d.req('threads')['threads']]
        for _ in range(R.randint(20,400)):
            for i in ids:
                if jobs[i] is not None and h.ended(jobs[i]):
                    r=h.result(jobs[i]); runs+=1; jobs[i]=None
                    if r!=want: bad.append(r[:300])
                if jobs[i] is None: jobs[i]=h.call('go',i)
            t=R.choice(th); c=R.random()
            if c<.12: q=('setBreakpoints',dict(source=dict(path='/work/main.lua'),breakpoints=[dict(line=R.randint(1,lines),**R.choice([{},{},{'condition':'i == 3'},{'condition':'nope.x'},{'hitCondition':'%5'},{'logMessage':'{i} {up.n}'}])) for _ in range(R.randint(0,4))]))
            elif c<.5: q=(R.choice(['continue','next','stepIn','stepOut']),dict(threadId=t))
            elif c<.58: q=('pause',dict(threadId=t))
            elif c<.7: q=('stackTrace',dict(threadId=t,**R.choice([{},{'startFrame':1,'levels':2}])))
            elif c<.78: q=('scopes',dict(frameId=R.choice(frames)))
            elif c<.9: q=('variables',dict(variablesReference=R.choice(refs)))
            elif c<.95: q=('evaluate',dict(expression=R.choice(['i','s','up','t[1]','nope.a','1+1','_G']),**R.choice([{},{'frameId':R.choice(frames)}])))
            elif c<.96: q=('threads',None)
            elif c<.97: q=('exceptionInfo',dict(threadId=t))
            elif c<.98: h.cmd('pause '+R.choice(ids)); continue
            elif c<.985: x=R.choice(ids); h.cmd('detach '+x); h.cmd('attach '+x); th=[x['id'] for x in d.req('threads')['threads']]; continue
            elif c<.99: d.rawmsg('{bad'); continue
            else: h.cmd('gc'); continue
            r=d.ask(*q); reqs+=1; b=r.get('body') or {}
            if r['success']:
                if q[0]=='stackTrace': frames=[f['id'] for f in b['stackFrames']] or [0]
                if q[0] in('scopes','variables'): refs=([v['variablesReference'] for v in b.get('scopes',[])+b.get('variables',[])]+refs)[:60]
            else:
                m=r['message'].split('exception: ')[-1][:70]; errs[m]=errs.get(m,0)+1
        x=R.random()
        if x<.4: d.req('disconnect')
        elif x<.7: d.close()
        elif x<.85: d.raw(b'Content-Length: 50\r\n\r\n{"se'); d.close()
        else: d.send('next',dict(threadId=th[0])); d.send('disconnect'); d.close()
    for i in ids:
        if jobs[i] is not None:
            r=h.result(jobs[i],30); runs+=1
            if r!=want: bad.append(r[:300])
    return dict(want=want,runs=runs,bad=bad[:3],nbad=len(bad),clients=clients,reqs=reqs,errs=errs)

CMD=['handshake','stepin','stepover','stepout','run','refresh','pause','error_rx','addwatch','delwatch','breakpoint','zzz']
class RemoteClient:
    def __init__(s,port,read=True):
        s.s=socket.create_connection(('127.0.0.1',port)); s.s.settimeout(10); s.buf=b''; s.closed=False; s.got=[]
        if read: threading.Thread(target=s.rd,daemon=True).start()
    def rd(s):
        try:
            while 1:
                b=s.s.recv(65536)
                if not b: break
                s.buf+=b
        except OSError: pass
        s.closed=True
    def send(s,t): s.s.sendall(t if isinstance(t,bytes) else t.encode()+b'\0')
    def cmd(s,c,arg='',**k): s.send('<Command cmd="%s" arg="%s" %s/>'%(c,arg,' '.join('%s="%s"'%x for x in k.items())))
    def wait(s,t,to=8):
        end=time.time()+to
        while t not in s.buf:
            if time.time()>end or s.closed: raise Exception('no %r closed=%s'%(t,s.closed))
            time.sleep(.005)
        i=s.buf.index(t); s.buf=s.buf[i+len(t):]
W="function work() local s = 0 for i = 1, 300 do s = s + i; local ok = pcall(error, 'x\\27' .. i) end return s end"
def remote(h,http=True):
    p=random.randint(20000,30000); h.cmd('remote %s %d'%(p+100 if http else '-',p)); return p
def fuzz_remote(h,seed,secs=14):
    r=random.Random(seed); p=remote(h); h.cmd('new 1'); h.cmd('rattach 1 free'); h.cmd('new 2'); h.cmd('rattach 2 free'); 
    for i in '12': h.result(h.run(W,id=i))
    end=time.time()+secs; n=runs=0; jobs={}
    while time.time()<end:
        q=p+r.randint(0,1); c=RemoteClient(q); 
        for _ in range(r.randint(1,60)):
            for i in '12':
                if i in jobs and h.ended(jobs[i]): x=h.result(jobs.pop(i)); assert x=='OK 45150.0',x; runs+=1
                if i not in jobs: jobs[i]=h.call('work',i)
            x=r.random(); n+=1
            try:
                if x<.04: c.send(bytes(r.randrange(256) for _ in range(r.randint(1,200)))); 
                elif x<.05: c.send(b'<Command'); break
                elif x<.06: c.cmd('error_rx','('); break
                elif x<.1: c.cmd('breakpoint',r.choice(['set','clear','']),src=r.choice([0,1,2,'x',99,-1]),line=r.randint(-1,3),col=r.randint(0,9))
                else: c.cmd(r.choice(CMD),r.choice(['','s','i','a.b.c','s, i','$$','1 2']))
            except OSError: break
        c.s.close()
    h.cmd('rdispose'); out=[h.result(j,20) for j in jobs.values()]; return n,runs,out,h.result(h.call('work'))

if __name__=='__main__':
    if len(sys.argv)<4: sys.exit(__doc__)
    bad=0
    for seed in range(int(sys.argv[2]),int(sys.argv[2])+int(sys.argv[3])):
        h=Host()
        try:
            r=(fuzz if sys.argv[1]=='vscode' else fuzz_remote)(h,seed,float(sys.argv[4]) if len(sys.argv)>4 else 14)
            if isinstance(r,dict): bad+=r['nbad']
        except Exception as e: r='FAILED '+repr(e)[:1000]; bad+=1
        print(seed,r,flush=True); h.close()
    sys.exit(bad>0)
