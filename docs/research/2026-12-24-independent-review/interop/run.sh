#!/bin/sh
# usage: ./run.sh NN-name [args]
# Builds NN-name.cs with Harness.csproj against the prebuilt interpreter DLL and runs it.
# Uses $DOTNET_ROOT/dotnet when DOTNET_ROOT is set, else dotnet from PATH. T=seconds sets the timeout.
D=${DOTNET_ROOT:+$DOTNET_ROOT/}dotnet
cd "$(dirname "$0")"
name=$1; shift
rm -rf "out/$name"
$D build -c Release -v q -nologo -p:Repro=$name -o "out/$name" 2>&1 | grep -E "error" | sort -u | head -20
[ -f "out/$name/Harness.dll" ] && timeout ${T:-60} $D "out/$name/Harness.dll" "$@"
echo "[exit $?]"
