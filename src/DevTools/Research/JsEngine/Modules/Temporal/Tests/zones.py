# zones.py names FOLDER: the names of the zones in FOLDER as NAMES of zones.js. zones.py offsets FOLDER COUNT: what zones.js prints with COUNT, by the reader of Python (3.9 or newer).
import datetime, json, os, sys, zoneinfo

def names(folder):
    for path, folders, files in os.walk(folder):
        folders[:] = [f for f in folders if f not in ("right", "posix")]
        for f in files:
            with open(os.path.join(path, f), "rb") as file:
                if file.read(4) == b"TZif" and f not in ("localtime", "posixrules"):
                    yield os.path.relpath(os.path.join(path, f), folder)

folder = sys.argv[2]
zones = [[n, k * 7919 + 1] for k, n in enumerate(sorted(names(folder)))]
if sys.argv[1] == "names":
    print("const NAMES = " + json.dumps(zones) + ";")
else:
    zoneinfo.reset_tzpath([os.path.abspath(folder)])
    start = datetime.datetime(1970, 1, 1, tzinfo=datetime.timezone.utc)
    for name, seed in zones:
        zone = zoneinfo.ZoneInfo(name)
        for k in range(int(sys.argv[3])):
            seed = seed * 48271 % 2147483647
            time = -4102444800 + seed * 6
            print(name, time, int((start + datetime.timedelta(seconds=time)).astimezone(zone).utcoffset().total_seconds()))
