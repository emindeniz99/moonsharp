#!/bin/bash
# queue.sh NAME:MODE...: IL2CPP builds, one after another, such as ms-a:inc luacs:plain. SKIPCPP=1 for a second mode.
# Lunil needs deeper brackets than clang allows by default (LuaHostJitStatistics.GetHashCode).
. /home/user/rivals/env.sh; cd $R
one() { case $1 in ms-a|ms-b|ms-b2) ./il2cpp.sh $1 MoonSharp $R/$1;; luacs) GEN=$R/lib/gen/Lua.SourceGenerator.dll ./il2cpp.sh luacs LuaCSharp $R/lib/luacs-ns21 $R/lib/luacs-dep;;
 nova) GEN=$R/lib/gen/WallstopStudios.NovaSharp.Interop.Generator.dll ./il2cpp.sh nova NovaSharp $R/lib/nova-ns21;;
 lunil) export CCC_OVERRIDE_OPTIONS='#+-fbracket-depth=1024'; MORE=$(ls $R/out/gen/*.g.cs) GEN=$R/lib/gen/Lunil.Hosting.Generators.dll ./il2cpp.sh lunil Lunil $R/lib/lunil-ns21 $R/lib/lunil-dep;; esac; }
for x in "$@"; do MODES=${x#*:} one ${x%:*} 2>&1 | grep --line-buffered -v 'cp: warning'; done; echo QUEUE DONE
