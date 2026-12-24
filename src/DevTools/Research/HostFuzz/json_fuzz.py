"""json_fuzz.py <moonsharp-host.dll> <seed> <documents>: random JSON documents, more than half of them changed at random,
read by the host's reader and by the json module, and compared with Python's json. Prints up to four examples a kind."""
import collections, json, math, random, sys
from worker import Worker

TEXT = ["a", "b", "1", " ", '"', "\\", "/", "\n", "\t", "\x01", "\x1f", "\x7f", "é", "ş", "日", "👋", "\u2028", "\0", "$", "%", "'", "]]"]
JUNK = list("{}[],:\"\\0123456789.eE+-tfn \n\t/*'") + ["null", "true", "//x", "\\u12", "\\ud800", "\ufeff", "\u00a0", "NaN", "0x1", "00", "1.", ".5", "1e", "1e+"]


def number(r):
    return r.choice([0, -0.0, 1, -1, 1.5, 1e300, 5e-324, 2**53, -2**53, 0.1, 1 / 3, 1e21, 1e20, 1e-5, 1e16,
                     r.random() * 10 ** r.randrange(-20, 20), r.randrange(-10**9, 10**9)])


def text(r):
    return "".join(r.choice(TEXT) for _ in range(r.randrange(6)))


def value(r, depth=0):
    kind = r.randrange(9 if depth < 4 else 6)
    if kind < 2:
        return None if kind else r.random() < 0.5
    if kind < 4:
        return number(r)
    if kind < 6:
        return text(r)
    if kind < 8:
        return [value(r, depth + 1) for _ in range(r.randrange(4))]
    return {text(r): value(r, depth + 1) for _ in range(r.randrange(4))}


def change(r, s):
    for _ in range(r.randrange(1, 3)):
        i, j = sorted((r.randrange(len(s) + 1), r.randrange(len(s) + 1)))
        s = s[:i] + r.choice(JUNK) + s[i:] if r.random() < 0.6 else s[:i] + s[min(j, i + 5):]
    return s


def refuse(constant):
    raise ValueError(constant)


def python(s):
    try:
        return True, json.loads(s, parse_constant=refuse)
    except ValueError:
        return False, None


def outside(v):  # what the contract refuses: large integers and halves of surrogate pairs
    if isinstance(v, str):
        return any(0xD800 <= ord(c) < 0xE000 for c in v)
    if isinstance(v, (int, float)):
        return math.isinf(v) or isinstance(v, int) and abs(v) > 2**53
    if isinstance(v, dict):
        return any(outside(x) for pair in v.items() for x in pair)
    return isinstance(v, list) and any(map(outside, v))


def expected(v):  # doubles, and no null in an object
    if isinstance(v, (bool, str)) or v is None:
        return v
    if isinstance(v, (int, float)):
        return float(v)
    if isinstance(v, list):
        return [expected(x) for x in v]
    return {k: expected(x) for k, x in v.items() if x is not None}


r, documents, found = random.Random(int(sys.argv[2])), int(sys.argv[3]), collections.Counter()


def report(kind, *details):
    found[kind] += 1
    if found[kind] <= 4:
        print(kind, *(repr(d)[:240] for d in details), flush=True)


worker = Worker(sys.argv[1])
worker.call(id=1, op="load", module="m", source="""return { echo = function(x) return x end,
    module = function(s) local ok, v = pcall(json.parse, s) if not ok then return { refused = tostring(v):gsub('[^ -~]', '?') .. '' } end return { text = json.serialize(v) } end }""")
for n in range(documents):
    s = json.dumps(value(r), ensure_ascii=r.random() < 0.5)
    s = change(r, s) if r.random() < 0.6 else s
    valid, v = python(s)
    if valid and outside(v):
        continue
    host = json.loads(worker.call(id=n, op="invoke", module="m", function="echo", argsJson="[" + s + "]"))["result"]
    if python("[" + s + "]")[0] != host["ok"]:
        report("host accepts" if host["ok"] else "host refuses", s, host.get("error"))
    elif valid and expected(v) != expected(host["value"]):
        report("host changes", s, host["value"])
    if valid and not isinstance(v, (list, dict)):
        continue  # json.parse takes an array or an object
    module = json.loads(worker.call(id=n, op="invoke", module="m", function="module", args=[s]))["result"]
    if not module["ok"]:
        report("json module ends with a host error", s, module["error"]["message"])
    elif valid != ("text" in module["value"]):
        report("json module refuses" if valid else "json module accepts", s, module["value"])
    elif valid and not python(module["value"]["text"])[0]:
        report("json module writes invalid JSON", s, module["value"])
print("seed", sys.argv[2], "documents", documents, dict(found))
worker.close()
