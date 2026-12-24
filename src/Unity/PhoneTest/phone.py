#!/usr/bin/env python3
"""The phone test: prepare, build, install, run and fetch the result (PHONE.md).

    python3 src/Unity/PhoneTest/phone.py doctor
    python3 src/Unity/PhoneTest/phone.py ios
    python3 src/Unity/PhoneTest/phone.py android
    python3 src/Unity/PhoneTest/phone.py prepare

doctor    looks for everything that the other commands need, the phones included,
          and says for each thing what to do. It builds and changes nothing; adb
          leaves its server running.
ios       builds the app twice with IL2CPP in release mode: with Unity's
android   incremental collector and High stripping, and without that collector and
          with Medium stripping. Then it installs both on the connected phone, starts
          them, and writes ONE file to send back: WORK/results/moonsharp-phone-*.txt
          with every check, the speed of both side by side and what went wrong.
prepare   what ios and android do first by themselves when the repository has
          changed: stages the Unity package (tools/upm/stage-local-package.sh) and
          makes a Unity project per platform in --work, with the app of Assets, the
          conformance corpus and the game programs. It replaces its own old projects.

Everything that can be missing ends the command with one line that says what to
do. --dry-run prints each command without running it and needs nothing.
"""
import argparse
import errno
import json
import math
import os
from pathlib import Path
import platform as machine
import re
import shlex
import shutil
import signal
import subprocess
import sys
import tempfile
import time
import urllib.parse

HERE = Path(__file__).resolve().parent
REPO = HERE.parents[2]
RESULT = "moonsharp-phone-result.txt"
MODULES = {"ios": ("iOSSupport", "iOS Build Support"), "android": ("AndroidPlayer", "Android Build Support, with its SDK, NDK and OpenJDK")}


class Problem(Exception):
    """What is missing and what to do, for the owner."""


def say(text):
    print(text, flush=True)


class Unsure(Exception):
    """What doctor cannot tell for certain, and what to look at."""


def brew(package):
    """How to install a program on a Mac that may be new."""
    return ("" if shutil.which("brew") else "install Homebrew (https://brew.sh), then ") + "brew install " + package


class Commands:
    """Runs the outside programs; with dry it only prints them."""

    def __init__(self, dry):
        self.dry = dry
        self.log = None  # of the last program that run started

    def show(self, cmd):
        say("+ " + " ".join(shlex.quote(str(c)) for c in cmd))

    def run(self, cmd, log, timeout, env=None, cwd=REPO):
        """The exit code; the output goes to log."""
        if self.dry:
            for key in sorted(env or {}):
                say("  %s=%s" % (key, shlex.quote(env[key])))
            self.show(cmd)
            return 0
        say("  (output in %s)" % log)
        self.log = log
        if shutil.which("caffeinate"):  # a Mac that goes to sleep stops the build
            cmd = ["caffeinate", "-i", *cmd]
        log.parent.mkdir(parents=True, exist_ok=True)
        with open(log, "wb") as out:
            proc = subprocess.Popen([str(c) for c in cmd], stdout=out, stderr=subprocess.STDOUT, stdin=subprocess.DEVNULL,
                                    env=dict(os.environ, **(env or {})), cwd=cwd, start_new_session=True)
            try:
                return proc.wait(timeout=timeout)
            except subprocess.TimeoutExpired:
                raise Problem("%s took longer than %d minutes. See %s" % (log.stem, timeout // 60, log))
            finally:
                if proc.poll() is None:
                    os.killpg(proc.pid, signal.SIGKILL)
                    proc.wait()

    def read(self, cmd, timeout=60, dry_value="", cwd=None):
        """(exit code, output) of a short command."""
        if self.dry:
            self.show(cmd)
            return 0, dry_value
        try:
            r = subprocess.run([str(c) for c in cmd], stdout=subprocess.PIPE, stderr=subprocess.STDOUT, stdin=subprocess.DEVNULL,
                               timeout=timeout, text=True, errors="replace", cwd=cwd)
        except subprocess.TimeoutExpired:
            return 1, "%s did not answer in %d seconds" % (Path(str(cmd[0])).name, timeout)
        except OSError as e:
            return 1, str(e)
        return r.returncode, r.stdout


def tail(log, lines=15):
    if not log.is_file():
        return ""
    return "\n".join(log.read_text(encoding="utf-8", errors="replace").splitlines()[-lines:])


def explain(log, known, what):
    """The Problem for a failed command: the first known message in its log, or its last lines."""
    text = log.read_text(encoding="utf-8", errors="replace") if log.is_file() else ""
    for pattern, advice in known:
        if re.search(pattern, text):
            return Problem("%s failed: %s\nLog: %s" % (what, advice, log))
    errors = [l for l in text.splitlines() if re.search(r"\berror\b|Exception:", l, re.I)]
    return Problem("%s failed. Its messages:\n%s\nLog: %s" % (what, "\n".join(errors[:8]) or tail(log), log))


# ---------------------------------------------------------------- Unity

def version_key(name):
    return [int(n) for n in re.findall(r"\d+", name)[:4]]


def editors(folders):
    """{version: folder of the editor}, as Unity Hub installs them."""
    found = {}
    for folder in folders:
        for app in sorted(folder.glob("*/Unity.app")) + sorted(folder.glob("*/Editor/Unity")):
            home = app.parent if app.name == "Unity.app" else app.parent.parent
            if re.match(r"\d+\.\d+\.\d+", home.name):
                found[home.name] = home
    return found


def editor_home(engines):
    return engines.parents[2] if engines.parent.name == "Data" else engines.parent


def unity(a, platforms):
    """(version, executable, playback engines folder) of the editor to use."""
    if a.dry_run and not a.unity:
        home = Path("/Applications/Unity/Hub/Editor/6000.3.27f2")
        return home.name, home / "Unity.app/Contents/MacOS/Unity", home / "PlaybackEngines"
    if a.unity:
        home = a.unity.resolve()
        found = {home.name: home}
        if not (home / "Unity.app").exists() and not (home / "Editor/Unity").exists():
            raise Problem("No Unity editor in %s. Give the folder that holds Unity.app, such as "
                          "/Applications/Unity/Hub/Editor/6000.3.27f2" % home)
    else:
        found = editors([a.applications / "Unity/Hub/Editor", Path.home() / "Unity/Hub/Editor"])
        if not found:
            raise Problem("No Unity editor found in /Applications/Unity/Hub/Editor. Install Unity Hub (https://unity.com/download), and in it "
                          "Unity 6000.3 with iOS Build Support and Android Build Support, SDK, NDK and OpenJDK included. "
                          "An editor in another folder: --unity FOLDER.")
    good = {v: h for v, h in found.items() if version_key(v)[:2] >= [2021, 3]}
    if not good:
        raise Problem("MoonSharp needs Unity 2021.3 or newer; found " + ", ".join(sorted(found)))

    def engines(home):
        inside = home / "Editor/Data/PlaybackEngines"
        return inside if inside.is_dir() else home / "PlaybackEngines"
    # The newest that has the modules, 6000.3 first: an LTS, and the newest of them that many games use.
    order = sorted(good, key=lambda v: (version_key(v)[:2] == [6000, 3], version_key(v)), reverse=True)
    for version in order:
        if all((engines(good[version]) / MODULES[p][0]).is_dir() for p in platforms):
            home = good[version]
            exe = home / "Unity.app/Contents/MacOS/Unity"
            # The folder's name may say more than the version, which goes into the project.
            version = re.match(r"[\d.]+([a-z]+\d+)?", version).group()
            return version, exe if exe.exists() else home / "Editor/Unity", engines(home)
    names = [MODULES[p][1] for p in platforms if not (engines(good[order[0]]) / MODULES[p][0]).is_dir()]
    raise Problem("Unity %s has no %s. In Unity Hub: Installs, the gear of this version, Add modules.%s"
                  % (order[0], " and no ".join(names),
                     "\nTo test one platform only: --only ios (or android)" if len(platforms) > 1 else ""))


UNITY_ERRORS = [
    (r"No valid Unity Editor license|com\.unity\.editor\.headless|License is not active|Access token is unavailable",
     "Unity has no active licence. Open Unity Hub, sign in, and check Settings, Licenses."),
    (r"another Unity instance is running with this project", "the project is open in another Unity. Close it."),
    (r"Android SDK not found|Unable to locate Android SDK|Android NDK not found|JDK not found|Unable to list target platforms",
     "Unity has no Android SDK, NDK or JDK. In Unity Hub: Installs, the gear of this version, Add modules, "
     "Android SDK & NDK Tools and OpenJDK."),
    (r"Bad CPU type in executable", "a program of this Unity needs Rosetta: softwareupdate --install-rosetta --agree-to-license"),
    (r"No space left on device", "the disk is full."),
]


# ---------------------------------------------------------------- prepare

def dotnet(c):
    """The .NET SDK's program: the one that mise.toml pins, else the one on the PATH."""
    path = ""
    if shutil.which("mise"):
        code, text = c.read(["mise", "which", "dotnet"], cwd=REPO)
        path = text.strip() if code == 0 else ""
    path = path or shutil.which("dotnet")
    if not path:
        first = "" if shutil.which("mise") else brew("mise") + ", then "
        raise Problem("The .NET SDK is missing: %sin this folder: mise trust && mise install dotnet" % first)
    if c.read([path, "--version"], cwd=REPO)[0]:
        raise Problem("%s has no .NET SDK, only a runtime. In this folder: mise trust && mise install dotnet" % path)
    return path


def rsync():
    if not shutil.which("rsync"):
        raise Problem("rsync is missing: " + brew("rsync"))
    return "found"


def prepare_needs(a, c, platforms, engines):
    """[(name, check)] of what prepare needs besides Unity."""
    return [(".NET SDK", lambda: dotnet(c)), ("rsync", rsync)]


FIXTURES = REPO / "src/Hosting/fixtures"


def scripts():
    """{path below Assets/Resources: file}: what the app reads as text assets."""
    found = {}
    for file in sorted(FIXTURES.glob("*.suite.json")) + sorted(FIXTURES.glob("scripts/*.lua")):
        found["phone/%s.txt" % file.relative_to(FIXTURES).as_posix()] = file
    found["phone/ops.lua.txt"] = REPO / "src/DevTools/Research/VmLoops/ops.lua"
    for name in ["normal", "careful"]:
        found["phone/%s.lua.txt" % name] = REPO / ("src/DevTools/Research/FrameGarbage/%s.lua" % name)
    return found


# Switches of the library that the app also runs with (PhoneEngines.cs), when the source has them.
SWITCHES = {"PHONE_LUA55": r"\benum LuaVersion\b", "PHONE_REGISTER_VM": r"\bbool RegisterVm\b"}


def switches():
    source = "".join(f.read_text(encoding="utf-8-sig", errors="replace") for f in sorted((REPO / "src/MoonSharp.Interpreter").glob("*.cs")))
    return [name for name, pattern in SWITCHES.items() if re.search(pattern, source)]


def commit(c):
    """The commit of this repository, "+changes" when files differ from it."""
    code, text = c.read(["git", "rev-parse", "--short=10", "HEAD"], cwd=REPO)
    if code:
        return "unknown"
    return text.strip() + ("+changes" if c.read(["git", "status", "--porcelain"], cwd=REPO)[1].strip() else "")


def write_scripts(resources):
    for name, file in scripts().items():
        (resources / name).parent.mkdir(parents=True, exist_ok=True)
        shutil.copy2(file, resources / name)
    # Two .lua files for the package's importer and the default script loader.
    folder = resources / "MoonSharp/Scripts"
    folder.mkdir(parents=True, exist_ok=True)
    (folder / "phone-main.lua").write_text('return require("phone-module") .. " module"\n')
    (folder / "phone-module.lua").write_text('return "main"\n')


def make_project(project, version):
    shutil.copytree(HERE / "Assets", project / "Assets")
    shutil.copytree(HERE / "Packages", project / "Packages")
    # Embedded, so that the project does not depend on the staging folder.
    shutil.copytree(REPO / ".upm-staging/org.moonsharp.moonsharp", project / "Packages/org.moonsharp.moonsharp")
    (project / "Assets/Hosting").mkdir()
    for file in sorted((REPO / "src/Hosting/MoonSharp.Hosting").glob("*.cs")):
        shutil.copy2(file, project / "Assets/Hosting" / file.name)
    write_scripts(project / "Assets/Resources")
    (project / "Assets/csc.rsp").write_text("".join("-define:%s\n" % s for s in switches()))
    (project / "ProjectSettings").mkdir()
    (project / "ProjectSettings/ProjectVersion.txt").write_text("m_EditorVersion: %s\n" % version)
    # MoonSharp > Compile Scripts at Build; the check "Scripts from Resources" says whether it reached the app.
    (project / "ProjectSettings/MoonSharpBytecode.txt").write_text("lineNumbers = true\n")


def prepare(a, c):
    platforms = [a.only] if a.only else ["ios", "android"]
    version, _, engines = unity(a, platforms)
    say("Unity " + version)
    now = commit(c) if not c.dry else ""
    if not c.dry:
        for _, check in prepare_needs(a, c, platforms, engines):
            check()
        for p in platforms:
            if (a.work / p).exists() and not (a.work / p / "phone.json").is_file():
                raise Problem("%s exists and is not a project of phone.py. Move it away, or use --work DIR." % (a.work / p))
    say("Staging the Unity package")
    log = a.work / "logs/package.log"
    # The script calls dotnet by its name, and mise's need not be on the PATH.
    env = {} if c.dry else {"PATH": "%s%s%s" % (Path(dotnet(c)).parent, os.pathsep, os.environ["PATH"])}
    if c.run(["bash", REPO / "tools/upm/stage-local-package.sh"], log, 1200, env):
        raise explain(log, [(r"NETSDK1045|does not support targeting", "the .NET SDK is too old: mise install dotnet")], "stage-local-package.sh")
    for p in platforms:
        project = a.work / p
        say("Making the Unity project %s" % project)
        if c.dry:
            continue
        if project.exists():
            shutil.rmtree(project)
        make_project(project, version)
        (project / "phone.json").write_text(json.dumps({"unity": version, "editor": str(engines), "commit": now}) + "\n")
    say("PREPARED: %s" % a.work)


# ---------------------------------------------------------------- iPhone

LICENCE = "Xcode's licence is not accepted: sudo xcodebuild -license accept"


def xcode(a, c):
    """Xcode's version."""
    if c.dry:
        return ""
    missing = Problem("Xcode is missing. iOS needs a Mac with Xcode 15 or newer from the App Store. Open it once after the installation.")
    if not shutil.which("xcrun") or not shutil.which("xcodebuild"):
        raise missing
    code, text = c.read(["xcodebuild", "-version"])
    if code:
        if "license" in text:
            raise Problem(LICENCE)
        # Every Mac has a program xcodebuild, which says "requires Xcode" also where there is no Xcode.
        installed = sorted(a.applications.glob("Xcode*.app"))
        if not installed:
            raise missing
        raise Problem("Xcode is not selected: sudo xcode-select -s %s\n%s" % (shlex.quote(str(installed[0])), text.strip()))
    found = re.search(r"Xcode (\d+)[\d.]*", text)
    if found and int(found.group(1)) < 15:
        raise Problem("%s is too old: xcrun devicectl needs Xcode 15 or newer." % found.group())
    return found.group() if found else text.strip()


def team(a, c):
    if a.team:
        return a.team
    if c.dry:
        c.show(["security", "find-certificate", "-a", "-c", "Apple Development", "-p"])
        return "TEAMID0000"
    code, pems = c.read(["security", "find-certificate", "-a", "-c", "Apple Development", "-p"])
    teams = {}
    for pem in re.findall(r"-----BEGIN CERTIFICATE-----.*?-----END CERTIFICATE-----", pems if code == 0 else "", re.S):
        r = subprocess.run(["openssl", "x509", "-noout", "-subject", "-checkend", "0"], input=pem, stdout=subprocess.PIPE,
                           stderr=subprocess.DEVNULL, text=True)
        found = re.search(r"OU ?= ?([A-Z0-9]{10})", r.stdout)
        if found and r.returncode == 0:
            name = re.search(r"\bO ?= ?([^,/]+)", r.stdout)
            teams[found.group(1)] = name.group(1).strip() if name else ""
    if not teams:
        raise Problem("No signing team found. In Xcode: Settings, Accounts, add your Apple ID (a free one works), then Manage Certificates, "
                      "+, Apple Development. Or give the team: --team ABCDE12345")
    if len(teams) > 1:
        raise Problem("More than one signing team. Choose one with --team:\n" + "\n".join("  --team %s   %s" % t for t in sorted(teams.items())))
    return next(iter(teams))


def choose(devices, wanted, what):
    """One of [(id, name)]."""
    if wanted:
        devices = [d for d in devices if wanted in d]
        if not devices:
            raise Problem("No connected %s with the id or name %s" % (what, wanted))
    if len(devices) > 1:
        raise Problem("More than one %s is connected. Choose one with --device:\n%s" % (what, "\n".join("  --device %s   %s" % d for d in devices)))
    return devices[0]


def devicectl(c, args):
    with tempfile.TemporaryDirectory() as folder:
        file = Path(folder) / "out.json"
        code, text = c.read(["xcrun", "devicectl", *args, "--json-output", file], 120)
        if not file.is_file():
            raise Problem(LICENCE if "license" in text else "xcrun devicectl %s failed:\n%s" % (" ".join(args[:2]), text.strip()))
        return json.loads(file.read_text(encoding="utf-8"))


def iphone(a, c):
    """(id, name) of the connected iPhone."""
    ready, problems = [], []
    for d in devicectl(c, ["list", "devices"]).get("result", {}).get("devices", []):
        hardware, connection, properties = d.get("hardwareProperties", {}), d.get("connectionProperties", {}), d.get("deviceProperties", {})
        if hardware.get("platform") != "iOS" or hardware.get("reality", "physical") != "physical":
            continue
        label = properties.get("name", "") or hardware.get("marketingName", "")
        udid = hardware.get("udid") or d["identifier"]
        system = properties.get("osVersionNumber", "")
        if a.device and a.device not in (udid, label):
            continue
        if re.match(r"\d+", system) and int(re.match(r"\d+", system).group()) < 17:
            problems.append("%s has iOS %s; Xcode's devicectl needs iOS 17 or newer on it." % (label, system))
        elif connection.get("pairingState") != "paired":
            problems.append("%s does not trust this Mac. Unlock it, connect it by cable and tap Trust." % label)
        elif connection.get("tunnelState") == "unavailable":
            problems.append("%s is known but not connected. Connect it by cable and unlock it." % label)
        elif properties.get("developerModeStatus") == "disabled":
            problems.append("%s has Developer Mode off. On the phone: Settings, Privacy & Security, Developer Mode, on; it restarts. "
                            "If the switch is not there, open Xcode with the phone connected, then open Settings again." % label)
        else:
            ready.append((udid, label))
    if not ready:
        raise Problem("\n".join(problems) or "No iPhone found. Connect it by cable, unlock it and tap Trust. It needs iOS 17 or newer.")
    return choose(ready, a.device, "iPhone")


class Iphone:

    def __init__(self, a, c):
        self.c, self.a = c, a
        self.tools = xcode(a, c)
        self.team = team(a, c)
        self.private = [(self.team, "(team)")]
        if c.dry:
            c.show(["xcrun", "devicectl", "list", "devices", "--json-output", "FILE"])
            self.id = "DEVICE-ID"
            return
        self.id, label = iphone(a, c)
        self.private += [(self.id, "(phone)"), (label, "(phone)")]
        say("iPhone: " + label)

    def app_id(self, gc):
        # An identifier belongs to the first team that registers it, so the team is a part of it.
        return "%s.gc%s" % (self.a.app_id or "org.moonsharp.phone." + self.team.lower(), gc)

    method, target, built = "MoonSharp.PhoneTest.PhoneBuild.Ios", "iOS", "ios"

    def compile(self, name, app, out):
        """The app to install."""
        derived, log = out / "DerivedData", self.a.work / "logs" / ("xcodebuild-%s.log" % name)
        say("Compiling and signing with Xcode. If the Mac asks for a password for codesign, type the one of your Mac account and choose Always Allow.")
        if self.c.run(["xcodebuild", "-project", out / self.built / "Unity-iPhone.xcodeproj", "-scheme", "Unity-iPhone", "-configuration", "Release",
                       "-destination", "id=" + self.id, "-derivedDataPath", derived, "-allowProvisioningUpdates", "CODE_SIGN_STYLE=Automatic",
                       "DEVELOPMENT_TEAM=" + self.team, "build"], log, 3600):
            raise explain(log, [
                (r"No Account for Team|No Accounts?:|Unable to log in|session has expired", "Xcode is not signed in for team %s. In Xcode: Settings, "
                 "Accounts, add your Apple ID or sign in again." % self.team),
                (r"maximum (number of )?App IDs?|maximum number of apps", "a free Apple ID may make 10 app identifiers in 7 days. Use "
                 "--gc on, or the identifier of an app you already have with --app-id."),
                (r"cannot be registered to your development team|identifier .* is not available", "the app identifier %s belongs to another team. "
                 "Choose your own prefix: --app-id com.yourname.moonsharp" % app),
                (r"device is not registered|doesn't include the currently selected device", "the phone is not in the team's device list. A paid "
                 "team's admin must add it, or use your own Apple ID with --team."),
                (r"No profiles for|requires a provisioning profile", "Xcode has no provisioning profile. Open %s once in Xcode and choose your team "
                 "in Signing & Capabilities." % (out / self.built / "Unity-iPhone.xcodeproj")),
                (r"resource fork, Finder information, or similar detritus", "iCloud or another program keeps notes on the files in %s, and codesign "
                 "refuses them. Use a folder that is not synchronized: --work ~/moonsharp-phone" % self.a.work),
                (r"errSecInternalComponent|User interaction is not allowed", "the keychain is locked. Run: security unlock-keychain, then again "
                 "phone.py ios"),
                (r"is not installed\. (To use with Xcode|Please download)|iOS [\d.]+ Platform Not Installed", "Xcode has no iOS platform: "
                 "xcodebuild -downloadPlatform iOS"),
                (r"Unable to find a destination|device is locked|is busy: ", "Xcode cannot use the phone now. Unlock it, wait until Xcode's "
                 "Window, Devices and Simulators shows it as ready, and run this again."),
            ], "xcodebuild")
        apps = sorted((derived / "Build/Products/Release-iphoneos").glob("*.app")) if not self.c.dry else [derived / "Build/Products/Release-iphoneos/MoonSharp.app"]
        if not apps:
            raise Problem("xcodebuild made no app. Log: %s" % log)
        return apps[0]

    def install(self, file, app):
        self.bundle = file.name
        code, text = self.c.read(["xcrun", "devicectl", "device", "install", "app", "--device", self.id, file], 600)
        if code:
            if re.search(r"maximum number of (installed )?apps|MaximumNumberOfFreeAppsReached|0xe8008021", text, re.I):
                raise Problem("a free Apple ID may have 3 of its apps on the phone. Delete one and run this again.")
            raise Problem("The app could not be installed. Unlock the phone and run this again.\n" + text.strip()[-1500:])

    def start(self, app):
        """None, or what the owner must do before it can start."""
        code, text = self.c.read(["xcrun", "devicectl", "device", "process", "launch", "--terminate-existing", "--device", self.id, app], 120)
        if code == 0:
            return None
        if re.search(r"explicitly trusted|invalid code signature|Security", text):
            return "On the phone: Settings, General, VPN & Device Management, your Apple ID, Trust. The phone needs the internet for it."
        if re.search(r"[Ll]ocked", text):
            return "Unlock the phone."
        return "The app does not start. Unlock the phone, or open the app by hand. devicectl says: " + text.strip()[-600:]

    def alive(self, app):
        """Whether the app's process exists, or None when devicectl does not say."""
        try:
            running = devicectl(self.c, ["device", "info", "processes", "--device", self.id])["result"]["runningProcesses"]
        except (Problem, KeyError, ValueError):
            return None
        return any("/%s/" % self.bundle in urllib.parse.unquote(p.get("executable", "")) for p in running)

    def fetch(self, app):
        with tempfile.TemporaryDirectory() as folder:
            file = Path(folder) / RESULT
            self.c.read(["xcrun", "devicectl", "device", "copy", "from", "--device", self.id, "--domain-type", "appDataContainer",
                         "--domain-identifier", app, "--source", "Documents/" + RESULT, "--destination", file], 60)
            return file.read_text(encoding="utf-8", errors="replace") if file.is_file() else ""


# ---------------------------------------------------------------- Android

def find_adb(c, engines):
    adb = engines / "AndroidPlayer/SDK/platform-tools/adb"
    home = os.environ.get("ANDROID_HOME") or os.environ.get("ANDROID_SDK_ROOT")
    choices = [adb] + ([Path(home) / "platform-tools/adb"] if home else []) + ([Path(shutil.which("adb"))] if shutil.which("adb") else [])
    found = adb if c.dry else next((f for f in choices if f.is_file()), None)
    if found is None:
        raise Problem("No adb. In Unity Hub: Installs, the gear of this version, Add modules, Android SDK & NDK Tools. "
                      "Or: " + brew("--cask android-platform-tools"))
    return found


def android_phone(a, c, adb):
    """(id, model, API level) of the connected Android phone."""
    code, text = c.read([adb, "devices", "-l"])
    if c.dry:
        return "SERIAL", "", ""
    ready, problems = [], []
    for line in text.splitlines():
        m = re.match(r"(\S+)\s+(device|unauthorized|offline|no permissions)\b(.*)", line)
        if not m or a.device and a.device != m.group(1):
            continue
        model = re.search(r"model:(\S+)", m.group(3))
        if m.group(2) == "device":
            ready.append((m.group(1), model.group(1) if model else ""))
        elif m.group(2) == "unauthorized":
            problems.append("%s does not trust this Mac. Unlock it and tap Allow for USB debugging." % m.group(1))
        else:
            problems.append("%s is %s. Disconnect the cable and connect it again." % (m.group(1), m.group(2)))
    if not ready:
        raise Problem("\n".join(problems) or "No Android phone found. On the phone: Settings, About phone, tap Build number 7 times; then "
                      "Developer options, USB debugging, on. Connect it by cable and tap Allow. A cable that only charges does not work. "
                      "On a Samsung phone also: Settings, Security and privacy, Auto Blocker, off."
                      + ("" if code == 0 else "\nadb says: " + text.strip()))
    serial, model = choose(ready, a.device, "Android phone")
    abis, sdk = (c.read([adb, "-s", serial, "shell", "getprop", p])[1].strip() for p in ["ro.product.cpu.abilist", "ro.build.version.sdk"])
    if "arm64-v8a" not in abis:
        raise Problem("%s has no arm64-v8a processor mode (it has %s)." % (model, abis))
    if sdk.isdigit() and int(sdk) < 26:
        raise Problem("%s has Android API %s; this app needs 26 (Android 8) or newer." % (model, sdk))
    return serial, model, sdk


class Android:

    def __init__(self, a, c, engines):
        self.c, self.a = c, a
        self.adb = find_adb(c, engines)
        self.id, model, sdk = android_phone(a, c, self.adb)
        self.tools, self.private = "", [(self.id, "(phone)")]
        if not c.dry:
            say("Android phone: %s, API %s" % (model, sdk))

    def shell(self, *args, timeout=60):
        return self.c.read([self.adb, "-s", self.id, "shell", *args], timeout)[1]

    def app_id(self, gc):
        return "%s.gc%s" % (self.a.app_id or "org.moonsharp.phone", gc)

    method, target, built = "MoonSharp.PhoneTest.PhoneBuild.Android", "Android", "phone.apk"

    def compile(self, name, app, out):
        return out / self.built

    def install(self, file, app):
        install = [self.adb, "-s", self.id, "install", "-r", file]
        code, text = self.c.read(install, 600)
        if "INSTALL_FAILED_UPDATE_INCOMPATIBLE" in text or "INSTALL_FAILED_VERSION_DOWNGRADE" in text:
            # An app of the same test, built on another machine.
            self.c.read([self.adb, "-s", self.id, "uninstall", app], 120)
            code, text = self.c.read(install, 600)
        if code:
            if "USER_RESTRICTED" in text:
                raise Problem("The phone refused the app. Turn on Install via USB in Developer options, and tap Install when the phone asks.")
            if "VERIFICATION_FAILURE" in text:
                raise Problem("Google Play Protect refused the app. Allow it on the phone, or: %s shell settings put global verifier_verify_adb_installs 0"
                              % self.adb)
            if "INSUFFICIENT_STORAGE" in text:
                raise Problem("The phone's storage is full.")
            raise Problem("The app could not be installed:\n" + text.strip()[-1500:])

    def start(self, app):
        self.shell("input", "keyevent", "KEYCODE_WAKEUP")
        self.shell("am", "force-stop", app)
        code, text = self.c.read([self.adb, "-s", self.id, "shell", "monkey", "-p", app, "-c", "android.intent.category.LAUNCHER", "1"])
        return None if code == 0 and "No activities found" not in text else "The app does not start: " + text.strip()[-600:]

    def alive(self, app):
        return bool(self.shell("pidof", app).strip())

    def fetch(self, app):
        code, text = self.c.read([self.adb, "-s", self.id, "shell", "cat", "/sdcard/Android/data/%s/files/%s" % (app, RESULT)])
        return text if code == 0 else ""


# ---------------------------------------------------------------- build and run

def follow(phone, app, build, a):
    """The text of the finished result file. Starts an app that ended in a check again: it then leaves that check out."""
    started, told, crashes = False, None, 0
    deadline = time.monotonic() + a.wait * 60
    text, changed = "", time.monotonic()
    while time.monotonic() < deadline:
        if not started:
            todo = phone.start(app)
            if todo and todo != told:
                say("ACTION NEEDED: %s\n  (trying again until it works)" % todo)
                told = todo
            if todo is None:
                started, changed = True, time.monotonic()
                say("The app runs. Leave the phone unlocked; it takes one to two minutes.")
            else:
                time.sleep(a.poll)
                continue
        now = phone.fetch(app).replace("\r", "")
        # A file of an older build is not this run's.
        if "MOONSHARP_PHONE_BUILD " + build not in now.splitlines()[:1]:
            now = ""
        if now != text:
            text, changed = now, time.monotonic()
        if re.search(r"^MOONSHARP_PHONE_RESULT ", text, re.M):
            return text
        if time.monotonic() - changed > a.stall:
            changed = time.monotonic()
            last = ([l[8:] for l in text.splitlines() if l.startswith("RUNNING ")] or ["the start"])[-1]
            if phone.alive(app) is False:
                if crashes == 5:
                    break
                crashes += 1
                say("The app ended during: %s. Starting it again; it then leaves this check out." % last)
                started = False
            else:
                say("ACTION NEEDED: nothing new since \"%s\". Unlock the phone and bring the app to the front; if it is closed, open it." % last)
        time.sleep(a.poll)
    problem = Problem("No finished result; the app ended %d times. Last lines:\n%s\nPhotograph the phone's screen."
                      % (crashes, "\n".join(text.splitlines()[-5:]) or "(none)"))
    problem.text = text
    raise problem


# (stripping level, incremental collector). Both levels and both collectors in two builds: the level removes code and
# does not change what is left, so the speed of the two tells about the collector.
BUILDS = [("High", "on"), ("Medium", "off")]


def builds(a):
    if a.stripping:
        return [(level, gc) for level in dict.fromkeys(a.stripping) for gc in ([a.gc] if a.gc else ["on", "off"])]
    return [b for b in BUILDS if a.gc in (None, b[1])]


# ---------------------------------------------------------------- the file to send

NUMBER = r"(-?[\d.]+)"
FRAMES = re.compile(r"garbage {0} KB in a frame; Lua step median {0} ms, longest {0} ms; frame median {0} ms, longest {0} ms; {0} collections".format(NUMBER))
FRAME_ROWS = ["garbage in a frame, KB", "Lua step, median, ms", "Lua step, longest, ms", "frame, median, ms", "frame, longest, ms", "collections"]


def numbers(text):
    """{(engine, row): value} of an app's BENCH and FRAMES lines."""
    found = {}
    for line in text.splitlines():
        m = re.match(r"BENCH (.+?): (.+) %s ns \(" % NUMBER, line)
        if m:
            found[m.group(1), m.group(2) + ", ns"] = float(m.group(3))
        m = re.match(r"FRAMES (.+?), (.+?): (.*)", line)
        values = m and FRAMES.match(m.group(3))
        if values:
            for row, value in zip(FRAME_ROWS, values.groups()):
                found[m.group(1), "game %s: %s" % (m.group(2), row)] = float(value)
    return found


def mean(ratios):
    return math.exp(sum(math.log(r) for r in ratios) / len(ratios)) if ratios else None


def table(titles, columns):
    """The numbers of the apps next to each other, and how the engines compare. The first column is over the second."""
    rows = list(dict.fromkeys(key for column in columns for key in column))
    engines = list(dict.fromkeys(engine for engine, _ in rows))
    both = len(columns) == 2
    width = max([len(row) for _, row in rows] + [24])
    out = []

    def ratio(engine, row):
        one, two = (c.get((engine, row)) for c in columns)
        return one / two if one and two else None

    for engine in engines:
        out += ["", engine.ljust(width) + "".join(t.rjust(12) for t in titles) + ("%s/%s" % tuple(titles) if both else "").rjust(18)]
        games = [row for e, row in rows if e == engine and row.startswith("game_")]
        together = both and mean([x for x in (ratio(engine, row) for row in games) if x])
        if together:
            out.append(("%d game programs together" % len(games)).ljust(width) + "".rjust(12 * len(columns)) + ("%.2f" % together).rjust(18))
        for e, row in rows:
            if e == engine:
                r = ratio(e, row) if both else None
                out.append(row.ljust(width) + "".join(("%.2f" % c[e, row] if (e, row) in c else "-").rjust(12) for c in columns)
                           + ("%.2f" % r if r else "").rjust(18 if both else 0))
    for title, column in zip(titles, columns):
        for engine in engines[1:]:
            r = mean([column[engine, row] / column[engines[0], row] for e, row in rows
                      if e == engine and row.startswith("game_") and column.get((engine, row)) and column.get((engines[0], row))])
            if r:
                out.append("%s: %s needs %.2f times as long as %s for the game programs" % (title, engine, r, engines[0]))
    return out


class Report:
    """The one file to send. Written again after each step, so that it is there whatever ends the command."""

    def __init__(self, a, c, platform, head):
        self.file = a.work / "results" / ("moonsharp-phone-%s-%s.txt" % (platform, time.strftime("%Y%m%d-%H%M%S")))
        self.c, self.head, self.apps, self.problems, self.private = c, head, [], [], [(str(Path.home()), "~")]
        self.write()

    def add(self, title, text):
        self.apps.append((title, text))
        self.write()

    def problem(self, text, log=None):
        lines = log.read_text(encoding="utf-8", errors="replace").splitlines() if log and log.is_file() else []
        errors = [l for l in lines if re.search(r"\berror\b|Exception:", l, re.I)][:20]
        shown = "\n".join(["PROBLEM: " + text] + (["", "From %s:" % log.name] + errors + ["..."] + lines[-40:] if lines else []))
        for secret, instead in self.private:
            shown = shown.replace(secret, instead)
        # The signing identity in Xcode's log is a name or an address.
        shown = re.sub(r"[\w.+-]+@[\w-]+\.[\w.-]+", "(address)", shown)
        self.problems.append(re.sub(r"(Apple Development|iPhone Developer): [^\"\n(]+", r"\1: ... ", shown))
        self.write()

    def write(self):
        if self.c.dry:
            return
        results = [l for _, text in self.apps for l in text.splitlines() if l.startswith("MOONSHARP_PHONE_RESULT")]
        devices = [l.partition(" ")[2] for _, text in self.apps for l in text.splitlines() if l.startswith("MOONSHARP_PHONE_DEVICE")]
        seconds = [int(n) for _, text in self.apps for n in re.findall(r"^The app took (\d+) seconds", text, re.M)]
        out = ["MoonSharp phone test", *self.head]
        # Without what differs between the two apps; their results say it.
        out += ["Phone: " + " | ".join(p for p in d.split(" | ") if not p.startswith(("stripping ", "incremental GC "))) for d in devices[:1]]
        out += results + (["Time on the phone: %d seconds" % sum(seconds)] if seconds else [])
        for problem in self.problems:
            out += ["", problem]
        columns = [(title, numbers(text)) for title, text in self.apps]
        columns = [(title, found) for title, found in columns if found]
        if columns:
            out += ["", "SPEED. Less is better. The builds also differ in the stripping level, which removes code and does not change what is left."]
            out += table([title for title, _ in columns], [found for _, found in columns])
        for title, text in self.apps:
            out += ["", "=" * 20 + " the app with %s" % title, text.strip()]
        text = "\n".join(out) + "\n"
        self.file.parent.mkdir(parents=True, exist_ok=True)
        self.file.write_text(text, encoding="utf-8")


def build_and_run(a, c, platform):
    project = a.work / platform

    def prepared():
        return json.loads((project / "phone.json").read_text()) if (project / "phone.json").is_file() else {}
    state = prepared() if not c.dry else {}
    if a.unity is None and state.get("editor") and Path(state["editor"]).is_dir():
        a.unity = editor_home(Path(state["editor"]))
    version, exe, engines = unity(a, [platform])
    # The phone first: a missing one shows before the long build.
    phone = Iphone(a, c) if platform == "ios" else Android(a, c, engines)
    if not c.dry:
        now = commit(c)
        if state.get("unity") != version or state.get("commit") != now or now.endswith("+changes"):
            a.only = platform
            prepare(a, c)
            state = prepared()
    report = Report(a, c, platform, ["Commit %s, Unity %s%s, on %s" % (state.get("commit"), version, ", " + phone.tools if phone.tools else "", machine.platform())])
    report.private += [(secret, shown) for secret, shown in phone.private if secret]
    try:
        failed = build_all(a, c, platform, project, state, version, exe, phone, report)
    except (Problem, OSError) as e:
        report.problem(str(e), c.log)
        say("\nPROBLEM: " + str(e))
        failed = 2
    if not c.dry:
        say("\nSEND THIS FILE: %s" % report.file)
        if sys.platform == "darwin":
            c.read(["open", "-R", report.file])
    return failed


def build_all(a, c, platform, project, state, version, exe, phone, report):
    """The exit code: 0, 1 when a check failed, 2 when an app gave no result."""
    ready = []
    # Both builds before the first app: the phone and the person are needed only at the end.
    for level, gc in builds(a):
        name = "%s-%s-gc%s" % (platform, level.lower(), gc)
        out, app = a.work / "builds" / name, phone.app_id(gc)
        build = "%s-%s" % (name, time.strftime("%Y%m%d-%H%M%S"))
        say("\nBuilding %s with %s stripping, incremental GC %s, in Unity %s (the longest step; you can leave)" % (platform, level, gc, version))
        if not c.dry:
            shutil.rmtree(out, ignore_errors=True)
            out.mkdir(parents=True)
            (project / "Assets/Resources/phone-build.txt").write_text("%s\n%s\n%s\n%s\nbytecode\n" % (build, level, gc, state["commit"]))
        env = {"MOONSHARP_PHONE_OUTPUT": str(out / phone.built), "MOONSHARP_PHONE_STRIPPING": level, "MOONSHARP_PHONE_INCREMENTAL": gc,
               "MOONSHARP_PHONE_APP_ID": app, "MOONSHARP_PHONE_PRODUCT": "MoonSharp GC " + gc}
        log = a.work / "logs" / ("unity-%s.log" % name)
        cmd = [exe, "-batchmode", "-quit", "-projectPath", project, "-buildTarget", phone.target, "-executeMethod", phone.method, "-logFile", "-"]
        code = c.run(cmd, log, 5400, env)
        if code or not c.dry and "MOONSHARP_PHONE_BUILD_PASS" not in log.read_text(encoding="utf-8", errors="replace"):
            raise explain(log, UNITY_ERRORS, "The Unity build")
        ready.append((level, gc, build, app, phone.compile(name, app, out)))
    c.log = None  # what fails now is in no log
    say("\nBOTH APPS ARE BUILT. Now the phone: unlock it and leave it unlocked and connected." if len(ready) > 1 else "\nThe app is built. Unlock the phone.")
    code = 0
    for level, gc, build, app, file in ready:
        phone.install(file, app)
        if c.dry:
            phone.start(app)
            phone.fetch(app)
            continue
        title = "GC " + gc if len({b[1] for b in ready}) == len(ready) else "%s %s" % (level, gc)
        try:
            text = follow(phone, app, build, a)
        except Problem as e:  # the other app may still run
            say("\nPROBLEM: " + str(e))
            report.problem("the app with %s: %s" % (title, e))
            report.add(title, e.text)
            code = 2
            continue
        report.add(title, text)
        shown = [l for l in text.splitlines() if l.strip() and not l.startswith(("RUNNING ", "MOONSHARP_PHONE_BUILD"))]
        say("\n".join(shown))
        if not shown[-1].startswith("MOONSHARP_PHONE_RESULT PASS"):
            code = max(code, 1)
    return code


# ---------------------------------------------------------------- doctor

def licence():
    # Where Unity's manual says that its licence files are; a floating licence of a company may be elsewhere.
    files = sorted((Path.home() / "Library/Unity/licenses").glob("*.xml")) + [Path("/Library/Application Support/Unity/Unity_lic.ulf")]
    found = next((f for f in files if f.is_file()), None)
    if not found:
        raise Unsure("no licence file found. Open Unity Hub, sign in, and look at Settings, Licenses; a free Personal licence works.")
    return "%s (whether it is still valid shows in the first build)" % found


def first_launch(c):
    if c.read(["xcodebuild", "-checkFirstLaunchStatus"])[0]:
        raise Unsure("Xcode may not have finished its first start. Open Xcode once and let it install what it asks for, or: "
                     "sudo xcodebuild -runFirstLaunch")
    return "done"


def ios_sdk(c):
    code, text = c.read(["xcodebuild", "-showsdks"])
    found = re.search(r"-sdk iphoneos([\d.]+)", text)
    if not found:
        raise Problem("Xcode has no iOS platform: xcodebuild -downloadPlatform iOS")
    return "iOS " + found.group(1)


def keychain(c):
    code, text = c.read(["security", "show-keychain-info"])
    if code:
        raise Unsure("the keychain with the signing key may be locked: security unlock-keychain")
    return "unlocked"


def iphone_ready(a, c, sdk):
    """What does not stop devicectl from seeing the phone, and may stop the installation."""
    udid, label = iphone(a, c)
    d = next(d for d in devicectl(c, ["list", "devices"])["result"]["devices"] if (d.get("hardwareProperties", {}).get("udid") or d["identifier"]) == udid)
    properties = d.get("deviceProperties", {})
    system = properties.get("osVersionNumber", "")
    if sdk and system and version_key(system)[0] > version_key(sdk)[0]:
        raise Unsure("%s has iOS %s and Xcode knows %s. Update Xcode in the App Store if the app cannot be installed." % (label, system, sdk))
    if properties.get("ddiServicesAvailable") is False:
        raise Unsure("Xcode has not prepared %s yet. Unlock it, open Xcode, Window, Devices and Simulators, and wait until it shows no message; or: "
                     "xcrun devicectl device info details --device %s" % (label, udid))
    return "%s, iOS %s. Low Power Mode must be off (the app says when it is on)" % (label, system)


def android_ready(a, c, adb):
    serial, model, sdk = android_phone(a, c, adb)
    shell = [adb, "-s", serial, "shell"]
    level = re.search(r"level: (\d+)", c.read([*shell, "dumpsys", "battery"])[1])
    if c.read([*shell, "settings", "get", "global", "low_power"])[1].strip() == "1":
        raise Unsure("%s has its battery saver on, which makes it slow: %s shell settings put global low_power 0" % (model, adb))
    if level and int(level.group(1)) < 20:
        raise Unsure("%s has %s%% of its battery. Below 20 many phones run slower: charge it first." % (model, level.group(1)))
    return "%s, API %s" % (model, sdk)


def android_tools(c, engines):
    missing = [n for n in ["SDK", "NDK", "OpenJDK"] if not (engines / "AndroidPlayer" / n).is_dir()]
    if missing:
        raise Problem("Unity's folder has no %s. In Unity Hub: Installs, the gear of this version, Add modules, Android SDK & NDK Tools and OpenJDK. "
                      "Only if Unity's Settings, External Tools name others, go on without." % " and no ".join(missing))
    for clang in sorted((engines / "AndroidPlayer/NDK/toolchains/llvm/prebuilt").glob("*/bin/clang")):
        if "Bad CPU type" in c.read([clang, "--version"])[1]:
            raise Problem("the NDK of this Unity needs Rosetta: softwareupdate --install-rosetta --agree-to-license")
    return "SDK, NDK and OpenJDK"


def disk(a):
    folder = next(f for f in [a.work, *a.work.parents] if f.is_dir())
    free = shutil.disk_usage(folder).free / 1e9
    if free < 20:
        raise Unsure("%.0f GB free at %s. Two Unity projects and four builds may need more than that (nobody has measured it)." % (free, folder))
    return "%.0f GB free" % free


def folder(a):
    if not re.fullmatch(r"[\x21-\x7e]+", str(a.work)):
        raise Unsure("%s has a space or a letter that Android's tools may not take. Use: --work /Users/Shared/moonsharp-phone" % a.work)
    if any(a.work.is_relative_to(Path.home() / f) for f in ["Desktop", "Documents", "Library/Mobile Documents"]):
        raise Unsure("%s may be in iCloud, and then Xcode cannot sign the app. Use: --work ~/moonsharp-phone" % a.work)
    return str(a.work)


def doctor(a, c):
    """One line per thing that the other commands need, in the order in which they would miss it."""
    platforms = [a.only] if a.only else ["ios", "android"]
    count = {"OK": 0, "LOOK": 0, "FIX": 0}

    def check(name, look):
        try:
            state, value, text = "OK", look(), None
        except Unsure as e:
            state, value, text = "LOOK", None, str(e)
        except Problem as e:
            state, value, text = "FIX", None, str(e)
        count[state] += 1
        shown = value[0] if isinstance(value, tuple) else value
        say("%-5s %s: %s" % (state, name, " ".join((text or str(shown)).split())))
        return value

    editor = check("Unity", lambda: unity(a, platforms))
    engines = editor[2] if editor else None
    check("Unity licence", licence)
    for name, look in prepare_needs(a, c, platforms, engines):
        check(name, look)
    if "ios" in platforms:
        if check("Xcode", lambda: xcode(a, c)):
            check("Xcode's first start", lambda: first_launch(c))
            sdk = check("Xcode's iOS platform", lambda: ios_sdk(c))
            check("Signing team", lambda: team(a, c))
            check("Keychain", lambda: keychain(c))
            check("iPhone", lambda: iphone_ready(a, c, sdk))
        else:
            say("      Signing team, iPhone: not looked at, they need Xcode")
    if "android" in platforms:
        if engines:
            check("Unity's Android tools", lambda: android_tools(c, engines))
        # Without Unity, an adb on the PATH can still look for the phone.
        adb = check("adb", lambda: find_adb(c, engines or a.applications))
        if adb:
            check("Android phone", lambda: android_ready(a, c, adb))
        else:
            say("      Android phone: not looked at, it needs adb")
    check("Working folder", lambda: folder(a))
    check("Disk", lambda: disk(a))
    if count["FIX"]:
        say("\nDOCTOR: %d to fix, from the top. Then run phone.py doctor again." % count["FIX"])
        return 2
    say("\nDOCTOR: nothing to fix%s. Next: phone.py %s" % (
        ", %d to look at" % count["LOOK"] if count["LOOK"] else "", " and phone.py ".join(platforms)))
    return 0


def main():
    p = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    p.add_argument("command", choices=["doctor", "ios", "android", "prepare"])
    p.add_argument("--work", type=Path, default=Path.home() / "moonsharp-phone", help="the working folder (default: ~/moonsharp-phone)")
    p.add_argument("--unity", type=Path, help="the editor's folder (default: the newest in Unity Hub's folder, 6000.3 first)")
    p.add_argument("--only", choices=["ios", "android"], help="doctor and prepare: one platform")
    p.add_argument("--team", help="ios: the signing team's id (default: the one in the keychain)")
    p.add_argument("--app-id", help="the start of the app identifiers; .gcon and .gcoff are added")
    p.add_argument("--device", help="the phone's id, when several are connected")
    p.add_argument("--stripping", choices=["High", "Medium"], action="append", help="one level, with both collectors (default: High with the incremental one, Medium without)")
    p.add_argument("--gc", choices=["on", "off"], help="one build only, with or without the incremental collector")
    p.add_argument("--wait", type=float, default=15, help="minutes to wait for one app's result")
    p.add_argument("--stall", type=float, default=45, help=argparse.SUPPRESS)
    p.add_argument("--poll", type=float, default=3, help=argparse.SUPPRESS)
    p.add_argument("--applications", type=Path, default=Path("/Applications"), help=argparse.SUPPRESS)
    p.add_argument("--dry-run", action="store_true", help="print each command, run nothing")
    a = p.parse_args()
    if a.command == "doctor" and a.dry_run:
        p.error("doctor builds, installs and changes nothing; it has no --dry-run")
    a.work = a.work.resolve()
    c = Commands(a.dry_run)
    try:
        if a.command == "doctor":
            return doctor(a, c)
        if a.command == "prepare":
            prepare(a, c)
            return 0
        return build_and_run(a, c, a.command)
    except Problem as e:
        say("\nPROBLEM: " + str(e))
        return 2
    except OSError as e:
        say("\nPROBLEM: %s. %s" % (e, "Make room on the disk and run this again." if e.errno == errno.ENOSPC else "Send this line."))
        return 2


if __name__ == "__main__":
    sys.exit(main())
