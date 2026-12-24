#!/usr/bin/env python3
"""UnityLocal/il2cpp/build.py with one more choice: MODE=inc compiles with the write barriers of Unity's incremental collector
(its default), MODE=plain without.

    MODE=inc|plain build-mode.py PATH_OF_build.py ITS ARGUMENTS...
"""
import os
import sys

path = sys.argv[1]
text = open(path).read()
extra = "-DIL2CPP_ENABLE_WRITE_BARRIERS=1 -DIL2CPP_INCREMENTAL_TIME_SLICE=3 " if os.environ["MODE"] == "inc" else ""
mark = "-D__STDC_FORMAT_MACROS "
assert text.count(mark) == 1
sys.argv = sys.argv[1:]
exec(compile(text.replace(mark, mark + extra), path, "exec"), {"__file__": path, "__name__": "__main__"})
