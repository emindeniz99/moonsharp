#!/usr/bin/env python3
"""open.py SEED COUNT 5.2|5.5: random programs about lists with an open end, the values of a last call or of '...', in every place
that takes one: constructors with fields before and after, arguments, returns (past a <close> too), keys, assignments, loops. The
functions between are of all kinds: Lua, C#, tables with __call, metamethods. For yields/ and any other comparison."""
import random, sys
r = random.Random(int(sys.argv[1])); count = int(sys.argv[2]); lua55 = sys.argv[3] == "5.5"
PRELUDE = """local function id(...) return ... end
local function none() end
local function two(a) return a, "t" end
local function rec(n, ...) if n <= 0 then return ... end return rec(n - 1, n, ...) end
local callable = setmetatable({}, {__call = function(self, ...) return "c", ... end})
local mt = {} mt.__index = function(t, k) return id("i" .. tostring(k), k) end mt.__newindex = function(t, k, v) rawset(t, k, v) end
mt.__add = function(a, b) return id(5, 6) end mt.__concat = function(a, b) return id("cc", 1) end mt.__eq = function() return true end mt.__lt = function() return id(true, 1) end mt.__le = function() return true end
local obj = setmetatable({m = function(self, ...) return "m", ... end}, mt)
local ud = UD or {v = 6} -- of yields/: a getter in C# that calls Lua
local function S(t) local o = {} for i = 1, 12 do o[i] = type(rawget(t, i)) == "table" and "T" or tostring(rawget(t, i)) end return table.concat(o, ",") .. ";" .. tostring(rawget(t, "x")) .. tostring(rawget(t, "y")) .. tostring(rawget(t, "z")) end
local function iter(n, k) k = (k or 0) + 1 if k <= n then return id(k, "v" .. k) end end
"""
def atom():
    return r.choice(["1", "2.5", '"s"', "nil", "true", "false", "a", "b", "u", '"k" .. a', "a + 1", "(...)", "obj.q", "#g", "a == b", "not a", "a < b", "(id(...))", "b and a", "nil or b", "g[1]", "-a", "obj + 1", "obj < obj", "ud.v", "ud.v"])
def many(d):
    return r.choice(["...", "...", "id(%s)" % items(d), "id(...)", "none()", "two(%s)" % atom(), "rec(%d, ...)" % r.randint(0, 5), "callable(%s)" % items(d), "obj:m(%s)" % items(d), "table.unpack(g)", "select(2, ...)", "select(%s, 7, 8, 9, 10)" % r.randint(1, 4),
        "pcall(id, %s)" % items(d), "pcall(error, %s)" % atom(), "table.unpack({%s}, 1, %d)" % (items(d), r.randint(0, 7)), '("abc"):byte(1, -1)', "string.find('xay', 'a')", "coroutine.wrap(function(...) return coroutine.yield(...) end)(%s)" % items(d), "g.f(%s)" % items(d)])
def value(d):
    if d <= 0 or r.random() < .55: return atom()
    return r.choice(["(%s)" % many(d - 1), many(d - 1), "#%s" % table(d - 1), "S(%s)" % table(d - 1), "select('#', %s)" % items(d - 1), "%s == %s" % (atom(), atom()), "tostring(%s) .. %s" % (atom(), '"q"'), "(function(...) return %s end)(%s)" % (items(d - 1), items(d - 1))])
def items(d):
    v = [value(d - 1) for _ in range(r.choice([0, 0, 1, 1, 2, 3]))]
    if d > 0 and r.random() < .7: v.append(many(d - 1))
    return ", ".join(v) or "nil"
def table(d):
    v = []
    for _ in range(r.choice([0, 1, 2, 3, 5])):
        k = r.random()
        v.append("%s = %s" % (r.choice("xyz"), value(d - 1)) if k < .25 else "[%s] = %s" % (r.choice(["1", "2", "a", '"z"', "b", "#g + 1", "id(3)"]), value(d - 1)) if k < .5 else value(d - 1))
    if r.random() < .75: v.append(many(d - 1))
    return "{" + ", ".join(v) + r.choice(["", "", ","]) + "}"
def statement(d, loop=False):
    k = r.randint(0, 17)
    if k <= 4: return "do local t = %s P(S(t)) end" % table(3)
    if k == 5: return "P(%s)" % items(3)
    if k == 6: return "do local p, q, w = %s P(p, q, w) end" % items(3)
    if k == 7: return "g[%s], u, g.z = %s" % (r.choice(["1", "2", "a"]), items(2))
    if k == 8: return "do local t = {} t[%s] = %s P(S(t)) end" % (r.choice(["id(2, 3)", "(...) or 1", "two(4)"]), value(2))
    if k == 9 and d: return "for i = 1, %d do %s end" % (r.randint(1, 3), body(d - 1, True))
    if k == 10 and d: return "for p, q in %s do P(p, q) %s end" % (r.choice(["ipairs(%s)" % table(1), "iter, 3", "id(iter, 2)", "pairs({5, 6})"]), body(d - 1, True))
    if k == 11 and d: return "if %s then %s else %s end" % (value(1), body(d - 1, loop), body(d - 1, loop))
    if k == 12 and d: return "local function h%d(...) %s return %s end P(h%d(%s))" % (d, body(d - 1), items(2), d, items(2))
    if k == 13: return "do local ok = %s P(ok) end" % value(2)
    if k == 14: return "g.f = function(...) return %s end" % items(2).replace("g.f(", "id(") # not itself
    if k == 15: return "do local s = \"\" for i = 1, 3 do local c = i .. s s = c .. \"-\" end P(s) end"
    if k == 16 and lua55: return "do local c <close> = setmetatable({}, {__close = function() P(\"close\", %s) end}) P(%s) end" % (atom().replace("(...)", "1"), items(2).replace("...", "g[1]"))
    if k == 17: return "P(pcall(function(...) %s return %s end, %s))" % (body(0) if d else "", items(2), items(2))
    return "P(S(%s), %s)" % (table(2), value(2))
def body(d, loop=False):
    return " ".join(statement(d, loop) for _ in range(r.randint(1, 3)))
def close():
    return 'local c <close> = setmetatable({}, {__close = function(...) P("end", select("#", ...), rec(3, 1)) end}) ' if lua55 and r.random() < .3 else ""
for _ in range(count):
    print(PRELUDE + "local g, u = {3, 4, f = id}, 1\nlocal function main(a, b, ...) %s%s return %s end" % (close(), body(2), items(3)))
    for _ in range(2):
        print("P(pcall(main, %s))" % r.choice(['1, 2, "x", "y", "z"', "3, 3", "1, 2, nil, nil", "2, 1, table.unpack({1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13})"]))
    print("--@@@")
