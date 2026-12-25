#!/usr/bin/env python3
"""The generic code of an IL2CPP program: the ten largest generic classes and methods, and what each type costs.

  tools/size/il2cpp-generics.py UNITY_DATA_DIR OUT [PROGRAM]

OUT is the folder of src/DevTools/Research/UnityLocal/unity-il2cpp.sh after a build with ARCH; PROGRAM is
OUT/build/app when it is not given. il2cpp converts OUT/linked once more, with comments, because only those have
the whole names; no compiler runs. One minute. Needs nm of binutils or, for an ARM64 program, NM=llvm-nm.

il2cpp makes the code of a generic class again for each struct, with all methods that the class has. Classes, and enums over int,
share one. CI has no Unity: there src/TestRunners/Il2cppInstructions looks for collections of structs in the DLL.
"""
import collections
import os
import re
import subprocess
import sys
import tempfile
from pathlib import Path

if len(sys.argv) not in (3, 4):
    sys.exit(__doc__)
data, out = Path(sys.argv[1]), Path(sys.argv[2])
program = Path(sys.argv[3]) if len(sys.argv) == 4 else out / "build/app"

names = {}  # of a function in the program: "Result Class`1<Argument>::Method(...)"
with tempfile.TemporaryDirectory() as temp:
    subprocess.run([data / "il2cpp/build/deploy/il2cpp", "--convert-to-cpp", "--emit-comments", f"--directory={out}/linked",
        f"--generatedcppdir={temp}/cpp", f"--data-folder={temp}/data", "--dotnetprofile=unityaot-linux", "--platform=Linux",
        "--architecture=x64", "--emit-null-checks", "--enable-array-bounds-check"], check=True, stdout=subprocess.DEVNULL)
    function = re.compile(r"IL2CPP_EXTERN_C[^(]*?\b(\w+_m[0-9A-F]{40}\w*) \(")
    for file in Path(temp, "cpp").glob("*.cpp"):
        comment = ""
        for line in file.open(errors="replace"):
            if line.startswith("// "):
                comment = line[3:]
            elif comment and (match := function.match(line)):
                names.setdefault(match[1], comment)

families, arguments, both, total = collections.Counter(), collections.Counter(), collections.Counter(), 0
for line in subprocess.run([os.environ.get("NM", "nm"), "-S", "--defined-only", program], check=True, capture_output=True, text=True).stdout.splitlines():
    parts = line.split()
    if len(parts) != 4 or parts[2] not in "tTwW":
        continue
    size = int(parts[1], 16)
    total += size
    name = names.get(parts[3], "")
    match = re.search(r"([\w.+/`]+`\d+(?:/[\w`]+)?)<(.*)>::", name) or re.search(r"::(\w+)<(.*?)>\(", name)
    if match:
        family = match[1].split(".")[-1]
        argument = re.sub(r"(\w+\.)+", "", match[2])
        families[family] += size
        both[argument, family] += size
        arguments[argument, "MoonSharp" in match[2]] += size

if not families:
    sys.exit(f"no generic code in {program}: is it the program of {out}?")
kb = lambda size: f"{size / 1024:7.1f} KB"
print(f"{kb(total)}  all functions\n{kb(sum(families.values()))}  generic code")
print(f"{kb(sum(size for (_, ours), size in arguments.items() if ours))}  of it with a type of MoonSharp\n\nThe ten largest:")
for family, size in families.most_common(10):
    print(f"{kb(size)}  {family}")
for title, ours in ("Types of MoonSharp:", True), ("Other types:", False):
    print("\n" + title)
    for (argument, _), size in [x for x in arguments.most_common() if x[0][1] == ours][:20]:
        largest = [f"{family} {part / 1024:.1f}" for (a, family), part in both.most_common() if a == argument][:3]
        print(f"{kb(size)}  {argument[:70]:70}  {', '.join(largest)}")
