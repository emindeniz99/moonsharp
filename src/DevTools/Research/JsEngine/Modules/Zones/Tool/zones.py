"""zones.py SOURCES COMPILED VERSION FROM: zones.txt on stdout. zones.sh runs it. SOURCES: the unpacked tzdata, COMPILED: what `zic -b fat` made of it, FROM: the first year whose changes count, or 0.

One line for each name, in the order of the names in capitals:
    Europe/Paris=OFFSETS RULE CHANGES   a zone
    Europe/Oslo=@Europe/Berlin          a zone of its own with the same times
    Asia/Calcutta>Asia/Kolkata          an old name
OFFSETS: seconds east of Greenwich, with commas; the first one is that before all changes. RULE: that of the years after the changes, as POSIX has it. CHANGES: for each a digit for the offset
from then on, and the time since the one before (the first since -2 ** 31): three digits, quarters of an hour, or !SECONDS!. The digits are those of DIGITS, base 64.
The first line has a sum over the others, so that a damaged file is found.
"""
import calendar, datetime, os, re, struct, sys

DIGITS = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz-_"
UTC = {"UTC", "GMT", "UCT", "Universal", "Zulu", "Greenwich", "GMT0", "GMT+0", "GMT-0"}
sources, compiled, version, since = sys.argv[1], sys.argv[2], sys.argv[3], int(sys.argv[4])
year = lambda y: ((y - 1970) * 1461 + 1) // 4 * 86400 if y < 2100 else sys.exit("too late")
start = year(since) if since else None


def read(name):
    """(times, offsets from then on, the offset before, the rule)"""
    data = open(os.path.join(compiled, name), "rb").read()
    size = lambda at, t: (lambda u, s, l, n, y, c: (n, y, n * (t + 1) + y * 6 + c + l * (t + 4) + s + u))(*struct.unpack(">6I", data[at + 20:at + 44]))
    second = 44 + size(0, 4)[2]
    count, types, length = size(second, 8)
    at = second + 44
    times, which = struct.unpack(f">{count}q", data[at:at + 8 * count]), data[at + 8 * count:at + 9 * count]
    offsets = [struct.unpack(">i", data[at + 9 * count + 6 * k:at + 9 * count + 6 * k + 4])[0] for k in range(types)]
    return times, [offsets[w] for w in which], offsets[0], data[at + length + 1:-1].decode()


def rule_changes(rule, first, last):
    """What the rule changes in these years: (time, offset), and the offset in winter."""
    clock = r"([+-]?\d+(?::\d+){0,2})"
    seconds = lambda c: (-1 if c[0] == "-" else 1) * sum(int(n) * 60 ** (2 - k) for k, n in enumerate(c.lstrip("+-").split(":")))
    usual, summer, days = re.fullmatch(rf"(?:<[^>]+>|[A-Za-z]+){clock}(?:(?:<[^>]+>|[A-Za-z]+){clock}?,(.+))?", rule).groups()
    usual = -seconds(usual)
    if not days:
        return [], usual
    summer = -seconds(summer) if summer else usual + 3600
    changes = []
    for y in range(first, last + 1):
        for day, before, after in zip(days.split(","), (usual, summer), (summer, usual)):
            day, _, time = day.partition("/")
            if day[0] != "M":
                sys.exit("a rule with days of the year: " + rule)
            month, week, weekday = map(int, day[1:].split("."))
            of_month = calendar.monthcalendar(y, month)  # weeks that begin on Monday
            of_weekday = [w[(weekday - 1) % 7] for w in of_month if w[(weekday - 1) % 7]]
            at = datetime.date(y, month, of_weekday[min(week, len(of_weekday)) - 1]).toordinal() - 719163
            changes.append((at * 86400 + (seconds(time) if time else 7200) - before, after))
    return sorted(changes), usual


def line(name):
    times, after, before, rule = read(name)
    changes, now = [], before
    for t, o in zip(times, after):
        if start is not None and t < start:
            before = o
        elif o != now:
            changes.append((t, o))
        now = o
    # The files go on to 2037. As few changes as possible, so that the rule says all that come after the last of them.
    by_rule, winter = rule_changes(rule, 1840, 2037)
    for keep in range(len(changes) + 1):
        t, o = changes[keep - 1] if keep else (-2 ** 40, before)
        if o == ([winter] + [c[1] for c in by_rule if c[0] <= t])[-1] and changes[keep:] == [c for c in by_rule if c[0] > t]:
            break
    else:
        sys.exit(name + ": the rule is not what the file has in the end")
    changes = changes[:keep]
    offsets, text, last = [before], "", -2 ** 31
    for t, o in changes:
        if o not in offsets:
            offsets.append(o)
        n, rest = divmod(t - last, 900)
        text += DIGITS[offsets.index(o)] + (DIGITS[n >> 12] + DIGITS[n >> 6 & 63] + DIGITS[n & 63] if rest == 0 and 0 <= n < 1 << 18 else f"!{t - last}!")
        last = t
    return ",".join(map(str, offsets)) + " " + rule + " " + text


links = {}
for f in ("africa", "antarctica", "asia", "australasia", "europe", "northamerica", "southamerica", "etcetera", "backward", "backzone"):
    for row in open(os.path.join(sources, f), encoding="utf-8"):
        # "Link Australia/Sydney Australia/ACT #= Australia/Canberra": an old name of the last one, which has the times of the first. backzone names the zone of the same country where backward has
        # one with the same times: Timbuktu is Bamako there and Abidjan here.
        found = re.match(r"(?:#PACKRATLIST zone\.tab )?Link\s+(\S+)\s+(\S+)(?:\s+#=\s*(\S+))?", row)
        if found:
            links[found[2]] = found[3] or found[1]
links["Atlantic/Jan_Mayen"] = "Arctic/Longyearbyen"  # ECMA-402: the zone of its country, SJ, and not of Norway
of_countries = {row.split("\t")[2].strip() for row in open(os.path.join(sources, "zone.tab"), encoding="utf-8") if not row.startswith("#")}
names = [os.path.relpath(os.path.join(p, f), compiled) for p, _, files in os.walk(compiled) for f in files]
lines, known = [], {}
for name in sorted(names, key=str.upper):
    if name.removeprefix("Etc/") in UTC:
        continue  # the code has them
    target = name
    while target in links and target not in of_countries:
        target = links[target]
    if target != name:
        lines.append(f"{name}>{target}")
        continue
    data = line(name)
    lines.append(f"{name}=" + (f"@{known[data]}" if data in known else data))
    known.setdefault(data, name)
body = "".join(l + "\n" for l in lines)
total = 2166136261
for c in body.encode("ascii"):
    total = (total ^ c) * 16777619 & 0xFFFFFFFF
sys.stdout.write(f"JsEngine zones 1 {total:08x}, tzdata {version}{', changes from ' + str(since) if since else ''}, public domain\n" + body)
