#!/usr/bin/env python3
"""Tests of phone.py on any machine: its commands against stand-ins for Unity,
Xcode, devicectl and adb (class Fakes), which behave as these programs do in the
cases below. The real programs' texts and options are not tested here.

    python3 src/Unity/PhoneTest/test_phone.py
"""
import json
import os
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile
import unittest

HERE = Path(__file__).resolve().parent

# One program under many names. FAKE is a folder with set.json (what is wrong) and the "phone".
FAKE = r'''#!%s -I
import json, os, sys, time
from pathlib import Path
name, args, fake = Path(sys.argv[0]).name, sys.argv[1:], Path(os.environ["FAKE"])
bad = json.loads((fake / "set.json").read_text())
with open(fake / "calls.txt", "a") as f:
    f.write(json.dumps([name] + args) + "\n")
def end(text="", code=0):
    print(text)
    sys.exit(code)
def value(option):
    return args[args.index(option) + 1]
def start():
    # The app: a build's first start ends in bad["crash"], when set, as PhoneTest.cs leaves the file.
    build = (fake / "installed").read_text()
    n = int((fake / "starts").read_text()) + 1 if (fake / "starts").exists() else 1
    (fake / "starts").write_text(str(n))
    lines = ["MOONSHARP_PHONE_BUILD " + build, "MOONSHARP_PHONE_DEVICE Fake1,1 | OS 1 | stripping High | incremental GC on | 6 cores", "RUNNING Scripts run", "PASS Scripts run", "RUNNING Structs"]
    crashed = bad.get("crash") and n == 1 or bad.get("never", "-") + "-" in build
    if not crashed:
        failed = 1 if bad.get("crash") or bad.get("fail") else 0
        slow = 1.5 if "-gcon-" in build else 1
        for engine, by in [("Lua 5.5", 1), ("Lua 5.2", 2)]:
            lines += ["BENCH %%s: %%s %%.1f ns (1.0 to 2.0)" %% (engine, name, n * slow * by) for name, n in [("static", 100), ("game_path", 1000), ("game_parse", 10)]]
            lines += ["FRAMES %%s, as usual: garbage 31.5 KB in a frame; Lua step median 0.50 ms, longest %%.2f ms; frame median 16.67 ms, longest 17.20 ms; 3 collections in 600 frames" %% (engine, slow)]
        lines += ["The app took 50 seconds"]
        lines += ["FAIL Structs: x" if failed else "PASS Structs", "MOONSHARP_PHONE_RESULT %%s 1 passed, %%d failed" %% ("FAIL" if failed else "PASS", failed)]
    (fake / "alive").write_text("" if crashed else "1")
    (fake / "result.txt").write_text("\n".join(lines) + "\n")
if name == "Unity":
    if "unity" in bad:
        end(bad["unity"], 1)
    out, project = Path(os.environ["MOONSHARP_PHONE_OUTPUT"]), Path(value("-projectPath"))
    build = (project / "Assets/Resources/phone-build.txt").read_text().split("\n")
    assert build[1:3] == [os.environ["MOONSHARP_PHONE_STRIPPING"], os.environ["MOONSHARP_PHONE_INCREMENTAL"]], build
    assert build[4] == "bytecode", build
    if value("-buildTarget") == "iOS":
        out.mkdir()
        (out / "build").write_text(build[0])
    else:
        import zipfile
        with zipfile.ZipFile(out, "w") as z:
            z.writestr("assets/build", build[0])
    end("MOONSHARP_PHONE_BUILD_PASS: " + value("-buildTarget"))
if name == "git":
    end("0123456789" if args[0] == "rev-parse" else bad.get("git", ""))
if name == "clang":
    end("Bad CPU type in executable" if "clang" in bad else "clang 14")
if name in ("cmake", "dotnet"):
    end(bad.get(name, name + " version 10.0.401"), 1 if name in bad else 0)
if name == "xcodebuild":
    if args == ["-checkFirstLaunchStatus"]:
        end("", 69 if "first" in bad else 0)
    if args == ["-showsdks"]:
        end(bad.get("sdks", "iOS SDKs:\n\tiOS 27.1                      \t-sdk iphoneos27.1"))
    if args == ["-version"]:
        end(bad.get("xcode", "Xcode 27.1\nBuild version 27B1"), 1 if "xcode_code" in bad else 0)
    if "xcodebuild" in bad:
        end(bad["xcodebuild"], 65)
    app = Path(value("-derivedDataPath")) / "Build/Products/Release-iphoneos/MoonSharp High.app"
    app.mkdir(parents=True)
    (app / "build").write_text((Path(value("-project")).parent / "build").read_text())
    end("** BUILD SUCCEEDED **")
if name == "security" and args == ["show-keychain-info"]:
    end("", 36 if "keychain" in bad else 0)
if name == "security":
    end((fake / "certificates.pem").read_text())
if name == "xcrun":
    assert args[0] == "devicectl", args
    if args[1:3] == ["list", "devices"]:
        Path(value("--json-output")).write_text(json.dumps({"result": {"devices": bad.get("devices", [json.loads((fake / "iphone.json").read_text())])}}))
    elif args[1:4] == ["device", "install", "app"]:
        if "install" in bad:
            end(bad["install"], 1)
        (fake / "installed").write_text((Path(args[-1]) / "build").read_text())
        (fake / "starts").unlink(missing_ok=True)
    elif args[1:4] == ["device", "process", "launch"]:
        tries = fake / "launches"
        n = len(tries.read_text()) if tries.exists() else 0
        tries.write_text("x" * (n + 1))
        if n < bad.get("untrusted", 0):
            end("invalid code signature, inadequate entitlements or its profile has not been explicitly trusted by the user", 1)
        start()
    elif args[1:4] == ["device", "info", "processes"]:
        running = [{"executable": "file:///private/var/containers/Bundle/Application/A/MoonSharp%%20High.app/MoonSharp%%20High"}] if (fake / "alive").read_text() else []
        Path(value("--json-output")).write_text(json.dumps({"result": {"runningProcesses": running}}))
    elif args[1:4] == ["device", "copy", "from"]:
        if not (fake / "result.txt").exists():
            end("no such file", 1)
        Path(value("--destination")).write_text((fake / "result.txt").read_text())
    else:
        end("unknown: " + " ".join(args), 64)
    end()
if name == "adb":
    if args[0] == "devices":
        end("List of devices attached\n" + bad.get("adb", "SERIAL1  device usb:1-1 product:x model:Pixel_9 device:x"))
    assert args[:2] == ["-s", "SERIAL1"], args
    args = args[2:]
    if args[0] == "install":
        if "install" in bad:
            end(bad["install"], 1)
        import zipfile
        (fake / "installed").write_text(zipfile.ZipFile(args[-1]).read("assets/build").decode())
        (fake / "starts").unlink(missing_ok=True)
        end("Success")
    if args[0] == "shell":
        if args[1] == "getprop":
            end({"ro.product.cpu.abilist": bad.get("abi", "arm64-v8a,armeabi-v7a"), "ro.build.version.sdk": bad.get("sdk", "36")}[args[2]])
        if args[1] == "monkey":
            start()
            end("Events injected: 1")
        if args[1] == "pidof":
            end((fake / "alive").read_text())
        if args[1] == "cat":
            end((fake / "result.txt").read_text() if (fake / "result.txt").exists() else "No such file", 0 if (fake / "result.txt").exists() else 1)
        if args[1] == "dumpsys":
            end("  AC powered: false\n  level: %%d\n" %% bad.get("battery", 80))
        if args[1] == "settings":
            end(str(bad.get("low_power", 0)))
        if args[1] in ("input", "am"):
            end()
    end("unknown: " + " ".join(args), 64)
end("unknown program " + name, 64)
'''

IPHONE = {"identifier": "ID-1", "hardwareProperties": {"platform": "iOS", "reality": "physical", "udid": "UDID-1", "marketingName": "iPhone 17"},
          "connectionProperties": {"pairingState": "paired", "tunnelState": "connected"},
          "deviceProperties": {"name": "Test phone", "developerModeStatus": "enabled", "ddiServicesAvailable": True, "osVersionNumber": "26.1"}}


def iphone(**changes):
    d = json.loads(json.dumps(IPHONE))
    for group in d.values():
        if isinstance(group, dict):
            group.update({k: v for k, v in changes.items() if k in group})
    return d


class PhoneTests(unittest.TestCase):
    def setUp(self):
        folder = tempfile.TemporaryDirectory()
        self.addCleanup(folder.cleanup)
        self.root = Path(folder.name).resolve()
        self.fake, self.bin, self.work = self.root / "fake", self.root / "bin", self.root / "work"
        self.editor = self.root / "Hub/6000.3.27f2"
        for d in [self.fake, self.bin, self.editor / "Unity.app/Contents/MacOS", self.editor / "PlaybackEngines/iOSSupport",
                  self.editor / "PlaybackEngines/AndroidPlayer/SDK/platform-tools"]:
            d.mkdir(parents=True)
        program = self.root / "program"
        program.write_text(FAKE % sys.executable)
        program.chmod(0o755)
        for name in ["xcrun", "xcodebuild", "security", "git"]:
            shutil.copy2(program, self.bin / name)
        shutil.copy2(program, self.editor / "Unity.app/Contents/MacOS/Unity")
        shutil.copy2(program, self.editor / "PlaybackEngines/AndroidPlayer/SDK/platform-tools/adb")
        (self.fake / "iphone.json").write_text(json.dumps(IPHONE))
        self.certificates([("Me", "ABCDE12345")])
        for p in ["ios", "android"]:
            (self.work / p / "Assets/Resources").mkdir(parents=True)
            (self.work / p / "phone.json").write_text(json.dumps({"unity": "6000.3.27f2", "editor": str(self.editor / "PlaybackEngines"), "commit": "0123456789"}))

    def certificates(self, owners):
        text = ""
        for name, unit in owners:
            subprocess.run(["openssl", "req", "-x509", "-newkey", "rsa:2048", "-nodes", "-days", "2", "-keyout", str(self.root / "key"), "-out",
                            str(self.root / "pem"), "-subj", "/CN=Apple Development: x (ZZZZZZZZZZ)/OU=%s/O=%s" % (unit, name)],
                           check=True, stderr=subprocess.DEVNULL)
            text += (self.root / "pem").read_text()
        (self.fake / "certificates.pem").write_text(text)

    def phone(self, *args, code=0, path=None, **bad):
        (self.fake / "set.json").write_text(json.dumps(bad))
        env = dict(os.environ, FAKE=str(self.fake), HOME=str(self.root), PATH=path or "%s:%s" % (self.bin, os.environ["PATH"]))
        for key in ["ANDROID_HOME", "ANDROID_SDK_ROOT", "ANDROID_NDK", "ANDROID_NDK_HOME", "ANDROID_NDK_ROOT"]:
            env.pop(key, None)
        r = subprocess.run([sys.executable, str(HERE / "phone.py"), "--work", str(self.work), *args, "--poll", "0.05", "--stall", "0.5",
                            "--wait", "0.3", "--applications", str(self.root / "Applications")], stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True, env=env, timeout=600)
        self.assertEqual(code, r.returncode, r.stdout)
        self.assertNotIn("Traceback", r.stdout)
        return r.stdout

    def problem(self, expected, *args, **bad):
        text = self.phone(*args, code=2, **bad)
        self.assertIn(expected, text)
        self.assertEqual(1, text.count("PROBLEM: "), text)

    def report(self, text):
        """The one file that the command names."""
        files = list((self.work / "results").glob("*"))
        self.assertEqual(1, len(files))
        self.assertIn("SEND THIS FILE: %s" % files[0], text)
        return files[0].read_text()

    def test_ios_builds_installs_and_writes_one_file(self):
        text = self.phone("ios")
        self.assertEqual(2, text.count("MOONSHARP_PHONE_RESULT PASS 1 passed, 0 failed"), text)
        report = self.report(text)
        for line in ["Commit 0123456789, Unity 6000.3.27f2, Xcode 27.1, on ", "Phone: Fake1,1 | OS 1 | 6 cores\n", "Time on the phone: 100 seconds"]:
            self.assertIn("\n" + line, report)
        rows = [" ".join(l.split()) for l in report.splitlines()]
        for row in ["Lua 5.5 GC on GC off GC on/GC off", "static, ns 150.00 100.00 1.50", "game_path, ns 1500.00 1000.00 1.50", "2 game programs together 1.50",
                    "game as usual: Lua step, longest, ms 1.50 1.00 1.50", "game as usual: frame, longest, ms 17.20 17.20 1.00", "Lua 5.2 GC on GC off GC on/GC off",
                    "GC off: Lua 5.2 needs 2.00 times as long as Lua 5.5 for the game programs"]:
            self.assertIn(row, rows)
        self.assertEqual(2, report.count("PASS Scripts run"))
        calls = [json.loads(l) for l in (self.fake / "calls.txt").read_text().splitlines()]
        self.assertIn("DEVELOPMENT_TEAM=ABCDE12345", str(calls))
        for gc in ["on", "off"]:
            self.assertIn("org.moonsharp.phone.abcde12345.gc" + gc, str(calls))
        # The person is needed only after both builds.
        order = ["build" if c[0] == "Unity" or c[-1] == "build" else "install" for c in calls if c[0] == "Unity" or c[-1] == "build" or "install" in c]
        self.assertEqual(["build"] * 4 + ["install"] * 2, order)

    def test_android_builds_installs_and_writes_one_file(self):
        text = self.phone("android")
        self.assertEqual(2, text.count("MOONSHARP_PHONE_RESULT PASS 1 passed, 0 failed"), text)
        self.assertIn("Android phone: Pixel_9, API 36", text)
        self.assertIn("static, ns", self.report(text))

    def test_which_builds(self):
        def names(*args):
            text = self.phone("android", "--dry-run", *args)
            return [(l.split("=")[1]) for l in text.splitlines() if "_STRIPPING=" in l or "_INCREMENTAL=" in l]
        self.assertEqual(["on", "High", "off", "Medium"], names())
        self.assertEqual(["off", "Medium"], names("--gc", "off"))
        self.assertEqual(["on", "High", "off", "High"], names("--stripping", "High"))
        self.assertEqual(["off", "High"], names("--stripping", "High", "--gc", "off"))

    def test_the_file_tells_what_went_wrong(self):
        private = "%s/x error: identity \"Apple Development: Some One (ZZZZZZZZZZ)\" some@one.org UDID-1 ABCDE12345" % self.root
        text = self.phone("ios", code=2, xcodebuild=private)
        report = self.report(text)
        self.assertIn("PROBLEM: xcodebuild failed", report)
        self.assertIn('~/x error: identity "Apple Development: ... (ZZZZZZZZZZ)" (address) (phone) (team)', report)
        for secret in ["Some One", "some@one.org", "UDID-1", "ABCDE12345", str(self.root)]:
            self.assertNotIn(secret, report)

    def test_an_app_without_a_result_does_not_hide_the_other(self):
        text = self.phone("android", code=2, never="gcon")
        report = self.report(text)
        self.assertIn("PROBLEM: the app with GC on: No finished result", report)
        self.assertIn("the app with GC off\nMOONSHARP_PHONE_BUILD android-medium-gcoff", report)
        self.assertEqual(2, report.count("MOONSHARP_PHONE_RESULT PASS"))  # the head and the app

    def test_a_failed_check_ends_with_1(self):
        self.assertIn("FAIL Structs", self.phone("android", code=1, fail=True))

    def test_a_crash_starts_the_app_again(self):
        for platform in ["ios", "android"]:
            (self.fake / "starts").unlink(missing_ok=True)
            text = self.phone(platform, "--gc", "on", code=1, crash=True)
            self.assertIn("The app ended during: Structs. Starting it again", text)
            self.assertIn("MOONSHARP_PHONE_RESULT FAIL", text)

    def test_untrusted_developer_is_told_once_and_waits(self):
        text = self.phone("ios", "--gc", "on", untrusted=4)
        self.assertEqual(1, text.count("VPN & Device Management"), text)
        self.assertIn("MOONSHARP_PHONE_RESULT PASS", text)

    def test_iphone_problems(self):
        self.problem("No iPhone found", "ios", devices=[])
        self.problem("tap Trust", "ios", devices=[iphone(pairingState="unpaired")])
        self.problem("not connected", "ios", devices=[iphone(tunnelState="unavailable")])
        self.problem("Developer Mode off", "ios", devices=[iphone(developerModeStatus="disabled")])
        self.problem("has iOS 16.7.10", "ios", devices=[iphone(osVersionNumber="16.7.10", tunnelState="unavailable")])
        self.problem("More than one iPhone", "ios", devices=[IPHONE, iphone(udid="UDID-2")])
        self.problem("3 of its apps", "ios", install="error: 0xe8008021 The maximum number of installed apps using a free developer profile has been reached")

    def test_signing_problems(self):
        self.problem("not signed in for team ABCDE12345", "ios", xcodebuild="error: No Account for Team \"ABCDE12345\".")
        self.problem("belongs to another team", "ios", xcodebuild="error: The app identifier \"x\" cannot be registered to your development team")
        self.problem("--work ~/moonsharp-phone", "ios", xcodebuild="MoonSharp.app: resource fork, Finder information, or similar detritus not allowed")
        self.problem("downloadPlatform", "ios", xcodebuild="iOS 27.1 is not installed. Please download and install the platform")
        self.problem("error: something new", "ios", xcodebuild="note\nerror: something new\n")
        self.certificates([("Me", "ABCDE12345"), ("Firm", "FGHIJ67890")])
        self.problem("--team FGHIJ67890   Firm", "ios")
        self.phone("ios", "--team", "FGHIJ67890", "--gc", "on")
        (self.fake / "certificates.pem").write_text("")
        self.problem("No signing team found", "ios")

    def test_xcode_problems(self):
        self.problem("too old", "ios", xcode="Xcode 14.3")
        self.problem("licence is not accepted", "ios", xcode="You have not agreed to the Xcode license agreements", xcode_code=1)
        # The command line tools alone have an xcodebuild too, which cannot be selected away.
        tools = "xcode-select: error: tool 'xcodebuild' requires Xcode, but active developer directory is a command line tools instance"
        self.problem("Xcode is missing", "ios", xcode=tools, xcode_code=1)
        (self.root / "Applications/Xcode-27.app").mkdir(parents=True)
        self.problem("sudo xcode-select -s %s/Applications/Xcode-27.app" % self.root, "ios", xcode=tools, xcode_code=1)
        empty = self.root / "empty"
        empty.mkdir()
        self.problem("Xcode is missing", "ios", path=str(empty))

    def test_android_problems(self):
        self.problem("USB debugging, on", "android", adb="")
        self.problem("tap Allow", "android", adb="SERIAL1 unauthorized usb:1")
        self.problem("offline", "android", adb="SERIAL1 offline usb:1")
        self.problem("More than one Android phone", "android", adb="SERIAL1 device model:A\nSERIAL2 device model:B")
        self.problem("no arm64-v8a", "android", abi="armeabi-v7a")
        self.problem("needs 26", "android", sdk="24")
        self.problem("verifier_verify_adb_installs 0", "android", install="Failure [INSTALL_FAILED_VERIFICATION_FAILURE]")
        self.problem("Install via USB", "android", install="Failure [INSTALL_FAILED_USER_RESTRICTED: Install canceled by user]")
        (self.editor / "PlaybackEngines/AndroidPlayer/SDK/platform-tools/adb").unlink()
        if not shutil.which("adb"):
            self.problem("No adb", "android")

    def test_unity_problems(self):
        self.problem("no active licence", "android", unity="No valid Unity Editor license found. Please activate your license.")
        self.problem("error CS0103", "android", unity="Assets/X.cs(1,1): error CS0103: The name 'x' does not exist")
        self.problem("--install-rosetta", "android", unity="clang: Bad CPU type in executable")
        self.problem("open in another Unity", "android", unity="It looks like another Unity instance is running with this project open.")
        shutil.rmtree(self.editor / "PlaybackEngines/AndroidPlayer")
        self.problem("no Android Build Support", "android")
        (self.work / "blocked").write_text("")
        self.problem("Not a directory", "prepare", "--unity", str(self.editor), "--work", str(self.work / "blocked/x"), "--only", "ios")
        shutil.rmtree(self.editor / "Unity.app")
        self.problem("No Unity editor in", "ios")

    def test_prepare_problems(self):
        self.problem("No Unity editor found", "prepare")
        hub = ["--unity", str(self.editor)]
        self.problem(".NET SDK is missing", "prepare", *hub, path=str(self.bin))
        shutil.rmtree(self.editor / "PlaybackEngines/iOSSupport")
        self.problem("no iOS Build Support", "prepare", *hub)
        self.problem("--only ios (or android)", "prepare", *hub)
        old = self.root / "2020.3.1f1"
        (old / "Unity.app").mkdir(parents=True)
        self.problem("2021.3 or newer", "prepare", "--unity", str(old))

    @unittest.skipUnless(shutil.which("dotnet") and shutil.which("rsync"), "needs dotnet and rsync")
    def test_prepare_makes_both_projects(self):
        """With the real stage-local-package.sh."""
        text = self.phone("prepare", "--unity", str(self.editor), "--only", "ios")
        self.assertIn("PREPARED", text)
        # The other command does it by itself, because the project is of another commit; and not a second time.
        (self.work / "android/phone.json").write_text('{"unity": "6000.3.27f2", "commit": "other"}')
        text = self.phone("android", "--unity", str(self.editor))
        self.assertIn("PREPARED", text)
        self.assertNotIn("PREPARED", self.phone("android", "--unity", str(self.editor)))
        for p in ["ios", "android"]:
            for name in ["Assets/Phone/PhoneTest.cs", "Assets/Editor/PhoneBuild.cs", "Assets/Hosting/ScriptHost.cs", "Assets/Plugins/iOS/PhoneThermal.mm",
                         "Assets/Resources/phone/luau.suite.json.txt", "Assets/Resources/phone/scripts/offers.lua.txt", "Assets/Resources/phone/ops.lua.txt", "Assets/Resources/phone/normal.lua.txt", "Assets/csc.rsp",
                         "Assets/Resources/MoonSharp/Scripts/phone-main.lua", "ProjectSettings/ProjectVersion.txt", "ProjectSettings/MoonSharpBytecode.txt",
                         "Packages/org.moonsharp.moonsharp/Runtime/Analyzers/MoonSharp.SourceGenerator.dll",
                         "Packages/org.moonsharp.moonsharp/Runtime/link.xml", "Packages/org.moonsharp.moonsharp/Editor/LuaImporter.cs"]:
                self.assertTrue((self.work / p / name).is_file(), name)
        # Every suite of the corpus has its row in the app.
        checks = (HERE / "Assets/Phone/PhoneChecks.cs").read_text(encoding="utf-8")
        for suite in (self.work / "ios/Assets/Resources/phone").glob("*.suite.json.txt"):
            self.assertIn('"%s"' % suite.name.split(".")[0], checks)
        # Never over a folder that is not its own.
        (self.work / "ios/phone.json").unlink()
        self.problem("is not a project of phone.py", "prepare", "--unity", str(self.editor))

    def doctor(self, *args, code=0, path=None, **bad):
        """{name: (state, text)} of doctor's lines, in their order, and its last line."""
        text = self.phone("doctor", *args, code=code, path=path, **bad)
        self.assertNotIn("PROBLEM", text)
        found = {}
        for l in text.splitlines():
            if l.startswith(("OK ", "LOOK ", "FIX ")):
                name, _, rest = l[6:].partition(": ")
                found[name] = (l[:6].strip(), rest)
        return found, text.strip().splitlines()[-1]

    def tools(self, *names):
        """A PATH with these fake programs, and openssl, which every Mac has."""
        folder = self.root / "tools"
        folder.mkdir(exist_ok=True)
        if not (folder / "openssl").exists():
            (folder / "openssl").symlink_to(shutil.which("openssl"))
        for name in names:
            shutil.copy2(self.root / "program", folder / name)
        return str(folder)

    PROGRAMS = ["dotnet", "rsync"]

    def test_doctor_on_a_new_mac(self):
        """From nothing to ready: each step does what the first FIX line says, and that line goes away."""
        editor, work = self.root / "Applications/Unity/Hub/Editor/6000.3.27f2", ["--work", str(self.root / "new/work")]
        path = self.tools()

        def step(name, expected, **bad):
            found, last = self.doctor(*work, code=2, path=path, **bad)
            first = next(n for n, (state, _) in found.items() if state == "FIX")
            self.assertEqual(name, first, found)
            self.assertIn(expected, found[name][1])
            self.assertIn("%d to fix" % sum(state == "FIX" for state, _ in found.values()), last)
            return found
        step("Unity", "Install Unity Hub")
        (editor / "Unity.app/Contents/MacOS").mkdir(parents=True)
        step("Unity", "no iOS Build Support and no Android Build Support")
        for module in ["iOSSupport", "AndroidPlayer"]:
            (editor / "PlaybackEngines" / module).mkdir(parents=True)
        step(".NET SDK", "install Homebrew (https://brew.sh), then brew install mise, then in this folder: mise trust && mise install dotnet")
        self.tools("dotnet")
        step(".NET SDK", "only a runtime", dotnet="No .NET SDKs were found.")
        self.tools("brew")
        step("rsync", "rsync is missing: brew install rsync")
        self.tools("rsync")
        step("Xcode", "Xcode is missing")
        self.tools("xcodebuild", "xcrun", "security")
        none = "xcode-select: error: tool 'xcodebuild' requires Xcode"
        step("Xcode", "from the App Store", xcode=none, xcode_code=1)
        step("Xcode", "too old", xcode="Xcode 14.3")
        step("Xcode's iOS platform", "-downloadPlatform iOS", sdks="macOS SDKs:")
        certificates = (self.fake / "certificates.pem").read_text()
        (self.fake / "certificates.pem").write_text("")
        step("Signing team", "Manage Certificates")
        (self.fake / "certificates.pem").write_text(certificates)
        step("iPhone", "No iPhone found", devices=[])
        step("iPhone", "tap Trust", devices=[iphone(pairingState="unpaired")])
        step("Unity's Android tools", "no SDK and no NDK and no OpenJDK" if not (editor / "PlaybackEngines/AndroidPlayer/NDK").exists() else "no SDK and no OpenJDK")
        for name in ["SDK/platform-tools", "NDK", "OpenJDK"]:
            (editor / "PlaybackEngines/AndroidPlayer" / name).mkdir(parents=True, exist_ok=True)
        step("adb", "No adb")
        shutil.copy2(self.root / "program", editor / "PlaybackEngines/AndroidPlayer/SDK/platform-tools/adb")
        step("Android phone", "USB debugging, on", adb="")
        found, last = self.doctor(*work, path=path)
        self.assertEqual({"Unity licence"}, {n for n, (state, _) in found.items() if state == "LOOK"} - {"Disk"}, found)
        self.assertIn("Next: phone.py ios and phone.py android", last)
        licence = self.root / "Library/Unity/licenses/UnityEntitlementLicense.xml"
        licence.parent.mkdir(parents=True)
        licence.write_text("")
        self.assertEqual("OK", self.doctor(*work, path=path)[0]["Unity licence"][0])
        self.assertEqual("LOOK", self.doctor(*work, path=path, first=True)[0]["Xcode's first start"][0])
        for name, expected, bad in [("Keychain", "security unlock-keychain", {"keychain": 1}),
                                    ("iPhone", "Devices and Simulators", {"devices": [iphone(ddiServicesAvailable=False)]}),
                                    ("iPhone", "Update Xcode", {"devices": [iphone(osVersionNumber="28.0")]}),
                                    ("Android phone", "settings put global low_power 0", {"low_power": 1}),
                                    ("Android phone", "charge it", {"battery": 12})]:
            state, text = self.doctor(*work, path=path, **bad)[0][name]
            self.assertEqual("LOOK", state)
            self.assertIn(expected, text)
        clang = editor / "PlaybackEngines/AndroidPlayer/NDK/toolchains/llvm/prebuilt/darwin-x86_64/bin/clang"
        clang.parent.mkdir(parents=True)
        shutil.copy2(self.root / "program", clang)
        step("Unity's Android tools", "--install-rosetta", clang=1)
        for name, expected in [("Documents/phone", "iCloud"), ("My phone", "a space")]:
            state, text = self.doctor("--work", str(self.root / name), path=path)[0]["Working folder"]
            self.assertEqual("LOOK", state)
            self.assertIn(expected, text)
        self.assertFalse((self.root / "new").exists())

    def test_doctor_starts_no_build(self):
        path = self.tools("xcodebuild", "xcrun", "security", *self.PROGRAMS)
        for name in ["NDK/build/cmake", "OpenJDK"]:
            (self.editor / "PlaybackEngines/AndroidPlayer" / name).mkdir(parents=True)
        (self.editor / "PlaybackEngines/AndroidPlayer/NDK/build/cmake/android.toolchain.cmake").write_text("")
        before = sorted(self.work.rglob("*"))
        found, last = self.doctor("--unity", str(self.editor), path=path)
        self.assertIn("Test phone, iOS 26.1", found["iPhone"][1])
        self.assertEqual(("OK", "Pixel_9, API 36"), found["Android phone"])
        self.assertIn("Next: phone.py ios and phone.py android", last)
        self.assertEqual(before, sorted(self.work.rglob("*")))
        calls = {" ".join(json.loads(l)[:4]).split(" --json-output")[0] for l in (self.fake / "calls.txt").read_text().splitlines()}
        self.assertEqual({"xcodebuild -version", "xcodebuild -checkFirstLaunchStatus", "xcodebuild -showsdks", "xcrun devicectl list devices",
                          "security find-certificate -a -c", "security show-keychain-info", "adb devices -l", "adb -s SERIAL1 shell"} | {"dotnet --version"}, calls)
        found, last = self.doctor("--unity", str(self.editor), "--only", "android", path=path)
        self.assertNotIn("Xcode", found)
        self.assertIn("Next: phone.py android", last)

    def test_dry_run_needs_nothing(self):
        for command, line in [("prepare", "stage-local-package.sh"), ("ios", "devicectl device install app"), ("android", "monkey -p org.moonsharp.phone.gcoff")]:
            self.assertIn(line, self.phone(command, "--dry-run", path=str(self.root / "nowhere")))


if __name__ == "__main__":
    unittest.main(verbosity=1)
