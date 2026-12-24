// The libcg.so of a program that counts its write barriers (UnityLocal's COUNT_BARRIERS=1): what Program.cs calls around the
// part it counts goes to the counters in the program.
#define _GNU_SOURCE
#include <dlfcn.h>

void cg_zero(void) { ((void (*)(void))dlsym(RTLD_DEFAULT, "barriers_zero"))(); }
void cg_dump(const char *name) { ((void (*)(const char *))dlsym(RTLD_DEFAULT, "barriers_dump"))(name); }
