#!/bin/bash
# collect.sh: builds the three rivals as this comparison did and puts the DLLs where bnet.sh and il2cpp.sh look for them.
# Lunil's build-time generator targets net9.0 and needs the .NET 10 that its SDK's Roslyn uses, so three project files are changed.
set -e; . /home/user/rivals/env.sh; cd $R; L=src/Lua-CSharp/src; U=src/Lunil/src; N=src/NovaSharp/src; G=nuget
for f in net10.0 netstandard2.1; do dotnet build $L/Lua/Lua.csproj -c Release -f $f -m:2 -v q; done
grep -rl 'TargetFramework=net9.0' $U --include=*.csproj | xargs -r sed -i 's/TargetFramework=net9.0/TargetFramework=net10.0/'
sed -i 's/<TargetFramework>net9.0</<TargetFramework>net10.0</' $U/Lunil.Build/LuaVersionGenerator.csproj
dotnet build $U/Lunil.Hosting/Lunil.Hosting.csproj -c Release -m:2 -v q -p:EnablePackageValidation=false
for p in $N/runtime/WallstopStudios.NovaSharp.Interpreter $N/interop/WallstopStudios.NovaSharp.Interop.Generator; do dotnet build $p/*.csproj -c Release -m:2 -v q -p:TreatWarningsAsErrors=false -p:RunAnalyzersDuringBuild=false; done
mkdir -p lib/{luacs-net10,luacs-ns21,luacs-dep,lunil-net10,lunil-ns21,lunil-dep,nova-net10,nova-ns21,gen}
cp $L/Lua/bin/Release/net10.0/{Lua,Lua.Annotations}.dll lib/luacs-net10/; cp $L/Lua/bin/Release/netstandard2.1/{Lua,Lua.Annotations}.dll lib/luacs-ns21/
cp $U/Lunil.Hosting/bin/Release/net10.0/*.dll lib/lunil-net10/; cp $U/Lunil.Hosting/bin/Release/netstandard2.1/*.dll lib/lunil-ns21/
for d in nova-net10 nova-ns21; do cp $N/runtime/WallstopStudios.NovaSharp.Interpreter/bin/Release/netstandard2.1/*.dll lib/$d/; done
cp $G/zstring/2.6.0/lib/net7.0/ZString.dll lib/nova-net10/; cp $G/zstring/2.6.0/lib/netstandard2.1/ZString.dll $G/system.runtime.compilerservices.unsafe/6.0.0/lib/netstandard2.0/*.dll lib/nova-ns21/
cp $G/microsoft.bcl.asyncinterfaces/6.0.0/lib/netstandard2.1/*.dll $G/microsoft.bcl.timeprovider/8.0.0/lib/netstandard2.0/*.dll $G/system.runtime.compilerservices.unsafe/6.0.0/lib/netstandard2.0/*.dll lib/luacs-dep/
for p in microsoft.bcl.asyncinterfaces/10.0.16/lib/netstandard2.1 microsoft.bcl.timeprovider/10.0.0/lib/netstandard2.0 system.collections.immutable/10.0.0/lib/netstandard2.0 system.diagnostics.diagnosticsource/10.0.0/lib/netstandard2.0 \
  system.io.pipelines/10.0.16/lib/netstandard2.0 system.runtime.compilerservices.unsafe/6.1.2/lib/netstandard2.0 system.text.encodings.web/10.0.16/lib/netstandard2.0 system.text.json/10.0.16/lib/netstandard2.0; do cp $G/$p/*.dll lib/lunil-dep/; done
cp $L/Lua/bin/Release/net10.0/Lua.SourceGenerator.dll $U/Lunil.Hosting.Generators/bin/Release/netstandard2.0/Lunil.Hosting.Generators.dll $N/interop/*/bin/Release/netstandard2.0/WallstopStudios.NovaSharp.Interop.Generator.dll lib/gen/
for w in a b b2; do [ -d ms-$w ] || continue; dotnet build ms-$w/src/MoonSharp.Interpreter -c Release -m:2 -v q; dotnet build ms-$w/src/MoonSharp.SourceGenerator -c Release -m:2 -v q; mkdir -p lib/ms-$w lib/gen/$w
  cp ms-$w/src/MoonSharp.Interpreter/bin/Release/netstandard2.0/MoonSharp.Interpreter.dll lib/ms-$w/; cp ms-$w/src/MoonSharp.SourceGenerator/bin/Release/netstandard2.0/MoonSharp.SourceGenerator.dll lib/gen/$w/; done
