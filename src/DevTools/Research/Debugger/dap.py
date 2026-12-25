import subprocess,socket,json,threading,time,base64,os,sys,queue
B=os.environ.get('DBG_OUT','/tmp/debugger')+'/'
def b64(s): return base64.b64encode(s.encode() if isinstance(s,str) else s).decode() or '-'
class Host:
    def __init__(s,mono=None,culture=None,dll=None):
        mono=os.environ.get('MONO') if mono is None else mono
        base=B
        cmd=['mono',base+'mono/DebuggedHost.exe'] if mono else ['dotnet',base+'core/DebuggedHost.dll']
        if os.environ.get('DBG_HOST'): cmd=os.environ['DBG_HOST'].split()   # another build of the host, such as a NativeAOT one
        s.p=subprocess.Popen(cmd,stdin=subprocess.PIPE,stdout=subprocess.PIPE,stderr=subprocess.PIPE)
        s.lines=[];s.c=threading.Condition();s.err=[]
        def rd():
            for l in s.p.stdout:
                with s.c: s.lines.append(l.decode('utf8','replace').rstrip('\n'));s.c.notify_all()
            with s.c: s.lines.append('EOF');s.c.notify_all()
        threading.Thread(target=rd,daemon=True).start()
        threading.Thread(target=lambda:[s.err.append(l.decode('utf8','replace')) for l in s.p.stderr],daemon=True).start()
        s.done={};s.prints=[];s.logs=[]
        if culture:s.cmd('culture '+culture)
    def take(s,pred,timeout=20):
        end=time.time()+timeout
        with s.c:
            while 1:
                for i,l in enumerate(s.lines):
                    if pred(l): return s.lines.pop(i)
                if s.lines and s.lines[-1]=='EOF': raise Exception('HOST DIED rc=%s %s'%(s.p.wait(),''.join(s.err)[:1500]))
                left=end-time.time()
                if left<=0: raise TimeoutError('host: no line; have '+str(s.lines[-5:]))
                s.c.wait(left)
    def send(s,l): s.p.stdin.write((l+'\n').encode());s.p.stdin.flush()
    def cmd(s,l,timeout=20):
        s.send(l); r=s.take(lambda x:x.split(' ')[0] in('OK','PORT','JOB','FAIL','WHAT','BYE'),timeout)
        if r.startswith(('FAIL','WHAT')): raise Exception(l+' -> '+r)
        return r
    def server(s): s.cmd('server'); s.port=int(s.cmd('start').split()[1]); return s.port
    def script(s,id='1',attach=True):
        s.cmd('new '+id)
        if attach:s.cmd('attach '+id)
    def run(s,code,name='/work/main.lua',id='1'): return int(s.cmd('run %s %s %s'%(id,b64(name),b64(code))).split()[1])
    def call(s,f,id='1',how='call'): return int(s.cmd('%s %s %s'%(how,id,f)).split()[1])
    def result(s,job,timeout=20): return s.take(lambda l:l.startswith('DONE %d '%job),timeout).split(' ',2)[2]
    def ended(s,job): 
        with s.c: return any(l.startswith('DONE %d '%job) for l in s.lines)
    def printed(s):
        with s.c:
            r=[l for l in s.lines if l.startswith('PRINT')]; s.lines=[l for l in s.lines if not l.startswith('PRINT')]
        return [l.split(' ',2)[2] for l in r]
    def alive(s): return s.p.poll() is None
    def close(s):
        try:s.p.kill()
        except Exception:pass
        s.p.wait()
class Dap:
    def __init__(s,port,timeout=20):
        s.s=socket.create_connection(('127.0.0.1',port)); s.s.setsockopt(socket.IPPROTO_TCP,socket.TCP_NODELAY,1)
        s.t=timeout;s.seq=0;s.msgs=[];s.c=threading.Condition();s.closed=None;s.all=[]
        threading.Thread(target=s.rd,daemon=True).start()
    def rd(s):
        f=s.s.makefile('rb')
        try:
            while 1:
                n=None
                while 1:
                    l=f.readline()
                    if not l: raise EOFError('closed')
                    l=l.strip()
                    if not l:break
                    if l.lower().startswith(b'content-length:'): n=int(l.split(b':')[1])
                b=f.read(n); m=json.loads(b.decode('utf8'))
                with s.c: s.msgs.append(m); s.all.append(m); s.c.notify_all()
        except Exception as e:
            with s.c: s.closed=repr(e); s.c.notify_all()
    def raw(s,b): s.s.sendall(b if isinstance(b,bytes) else b.encode())
    def rawmsg(s,t): b=t.encode(); s.raw(b'Content-Length: %d\r\n\r\n'%len(b)+b)
    def take(s,pred,what,timeout=None):
        end=time.time()+(timeout or s.t)
        with s.c:
            while 1:
                for i,m in enumerate(s.msgs):
                    if pred(m): return s.msgs.pop(i)
                if s.closed: raise Exception('%s: connection %s'%(what,s.closed))
                left=end-time.time()
                if left<=0: raise TimeoutError('no '+what+'; have '+json.dumps(s.msgs)[-600:])
                s.c.wait(left)
    def send(s,cmd,args=None):
        s.seq+=1; m=dict(seq=s.seq,type='request',command=cmd)
        if args is not None:m['arguments']=args
        s.rawmsg(json.dumps(m)); return s.seq
    def ask(s,cmd,args=None,timeout=None):
        q=s.send(cmd,args); return s.take(lambda m:m['type']=='response' and m['request_seq']==q,'response to '+cmd,timeout)
    def req(s,cmd,args=None,timeout=None):
        r=s.ask(cmd,args,timeout)
        if not r['success']: raise Exception(cmd+' failed: '+str(r.get('message')))
        return r.get('body')
    def ev(s,name,timeout=None): return s.take(lambda m:m['type']=='event' and m['event']==name,'event '+name,timeout).get('body')
    def attach(s,bps=None,filters=None,**kw):
        kw.setdefault('stopOnEntry',False)
        s.caps=s.req('initialize',dict(adapterID='x',linesStartAt1=True,columnsStartAt1=True,pathFormat='path'))
        s.req('attach',kw); s.ev('initialized')
        for path,lines in (bps or {}).items(): s.bp(path,lines)
        if filters is not None: s.req('setExceptionBreakpoints',dict(filters=filters))
        s.req('configurationDone'); return s
    def bp(s,path,lines):
        return s.req('setBreakpoints',dict(source=dict(name=path.split('/')[-1],path=path),breakpoints=[l if isinstance(l,dict) else dict(line=l) for l in lines]))['breakpoints']
    def stopped(s,timeout=None): return s.ev('stopped',timeout)
    def stack(s,t=1,**k): return s.req('stackTrace',dict(threadId=t,**k))['stackFrames']
    def frames(s,t=1): return ' '.join('%s:%s'%(f['name'],f['line']) for f in s.stack(t) if f.get('source'))
    def line(s,t=1): return s.stack(t)[0]['line']
    def scopes(s,i=0,t=1):
        fs=[f for f in s.stack(t) if f.get('source')]; return {x['name']:x['variablesReference'] for x in s.req('scopes',dict(frameId=fs[i]['id']))['scopes']}
    def vars(s,ref,**k): return s.req('variables',dict(variablesReference=ref,**k))['variables']
    def show(s,scope='Local',i=0,t=1): return ' '.join('%s=%s'%(v['name'],v['value']) for v in s.vars(s.scopes(i,t)[scope]))
    def evalr(s,e,i=0,t=1,**k):
        fs=[f for f in s.stack(t) if f.get('source')]; return s.ask('evaluate',dict(expression=e,frameId=fs[i]['id'],context='watch',**k))
    def ev_(s,e,i=0,t=1): r=s.evalr(e,i,t); return r['body']['result'] if r['success'] else 'ERR '+r['message']
    def go(s,cmd='continue',t=1): return s.req(cmd,dict(threadId=t))
    def walk(s,host,job,cmd='next',most=60,t=1):
        """steps until the job ends; returns lines"""
        out=[s.where(t)]
        for _ in range(most):
            s.go(cmd,t)
            if not s.stop_or_end(host,job): return ' '.join(out)
            out.append(s.where(t))
        return ' '.join(out)+' ...'
    def where(s,t=1): f=s.stack(t)[0]; return '%s:%s'%(f['name'],f['line'])
    def stop_or_end(s,host,job,timeout=20):
        end=time.time()+timeout
        while time.time()<end:
            with s.c:
                for i,m in enumerate(s.msgs):
                    if m['type']=='event' and m['event']=='stopped': s.msgs.pop(i); return m.get('body')
            if host.ended(job):
                s.req('threads')
                with s.c:
                    for i,m in enumerate(s.msgs):
                        if m['type']=='event' and m['event']=='stopped': s.msgs.pop(i); return m.get('body')
                return None
            time.sleep(.003)
        raise TimeoutError('neither stop nor end')
    def output(s):
        with s.c:
            r=[m['body']['output'] for m in s.msgs if m['type']=='event' and m['event']=='output']; s.msgs=[m for m in s.msgs if not(m['type']=='event' and m['event']=='output')]
        return ''.join(r)
    def close(s):
        try: s.s.shutdown(2)
        except OSError: pass
        s.s.close()
