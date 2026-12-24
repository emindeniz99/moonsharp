FROM ubuntu:24.04

# .NET: the SDK, and the runtime of .NET 8, which the unit suite also runs on

ENV DEBIAN_FRONTEND=noninteractive

RUN apt-get update \
  && apt-get install -y --no-install-recommends ca-certificates git dotnet-sdk-10.0 dotnet-runtime-8.0 \
  && rm -rf /var/lib/apt/lists/*

# The runtime of .NET 11, which Ubuntu 24.04 does not have, for the unit suite too

ARG DOTNET_11_URL=https://builds.dotnet.microsoft.com/dotnet/Runtime/11.0.1/dotnet-runtime-11.0.1-linux-x64.tar.gz
ARG DOTNET_11_SHA256=540a901e2f87f7c8728ff63215b001dffb556a6a437702a219c9c23a484e8f70

ADD ${DOTNET_11_URL} /tmp/dotnet-11.tar.gz

RUN echo "${DOTNET_11_SHA256}  /tmp/dotnet-11.tar.gz" | sha256sum -c - \
  && mkdir /opt/dotnet-11 \
  && tar -xzf /tmp/dotnet-11.tar.gz -C /opt/dotnet-11 \
  && rm -f /tmp/dotnet-11.tar.gz

# Unity Mono

ARG UNITY_MONO_URL=https://github.com/Benjamin-Dobell/unity-mono/releases/download/2026-02-24.3/unity-mono-linux-2026-02-24.3.tar.gz
ARG UNITY_MONO_SHA256=3cecef994c10eb4eeae95fd34052decac4d62bb45b241e83b0ae1bc0e3ca0008

ADD ${UNITY_MONO_URL} /tmp/unity-mono.tar.gz

RUN echo "${UNITY_MONO_SHA256}  /tmp/unity-mono.tar.gz" | sha256sum -c - \
  && tar --keep-directory-symlink -xzf /tmp/unity-mono.tar.gz -C / \
  && rm -f /tmp/unity-mono.tar.gz

# MoonSharp

WORKDIR /build

COPY ci.sh ci.sh
COPY src/MoonSharp.Interpreter src/MoonSharp.Interpreter/
COPY src/MoonSharp.Interpreter.Tests src/MoonSharp.Interpreter.Tests/
COPY src/MoonSharp.SourceGenerator src/MoonSharp.SourceGenerator/
COPY src/MoonSharp.RemoteDebugger src/MoonSharp.RemoteDebugger/
COPY src/MoonSharp.VsCodeDebugger src/MoonSharp.VsCodeDebugger/
COPY src/TestRunners/ConsoleTestRunner src/TestRunners/ConsoleTestRunner/
COPY src/TestRunners/DotNetCoreTestRunner src/TestRunners/DotNetCoreTestRunner/
COPY src/moonsharp_ci.sln src/moonsharp_ci.sln

ENTRYPOINT ["sh", "/build/ci.sh"]
