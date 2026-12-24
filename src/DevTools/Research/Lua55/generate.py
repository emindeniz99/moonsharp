#!/usr/bin/env python3
"""generate.py <count> [seed]: small random Lua 5.5 programs, one chunk per line, for expected.lua (README.md).

Every program ends by itself (loops are counted), uses no global of another line and returns values whose text
does not depend on an address or on what the manual leaves open (the length of a table with holes). The same
count and seed give the same file.
"""
import random
import sys

INTS = ["0", "1", "-1", "2", "3", "7", "10", "-7", "63", "64", "255", "1000", "-1000",
        "math.maxinteger", "math.mininteger", "math.maxinteger - 1", "math.mininteger + 1",
        "9007199254740992", "9007199254740993", "-9007199254740993", "0x7fffffff", "0xffffffff", "1 << 62"]
FLOATS = ["0.0", "-0.0", "0.5", "1.0", "-1.5", "2.5", "3.0", "1e15", "1e16", "1e100", "-1e100", "1e308",
          "2^53", "2^63", "-2^63", "2^64", "0.1", "1/3", "math.pi", "math.huge", "-math.huge", "3.7", "-3.7",
          "1e-5", "123456.789"]
STRS = ['"10"', '"0x10"', '"3.0"', '" 7 "', '"1e2"', '"abc"', '""', '"-0"', '"9223372036854775808"', '"0x"',
        '"a b c"', '"hello world"', '"x1y22z333"', '"  pad  "', '"5."', '".5"']
OTHER = ["nil", "true", "false", "{}", "{1, 2, 3}"]
ARITH = ["+", "-", "*", "/", "//", "%", "^"]
BITS = ["&", "|", "~", "<<", ">>"]
CMP = ["==", "~=", "<", "<=", ">", ">="]


class Gen:
    def __init__(self, seed):
        self.r = random.Random(seed)

    def pick(self, items):
        return self.r.choice(items)

    def num(self):
        return self.pick(INTS) if self.r.random() < 0.55 else self.pick(FLOATS)

    def value(self):
        x = self.r.random()
        if x < 0.75:
            return self.num()
        if x < 0.93:
            return self.pick(STRS)
        return self.pick(OTHER)

    def expr(self, depth, names=()):
        x = self.r.random()
        if depth <= 0 or x < 0.25:
            if names and self.r.random() < 0.5:
                return self.pick(names)
            return self.value() if self.r.random() < 0.3 else self.num()
        if x < 0.55:
            return "(%s %s %s)" % (self.expr(depth - 1, names), self.pick(ARITH), self.expr(depth - 1, names))
        if x < 0.68:
            return "(%s %s %s)" % (self.expr(depth - 1, names), self.pick(BITS), self.expr(depth - 1, names))
        if x < 0.76:
            return "(%s %s %s)" % (self.expr(depth - 1, names), self.pick(CMP), self.expr(depth - 1, names))
        if x < 0.80:
            return "(%s .. %s)" % (self.expr(depth - 1, names), self.expr(depth - 1, names))
        if x < 0.85:
            return "(%s %s)" % (self.pick(["-", "~", "not "]), self.expr(depth - 1, names))
        if x < 0.89:
            return "(%s %s %s)" % (self.expr(depth - 1, names), self.pick(["and", "or"]), self.expr(depth - 1, names))
        one = self.pick(["math.type", "math.tointeger", "math.floor", "math.ceil", "math.abs", "tostring",
                         "tonumber", "math.sqrt", "type"])
        if self.r.random() < 0.75:
            return "%s(%s)" % (one, self.expr(depth - 1, names))
        two = self.pick(["math.fmod", "math.ult", "math.max", "math.min", "tonumber", "string.rep", "math.fmod"])
        if two == "string.rep":
            return "string.rep(%s, %d)" % (self.pick(STRS), self.r.randint(-1, 4))
        if two == "tonumber":
            return "tonumber(%s, %d)" % (self.pick(STRS + ['"zz"', '"777"', '"-ff"']), self.pick([2, 8, 10, 16, 36]))
        return "%s(%s, %s)" % (two, self.expr(depth - 1, names), self.expr(depth - 1, names))

    # One program of each shape.
    def p_expr(self):
        return "return " + ", ".join(self.expr(self.r.randint(1, 3)) for _ in range(self.r.randint(1, 3)))

    def p_locals(self):
        names = ["a", "b", "c"]
        decl = "local a, b, c = %s, %s, %s " % (self.num(), self.num(), self.value())
        body = " ".join("%s = %s" % (self.pick(names[:2]), self.expr(2, names)) for _ in range(self.r.randint(1, 3)))
        return decl + body + " return a, b, math.type(a), math.type(b)"

    def p_for(self):
        start, limit = self.pick(INTS + FLOATS + ["1", "1", "10"]), self.pick(INTS + FLOATS + ["5", "10", "0"])
        step = self.pick(["1", "-1", "2", "-3", "0.5", "-0.25", "1.0", "math.maxinteger", "math.mininteger",
                          "0", "0.0", "1e300", "7", "3"])
        return ("local n, s, last = 0, 0 for i = %s, %s, %s do n = n + 1 last = i if n <= 3 then s = s + i end "
                "if n >= 20 then break end end return n, s, last, math.type(last)") % (start, limit, step)

    def p_keys(self):
        keys = [self.pick(INTS[:12] + FLOATS[:8] + ["2^53", '"1"', "1.0", "2^31", "-0.0", "3", "3.0"])
                for _ in range(self.r.randint(2, 5))]
        sets = " ".join("t[%s] = %d" % (k, i + 1) for i, k in enumerate(keys))
        probe = self.pick(INTS[:12] + FLOATS[:8] + ["1", "1.0", "3", "3.0", "2^53"])
        return ("local t = {} %s local n, ints = 0, 0 for k in pairs(t) do n = n + 1 "
                "if math.type(k) == 'integer' then ints = ints + 1 end end "
                "return n, ints, t[%s], next(t) ~= nil") % (sets, probe)

    def p_table(self):
        items = ", ".join(self.pick(INTS[:12] + ["2.5", "3.0", "-1.5", "1e3"]) for _ in range(self.r.randint(0, 7)))
        op = self.pick([
            "table.sort(t)", "table.sort(t, function(x, y) return x > y end)", "table.insert(t, %s)" % self.num(),
            "table.insert(t, 1, %s)" % self.num(), "table.remove(t)", "table.remove(t, 1)",
            "table.move(t, 1, #t, 2)", "table.move(t, 2, #t, 1)", "t[#t + 1] = %s" % self.num(),
            "t = table.pack(table.unpack(t, %d))" % self.r.randint(1, 3),
            "t = {select(%d, table.unpack(t))}" % self.r.randint(-2, 4)])
        return "local t = {%s} %s return #t, table.concat(t, ' ')" % (items, op)

    def p_string(self):
        s = self.pick(STRS)
        i, j = self.r.randint(-8, 8), self.r.randint(-8, 8)
        return self.pick([
            "return (%s):sub(%d, %d), (%s):byte(%d, %d)" % (s, i, j, s, i, j),
            "return (%s):find(%s, %d, true)" % (s, self.pick(['"1"', '" "', '"l"', '""', '"z"']), i),
            "return (%s):find(%s, %d)" % (s, self.pick(['"%d+"', '"%s*"', '"(%a)(%d)"', '"^%s*"', '"[a-c]+"', '"()"', '"."']), i),
            "return (%s):gsub(%s, %s)" % (s, self.pick(['"%d"', '"%s*"', '"l+"', '""', '"(%a)"', '"%w+"', '"x*"']),
                                          self.pick(['"-"', '"%0%0"', '"<%1>"', '""', "string.upper", '{a = 1, x = "X"}'])),
            "local n, o = 0, {} for a in (%s):gmatch(%s) do n = n + 1 o[#o + 1] = tostring(a) end return n, table.concat(o, '|')"
            % (s, self.pick(['"%d+"', '"%a*"', '"()"', '"%s*"', '"."', '"%w+"'])),
            "return (%s):rep(%d, %s), (%s):reverse(), (%s):upper(), #(%s)" % (s, self.r.randint(-1, 3), self.pick(['","', '""']), s, s, s),
            "return string.format(%s, %s)" % (self.pick(['"%d"', '"%5d|"', '"%x"', '"%X"', '"%g"', '"%.3f"', '"%10.2f|"', '"%e"',
                                                       '"%s"', '"%q"', '"%5s|"', '"%-5s|"', '"%i"', '"%o"', '"%a"',
                                                       '"%.14g"', '"%u"', '"%+d"', '"%05d"', '"%.0f"', '"%#x"']),
                                              self.expr(1)),
            "return string.format('%%c', %s):byte(1, -1)" % self.expr(1),
            "return tostring(%s), tostring(%s)" % (self.expr(2), self.num()),
            "return #(%s .. %s), %s .. %s" % (self.num(), self.num(), self.num(), s),
            "return utf8.len(%s), utf8.codepoint(%s, 1), utf8.char(%s):byte(1, -1)" % (s, '"x"', self.pick(["65", "228", "8364", "0x10FFFF", "0"])),
            "return string.pack('<%s', %s):byte(1, -1)" % (self.pick(["i1", "i2", "i4", "i8", "I2", "I4", "d", "f", "j", "n", "B", "h"]), self.num()),
            "return math.tointeger(%s), math.floor(%s), math.ceil(%s), %s // 1, %s %% 1" % ((self.value(),) + (self.num(),) * 4),
        ])

    def p_func(self):
        e = self.expr(2, ("x", "y"))
        return self.pick([
            "local function f(x, y) return %s end return f(%s, %s), f(%s, %s)" % (e, self.num(), self.num(), self.num(), self.num()),
            "local function f(...) local x, y = ... return select('#', ...), %s end return f(%s), f(%s, %s)" % (e, self.num(), self.num(), self.num()),
            "local function f(...t) local x, y = t[1], t[2] return t.n, %s end return f(%s, %s, nil)" % (e, self.num(), self.num()),
            "local x, y = %s, %s local function f() x = %s return x end local r = f() return r, x, math.type(x)" % (self.num(), self.num(), e),
            "local x <const>, y <const> = %s, %s return %s" % (self.num(), self.num(), e),
            "local o = {} do local x <close> = setmetatable({}, {__close = function() o[#o + 1] = 'c' end}) local y = %s o[#o + 1] = math.type(%s) end return table.concat(o, ' ')" % (self.num(), self.expr(2, ("y",))),
            "local mt = {__index = function(t, k) return math.type(k) end, __idiv = function() return 'idiv' end, __band = function() return 'band' end, __shl = function() return 'shl' end} local t = setmetatable({}, mt) return t[%s], t // 1, 1 & t, t << %s" % (self.num(), self.num()),
            "local s, x, y = 0, %s, %s local i = 0 while i < 5 do i = i + 1 if i == 3 then goto continue end s = s + (%s) ::continue:: end return s" % (self.pick(INTS[:12]), self.pick(INTS[:12] + FLOATS[:8]), self.expr(1, ("x", "y", "i"))),
            "local co = coroutine.wrap(function(x, y) local z = coroutine.yield(%s) return z, math.type(z) end) local a = co(%s, %s) return a, co(a)" % (e, self.num(), self.num()),
            "global x, y x, y = %s, %s local r = %s x, y = nil, nil return r" % (self.num(), self.num(), e),
        ])

    def program(self):
        shapes = [(self.p_expr, 30), (self.p_locals, 12), (self.p_for, 12), (self.p_keys, 8), (self.p_table, 8),
                  (self.p_string, 18), (self.p_func, 12)]
        return self.r.choices([s for s, _ in shapes], [w for _, w in shapes])[0]()


def main():
    count = int(sys.argv[1])
    seed = int(sys.argv[2]) if len(sys.argv) > 2 else 1
    g = Gen(seed)
    print("# generated programs %d seed %d" % (count, seed))
    for _ in range(count):
        print(g.program())


main()
