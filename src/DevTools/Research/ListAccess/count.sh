#!/bin/bash
# WORK=<scratch folder> count.sh [scale]: which way the reads t[k] and the writes t[k] = v of the nine games go, in percent.
# With LIBRARIES=1 also those of src/DevTools/Libraries, with their own tests: 5 minutes, and downloads.
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"; src="$here/../../.."; copy="${WORK:?}/list/src"
rm -rf "$copy"; mkdir -p "$copy"
(cd "$src" && tar --exclude=bin --exclude=obj -c MoonSharp.Interpreter DevTools/Libraries) | tar -x -C "$copy"
cp "$here/ListAccess.cs" "$copy/MoonSharp.Interpreter/"
cp "$src/../LICENSE" "$src/../THIRD-PARTY-NOTICES.md" "$WORK/list/"
loop="$copy/MoonSharp.Interpreter/Execution/VM/Processor/Processor_Registers.cs"; table="$copy/MoonSharp.Interpreter/DataTypes/Table.cs"
sed -i 's/^\(\t*\)ref RInstr ins = ref code\[pc++\];/&\n\1ListAccess.Count(p, pc - 1, items, bp);/' "$loop"
sed -i 's/^\t\t\(LuaValue\[\] m_Array;\|long\[\] m_List;\|int m_Prefix;\|int m_Count;\|byte m_Flags;\|GrowingArray<int> m_Pending;\|DataType ListType$\|const byte LengthOpenFlag\)/\t\tinternal \1/' "$table"
[ "$(grep -c 'ListAccess.Count' "$loop")" = 1 ] || { echo "count.sh: the loop has changed" >&2; exit 1; }
dotnet build "$copy/MoonSharp.Interpreter" -c Release -f netstandard2.0 -p:MinVerSkip=true -o "$WORK/list/dll" -nologo -v q -clp:ErrorsOnly
dotnet build "$here" -c Release -p:MoonSharpDll="$WORK/list/dll/MoonSharp.Interpreter.dll" -p:BaseIntermediateOutputPath="$WORK/list/obj/" \
  -o "$WORK/list/bin" -nologo -v q -clp:ErrorsOnly
dotnet "$WORK/list/bin/listaccess.dll" "$here/../VmLoops/ops.lua" game_ "${1:-0.1}" > "$WORK/list/games.tsv"
python3 "$here/table.py" games "$WORK/list/games.tsv"
if [ "${LIBRARIES:-0}" = 1 ]; then
  mkdir -p "$WORK/list/libraries"
  LIST_ACCESS_OUT="$WORK/list/libraries" python3 "$copy/DevTools/Libraries/run.py" > "$WORK/list/libraries.log" || true
  python3 "$here/table.py" libraries "$WORK"/list/libraries/*
fi
