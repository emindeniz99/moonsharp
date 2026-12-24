#!/usr/bin/env python3
"""The phone test: prepare, build, install, run and fetch the result (PHONE.md).

    python3 src/Unity/PhoneTest/phone.py prepare
    python3 src/Unity/PhoneTest/phone.py ios
    python3 src/Unity/PhoneTest/phone.py android

prepare   stages the Unity package (tools/upm/stage-local-package.sh) and makes a
          Unity project per platform in --work, with the app of Assets, the
          conformance corpus and the game programs. It replaces its own old
          projects.
ios       builds the app with IL2CPP in release mode twice, with High and with
android   Medium stripping, installs both on the connected phone, starts them,
          waits for the result file and prints it. Results stay in WORK/results.

Everything that can be missing ends the command with one line that says what to
do. --dry-run prints each command without running it and needs nothing.
"""
import argparse
import json
import os
from pathlib import Path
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


class Commands:
    """Runs the outside programs; with dry it only prints them."""

    def __init__(self, dry):
        self.dry = dry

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
        log.parent.mkdir(parents=True, exist_ok=True)
        with open(log, "wb") as out:
            proc = subprocess.Popen([str(c) for c in cmd], stdout=out, stderr=subprocess.STDOUT, stdin=subprocess.DEVNULL,
                                    env=dict(os.environ, **(env or {})), cwd=cwd, start_new_session=True)
            try:
                return proc.wait(timeout=timeout)
            except subprocess.TimeoutExpired:
                raise Problem("%s took longer than %d minutes. See %s" % (cmd[0], timeout // 60, log))
            finally:
                if proc.poll() is None:
                    os.killpg(proc.pid, signal.SIGKILL)
                    proc.wait()

    def read(self, cmd, timeout=60, dry_value=""):
        """(exit code, output) of a short command."""
        if self.dry:
            self.show(cmd)
            return 0, dry_value
        try:
            r = subprocess.run([str(c) for c in cmd], stdout=subprocess.PIPE, stderr=subprocess.STDOUT, stdin=subprocess.DEVNULL,
                               timeout=timeout, text=True, errors="replace")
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
        found = editors([Path("/Applications/Unity/Hub/Editor"), Path.home() / "Unity/Hub/Editor"])
        if not found:
            raise Problem("No Unity editor found in /Applications/Unity/Hub/Editor. Install Unity 6000.3 with Unity Hub, "
                          "or give its folder with --unity.")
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
            return version, exe if exe.exists() else home / "Editor/Unity", engines(home)
    names = [MODULES[p][1] for p in platforms if not (engines(good[order[0]]) / MODULES[p][0]).is_dir()]
    raise Problem("Unity %s has no %s. In Unity Hub: Installs, the gear of this version, Add modules.%s"
                  % (order[0], " and no ".join(names),
                     "\nTo test one platform only: phone.py prepare --only ios (or android)" if len(platforms) > 1 else ""))


UNITY_ERRORS = [
    (r"No valid Unity Editor license|com\.unity\.editor\.headless|License is not active|Access token is unavailable",
     "Unity has no active licence. Open Unity Hub, sign in, and check Settings, Licenses."),
    (r"another Unity instance is running with this project", "the project is open in another Unity. Close it."),
    (r"Android SDK not found|Unable to locate Android SDK|Android NDK not found|JDK not found|Unable to list target platforms",
     "Unity has no Android SDK, NDK or JDK. In Unity Hub: Installs, the gear of this version, Add modules, "
     "Android SDK & NDK Tools and OpenJDK."),
    (r"No space left on device", "the disk is full."),
]


# ---------------------------------------------------------------- prepare

FIXTURES = REPO / "src/Hosting/fixtures"


def scripts():
    """{path below Assets/Resources: file}: what the app reads as text assets."""
    found = {}
    for file in sorted(FIXTURES.glob("*.suite.json")) + sorted(FIXTURES.glob("scripts/*.lua")):
        found["phone/%s.txt" % file.relative_to(FIXTURES).as_posix()] = file
    found["phone/ops.lua.txt"] = REPO / "src/DevTools/Research/VmLoops/ops.lua"
    return found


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
    (project / "ProjectSettings").mkdir()
    (project / "ProjectSettings/ProjectVersion.txt").write_text("m_EditorVersion: %s\n" % version)


def prepare(a, c):
    platforms = [a.only] if a.only else ["ios", "android"]
    version, _, engines = unity(a, platforms)
    say("Unity " + version)
    if not c.dry:
        for tool, advice in [("dotnet", "the .NET SDK builds the source generator. brew install mise, then in this folder: mise trust && "
                              "mise install dotnet, and start this with mise exec -- in front"), ("rsync", "brew install rsync")]:
            if not shutil.which(tool):
                raise Problem("%s is missing: %s" % (tool, advice))
        for p in platforms:
            if (a.work / p).exists() and not (a.work / p / "phone.json").is_file():
                raise Problem("%s exists and is not a project of phone.py. Move it away, or use --work DIR." % (a.work / p))
    say("Staging the Unity package")
    log = a.work / "logs/package.log"
    if c.run(["bash", REPO / "tools/upm/stage-local-package.sh"], log, 1200):
        raise explain(log, [(r"NETSDK1045|does not support targeting", "the .NET SDK is too old: mise install dotnet")], "stage-local-package.sh")
    for p in platforms:
        project = a.work / p
        say("Making the Unity project %s" % project)
        if c.dry:
            continue
        if project.exists():
            shutil.rmtree(project)
        make_project(project, version)
        (project / "phone.json").write_text(json.dumps({"unity": version, "editor": str(engines)}) + "\n")
    say("PREPARED: %s. Next: connect the phone, then phone.py %s" % (a.work, " and phone.py ".join(platforms)))


# ---------------------------------------------------------------- iPhone

def xcode(c):
    if c.dry:
        return
    if not shutil.which("xcrun") or not shutil.which("xcodebuild"):
        raise Problem("Xcode is missing. iOS needs a Mac with Xcode 15 or newer from the App Store.")
    code, text = c.read(["xcodebuild", "-version"])
    if code:
        if "license" in text:
            raise Problem("Xcode's licence is not accepted: sudo xcodebuild -license accept")
        raise Problem("Xcode is not selected: sudo xcode-select -s /Applications/Xcode.app\n" + text.strip())
    found = re.search(r"Xcode (\d+)", text)
    if found and int(found.group(1)) < 15:
        raise Problem("Xcode %s is too old: xcrun devicectl needs Xcode 15 or newer." % found.group(1))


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


class Iphone:

    def __init__(self, a, c):
        self.c, self.a = c, a
        xcode(c)
        self.team = team(a, c)
        if c.dry:
            c.show(["xcrun", "devicectl", "list", "devices", "--json-output", "FILE"])
            self.id = "DEVICE-ID"
            return
        listed = self.json(["list", "devices"])
        ready, problems = [], []
        for d in listed.get("result", {}).get("devices", []):
            hardware, connection, properties = d.get("hardwareProperties", {}), d.get("connectionProperties", {}), d.get("deviceProperties", {})
            if hardware.get("platform") != "iOS" or hardware.get("reality", "physical") != "physical":
                continue
            label = properties.get("name", "") or hardware.get("marketingName", "")
            udid = hardware.get("udid") or d["identifier"]
            if a.device and a.device not in (udid, label):
                continue
            if connection.get("pairingState") != "paired":
                problems.append("%s does not trust this Mac. Unlock it, connect it by cable and tap Trust." % label)
            elif connection.get("tunnelState") == "unavailable":
                problems.append("%s is known but not connected. Connect it by cable and unlock it." % label)
            elif properties.get("developerModeStatus") == "disabled":
                problems.append("%s has Developer Mode off. On the phone: Settings, Privacy & Security, Developer Mode, on; it restarts." % label)
            else:
                ready.append((udid, label))
        if not ready:
            raise Problem("\n".join(problems) or "No iPhone found. Connect it by cable, unlock it and tap Trust.")
        self.id, self.label = choose(ready, a.device, "iPhone")
        say("iPhone: " + self.label)

    def json(self, args):
        with tempfile.TemporaryDirectory() as folder:
            file = Path(folder) / "out.json"
            code, text = self.c.read(["xcrun", "devicectl", *args, "--json-output", file], 120)
            if not file.is_file():
                raise Problem("xcrun devicectl %s failed:\n%s" % (" ".join(args[:2]), text.strip()))
            return json.loads(file.read_text(encoding="utf-8"))

    def app_id(self, level):
        # An identifier belongs to the first team that registers it, so the team is a part of it.
        return "%s.%s" % (self.a.app_id or "org.moonsharp.phone." + self.team.lower(), level.lower())

    method, target, built = "MoonSharp.PhoneTest.PhoneBuild.Ios", "iOS", "ios"

    def install(self, level, out):
        derived, log = out / "DerivedData", self.a.work / "logs" / ("xcodebuild-%s.log" % level.lower())
        say("Compiling and signing with Xcode")
        if self.c.run(["xcodebuild", "-project", out / self.built / "Unity-iPhone.xcodeproj", "-scheme", "Unity-iPhone", "-configuration", "Release",
                       "-destination", "id=" + self.id, "-derivedDataPath", derived, "-allowProvisioningUpdates", "CODE_SIGN_STYLE=Automatic",
                       "DEVELOPMENT_TEAM=" + self.team, "build"], log, 3600):
            raise explain(log, [
                (r"No Account for Team|No Accounts?:|Unable to log in|session has expired", "Xcode is not signed in for team %s. In Xcode: Settings, "
                 "Accounts, add your Apple ID or sign in again." % self.team),
                (r"maximum (number of )?App IDs?|maximum number of apps", "a free Apple ID may make 10 app identifiers in 7 days. Use "
                 "--stripping High, or the identifier of an app you already have with --app-id."),
                (r"cannot be registered to your development team|identifier .* is not available", "the app identifier %s belongs to another team. "
                 "Choose your own prefix: --app-id com.yourname.moonsharp" % self.app_id(level)),
                (r"device is not registered|doesn't include the currently selected device", "the phone is not in the team's device list. A paid "
                 "team's admin must add it, or use your own Apple ID with --team."),
                (r"No profiles for|requires a provisioning profile", "Xcode has no provisioning profile. Open %s once in Xcode and choose your team "
                 "in Signing & Capabilities." % (out / self.built / "Unity-iPhone.xcodeproj")),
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
        self.bundle = apps[0].name
        code, text = self.c.read(["xcrun", "devicectl", "device", "install", "app", "--device", self.id, apps[0]], 600)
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
            return "On the phone: Settings, General, VPN & Device Management, your Apple ID, Trust."
        if re.search(r"[Ll]ocked", text):
            return "Unlock the phone."
        return "The app does not start. Unlock the phone, or open the app by hand. devicectl says: " + text.strip()[-600:]

    def alive(self, app):
        """Whether the app's process exists, or None when devicectl does not say."""
        try:
            running = self.json(["device", "info", "processes", "--device", self.id])["result"]["runningProcesses"]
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

class Android:

    def __init__(self, a, c, engines):
        self.c, self.a = c, a
        adb = engines / "AndroidPlayer/SDK/platform-tools/adb"
        home = os.environ.get("ANDROID_HOME") or os.environ.get("ANDROID_SDK_ROOT")
        choices = [adb] + ([Path(home) / "platform-tools/adb"] if home else []) + ([Path(shutil.which("adb"))] if shutil.which("adb") else [])
        self.adb = adb if c.dry else next((f for f in choices if f.is_file()), None)
        if self.adb is None:
            raise Problem("No adb. In Unity Hub: Installs, the gear of this version, Add modules, Android SDK & NDK Tools. "
                          "Or: brew install --cask android-platform-tools")
        code, text = c.read([self.adb, "devices", "-l"])
        if c.dry:
            self.id = "SERIAL"
            return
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
                          "Developer options, USB debugging, on. Connect it by cable and tap Allow."
                          + ("" if code == 0 else "\nadb says: " + text.strip()))
        self.id, model = choose(ready, a.device, "Android phone")
        abis, sdk = (self.shell("getprop", p).strip() for p in ["ro.product.cpu.abilist", "ro.build.version.sdk"])
        if "arm64-v8a" not in abis:
            raise Problem("%s has no arm64-v8a processor mode (it has %s)." % (model, abis))
        if sdk.isdigit() and int(sdk) < 26:
            raise Problem("%s has Android API %s; this app needs 26 (Android 8) or newer." % (model, sdk))
        say("Android phone: %s, API %s" % (model, sdk))

    def shell(self, *args, timeout=60):
        return self.c.read([self.adb, "-s", self.id, "shell", *args], timeout)[1]

    def app_id(self, level):
        return "%s.%s" % (self.a.app_id or "org.moonsharp.phone", level.lower())

    method, target, built = "MoonSharp.PhoneTest.PhoneBuild.Android", "Android", "phone.apk"

    def install(self, level, out):
        apk = out / self.built
        install = [self.adb, "-s", self.id, "install", "-r", apk]
        code, text = self.c.read(install, 600)
        if "INSTALL_FAILED_UPDATE_INCOMPATIBLE" in text or "INSTALL_FAILED_VERSION_DOWNGRADE" in text:
            # An app of the same test, built on another machine.
            self.c.read([self.adb, "-s", self.id, "uninstall", self.app_id(level)], 120)
            code, text = self.c.read(install, 600)
        if code:
            if "USER_RESTRICTED" in text:
                raise Problem("The phone refused the app. Turn on Install via USB in Developer options, and tap Install when the phone asks.")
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
                say("The app runs. Leave the phone unlocked; it takes about a minute.")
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
    raise Problem("No finished result; the app ended %d times. Last lines:\n%s\nPhotograph the phone's screen."
                  % (crashes, "\n".join(text.splitlines()[-5:]) or "(none)"))


def build_and_run(a, c, platform):
    project = a.work / platform
    state = {"unity": ""}
    if not c.dry:
        if not (project / "phone.json").is_file():
            raise Problem("Nothing is prepared in %s. Run first: phone.py prepare" % project)
        state = json.loads((project / "phone.json").read_text())
    if a.unity is None and state.get("editor"):
        a.unity = editor_home(Path(state["editor"]))
    version, exe, engines = unity(a, [platform])
    if state["unity"] and version != state["unity"]:
        raise Problem("The project was prepared for Unity %s, and this command found %s. Run phone.py prepare again." % (state["unity"], version))
    # The phone first: a missing one shows before the long build.
    phone = Iphone(a, c) if platform == "ios" else Android(a, c, engines)
    results, failed = [], False
    for level in a.stripping:
        out = a.work / "builds" / platform / level.lower()
        build = "%s-%s-%s" % (platform, level.lower(), time.strftime("%Y%m%d-%H%M%S"))
        app = phone.app_id(level)
        say("\nBuilding %s with %s stripping in Unity %s (the longest step)" % (platform, level, version))
        if not c.dry:
            shutil.rmtree(out, ignore_errors=True)
            out.mkdir(parents=True)
            (project / "Assets/Resources/phone-build.txt").write_text("%s\n%s\n" % (build, level))
        env = {"MOONSHARP_PHONE_OUTPUT": str(out / phone.built), "MOONSHARP_PHONE_STRIPPING": level, "MOONSHARP_PHONE_APP_ID": app,
               "MOONSHARP_PHONE_PRODUCT": "MoonSharp " + level}
        log = a.work / "logs" / ("unity-%s-%s.log" % (platform, level.lower()))
        cmd = [exe, "-batchmode", "-quit", "-projectPath", project, "-buildTarget", phone.target, "-executeMethod", phone.method, "-logFile", "-"]
        code = c.run(cmd, log, 5400, env)
        if code or not c.dry and "MOONSHARP_PHONE_BUILD_PASS" not in log.read_text(encoding="utf-8", errors="replace"):
            raise explain(log, UNITY_ERRORS, "The Unity build")
        phone.install(level, out)
        if c.dry:
            phone.start(app)
            phone.fetch(app)
            continue
        text = follow(phone, app, build, a)
        file = a.work / "results" / (build + ".txt")
        file.parent.mkdir(parents=True, exist_ok=True)
        file.write_text(text, encoding="utf-8")
        shown = [l for l in text.splitlines() if l.strip() and not l.startswith(("RUNNING ", "MOONSHARP_PHONE_BUILD"))]
        say("\n".join(shown))
        results.append((shown[-1], file))
        failed = failed or not shown[-1].startswith("MOONSHARP_PHONE_RESULT PASS")
    if c.dry:
        return 0
    say("\nSend these files (or photograph the phone):")
    for line, file in results:
        say("%s\n  %s" % (line, file))
    return 1 if failed else 0


def main():
    p = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    p.add_argument("command", choices=["prepare", "ios", "android"])
    p.add_argument("--work", type=Path, default=REPO.parent / "moonsharp-phone", help="the working folder (default: moonsharp-phone next to the repository)")
    p.add_argument("--unity", type=Path, help="the editor's folder (default: the newest in Unity Hub's folder, 6000.3 first)")
    p.add_argument("--only", choices=["ios", "android"], help="prepare: one platform")
    p.add_argument("--team", help="ios: the signing team's id (default: the one in the keychain)")
    p.add_argument("--app-id", help="the start of the app identifiers; the stripping level is added")
    p.add_argument("--device", help="the phone's id, when several are connected")
    p.add_argument("--stripping", choices=["High", "Medium"], action="append", help="one level only (default: High, then Medium)")
    p.add_argument("--wait", type=float, default=15, help="minutes to wait for one app's result")
    p.add_argument("--stall", type=float, default=45, help=argparse.SUPPRESS)
    p.add_argument("--poll", type=float, default=3, help=argparse.SUPPRESS)
    p.add_argument("--dry-run", action="store_true", help="print each command, run nothing")
    a = p.parse_args()
    a.work = a.work.resolve()
    a.stripping = a.stripping or ["High", "Medium"]
    c = Commands(a.dry_run)
    try:
        if a.command == "prepare":
            prepare(a, c)
            return 0
        return build_and_run(a, c, a.command)
    except Problem as e:
        say("\nPROBLEM: " + str(e))
        return 2


if __name__ == "__main__":
    sys.exit(main())
