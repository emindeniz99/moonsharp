#!/bin/bash
# il2cpp.sh NAME ENGINE FOLDER...: the benchmark program as an IL2CPP x64 program, in four link orders, with Unity's default
# incremental collector (inc) and without (plain). OUT: out/il2cpp/NAME/{inc,plain}/app-{0..3}.
# ENGINE MoonSharp: FOLDER is a worktree of the fork, whose sources are compiled as the Unity package is.
# Another ENGINE: FOLDER... hold its netstandard2.1 DLLs and what they need; GEN is its source generator.
# MORE: further C# files (for Lunil the output of its generator, which Unity's compiler does not load: its docs/unity-hosting says so).
# STAGE=cpp stops after il2cpp; SKIPCPP=1 uses the C++ of the last call. Unity's compiler, linker, il2cpp and flags are those of UnityLocal/unity-il2cpp.sh.
set -euo pipefail
. /home/user/rivals/env.sh; D=/home/user/unity-ref/u6000/opt/unity/Editor/Data; export ARCH=x64 JOBS=${JOBS:-2}
n=$1; e=$2; shift 2; B=$R/out/il2cpp/$n; T=$R/ms-b/src/DevTools/Research/UnityLocal; S=$R/report/src; O=$B/out
mkdir -p $B/plain $B/inc $O
if [ "${SKIPCPP:-}" = 1 ] && [ -d $O/cpp ]; then echo "$n: the C++ of the last call"
elif [ $e = MoonSharp ]; then
  printf '%s\n' $S/Main.cs $S/Host.MoonSharp.cs > $B/files.rsp
  (cd $1 && tools/upm/stage-local-package.sh > $B/stage.log 2>&1)
  # Only the C++ is wanted from this script: PATH finds a python3 that writes an empty program instead of calling build.py.
  mkdir -p $B/bin; printf '#!/bin/sh\ncase "$1" in *build.py) mkdir -p "$4"; printf "#!/bin/sh\\n" > "$4/app"; chmod +x "$4/app"; exit 0;; esac\nexec /usr/bin/env -i PATH=/usr/bin:/bin python3 "$@"\n' > $B/bin/python3; chmod +x $B/bin/python3
  PATH=$B/bin:$PATH taskset -c ${CPUS:-0-2} $1/src/DevTools/Research/UnityLocal/unity-il2cpp.sh $D $O @$B/files.rsp > $B/build.log 2>&1
else
  I=$O/in; rm -rf $I $O/linked $O/cpp; mkdir -p $I
  for f in "$@"; do cp $f/*.dll $I/; done; roots=$(cd $I && ls *.dll)
  cp -n $D/MonoBleedingEdge/lib/mono/unityaot-linux/*.dll $D/MonoBleedingEdge/lib/mono/unityaot-linux/Facades/*.dll $I/
  # compile against Unity's netstandard 2.1 and the engine's DLLs, as an assembly of a project does
  dotnet $D/DotNetSdkRoslyn/csc.dll -nologo -noconfig -nostdlib -langversion:9.0 -optimize+ -warn:0 -nowarn:CS0436 \
    "-define:UNITY_5_3_OR_NEWER;UNITY_2021_3_OR_NEWER;UNITY_6000_0_OR_NEWER;UNITY_STANDALONE;UNITY_STANDALONE_LINUX;ENABLE_IL2CPP;NETSTANDARD;NETSTANDARD2_1" \
    "-r:$D/NetStandard/ref/2.1.0/netstandard.dll" $(find $D/NetStandard/compat/2.1.0/shims -name '*.dll' | sed 's/^/-r:/') \
    $(for r in $roots; do echo -r:$I/$r; done) -analyzer:$GEN -target:exe -out:$I/app.exe $S/Main.cs $S/Host.$e.cs ${MORE:-} > $B/csc.log 2>&1 || { cat $B/csc.log | head; exit 1; }
  echo '<linker><assembly fullname="app" preserve="all"/></linker>' > $O/app.xml
  args=(--out=$O/linked --search-directory=$I --include-directory=$I --dotnetruntime=il2cpp --dotnetprofile=unityaot-linux --use-editor-options --rule-set=Minimal --platform=Linux --architecture=x64 --include-link-xml=$O/app.xml)
  for r in app.exe $roots; do args+=(--include-unity-root-assembly=$I/$r); done
  if $D/il2cpp/build/deploy/UnityLinker --help | grep -q -- --allowed-assembly; then for d in $I/*; do args+=(--allowed-assembly=$d); done; fi
  taskset -c ${CPUS:-0-2} $D/il2cpp/build/deploy/UnityLinker "${args[@]}" > $O/link.log 2>&1 || { echo "$n link failed"; tail -20 $O/link.log; exit 1; }
  mkdir -p $O/build
  taskset -c ${CPUS:-0-2} $D/il2cpp/build/deploy/il2cpp --convert-to-cpp --directory=$O/linked --generatedcppdir=$O/cpp --data-folder=$O/build/Data \
    --dotnetprofile=unityaot-linux --platform=Linux --architecture=x64 --emit-null-checks --enable-array-bounds-check > $O/build.log 2>&1 || { echo "$n il2cpp failed"; tail -20 $O/build.log; exit 1; }
fi
echo "$n: C++ written $(date +%T)"; [ "${STAGE:-}" = cpp ] && exit 0
for m in ${MODES:-inc plain}; do
  rm -rf $B/$m/Data; cp -r $O/build/Data $B/$m/; mkdir -p $B/tmp-$m
  for o in ${ORDERS:-0 1 2 3}; do MODE=$m ORDER=$o taskset -c ${CPUS:-0-2} python3 $R/report/build-mode.py $T/il2cpp/build.py $D/il2cpp $O/cpp $B/tmp-$m x64 > $B/$m.log 2>&1 || { echo "$n $m failed"; grep -m5 error: $B/$m.log; exit 1; }; cp $B/tmp-$m/app $B/$m/app-$o; done
  echo "$n $m built $(date +%T)"
done
