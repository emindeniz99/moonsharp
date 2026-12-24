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

# .NET Tests: what the repository uses, and .NET 8, which servers of games run for a while after the end of its support
cd ../../../../DotNetCoreTestRunner/bin/Release/net10.0
dotnet DotNetCoreTestRunner.dll /unit
cd ../net8.0
dotnet DotNetCoreTestRunner.dll /unit
