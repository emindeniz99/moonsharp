# Writes the programs of a file with Luau's syntax. Each means what it meant, so Lua 5.2's output of the original is what
# the result has to print with LuauFeatures.All.
# usage: luau.py SEED < programs.txt > luau.txt
import random,re,sys
r=random.Random(int(sys.argv[1])); c=r.choice; p=lambda q:r.random()<q
TOKEN=re.compile(r'--\[(=*)\[.*?\]\1\]|--[^\n]*|\[(=*)\[.*?\]\2\]|"(?:\\.|[^"\\])*"|\'(?:\\.|[^\'\\])*\'|0[xX][\da-fA-F.]*(?:[pP][+-]?\d*)?\w*|(?:\d|\.\d)[\d.]*(?:[eE][+-]?\d*)?\w*|[A-Za-z_]\w*|\.\.\.|\.\.|[=~<>]=|::|\s+|.',re.S)
def ty(d=0):
    return c([lambda:c(['any','number','string','nil','boolean','T.U','"a"','true']),lambda:ty(d+1)+'?' if d<2 else 'any',lambda:'('+ty(d+1)+' | '+ty(d+1)+')' if d<2 else 'any',lambda:'{'+ty(d+1)+'}' if d<2 else '{}',lambda:'{x: '+ty(d+1)+', [string]: any}' if d<2 else '{}',lambda:'('+ty(d+1)+', ...any) -> ('+ty(d+1)+', '+ty(d+1)+')' if d<1 else 'any',lambda:'Map<string, '+ty(d+1)+'>' if d<2 else 'any',lambda:'typeof(1 + 2)'])()
def number(t):
    k=r.random()
    if t.isdigit() and (t=='0' or t[0]!='0') and len(t)<9:
        n=int(t)
        if k<.3: return bin(n)
        if k<.5: return '_'.join(t)+c(['','_'])
        if k<.7: q=r.randint(2,5); return f'({n*q+r.randint(0,q-1)} // {q})'
        if k<.75: return f'0x{n:_X}'
    return ifexp(t)
def ifexp(t):
    return c([lambda:f'(if true then {t} else nil)',lambda:f'(if nil then 0 elseif 1 < 2 then {t} else "no")',lambda:f'(if false then {{}} else {t})',lambda:f'({t} :: {ty()})',lambda:f'((if not nil then {t} else error("no")) :: any)'])()
def string(t):
    s=t[1:-1]
    if '\\' in s or '`' in s or '{' in s or t[0]=='[': return ifexp(t)
    k=r.randint(0,len(s))
    return '('+c([lambda:'`'+s+'`',lambda:f'`{s[:k]}{{"{s[k:]}"}}`' if '"' not in s else '`'+s+'`',lambda:f'`{{`{s[:k]}`}}{s[k:]}`',lambda:f'`{s}{{if 1 > 2 then "x" else ""}}`'])()+')'
def program(src):
    q=c([.05,.15,.4]) # how much of it to change
    t=[m[0] for m in TOKEN.finditer(src)]
    # the positions of the tokens that are no space
    at=[i for i,x in enumerate(t) if not x.isspace() and not x.startswith('--')]
    o=list(t)
    word=lambda k:t[at[k]] if 0<=k<len(at) else ''
    k=0
    while k<len(at):
        i,x=at[k],t[at[k]]
        if x=='goto' and i+3<len(t) and t[i+4:i+5]==['--[[c]]'] and p(.8): # the end of the innermost loop
            o[i]='continue'; o[at[k+1]]=''; k+=2; continue
        if x=='local' and word(k+1)!='function':
            k+=1
            while True:
                if p(q): o[at[k]]+=': '+ty()
                if word(k+1)!=',': break
                k+=2
        elif x=='for':
            k+=1
            while True:
                if p(q): o[at[k]]+=': '+ty()
                if word(k+1)!=',': break
                k+=2
        elif x=='function':
            while word(k)!='(': k+=1
            if p(q/3): o[at[k]]=c(['<T>','<T, U...>'])+'('
            while word(k)!=')':
                if (word(k)=='...' or re.match(r'[A-Za-z_]',word(k))) and p(q): o[at[k]]+=': '+ty()
                k+=1
            if p(q): o[at[k]]+=': '+c([ty(),'()','('+ty()+', '+ty()+')','...any'])
        elif x[0] in '"\'[' and len(x)>1 and p(q): o[i]=string(x) if word(k-1) not in ')]' and not re.match(r'[A-Za-z_]\w*$',word(k-1)) or word(k-1) in KEY else x
        elif (x[0].isdigit() or x[0]=='.' and x[1:2].isdigit()) and p(q): o[i]=number(x)
        elif x in('true','false','nil') and p(q): o[i]=ifexp(x)
        elif re.match(r'[A-Za-z_]\w*$',x) and word(k+1)=='=' and word(k+2)==x and word(k+3) in OPS and k and word(k-1) not in('.',',',':','local','for','{','::') and p(.7):
            # x = x + y, where the value is one operand and the next token starts a statement
            v,e=word(k+4),word(k+5)
            if re.match(r'\w+$|"',v) and v not in KEY and (e in KEY or e=='' or re.match(r'[A-Za-z_]\w*$',e)) and e not in('and','or') and not (e not in KEY and v[0]=='"'):
                o[i]=x+' '+word(k+3)+'='; 
                for z in range(at[k+1],at[k+4]): o[z]='' if not t[z].isspace() else ('\n' if '\n' in t[z] else '')
                o[at[k+3]]=' '; k+=3
        k+=1
    s=''.join(o)
    if p(.2): s='type T0<X = string> = {X} export type T1 = '+ty()+' '+s
    return s
KEY=set('and break do else elseif end false for function goto if in local nil not or repeat return then true until while'.split())
OPS=set(['+','-','*','/','%','^','..'])
sys.stdout.write('\n--@@@\n'.join(program(x) for x in sys.stdin.read().split('\n--@@@\n')))
