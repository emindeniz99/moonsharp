#!/usr/bin/env bash
# Installs Mono and what the .NET SDK needs for NativeAOT, on a runner of GitHub (.github/workflows/arm64.yml).
set -euo pipefail

if [ "$(uname)" = Darwin ]; then
  # coreutils has the "timeout" that macOS lacks.
  HOMEBREW_NO_AUTO_UPDATE=1 brew install coreutils mono
else
  sudo apt-get update -q
  # mono-devel has the netstandard.dll that a library for .NET Standard needs on Mono.
  sudo apt-get install -y -q --no-install-recommends clang zlib1g-dev mono-devel
fi

mono --version | head -n 1
