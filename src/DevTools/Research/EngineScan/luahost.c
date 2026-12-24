#include <dlfcn.h>
#include <stdio.h>
typedef struct lua_State L;
int main(int c, char **v) {
  void *h = dlopen(v[1], RTLD_NOW); if (!h) { puts(dlerror()); return 1; }
  L *(*ns)(void) = dlsym(h, "luaL_newstate"); void (*ol)(L*) = dlsym(h, "luaL_openlibs"); void (*ol2)(L*,int,int) = dlsym(h, "luaL_openselectedlibs");
  int (*lx)(L*, const char*, const char*) = dlsym(h, "luaL_loadfilex"); int (*lf)(L*, const char*) = dlsym(h, "luaL_loadfile");
  int (*pk)(L*,int,int,int,long,void*) = dlsym(h, "lua_pcallk"); int (*pc)(L*,int,int,int) = dlsym(h, "lua_pcall");
  const char *(*ts)(L*,int,size_t*) = dlsym(h, "lua_tolstring");
  L *s = ns(); if (ol) ol(s); else ol2(s, ~0, 0);
  int r = lx ? lx(s, v[2], 0) : lf(s, v[2]);
  if (!r) r = pk ? pk(s,0,0,0,0,0) : pc(s,0,0,0);
  if (r) { printf("error %s\n", ts(s,-1,0)); return 1; }
  return 0;
}
