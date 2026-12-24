#!/usr/bin/env bash
# The NuGet package with the source generator, as a project outside the repository gets it: packs it, installs it from a
# folder and builds with every .NET SDK on this machine (8 is the oldest that is supported).
#
#     tools/sourcegen/check-nuget.sh [WORK_DIR]
#
# The last step publishes with NativeAOT and needs clang.
set -euo pipefail
# The programs are net8.0, the oldest that a user builds; they run on a newer .NET where that one is not installed.
export DOTNET_ROLL_FORWARD=Major

REPO_ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
WORK="${1:-}"
# A folder that the script made itself holds 350 MB: name one to look into it afterwards.
[ -n "$WORK" ] || { WORK="$(mktemp -d)"; trap 'rm -rf "$WORK"' EXIT; }
VERSION="0.0.0-check"

case "$WORK/" in "$REPO_ROOT"/*) echo "WORK_DIR must be outside the repository, whose build files would apply." >&2; exit 1 ;; esac

mkdir -p "$WORK/feed"
cd "$WORK"
# A packages folder of its own: NuGet keeps the first package of a version, and this version never changes. What else is
# needed comes from the machine's folder where it has it.
MACHINE_PACKAGES="${NUGET_PACKAGES:-$HOME/.nuget/packages}"
mkdir -p "$MACHINE_PACKAGES"

fail() { echo "check-nuget: $*" >&2; exit 1; }

dotnet pack "$REPO_ROOT/src/MoonSharp.Interpreter/MoonSharp.Interpreter.csproj" -c Release -o feed -p:MinVerVersionOverride="$VERSION" -v quiet -nologo -clp:ErrorsOnly
PACKAGE="feed/MoonSharp.$VERSION.nupkg"
unzip -l "$PACKAGE" > content.txt

for file in analyzers/dotnet/cs/MoonSharp.SourceGenerator.dll buildTransitive/MoonSharp.targets lib/netstandard2.0/MoonSharp.Interpreter.dll; do
  grep -q " $file\$" content.txt || fail "the package lacks $file"
done

# Its compiler comes with the SDK: in lib or as a dependency it would go into the user's program.
[ "$(grep -c "MoonSharp.SourceGenerator" content.txt)" = 1 ] || fail "the generator is in the package more than once"
unzip -p "$PACKAGE" MoonSharp.nuspec | grep -q "CodeAnalysis" && fail "the package depends on Roslyn"

cat > nuget.config <<XML
<configuration>
  <packageSources><clear /><add key="check" value="feed" /><add key="nuget.org" value="https://api.nuget.org/v3/index.json" /></packageSources>
  <packageSourceMapping>
    <packageSource key="check"><package pattern="MoonSharp" /><package pattern="CheckLib" /></packageSource>
    <packageSource key="nuget.org"><package pattern="*" /></packageSource>
  </packageSourceMapping>
  <fallbackPackageFolders><clear /><add key="machine" value="$MACHINE_PACKAGES" /></fallbackPackageFolders>
</configuration>
XML

# Without NuGet's audit: with warnings as errors, a new advisory for a package of the .NET SDK (the NativeAOT compiler) would
# fail this check, which is about MoonSharp's.
# project NAME FRAMEWORK OUTPUT_TYPE REFERENCES
project() {
  mkdir -p "$1"
  cat > "$1/$1.csproj" <<XML
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>$2</TargetFramework>
    <OutputType>$3</OutputType>
    <TreatWarningsAsErrors>true</TreatWarningsAsErrors>
    <EmitCompilerGeneratedFiles>true</EmitCompilerGeneratedFiles>
    <RollForward>Major</RollForward>
    <NuGetAudit>false</NuGetAudit>
    <PublishAot Condition="'\$(Aot)' == '$1'">true</PublishAot>
  </PropertyGroup>
  <ItemGroup>$4</ItemGroup>
</Project>
XML
}

PACKAGE_REFERENCE="<PackageReference Include=\"MoonSharp\" Version=\"$VERSION\" />"

# C# 7.3, the default of its framework.
project CheckLib netstandard2.0 Library "$PACKAGE_REFERENCE"
cat > CheckLib/Item.cs <<'CS'
[MoonSharp.Interpreter.MoonSharpUserData]
public class Item
{
    public string Name = "axe";
    public static void Register() { MoonSharp.Generated.GeneratedUserData.RegisterAll(); }
}
CS

project App net8.0 Exe "$PACKAGE_REFERENCE<ProjectReference Include=\"../CheckLib/CheckLib.csproj\" />"
cat > App/Program.cs <<'CS'
using System;
using MoonSharp.Interpreter;

[MoonSharpUserData]
public class Player
{
    public int Hp { get; set; } = 10;
    public Item Item = new Item();
    public int Hit(int damage) => Hp -= damage;
}

static class Program
{
    static int Main()
    {
        MoonSharp.Generated.GeneratedUserData.RegisterAll();
        Item.Register();

        foreach (Type type in new[] { typeof(Player), typeof(Item) })
            if (!(UserData.GetDescriptorForType(type, false) is MoonSharp.Interpreter.Interop.BasicDescriptors.GeneratedUserDataDescriptor))
                return Fail(type + " goes through reflection");

        var script = new Script();
        script.Globals["p"] = new Player();
        string result = script.DoString("return p:Hit(3) .. ' ' .. p.Hp .. ' ' .. p.Item.Name").String;
        return result == "7 7 axe" ? 0 : Fail(result);
    }

    static int Fail(string message)
    {
        Console.Error.WriteLine(message);
        return 1;
    }
}
CS

# The generator from source beside the one of the package.
project Twice net8.0 Exe "$PACKAGE_REFERENCE<ProjectReference Include=\"../CheckLib/CheckLib.csproj\" /><ProjectReference Include=\"$REPO_ROOT/src/MoonSharp.SourceGenerator/MoonSharp.SourceGenerator.csproj\" OutputItemType=\"Analyzer\" ReferenceOutputAssembly=\"false\" />"
cp App/Program.cs Twice/

# Projects that use a library which uses the package, as a project and as a package. Their own marked type gets no binding.
project BelowProject net8.0 Exe '<ProjectReference Include="../CheckLib/CheckLib.csproj" />'
project BelowPackage net8.0 Exe '<PackageReference Include="CheckLib" Version="1.0.0-check" />'
for name in BelowProject BelowPackage; do
  cat > "$name/Program.cs" <<'CS'
[MoonSharp.Interpreter.MoonSharpUserData]
public class Player
{
    public int Hp = 10;
    static void Main() { Item.Register(); }
}
CS
done

generated() { find "$1/obj" -name "*.g.cs" -path "*MoonSharp.SourceGenerator*" | wc -l; }

for sdk in $(dotnet --list-sdks | cut -d' ' -f1 | sort -t. -k1,1n -u); do
  echo "{ \"sdk\": { \"version\": \"$sdk\", \"rollForward\": \"disable\" } }" > global.json
  [ "$(dotnet --version)" = "$sdk" ] || fail "SDK $sdk was not chosen"
  export NUGET_PACKAGES="$WORK/packages-$sdk"
  rm -rf "$NUGET_PACKAGES" feed/CheckLib.* ./*/obj ./*/bin

  dotnet pack CheckLib -c Release -o feed -p:Version=1.0.0-check -v quiet -nologo

  for name in App Twice BelowProject BelowPackage; do
    dotnet build "$name" -c Release -v quiet -nologo -clp:NoSummary || fail "$name does not build with SDK $sdk"
    dotnet "$name/bin/Release/net8.0/$name.dll" || fail "$name fails with SDK $sdk"
  done

  # Beside the descriptors one file registers them. App would not run without them.
  [ "$(generated App)" = 2 ] || fail "SDK $sdk: App has $(generated App) generated files, not 2"
  [ "$(generated Twice)" = 2 ] || fail "SDK $sdk: Twice has $(generated Twice) generated files, not 2"
  [ "$(generated BelowProject)" = 0 ] || fail "SDK $sdk: the generator runs in a project below a project that uses it"
  [ "$(generated BelowPackage)" = 0 ] || fail "SDK $sdk: the generator runs in a project below a package that uses it"
  echo "SDK $sdk: bindings generated once, none for the projects below"
done

# The library's own reflection has warnings of the trimmer and the AOT compiler; what the generator writes must have none.
dotnet publish App -c Release -r "linux-$(uname -m | sed 's/x86_64/x64/;s/aarch64/arm64/')" -p:Aot=App -p:TrimmerSingleWarn=false \
  -o aot -v quiet -nologo -clp:NoSummary > aot.log 2>&1 || { cat aot.log; fail "App does not publish with NativeAOT"; }
grep "warning IL" aot.log > warnings.txt || fail "no warning at all: does the publish still print them?"
grep -v "/src/MoonSharp.Interpreter/[^ ]*: [A-Z]" warnings.txt && fail "NativeAOT warns about code outside the library"
./aot/App || fail "App fails under NativeAOT"
echo "NativeAOT: generated bindings used, no warning about them"
