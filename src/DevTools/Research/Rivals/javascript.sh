#!/usr/bin/env bash
# javascript.sh build|run|net: the nine games of ../VmLoops/games.js in two JavaScript engines without a JIT beside MoonSharp and real Lua.
#   build: downloads Jint, QuickJS-ng and Lua (checked against a hash) and makes $WORK/bin/{ours,jint,qjs,lua}/app-{0..3}
#   COLUMNS=jsreg build, COLUMNS="ours jsreg jint qjs" run 5: with the trial of ../JavaScriptOnRegisters
#   js16, js24 and jsnoinline: the engine of ../JsEngine, with values of 24 bytes, and without the four values inside an object
#   run ROUNDS: all of them in turn on one core, into $WORK/res
#   net ROUNDS: Jint and MoonSharp on .NET 10, with tiered compilation off, into $WORK/res-net
#   size: what Jint and MoonSharp add to an empty IL2CPP program, nothing of them stripped (after build)
#   high: the same at stripping level High, for a program that runs games.js, so with what the linker leaves of each engine
#   MORE=1 run ROUNDS: ../JsEngine/Tests/more.js as well, in the columns that take JavaScript
# Environment and tools: as originals.sh, whose functions this takes. The C engines: clang -O2, four link orders as well.
. "$(cd "$(dirname "$0")" && pwd)/originals.sh"
qjs_tag=v0.19.0 qjs_commit=1be9d97be830a174ac53ff64fa3d819d264c62df

build_jint() {
  package jint 4.18.2 1ad6890ef2d325277006fbc90de0448c6ab13f8632f20daddf70e57ad5d9759a
  package acornima 1.9.1 1730cfd80f2cf080ae08e660cf416c344237031a40d1084f8aecf5c89a38955b
  package system.runtime.compilerservices.unsafe 6.0.0 6c41b53e70e9eee298cff3a02ce5acdd15b04125589be0273f0566026720a762
  rm -rf jint-dll; mkdir jint-dll
  cp nuget/{jint,acornima}/lib/netstandard2.1/*.dll nuget/system.runtime.compilerservices.unsafe/lib/netstandard2.0/*.dll jint-dll/
  MAIN="$here/src/Jint.cs" foreign jint "" jint-dll
}

build_jsreg() { # ../JavaScriptOnRegisters, with the parser that Jint has; build jint first
  local trial="$here/../JavaScriptOnRegisters"
  rm -rf jsreg-dll; mkdir jsreg-dll
  cp nuget/acornima/lib/netstandard2.1/*.dll nuget/system.runtime.compilerservices.unsafe/lib/netstandard2.0/*.dll jsreg-dll/
  MAIN="$trial/App.cs" foreign jsreg "" jsreg-dll "$trial"/{Value,Code,Runtime,Library,RegExp,Scopes,Compiler}.cs
}

jsengine() { # name, defines: ../JsEngine
  local engine="$here/../JsEngine"
  rm -rf "$1-dll"; mkdir "$1-dll"
  cp nuget/system.runtime.compilerservices.unsafe/lib/netstandard2.0/*.dll "$1-dll/" # not used: foreign wants a DLL
  MAIN="$engine/Host/App.cs" foreign "$1" "" "$1-dll" ${2:+"-define:$2"} "$engine"/Engine/*.cs "$engine"/Engine/Library/*.cs "$here"/../JavaScriptOnRegisters/Parsing/*.cs
}
build_js16() { jsengine js16 ""; }
build_js24() { jsengine js24 JS_VALUE24; }
build_jsnoinline() { jsengine jsnoinline JS_NO_INLINE; }

c_program() { # name, flags and sources
  local name="$1" order; shift
  mkdir -p "bin/$name"
  for order in 0 1 2 3; do
    clang -O2 -DNDEBUG -D_GNU_SOURCE -w -ffunction-sections -fuse-ld=lld "-Wl,--shuffle-sections=.text*=$order" "$here/src/Host.C.c" "$@" -lm -ldl -o "bin/$name/app-$order"
  done
  echo "$name: built"
}

build_qjs() {
  [ -d qjs ] || git -c advice.detachedHead=false clone -q --depth 1 -b $qjs_tag https://github.com/quickjs-ng/quickjs qjs
  [ "$(git -C qjs rev-parse HEAD)" = $qjs_commit ]
  c_program qjs -DQUICKJS -Iqjs qjs/{dtoa,libregexp,libunicode,quickjs}.c
}

build_lua() {
  if [ ! -d lua-5.5.1 ]; then
    curl -sSfo lua.tar.gz https://www.lua.org/ftp/lua-5.5.1.tar.gz
    echo "1c4b4068d67061f2a2231ad2b5422e77acea1487ea9890f6320af614f4373dce  lua.tar.gz" | sha256sum -c --quiet
    tar -xzf lua.tar.gz
  fi
  # shellcheck disable=SC2046 # one argument per file
  c_program lua -DLUA_USE_LINUX -Ilua-5.5.1/src $(find lua-5.5.1/src -name '*.c' -not -name lua.c -not -name luac.c | sort) -Wl,-E
}

run_games() { # rounds
  local round order column name file command more
  mkdir -p res; python3 "$here/games-only.py" "$here/../VmLoops/ops.lua" > games.lua; cp "$here/../VmLoops/games.js" .
  cp "$here/../JsEngine/Tests/more.js" .
  for round in $(seq "$1"); do
    for order in 0 1 2 3; do
      for column in $(shuf -e ${COLUMNS:-ours jint qjs lua again}); do
        name=${column/again/ours}
        case "$name" in ours) command="games $WORK/games.lua game_ 40 0.3" ;; lua) command="games $WORK/games.lua 40 0.3" ;; *) command="games $WORK/games.js 40 0.3" ;; esac
        more=""; [ -n "${MORE:-}" ] && [ "$name" != ours ] && [ "$name" != lua ] && more="games $WORK/more.js 40 0.3"
        file="$WORK/res/$column.$round$order"
        # shellcheck disable=SC2086 # a command with its arguments
        (cd "bin/$name" && ulimit -v 8388608 && export LUA=55 REGISTER_VM=1 && timeout 600 taskset -c "${CPU:-3}" "./app-$order" $command &&
          { [ -z "$more" ] || timeout 600 taskset -c "${CPU:-3}" "./app-$order" $more; }) > "$file" 2> "$file.err" ||
          echo "$column, round $round, order $order failed: $(grep -m 1 . "$file.err" | cut -c 1-200)"
      done
    done
    echo "round $round $(date +%T)"
  done
  find res -name '*.err' -empty -delete
}

net_program() { # name, sources, references
  mkdir -p "net-$1"
  cat > "net-$1/$1.csproj" <<XML
<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net10.0</TargetFramework><AssemblyName>app</AssemblyName>
<EnableDefaultCompileItems>false</EnableDefaultCompileItems><NoWarn>CS0436</NoWarn></PropertyGroup><ItemGroup><Compile Include="$2" />$3</ItemGroup></Project>
XML
  dotnet build -c Release -v q -nologo "net-$1" > "net-$1.log" || { grep -m 3 error "net-$1.log"; return 1; }
}

run_net() { # rounds
  local round name command
  net_program jint "$here/src/Jint.cs" '<PackageReference Include="Jint" Version="4.18.2" />'
  net_program ours "$here/src/Main.cs;$here/src/Host.MoonSharp.cs" "<ProjectReference Include=\"$repo/src/MoonSharp.Interpreter/MoonSharp.Interpreter.csproj\" />
    <ProjectReference Include=\"$repo/src/MoonSharp.SourceGenerator/MoonSharp.SourceGenerator.csproj\" OutputItemType=\"Analyzer\" ReferenceOutputAssembly=\"false\" />"
  mkdir -p res-net
  for round in $(seq "$1"); do for name in $(shuf -e ours jint); do
    command="games $WORK/games.js 40 0.3"; [ "$name" = ours ] && command="games $WORK/games.lua game_ 40 0.3"
    # shellcheck disable=SC2086 # a command with its arguments
    LUA=55 REGISTER_VM=1 DOTNET_TieredCompilation=0 DOTNET_gcConcurrent=0 taskset -c "${CPU:-3}" dotnet "net-$name/bin/Release/net10.0/app.dll" $command > "res-net/$name.${round}0"
  done; done
}

sizes() {
  local name
  echo 'static class App { static void Main() { } }' > Empty.cs
  rm -rf empty-dll ours-dll; mkdir -p empty-dll ours-dll; cp out-ours/in/{MoonSharp.Interpreter,UnityEngine.CoreModule}.dll ours-dll/; cp out-ours/in/UnityEngine.CoreModule.dll empty-dll/
  for name in empty jint ours; do MAIN="$WORK/Empty.cs" foreign "size-$name" "" "$name-dll" > /dev/null; done
  for name in empty jint ours; do
    strip -o "size-$name.bin" "bin/size-$name/app-0"
    echo "$name: program $(stat -c %s "size-$name.bin") bytes, global-metadata.dat $(find "bin/size-$name" -name global-metadata.dat -exec stat -c %s {} +)"
  done
}

high_core() { # defines: the engine as a DLL of its own, which the linker may strip as in a game; what the program names is kept whole
  rm -rf high-core-dll; mkdir high-core-dll; echo '[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("app")]' > Visible.cs
  csc high-empty-dll -target:library -out:high-core-dll/JsEngine.dll ${1:+"-define:$1"} Visible.cs "$here"/../JsEngine/Engine/*.cs "$here"/../JsEngine/Engine/Library/*.cs "$here"/../JavaScriptOnRegisters/Parsing/*.cs
  MAIN="$here/../JsEngine/Host/App.cs" foreign "high-$name" "" high-core-dll
}

high() { # columns as DLLs with the games' host, at stripping level High
  local name
  RULE_SET=Experimental
  echo 'static class App { static void Main() { } }' > Empty.cs
  mkdir -p high-empty-dll; cp nuget/system.runtime.compilerservices.unsafe/lib/netstandard2.0/*.dll high-empty-dll/
  for name in empty ${COLUMNS:-jint js16}; do
    case "$name" in
      empty) MAIN="$WORK/Empty.cs" foreign high-empty "" high-empty-dll ;;
      jint) MAIN="$here/src/Jint.cs" foreign high-jint "" jint-dll ;;
      js16) high_core "" ;;
      js24) high_core JS_VALUE24 ;;
      jsnoinline) high_core JS_NO_INLINE ;;
      *) echo "high does not know $name"; return 1 ;;
    esac > "high-$name.log" 2>&1 || { tail -5 "high-$name.log"; return 1; }
    strip -o "high-$name.bin" "bin/high-$name/app-0"
    echo "$name: program $(stat -c %s "high-$name.bin") bytes, global-metadata.dat $(find "bin/high-$name" -name global-metadata.dat -exec stat -c %s {} +)"
    [ "$name" = empty ] || (cd "bin/high-$name" && ./app-0 check "$here/../VmLoops/games.js" | md5sum | sed 's/^/  results /')
  done
}

case "${1:-}" in
  build) for column in ${COLUMNS:-ours jint qjs lua}; do "build_$column"; done ;;
  run) run_games "${2:-5}" ;;
  net) run_net "${2:-4}" ;;
  size) sizes ;;
  high) high ;;
  *) sed -n '2,/^\. /s/^# \?//p' "$0" | sed '$d'; exit 2 ;;
esac
