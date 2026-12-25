"""shares.py FOLDER: the instructions of each game that profile.sh counted, by cause: a table of percent."""
import re,sys,subprocess,collections
G="entities vectors particles path events inventory results behaviour parse".split()
C=[("type searches of the runtime",r'il2cpp::metadata|google::dense|pthread_mutex|Il2CppReaderWriter|AppendOnlyGCHashMap|^Type_|Object_GetType|FromIl2CppType|MemoryExtensions_AsSpan|MemoryMarshal|GetTypeFromHandle|icalls::mscorlib::System::(Type|Object)|vm::Reflection|vm::Class::(Get|From|Init|IsAss)|GlobalMetadata|ArrayMetadata|vm::Runtime::ClassInit|os::'),
("write barriers",r'WriteBarrier|GC_end_stubborn'),
("allocation, clearing and collection",r'^GC_|memset|vm::(Object|Array)::New|il2cpp::gc|gcj|SZArrayNew|Array_Clear|_int_malloc|^malloc|^free|calloc'),
("regular expressions of the framework",r'^Regex|^Match|^Group|^Capture|RegExpInter|^RegexI|RegexRunner|RegexCharClass|RegExp'),
("copying",r'memcpy|memmove|Buffer_Memmove|Array_Copy'),
("numbers as objects (JsNumber)",r'^JsNumber|NumberSlot|TypeConverter|Number'),
("strings",r'^String_|^JsString|StringBuilder|SpanHelpers|ConcatenatedString|StringDict|^Key_|ToString'),
("variables: environments and identifiers",r'Environment|Identifier|SlotLocation|SlotChain|Binding|ThisBinding|ThisExpr'),
("properties, shapes and arrays",r'ObjectInstance|MemberExpr|ArrayInstance|Shape|PropertyDesc|JsObject|JsArray|Dictionary|PropertyKey|Descriptor|ArrayProto|ArrayIter|ObjectExpr|ArrayExpr|Engine_GetValue|Reference'),
("calls and frames",r'CallStack|ExecutionContext|ScriptFunction|CallExpr|FunctionDef|^Function_|Arguments|NewExpr|Construct|SpreadEl|ObjectPool|ReferencePool|Closure|ArrayPool'),
("the tree: statements and expressions",r'^Jint|Expression|Statement|EvaluationContext|Completion|Lane|^Pair|IsSuspended|RealmOf|Engine')]
def load(g):
    o=subprocess.run(['callgrind_annotate','--threshold=100','%s/game_%s.out'%(sys.argv[1],g)],capture_output=True,text=True).stdout; d=collections.Counter()
    for l in o.splitlines():
        m=re.match(r'\s*([\d,]+) \(\s*[\d.]+%\)\s+(?:\S*?:)?(.*)',l)
        if m and 'PROGRAM TOTALS' not in l: d[re.sub(r"_m[0-9A-F]{40}|\[.*|'\d+",'',m[2]).strip()]+=int(m[1].replace(',',''))
    return d
rows=collections.defaultdict(list); rest=collections.Counter()
for g in G:
    d=load(g); s=sum(d.values()); c=collections.Counter()
    for k,v in d.items():
        n=k.split('(')[0]
        for name,rx in C:
            if re.search(rx,n if not k.startswith(('il2cpp','google')) else k): c[name]+=v; break
        else: c['other']+=v; rest[n]+=v/s/9
    for name,_ in C+[('other','')]: rows[name].append(100*c[name]/s)
print('| Share of the instructions | '+' | '.join(G)+' | mean |')
for name,r in sorted(rows.items(),key=lambda x:-sum(x[1])): print('| %s | '%name+' | '.join('%.0f'%x for x in r)+' | **%.1f** |'%(sum(r)/9))
print([ (k[:60],round(v*100,2)) for k,v in rest.most_common(14)])
