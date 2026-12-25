#!/usr/bin/env python3
"""Compile il2cpp's C++ and libil2cpp with clang, for x64 or ARM64. unity-il2cpp.sh calls it when ARCH is set.

    build.py IL2CPP_DIR CPP_DIR OUT {x64|arm64} [CROSS_ROOT]

IL2CPP_DIR: Unity's Editor/Data/il2cpp. CPP_DIR: what `il2cpp --convert-to-cpp` wrote. The program is OUT/app.
CROSS_ROOT, for arm64: a folder with the unpacked Debian packages for the arm64 cross compiler (README.md).
The flags are those that Unity 6000.0.85f1 gives clang for a Release build on Linux x64. The editor has no baselib
for ARM64 Linux, so Baselib.cpp stands in for it there. Needs ninja, clang, lld; ccache keeps
libil2cpp from being compiled again in another folder.
"""
import os
from pathlib import Path
import shutil
import subprocess
import sys

here = Path(__file__).resolve().parent
il2cpp, cpp, out = (Path(p).resolve() for p in sys.argv[1:4])
arch = sys.argv[4]
lib = il2cpp / "libil2cpp"
gc = il2cpp / "external/bdwgc"

if arch == "arm64":
    root = Path(sys.argv[5]).resolve()
    machine = "--target=aarch64-linux-gnu --gcc-toolchain=%s/usr --sysroot=%s" % (root, root)
else:
    machine = "--target=x86_64-linux-gnu -msse2 -mcx16"

common = ("-w -fvisibility=hidden " + os.environ.get("OPT", "-O3") + " -fPIC -fno-strict-overflow -ffunction-sections -fdata-sections -fmessage-length=0 "
          # libil2cpp has functions without code (ResolveType). At no size they share the address of the next function and can
          # hide its unwind entry: an exception through that one ends the process. A call of one stops the program.
          "-mllvm -trap-unreachable "
          "-pthread -D_FILE_OFFSET_BITS=64 -DNDEBUG -D_GNU_SOURCE -DLINUX -D__STDC_FORMAT_MACROS ") + machine
runtime = ("-fexceptions -DBASELIB_INLINE_NAMESPACE=il2cpp_baselib -DIL2CPP_MONO_DEBUGGER_DISABLED -DRUNTIME_IL2CPP "
           + " ".join("-I%s" % d for d in (lib / "pch", lib, il2cpp / "external/baselib/Include",
                                           il2cpp / "external/baselib/Platforms/Linux/Include",
                                           lib / "os/ClassLibraryPAL/brotli/include")))
flags = {
    "generated": "-DHAVE_BDWGC_GC -I%s %s" % (cpp, runtime),
    "libil2cpp": "-DGC_NOT_DLL -DIL2CPP_DEFAULT_DATA_DIR_PATH=Data -I%s/include %s" % (gc, runtime),
    "gc": "-fexceptions -DGC_NOT_DLL -DHAVE_BOEHM_GC -DDEFAULT_GC_NAME=\\\"BDWGC\\\" -DALL_INTERIOR_POINTERS=1 "
          "-DGC_GCJ_SUPPORT=1 -DJAVA_FINALIZATION=1 -DNO_EXECUTE_PERMISSION=1 -DGC_NO_THREADS_DISCOVERY=1 "
          "-DIGNORE_DYNAMIC_LOADING=1 -DGC_DONT_REGISTER_MAIN_STATIC_DATA=1 -DGC_VERSION_MAJOR=7 -DGC_VERSION_MINOR=7 "
          "-DGC_VERSION_MICRO=0 -DGC_THREADS=1 -DUSE_MMAP=1 -DUSE_MUNMAP=1 -I%s/libatomic_ops/src -I%s/include" % (gc, gc),
    "zlib": "",
}
sources = {
    "generated": sorted(cpp.glob("*.cpp")) + sorted(cpp.glob("*.c")),
    "libil2cpp": sorted(f for s in ("*.cpp", "*.c") for f in lib.rglob(s) if "pch" not in f.parts)
                 + ([here / "Baselib.cpp"] if arch == "arm64" else []),
    "gc": [gc / "extra/gc.c", gc / "extra/krait_signal_handler.c"],
    "zlib": sorted((il2cpp / "external/zlib").glob("*.c")),
}

if os.environ.get("INCREMENTAL"):  # the time slice of the incremental collector in ms
    common += " -DIL2CPP_ENABLE_WRITE_BARRIERS=1 -DIL2CPP_INCREMENTAL_TIME_SLICE=" + os.environ["INCREMENTAL"]

wrap = ""
if os.environ.get("GC_CHECK"):  # GcCheck.cpp says what it does
    common += " -DIL2CPP_ENABLE_STRICT_WRITE_BARRIERS=1"
    sources["libil2cpp"].append(here / "GcCheck.cpp")
    wrap = " ".join("-Wl,--wrap=GC_" + f for f in ("end_stubborn_change", "malloc", "malloc_uncollectable", "gcj_malloc",
                                                   "gcj_vector_malloc", "set_on_collection_event"))

if os.environ.get("CAST_CHECK"):  # CastCheck.cpp says what it does
    flags["generated"] += " -fsanitize=float-cast-overflow"
    sources["libil2cpp"].append(here / "CastCheck.cpp")

objects = out / "obj"
order = os.environ.get("ORDER", "0")  # a number: the functions in another order (README.md, "Comparing two builds")
shuffle = "-Wl,--shuffle-sections=il2cpp=%s -Wl,--shuffle-sections=.text*=%s" % (order, order) if order != "0" else ""
baselib = "" if arch == "arm64" else il2cpp / "build/baselib/release_linux64/baselib.a"
lines = ["launcher = %s" % (shutil.which("ccache") or ""),
         "rule cc\n  command = $launcher clang -c -MD -MF $out.d $flags $in -o $out\n  depfile = $out.d\n  deps = gcc",
         "rule cxx\n  command = $launcher clang++ -std=c++17 -fno-rtti -c -MD -MF $out.d $flags $in -o $out\n  depfile = $out.d\n  deps = gcc",
         "rule link\n  command = clang++ %s -rdynamic -fuse-ld=lld %s %s -pie -pthread -Wl,--gc-sections -Wl,--no-undefined "
         "-Wl,--exclude-libs,ALL @$out.rsp %s -ldl -lm -lrt -o $out\n  rspfile = $out.rsp\n  rspfile_content = $in" % (machine, shuffle, wrap, baselib)]
built = []
for kind, files in sources.items():
    for f in files:
        name = str(f.relative_to(il2cpp) if il2cpp in f.parents else Path(kind) / f.name).replace(" ", "_")
        obj = objects / (name + ".o")
        built.append(str(obj))
        lines.append("build %s: %s %s\n  flags = %s %s" % (obj, "cc" if f.suffix == ".c" else "cxx", str(f).replace(" ", "$ "), common, flags[kind]))
lines.append("build %s: link %s" % (out / "app", " ".join(built)))
lines.append("default %s" % (out / "app"))
objects.mkdir(parents=True, exist_ok=True)
(out / "build.ninja").write_text("\n".join(lines) + "\n")
sys.exit(subprocess.run(["ninja", "-C", str(out), "-j", os.environ.get("JOBS", "2")]).returncode)
