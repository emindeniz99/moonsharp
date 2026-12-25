# Texts for the parser: the programs it reads on standard input, and shapes of its own (long lists, deep nesting, chains of operators),
# with other blanks, line ends and comments between the tokens, and most of them broken: tokens lost, doubled, swapped or
# taken from elsewhere, the end cut off, characters added. For loads/ and loads.lua.
# usage: syntax.py SEED COUNT < programs.txt   LUA_VERSION=5.2 leaves out that of 5.5   LUAU=1 adds Luau's   WHOLE=1 breaks none
# GIVEN=1 writes the programs it reads, whole and in their order, for harness.lua: COUNT is not used.
import io,os,random,re,sys
r=random.Random(int(sys.argv[1])); N=int(sys.argv[2]); c=r.choice; ri=r.randint; p=lambda q:r.random()<q
V=os.environ.get('LUA_VERSION')!='5.2'; WHOLE=os.environ.get('WHOLE')=='1'
sys.stdin=io.TextIOWrapper(sys.stdin.buffer,encoding='latin1',newline=''); sys.stdout=io.TextIOWrapper(sys.stdout.buffer,encoding='latin1',newline='')
SEP='\n--@@@\n'; given=[g for g in sys.stdin.read().split(SEP) if g.strip()]
TOKEN=re.compile(r'''--\[(=*)\[.*?\]\1\]|--[^\r\n]*|\[(=*)\[.*?\]\2\]|\s+|[A-Za-z_]\w*|0[xX][\w.]*(?:(?<=[pP])[+-]\w*)?|\.?\d(?:[eE][+-]|[\w.])*|"(?:\\.|[^"\\\n])*"|'(?:\\.|[^'\\\n])*'|\.\.\.|\.\.|[=~<>]=|//|<<|>>|::|.''',re.S)
LONG=[0,1,2,3,4,5,7,8,9,15,16,17,31,33,64,100]; HUGE=[250,255,256,257,600]
# What only Luau has, put between any two tokens. Its programs come from luau.py.
LUAU=['+=','..=','//=','a, b += 1','x += 1, 2','continue',': number','?','type T = {a: number, b: string?}','`a{x}b`','`{`','if x then 1 else 2','0b101','1_000','::','<T>(x: T) ->']*2 if os.environ.get('LUAU')=='1' else []
atom=lambda:c(['1','x','y','t.a','t[1]','f()','f(x, 2)',"'s'",'[[l]]','nil','true','...','{}','-1','#t','not x','(x)','0x1p4','1e3','.5','3.']+(['7 // 2','~x'] if V else []))
op=lambda:c(['+','-','*','/','%','^','..','==','~=','<','<=','>','>=','and','or']+(['//','&','|','~','<<','>>'] if V else []))
def chain(n): return ' '.join(x for _ in range(n) for x in (c(['','','','-','not','#','- -'])+' '+c([atom(),atom(),'('+atom()+' '+op()+' '+atom()+')']),op()))+' '+atom()
def expr(d=0):
    if d>3 or p(.4): return atom()
    n=lambda:c([0,1,1,2,3]); es=lambda k:', '.join(expr(d+1) for _ in range(k))
    return c([lambda:chain(c([1,2,3,6])),lambda:f'f({es(n())})',lambda:f't.m.n({es(n())})',lambda:f't:m({es(n())})',lambda:f'f{c([chr(39)+"q"+chr(39),"[==[x]==]","{1}"])}.a[{expr(d+1)}]',lambda:'{'+c([', ','; ']).join(field(d+1) for _ in range(n()))+c(['',',',';'])+'}',
        lambda:f'function({c(["","a","a, b","...","a, ..."]+(["...n","a, ...n"] if V else []))}) {block(d+1)} end',lambda:f'({expr(d+1)})',lambda:f'({expr(d+1)}).k'])()
def field(d): return c([lambda:expr(d),lambda:f'a = {expr(d)}',lambda:f'[{expr(d)}] = {expr(d)}',lambda:f'end_ = {expr(d)}'])()
def names(k): return ', '.join(c('abcxy')+str(ri(0,9)) for _ in range(k))
def stat(d=0):
    k=lambda:c([1,1,2,3]); es=lambda n:', '.join(expr(d+1) for _ in range(n)); b=lambda:block(d+1)
    if d>4: return 'x = 1'
    return c([lambda:f'local {names(k())}',lambda:f'local {names(k())} = {es(k())}',lambda:f'{c(["x","t.a","t[1].b","f().c","(f()).d"])} = {es(k())}',lambda:f'x, t.b, t[x], y = {es(k())}',lambda:f'if {expr(1)} then {b()} {" ".join("elseif "+expr(2)+" then "+b() for _ in range(c([0,0,1,2,9])))} {c(["","else "+b()])} end',
        lambda:f'while {expr(1)} do {b()} {c(["","break"])} end',lambda:f'repeat {b()} until {expr(1)}',lambda:f'for i = {es(c([2,2,3]))} do {b()} end',lambda:f'for {names(c([1,2,3]))} in {es(c([1,1,2,3]))} do {b()} end',lambda:f'function t{c(["",".a",".a.b",":m",".a:m"])}({c(["","a","a, ..."])}) {b()} end',
        lambda:f'local function g({c(["","a, b","..."])}) {b()} end',lambda:f'do {b()} end',lambda:'goto L1 ::L1::',lambda:'::L'+str(ri(2,99999))+'::',lambda:f'f({es(k())})',lambda:f't:m{c([chr(34)+"s"+chr(34),"{}","()"])}',lambda:';',lambda:f'do {b()} return {es(k()-1)}{c(["",";"])} end']+
        ([lambda:f'local {names(1)} <{c(["const","const","close"])}> = {expr(1)}',lambda:f'local <const> a, b = {es(2)}',lambda:'global x, y, t, f',lambda:'global <const> *',lambda:f'do global function g(a) {b()} end end'] if V else []))()
def block(d=0): return ' '.join(stat(d) for _ in range(c([0,1,1,2,3])))
def shape():
    n=c(LONG+HUGE) if p(.3) else c(LONG); d=c([1,2,5,50,100,150,190,198,199,200,201,210,250]); a=[str(i) for i in range(n)]; A=', '.join(a); vs=', '.join('v'+x for x in a) or 'v'
    return c([lambda:f'f({A})',lambda:f't = {{{A}}}',lambda:f't = {{{"; ".join(c([x,f"a{x} = {x}",f"[{x}] = {x}"]) for x in a)}}}',lambda:f'local {vs} = {A or 1} return {vs}',lambda:f'{vs} = {A or 1}',lambda:f'return {A}',lambda:f'x = {chain(n)}',lambda:f'x = {" .. ".join(a) or 1}',lambda:f'x = {" ^ ".join(a) or 1}',
        lambda:'x = '+'('*d+'1'+')'*d,lambda:'x = '+'{'*d+'}'*d,lambda:'do '*d+'end '*d,lambda:'x = '+'function() return '*d+'1 '+'end '*d,lambda:'if x then '+f'elseif y then f({ri(1,9)}) '*n+'end',lambda:'x = '+'- '*d+'1',lambda:'f'+'(1)'*n,lambda:'x = t'+'.a[1]'*n,lambda:'while x do '*d+'break '+'end '*d,
        lambda:f'local function f({vs}) return {vs} end',lambda:f'local {vs} return function() return {vs} end',lambda:f'do goto e {block()} ::e:: end '*c([1,2,40]),lambda:f'repeat local a = {expr()} {c(["","if x then break end"])} until a',lambda:'x = '+'f('*d+'1'+')'*d,lambda:f'x = "{"a"*n}" .. [[{chr(10)*n}]]'])()
def blank(): return c([' ','\t','\n','\r\n','\r','\f','\v',' --x\n',' --\n',' --[[ c ]]',' --[==[ a\n]] ]==]',' -- [[ not long\n','\n\n  ',' --[=x\n'])
def tokens(s): return [m.group() for m in TOKEN.finditer(s)]
ODD=['$','@','!','`','\\','"',"'",'[[','[=[','[==','--[[','--[==[','~','&','|','?','\0','\x80','\xff','1..2','0x','1e','1e+','0x1p','3x','..5','"\\q"','"\\x1"','"\\300"','"\\u{110000000}"','"\\u{}"','"\\u{41"','"\\z  a"','"\\\n"','"a\nb"',"'\\065\\10'",'::','goto','end','<const>','<x>','...','=','==','then','function','local','return','break','until','\ufeff'.encode().decode('latin1')]+LUAU
def broken(t):
    for _ in range(c([1,1,1,2,3])):
        if len(t)<2: break
        i,j=ri(0,len(t)-1),ri(0,len(t)-1)
        def cut(): del t[i:]
        def inside(): t[i]=t[i][:ri(0,len(t[i]))]
        def lose(): del t[i]
        def twice(): t.insert(i,t[i])
        def swap(): t[i],t[j]=t[j],t[i]
        def other(): t[i]=c(t)
        def add(): t.insert(i,' '+c(ODD)+c(['',' ']))
        c([cut,inside,lose,lose,lose,twice,swap,other,add,add])()
    return t
out=[]; GIVEN=os.environ.get('GIVEN')=='1'
for n in range(len(given) if GIVEN else N):
    s=given[n] if GIVEN else c(given) if given and p(.35) else shape() if p(.35) else ' '.join(stat() for _ in range(ri(1,5)))
    t=tokens(s); q=c([0,0,.02,.1,.4])
    if q: t=[x for k in t for x in ([blank(),k] if p(q) else [k])]
    if not (WHOLE or GIVEN) and p(.75): t=broken(t)
    s=''.join(t)
    out.append(s.replace(SEP,'\n'))
sys.stdout.write(SEP.join(out))
