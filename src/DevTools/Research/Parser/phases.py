#!/usr/bin/env python3
"""phases.py <dump> <map> [top] [core]: one dump of count.sh by phase of a load and by function.

A function of the JIT's code gets its own instructions and those of everything it calls outside the JIT's
code (the runtime, the core library where that is compiled ahead, the allocator and the collector), so the
shares add up to the whole but for the stubs between them ("not attributed"). Recursion needs no care: calls
between two functions of the JIT are not added. The last column of the list names the two largest of those
calls outside."""
import sys, re, bisect, collections

dump, mapfile = sys.argv[1:3]
top = int(sys.argv[3]) if len(sys.argv) > 3 else 40
# .NET: code without a name that is not in the map is the runtime or the core library compiled ahead
UNNAMED = len(sys.argv) > 4 and sys.argv[4] == 'core'
# Matched against the class and the method, without the types of the arguments.
PHASES = [
    ('lexer and tokens', r'Tree\.(Lexer|LexerUtils|Token|NameTable)\b'),
    ('fusing', r'InstructionFusion'),
    ('register code', r'RegisterCompiler|RegisterProto|RegisterCandidate|AddRegisterCode|EmitRegisterReturns|VM\.RInstr'),
    ('emitting', r':Compile|ByteCode|VM\.Instruction|SourceRef|SourceCode'),
    # with the two helpers that only the scopes call during a load
    ('scopes', r'Scope|SymbolRef:|Extension_Methods:GetOrDefault|Enumerable:TryGetLast|Enumerable:Last'),
    ('tree', r'Tree\.|ScriptLoadingContext'),
]

def method(name):
    m = re.search(r'\] ([^\s(]+)\(', name)  # .NET: "instance void [Assembly] Namespace.Class::Method(...)[Optimized]"
    return m.group(1).replace('::', ':') if m else name.split(' (')[0]

syms = []
for line in open(mapfile):
    p = line.rstrip().split(' ', 2)
    if len(p) == 3:
        syms.append((int(p[0], 16), int(p[1], 16), p[2]))
syms.sort()
starts = [s[0] for s in syms]

def jit(addr):
    i = bisect.bisect_right(starts, addr) - 1
    return syms[i][2] if i >= 0 and addr < starts[i] + syms[i][1] else None

own = collections.Counter(); outside = collections.Counter(); what = collections.defaultdict(collections.Counter)
total = 0; target = None; cfn = None; cur = None
for line in open(dump):
    if line.startswith('fn='):
        cur = line[3:].strip()
    elif line.startswith('cfn='):
        cfn = line[4:].strip()
    elif line.startswith('calls='):
        target = int(line.split()[1], 16)
    elif line.startswith('0x'):
        p = line.split()
        addr = int(p[0], 16); c = int(p[2]) if len(p) > 2 else 0
        name = jit(addr)
        if name and name.startswith('(wrapper'): name = None
        if target is not None:
            callee = jit(target)
            # outside: a function with a name that is not the JIT's, or one of the runtime's wrappers (the allocator)
            if name and ((callee is None and (UNNAMED or not cfn.startswith('0x'))) or (callee or '').startswith('(wrapper')):
                outside[name] += c; what[name][callee or cfn] += c
            target = None
        else:
            total += c
            if name: own[name] += c
            else: own['(outside the JIT) ' + cur] += c

def phase(name):
    if name.startswith('(outside'): return 'not called from a function of the JIT'
    for label, pattern in PHASES:
        if re.search(pattern, method(name)): return label
    return 'other'

by = collections.Counter(); byout = collections.Counter()
for name in set(own) | set(outside):
    if name.startswith('(outside'): continue
    by[phase(name)] += own[name] + outside[name]; byout[phase(name)] += outside[name]
rest = total - sum(by.values())
print('total %d' % total)
print('%-22s %7s %9s' % ('phase', 'share', 'outside'))
for label, c in by.most_common():
    print('%-22s %6.1f%% %8.1f%%' % (label, 100 * c / total, 100 * byout[label] / total))
print('%-22s %6.1f%%' % ('not attributed', 100 * rest / total))
print()
allf = collections.Counter({n: own[n] + outside[n] for n in set(own) | set(outside) if not n.startswith('(outside')})
for name, c in allf.most_common(top):
    most = ', '.join('%s %.1f%%' % (k[:40], 100 * v / total) for k, v in what[name].most_common(2))
    print('%5.2f%% %5.2f%%  %-90s %s' % (100 * c / total, 100 * outside[name] / total, name[:90], most))
