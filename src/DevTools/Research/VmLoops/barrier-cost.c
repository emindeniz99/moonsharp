// What a write barrier costs on this processor. Stands in for one that marks the page of a store in a table of bits, with an
// atomic or that orders nothing (relaxed) or everything (seq_cst). No code of another program is in here.
//   cc -O2 -o cost barrier-cost.c && ./cost        (on ARM64 also: cc -O2 -march=armv8.1-a -o cost-lse barrier-cost.c)
// Prints nanoseconds for each store: smallest of 15 runs.
#define _GNU_SOURCE
#include <stdint.h>
#include <stdio.h>
#include <stdlib.h>
#include <time.h>

#define NOINLINE __attribute__((noinline))
typedef struct { void *object; double number; int type; } value;   // 24 bytes, as a slot of the value stack
static uint64_t bits[1 << 12];

static double now(void) { struct timespec t; clock_gettime(CLOCK_MONOTONIC, &t); return t.tv_sec * 1e9 + t.tv_nsec; }
static NOINLINE void mark(void *p, int order) {
    uintptr_t page = (uintptr_t)p >> 12;
    uint64_t *word = &bits[(page >> 6) & ((1 << 12) - 1)], bit = 1ull << (page & 63);
    if (order == 0) __atomic_fetch_or(word, bit, __ATOMIC_RELAXED);
    else if (order == 1) __atomic_fetch_or(word, bit, __ATOMIC_SEQ_CST);
    else if (!(__atomic_load_n(word, __ATOMIC_RELAXED) & bit)) __atomic_fetch_or(word, bit, __ATOMIC_RELAXED);
}
static inline void keep(void) { __asm__ volatile("" ::: "memory"); }

// The slots of one small stack again and again; numbers, so the reference is null before and after.
#define LOOP(name, STORE) static NOINLINE void name(value *s, int n, int slots) { \
    for (int i = 0, k = 0; i < n; i++) { value *v = &s[k]; STORE; v->number = i; v->type = 3; keep(); if (++k == slots) k = 0; } }
LOOP(store, v->object = NULL)
LOOP(store_mark, v->object = NULL; keep(); mark(v, 0))
LOOP(store_mark_seq, v->object = NULL; keep(); mark(v, 1))
LOOP(store_look, v->object = NULL; keep(); mark(v, 2))
LOOP(compare, if (v->object != NULL) { v->object = NULL; keep(); mark(v, 0); })
// The same, where the reference really changes each time, so the comparison is only a price.
#define TWO ((i / slots) & 1 ? (void *)s : (void *)bits)
LOOP(change_mark, v->object = TWO; keep(); mark(v, 0))
LOOP(change_compare, void *x = TWO; if (v->object != x) { v->object = x; keep(); mark(v, 0); })

int main(void) {
    enum { N = 2000000 };
    static const struct { const char *name; void (*run)(value *, int, int); } cases[] = {
        { "store alone", store }, { "store, mark (relaxed)", store_mark }, { "store, mark (seq_cst)", store_mark_seq },
        { "store, look at the bit, mark if clear", store_look }, { "compare first: same reference, no store", compare },
        { "another reference: store, mark", change_mark }, { "another reference: compare, store, mark", change_compare } };
    printf("%-42s %10s %14s\n", "ns for each store", "8 slots", "4 MB of slots");
    for (size_t c = 0; c < sizeof cases / sizeof *cases; c++) {
        printf("%-42s", cases[c].name);
        for (int big = 0; big < 2; big++) {
            int slots = big ? (4 << 20) / (int)sizeof(value) : 8;
            value *s = aligned_alloc(4096, 8 << 20);
            for (int i = 0; i < slots; i++) s[i] = (value){ 0 };
            double best = 1e18;
            for (int r = 0; r < 15; r++) { double t = now(); cases[c].run(s, N, slots); t = now() - t; if (t < best) best = t; }
            printf(big ? " %14.2f" : " %10.2f", best / N);
            free(s);
        }
        printf("\n");
    }
    return 0;
}
