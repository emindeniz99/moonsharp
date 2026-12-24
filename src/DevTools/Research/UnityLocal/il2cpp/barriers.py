#!/usr/bin/env python3
"""barriers.py CPP_DIR: makes the C++ that il2cpp wrote count its write barriers (unity-il2cpp.sh with COUNT_BARRIERS=1).

Each Il2CppCodeGenWriteBarrier in a generated .cpp becomes a counter of its own, named after the C++ function it is in,
which has the name of the C# method. barriers_zero and barriers_dump (called by VmLoops' barriers.c) start and print the counts.
Barriers inside libil2cpp, such as those of Array.Copy, are not counted.
"""
from pathlib import Path
import sys

HEADER = """#pragma once
struct BarrierSite { const char* name; int line; long count; bool known; BarrierSite* next; };
extern BarrierSite* g_barrier_sites;
static inline void barrier_hit(BarrierSite* s) { if (!s->known) { s->known = true; s->next = g_barrier_sites; g_barrier_sites = s; } s->count++; }
#define COUNT_BARRIER(...) do { static BarrierSite s = { __FUNCTION__, __LINE__ }; barrier_hit(&s); } while (0)
"""
SOURCE = """#include "barriers.h"
#include <algorithm>
#include <cstdio>
#include <cstdlib>
#include <vector>
BarrierSite* g_barrier_sites;
extern "C" __attribute__((visibility("default"), used)) void barriers_zero() { for (BarrierSite* s = g_barrier_sites; s; s = s->next) s->count = 0; }
// "name operations": the barriers for each operation, and the places with the most of them, as many as TOP says.
extern "C" __attribute__((visibility("default"), used)) void barriers_dump(const char* label)
{
    char name[256] = ""; double n = 1;
    sscanf(label, "%255s %lf", name, &n);
    long all = 0; std::vector<BarrierSite*> sites;
    for (BarrierSite* s = g_barrier_sites; s; s = s->next) if (s->count) { all += s->count; sites.push_back(s); }
    printf("%s\\t%.1f\\n", name, all / n);
    std::sort(sites.begin(), sites.end(), [](BarrierSite* a, BarrierSite* b) { return a->count > b->count; });
    size_t top = getenv("TOP") ? atoi(getenv("TOP")) : 0;
    for (size_t k = 0; k < sites.size() && k < top; k++) printf("\\t%.1f\\t%s:%d\\n", sites[k]->count / n, sites[k]->name, sites[k]->line);
    fflush(stdout);
}
"""
folder = Path(sys.argv[1])
found = 0
for f in folder.glob("*.cpp"):
    text = f.read_text(encoding="utf-8-sig", errors="surrogateescape")
    count = text.count("Il2CppCodeGenWriteBarrier(")
    if count:
        found += count
        f.write_text('#include "barriers.h"\n' + text.replace("Il2CppCodeGenWriteBarrier(", "COUNT_BARRIER("), encoding="utf-8", errors="surrogateescape")
(folder / "barriers.h").write_text(HEADER)
(folder / "barriers.cpp").write_text(SOURCE)
print(found, "write barriers in the generated code")
sys.exit(found == 0)
