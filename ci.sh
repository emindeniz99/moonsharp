#!/usr/bin/env sh

set -e

# Build
dotnet build -c Release src/TestRunners/ConsoleTestRunner/ConsoleTestRunner.csproj
dotnet build -c Release src/TestRunners/DotNetCoreTestRunner/DotNetCoreTestRunner.csproj

# Mono Tests
cd src/TestRunners/ConsoleTestRunner/bin/Release/net45
mono ConsoleTestRunner.exe

# Mono ahead of time compilation tests
#  - chmod 777 aotregen.sh
#  - chmod 777 aottest.sh
#  - sudo ./aotregen.sh
#  - sudo ./aottest.sh

# .NET Tests: the build for .NET 10 on .NET 11, and .NET 8, which servers of games run for a while after the end of its
# support. On .NET 10 the suite runs in the job nativeaot-unit (nativeaot.sh).
cd ../../../../DotNetCoreTestRunner/bin/Release/net10.0
# Without register code: bytecode, debugged scripts and some functions run as stack code
REGISTER_VM=0 dotnet DotNetCoreTestRunner.dll /unit
DOTNET_ROOT=/opt/dotnet-11 DOTNET_ROLL_FORWARD=Major /opt/dotnet-11/dotnet DotNetCoreTestRunner.dll /unit
# As Lua 5.2 here, so that the old language stays proven: the tests run in the default version otherwise, Lua 5.5
cd ../net8.0
MOONSHARP_TEST_LUA=5.2 dotnet DotNetCoreTestRunner.dll /unit
