# Rewrites the programs it reads (split.py < in > out) so that each function goes through APART(number, function) once. In modes,
# APART gives the function back; with SPLIT=1, in all runs but the first, it loads the text of the function as a chunk of its own
# that shares the upvalues: every call and return then goes from one chunk to another.
import re,sys
TOKEN=re.compile(r'''--\[(=*)\[.*?\]\1\]|--[^\n]*|\[(=*)\[.*?\]\2\]|"(?:\\.|[^"\\])*"|'(?:\\.|[^'\\])*'|[A-Za-z_]\w*|\s+|\d[\w.]*(?:(?<=[eEpP])[+-]\w+)?|.''',re.S)
def split(text):
    t=[m.group(0) for m in TOKEN.finditer(text)]; out=[]; stack=[]; count=0; k=0
    def word(k):
        k+=1
        while k<len(t) and (t[k].isspace() or t[k].startswith('--')): k+=1
        return k
    while k<len(t):
        x=t[k]
        if x=='function':
            count+=1; n=word(k); name=''
            while n<len(t) and t[n]!='(': name+=t[n]; n=word(n)
            if name:
                if out and out[-1].isspace() and len(out)>1 and out[-2]=='local': out.append(name+' ')
                out.append(name.replace(':','.')+' = ')
            out.append(f'APART({count},function'); stack.append(f'--[[{count}]])')
            if name:
                k=n
                if ':' in name: out.append('(self'+('' if t[word(n)]==')' else ','))
                else: out.append('(')
        elif x in ('do','then','repeat'):
            # while and for have one do; elseif goes on with the block of its if
            if x!='then' or not out_elseif(t,k): stack.append('')
            out.append(x)
        elif x=='end' or x=='until': out.append(x+(stack.pop() if stack else ''))
        else: out.append(x)
        k+=1
    return ''.join(out)
def out_elseif(t,k):
    "whether the condition before this then began with elseif"
    depth=0
    while k>0:
        k-=1
        if t[k]=='end': depth+=1
        elif t[k] in ('function','do') and depth: depth-=1
        elif t[k]=='if':
            if depth: depth-=1
            else: return False
        elif t[k]=='elseif' and not depth: return True
    return False
if __name__=='__main__':
    data=sys.stdin.buffer.read().decode('latin1')
    sys.stdout.buffer.write('\n--@@@\n'.join('\n'+split(p) for p in data.split('\n--@@@\n')).encode('latin1'))
