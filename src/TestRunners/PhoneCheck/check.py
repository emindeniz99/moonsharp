#!/usr/bin/env python3
"""The phone test (src/Unity/PhoneTest/PHONE.md) without a phone, Unity or a Mac.

    python3 src/TestRunners/PhoneCheck/check.py [--mono] [--unity-engine DIR]...

Runs the app on stubs of UnityEngine, on .NET and with --mono on Mono: every
check must pass, and after a run that ended inside a check the next start must
count it as failed and run the others. Then runs phone.py's own tests.
--unity-engine compiles the same files against the UnityEngine*.dll of a folder,
as an iOS and an Android player; give it once per Unity version. What this cannot
show: IL2CPP, stripping, the phone's own stacks.
"""
import argparse
from concurrent.futures import ThreadPoolExecutor
import os
from pathlib import Path
import subprocess
import sys
import unittest

HERE = Path(__file__).resolve().parent
PHONE = HERE.parents[1] / "Unity/PhoneTest"
sys.path.insert(0, str(PHONE))
import phone  # noqa: E402
import test_phone  # noqa: E402

p = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
p.add_argument("--mono", action="store_true", help="also run on Mono (the net48 build)")
p.add_argument("--unity-engine", type=Path, action="append", default=[], help="a folder with UnityEngine*.dll")
a = p.parse_args()

SWITCHES = "-p:PhoneSwitches=" + "+".join(phone.switches())


def ran(output):
    """What Python's unittest says of a group: "Ran 9 tests in 20.1s"."""
    return "".join(l + " of phone.py" for l in output.splitlines() if l.startswith("Ran "))


def run(cmd, start="", env=None):
    r = subprocess.run([str(c) for c in cmd], cwd=str(HERE), stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True, errors="replace",
                       timeout=900, env=dict(os.environ, **(env or {})))
    if r.returncode:
        sys.exit("%s\n%s failed" % (r.stdout[-6000:], " ".join(str(c) for c in cmd)))
    print("\n".join(l for l in r.stdout.splitlines() if start and l.startswith(start)) or "ok: " + (ran(r.stdout) or " ".join(str(c) for c in cmd[-3:])), flush=True)


for engine in a.unity_engine:
    if not list(engine.glob("UnityEngine*.dll")):
        sys.exit("no UnityEngine*.dll in %s" % engine)
    for player in ["UNITY_IOS", "UNITY_ANDROID"]:
        run(["dotnet", "build", "-c", "Release", "-nologo", "-p:UnityEngineDir=" + str(engine.resolve()), "-p:Player=" + player, SWITCHES])
hosts = [("net10.0", ["dotnet", "PhoneCheck.dll"])] + ([("net48", ["mono", "PhoneCheck.exe"])] if a.mono else [])
# Three groups beside each other: the test that stages the real Unity package takes as long as half of the others.
names = ["PhoneTests." + n for n in unittest.defaultTestLoader.getTestCaseNames(test_phone.PhoneTests)]
others = [n for n in names if n != "PhoneTests.test_prepare_makes_both_projects"]
groups = [[n for n in names if n not in others], others[::2], others[1::2]]
runs = [([sys.executable, PHONE / "test_phone.py", *tests],) for tests in groups if tests]
for framework, command in hosts:
    run(["dotnet", "build", "-c", "Release", "-nologo", "-f", framework, SWITCHES])
    out = HERE / "bin/Release" / framework
    phone.write_scripts(out / "Resources")
    (out / "Resources/phone-build.txt").write_text("PhoneCheck\nnone\noff\nthis commit\n")
    runs += [([command[0], out / command[1], start], ("MOONSHARP_PHONE_RESULT", "MOONSHARP_PHONE_CHECK", "WRONG")) for start in "123"]
with ThreadPoolExecutor() as pool:  # nobody reads the times
    for done in [pool.submit(run, *r) for r in runs]:
        done.result()
