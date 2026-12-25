#!/bin/bash
# WORK=<scratch folder> count.sh [scale]: how many of the number instructions that the loops of
# VmLoops run have operands that one function alone proves to be integers or floats. README.md says what the columns are.
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"; src="$here/../../.."; copy="${WORK:?}/known/src" scale="${1:-0.1}"
rm -rf "$copy"; mkdir -p "$copy"
(cd "$src" && tar --exclude=bin --exclude=obj -c MoonSharp.Interpreter ../LICENSE ../THIRD-PARTY-NOTICES.md 2>/dev/null) | tar -x -C "$copy"
cp "$here/KnownNumbers.cs" "$copy/MoonSharp.Interpreter/"
loop="$copy/MoonSharp.Interpreter/Execution/VM/Processor/Processor_Registers.cs"
sed -i 's/^\(\t*\)ref RInstr ins = ref code\[pc++\];/&\n\1KnownNumbers.Count(p, m_RunningChunk.SymbolLists, pc - 1, items, bp);/' "$loop"
[ "$(grep -c 'KnownNumbers.Count' "$loop")" = 1 ] || { echo "count.sh: the loop has changed" >&2; exit 1; }
dotnet build "$copy/MoonSharp.Interpreter" -c Release -f netstandard2.0 -p:MinVerSkip=true -o "$WORK/known/dll" -nologo -v q -clp:ErrorsOnly
dotnet build "$here" -c Release -p:MoonSharpDll="$WORK/known/dll/MoonSharp.Interpreter.dll" -p:BaseIntermediateOutputPath="$WORK/known/obj/" \
  -o "$WORK/known/bin" -nologo -v q -clp:ErrorsOnly
for mode in "strict 5.5" "generous 5.5" "strict 5.2"; do
  set -- $mode
  for f in ops numeric; do
    dotnet "$WORK/known/bin/known.dll" "$here/../VmLoops/$f.lua" "" "$scale" "$2" "$1" > "$WORK/known/$1-$2-$f.tsv" &
    pids="${pids:-} $!"
  done
done
for p in $pids; do wait "$p"; done
for mode in strict-5.5 generous-5.5 strict-5.2; do
  cat "$WORK/known/$mode-ops.tsv" "$WORK/known/$mode-numeric.tsv" > "$WORK/known/$mode.tsv"
  echo "=== $mode"; python3 "$here/table.py" "$WORK/known/$mode.tsv"
done
