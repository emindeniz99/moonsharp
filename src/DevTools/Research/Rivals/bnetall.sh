#!/bin/bash
# bnetall.sh: the program of every engine on .NET 10, into out/net. Each MoonSharp build with its own source generator: lib/gen/<a|b|b2>.
cd /home/user/rivals
for w in a b b2; do ./bnet.sh ms-$w MoonSharp ms-$w $w/MoonSharp.SourceGenerator.dll; done
./bnet.sh luacs LuaCSharp luacs-net10 Lua.SourceGenerator.dll
./bnet.sh lunil Lunil lunil-net10 Lunil.Hosting.Generators.dll
./bnet.sh nova NovaSharp nova-net10 WallstopStudios.NovaSharp.Interop.Generator.dll
