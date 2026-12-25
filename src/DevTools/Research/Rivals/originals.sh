#!/usr/bin/env bash
# originals.sh build|run: MoonSharp of this repository beside the original MoonSharp and the released Lua-CSharp, as IL2CPP programs.
#   build: downloads the NuGet packages (checked against a hash) and makes $WORK/bin/{ours,ms200,msmaster,luacs}/app-{0..3}, four link orders each
#   run ROUNDS: all of them in turn on one core, into $WORK/res; originals-table.py makes the table
# Environment: WORK, a folder; UNITY, Unity 6000.0's Editor/Data; JOBS; CPU, the core of the runs (3); COLUMNS, some of the columns.
# Nothing in WORK may be published: it holds Unity's code. ours is this worktree, msmaster its ancestor fbd03678, the last commit of upstream.
# The compiler, linker, il2cpp and flags are those of UnityLocal/unity-il2cpp.sh: stripping Minimal, incremental collector on.
set -euo pipefail
here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"; repo="$(cd "$here/../../../.." && pwd)"; local_il2cpp="$here/../UnityLocal"
: "${WORK:?}" "${UNITY:?}"; mkdir -p "$WORK"; cd "$WORK"
export ARCH=x64 INCREMENTAL=3 RULE_SET=Minimal JOBS="${JOBS:-4}"
defines="UNITY_5_3_OR_NEWER;UNITY_2021_3_OR_NEWER;UNITY_2022_1_OR_NEWER;UNITY_6000_0_OR_NEWER;UNITY_STANDALONE;UNITY_STANDALONE_LINUX;ENABLE_IL2CPP;NETSTANDARD;NETSTANDARD2_1"

package() { # name, version, sha256
  [ -d "nuget/$1" ] && return
  mkdir -p nuget; curl -sSfo "nuget/$1.zip" "https://api.nuget.org/v3-flatcontainer/$1/$2/$1.$2.nupkg"
  echo "$3  nuget/$1.zip" | sha256sum -c --quiet
  python3 -I -c 'import sys, zipfile; zipfile.ZipFile(sys.argv[1]).extractall(sys.argv[2])' "nuget/$1.zip" "nuget/$1"
}

csc() { # folder with the DLLs, then the arguments
  local dlls="$1"; shift
  # shellcheck disable=SC2046 # one argument per reference
  dotnet "$UNITY/DotNetSdkRoslyn/csc.dll" -nologo -noconfig -nostdlib -langversion:9.0 -optimize+ -warn:0 -nowarn:CS0436 "-define:$defines" \
    "-r:$UNITY/NetStandard/ref/2.1.0/netstandard.dll" $(find "$UNITY/NetStandard/compat/2.1.0/shims" "$dlls" -name '*.dll' | sed 's/^/-r:/') "$@"
}

orders() { # name, folder of unity-il2cpp.sh
  local order
  mkdir -p "bin/$1"; rm -rf "bin/$1/Data"; cp -r "$2/build/Data" "bin/$1/"
  for order in 0 1 2 3; do
    ORDER=$order python3 "$local_il2cpp/il2cpp/build.py" "$UNITY/il2cpp" "$2/cpp" "$2/build" x64 > "$2/build.log" 2>&1 || { grep -m 5 error: "$2/build.log"; return 1; }
    cp "$2/build/app" "bin/$1/app-$order"
  done
  echo "$1: built"
}

foreign() { # name, host file or "", folder with the DLLs of the engine, arguments for csc; MAIN, a program in place of Main.cs
  local name="$1" host="$2" dlls="$3" out="$WORK/out-$1" roots dll args; shift 3
  rm -rf "$out"; mkdir -p "$out/in" "$out/build"
  cp "$dlls"/*.dll "$out/in/"; roots="$(cd "$out/in" && ls ./*.dll)"
  csc "$dlls" -target:exe "-out:$out/in/app.exe" "${MAIN-$here/src/Main.cs}" ${host:+"$here/src/$host"} "$@"
  cp -n "$UNITY"/MonoBleedingEdge/lib/mono/unityaot-linux/*.dll "$UNITY"/MonoBleedingEdge/lib/mono/unityaot-linux/Facades/*.dll "$out/in/"
  echo '<linker><assembly fullname="app" preserve="all"/></linker>' > "$out/app.xml"
  args=(--out="$out/linked" --search-directory="$out/in" --include-directory="$out/in" --dotnetruntime=il2cpp --dotnetprofile=unityaot-linux
    --use-editor-options --rule-set=$RULE_SET --platform=Linux --architecture=x64 --include-link-xml="$out/app.xml")
  for dll in app.exe $roots; do args+=(--include-unity-root-assembly="$out/in/$dll"); done
  for dll in "$out"/in/*; do args+=(--allowed-assembly="$dll"); done
  "$UNITY/il2cpp/build/deploy/UnityLinker" "${args[@]}" > "$out/link.log" 2>&1 || { tail -20 "$out/link.log"; return 1; }
  "$UNITY/il2cpp/build/deploy/il2cpp" --convert-to-cpp --directory="$out/linked" --generatedcppdir="$out/cpp" --data-folder="$out/build/Data" \
    --dotnetprofile=unityaot-linux --platform=Linux --architecture=x64 --emit-null-checks --enable-array-bounds-check > "$out/il2cpp.log" 2>&1 ||
    { tail -20 "$out/il2cpp.log"; return 1; }
  orders "$name" "$out"
}

build_ours() {
  "$repo/tools/upm/stage-local-package.sh" > stage.log 2>&1
  printf '%s\n' "$here/src/Main.cs" "$here/src/Host.MoonSharp.cs" > ours.rsp
  DEFINES="UNITY_2022_1_OR_NEWER;UNITY_6000_0_OR_NEWER" "$local_il2cpp/unity-il2cpp.sh" "$UNITY" out-ours "@$WORK/ours.rsp" > ours.log 2>&1 || { tail -5 ours.log; return 1; }
  orders ours "$WORK/out-ours"
}

build_ms200() {
  package moonsharp 2.0.0 6be871a1c30b36503900737d0b2c5c769942286a6e865d96a2a6912ca45ae060
  foreign ms200 Host.Original.cs nuget/moonsharp/lib/netstandard1.6
}

build_msmaster() { # its sources, compiled as Unity compiles them
  rm -rf msmaster-src msmaster-dll; mkdir -p msmaster-src msmaster-dll
  git -C "$repo" archive fbd03678 src/MoonSharp.Interpreter | tar -x -C msmaster-src
  find "$WORK/msmaster-src" -name '*.cs' -not -name AssemblyInfo.cs > msmaster.rsp
  csc msmaster-dll -target:library -out:msmaster-dll/MoonSharp.Interpreter.dll "@msmaster.rsp"
  foreign msmaster Host.Original.cs msmaster-dll
}

build_luacs() { # and the packages that it needs in netstandard2.1
  package luacsharp 0.5.8 051cc0cc270e722fbe961be3850138972561dbbc2c91d5f60c715b3cfb0d7b9c
  package luacsharp.annotations 0.5.8 1ec5ff979f80f2a371c50b20f0f2065792711a69b6f16ec21c7eebdab16097c2
  package luacsharp.sourcegenerator 0.5.8 d1ba0c373e362d8c0a0b76afd0d63fa4ba975b6e4be4df0210cb4a34d24248b1
  package microsoft.bcl.timeprovider 8.0.0 7c1bc34970d22183334daf3e03ef7c2aa8445d83fa135ef02e8f943709727f85
  package microsoft.bcl.asyncinterfaces 6.0.0 e3df87fe2170a7e01f0880af59caa8f6eb380b3c40a4f282dfb43912aaf0f895
  package system.runtime.compilerservices.unsafe 6.0.0 6c41b53e70e9eee298cff3a02ce5acdd15b04125589be0273f0566026720a762
  rm -rf luacs-dll; mkdir luacs-dll
  cp nuget/luacsharp/lib/netstandard2.1/*.dll nuget/luacsharp.annotations/lib/netstandard2.1/*.dll nuget/microsoft.bcl.timeprovider/lib/netstandard2.0/*.dll \
    nuget/microsoft.bcl.asyncinterfaces/lib/netstandard2.1/*.dll nuget/system.runtime.compilerservices.unsafe/lib/netstandard2.0/*.dll luacs-dll/
  foreign luacs Host.LuaCSharp.cs luacs-dll "-analyzer:$(find "$PWD/nuget/luacsharp.sourcegenerator" -name '*.dll' | head -n 1)"
}

# Each column is a program and the language. A round takes one link order of every program, in a new order each time; "ours55" runs twice
# in it. No round is thrown away: a shared machine can have slow phases of a part of a second, so each loop has many short
# repetitions, and the table takes the best.
run() {
  local round order column name lua file command access
  mkdir -p res; python3 "$here/games-only.py" "$here/../VmLoops/ops.lua" > games.lua; cp "$here/more.lua" .
  for round in $(seq "$1"); do
    for order in 0 1 2 3; do
      for column in $(shuf -e ${COLUMNS:-ours55 ours52 ms200 ms200refl msmaster luacs again}); do
        access=()
        case "$column" in
          ours52) name=ours lua=52 ;;
          ours55|again) name=ours lua=55 ;;
          ms200refl) name=ms200 lua=52 access=(ACCESS=Reflection) ;;
          *) name=$column lua=52 ;;
        esac
        file="$WORK/res/$column.$round$order"; : > "$file"
        for command in "games $WORK/games.lua game_ 40 0.3" "games $WORK/more.lua load_5kb_new 40 1" "calls 20"; do
          [[ $column = ms200refl && $command != calls* ]] && continue # the access mode is for C# objects only
          # shellcheck disable=SC2086 # a command with its arguments
          (cd "bin/$name" && ulimit -v 8388608 && env LUA=$lua REGISTER_VM=1 "${access[@]}" timeout 300 taskset -c "${CPU:-3}" "./app-$order" $command) >> "$file" 2>> "$file.err" ||
            echo "$column, round $round, order $order: $command failed: $(grep -m 1 . "$file.err" | cut -c 1-200)"
        done
      done
    done
    echo "round $round $(date +%T)"
  done
  find res -name '*.err' -empty -delete
}

[ "${BASH_SOURCE[0]}" = "$0" ] || return 0 # javascript.sh takes the functions

case "${1:-}" in
  build) for column in ${COLUMNS:-ours ms200 msmaster luacs}; do "build_$column"; done ;;
  run) run "${2:-5}" ;;
  *) sed -n '2,/^set/s/^# \?//p' "$0" | sed '$d'; exit 2 ;;
esac
