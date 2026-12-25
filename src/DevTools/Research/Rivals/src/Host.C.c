/* The game programs with a C engine: QuickJS-ng with games.js (-DQUICKJS), or Lua with the text of games-only.py.
 *
 *   app games FILE REPETITIONS SCALE   each program: name, best and median ns per step, as src/Main.cs prints them
 *   app check FILE                     what each program returns for a twentieth of its steps
 *
 * C calls each function once per repetition, as Main.cs does.
 */
#include <math.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <time.h>

static double now(void) { struct timespec t; clock_gettime(CLOCK_MONOTONIC, &t); return t.tv_sec * 1e9 + t.tv_nsec; }
static int ascending(const void *a, const void *b) { double x = *(const double *)a, y = *(const double *)b; return (x > y) - (x < y); }
static void fail(const char *text) { fprintf(stderr, "%s\n", text ? text : "error"); exit(1); }

static char *read_file(const char *path, size_t *length)
{
  FILE *f = fopen(path, "rb");
  char *text;
  if (!f) fail(path);
  fseek(f, 0, SEEK_END); *length = ftell(f); rewind(f);
  text = malloc(*length + 1);
  if (fread(text, 1, *length, f) != *length) fail(path);
  text[*length] = 0;
  fclose(f);
  return text;
}

static void show(const char *name, int none, double value) { if (none) printf("%s\tnil\n", name); else printf("%s\t%.10g\n", name, value); }

#ifdef QUICKJS
#include "quickjs.h"
static JSContext *ctx;
static JSValue games;
static JSPropertyEnum *names;

static JSValue checked(JSValue v)
{
  if (JS_IsException(v)) { JSValue e = JS_GetException(ctx); fail(JS_ToCString(ctx, e)); }
  return v;
}

static int open_file(const char *path)
{
  size_t length; uint32_t count;
  char *text = read_file(path, &length);
  JSRuntime *rt = JS_NewRuntime();
  ctx = JS_NewContext(rt);
  games = checked(JS_Eval(ctx, text, length, path, JS_EVAL_TYPE_GLOBAL));
  JS_GetOwnPropertyNames(ctx, &names, &count, games, JS_GPN_STRING_MASK);
  return (int)count;
}

static JSValue current;
static const char *pick(int i, double *steps)
{
  current = JS_GetProperty(ctx, games, names[i].atom);
  JS_ToFloat64(ctx, steps, JS_GetPropertyStr(ctx, current, "steps"));
  return JS_AtomToCString(ctx, names[i].atom);
}

static int run(double n, double *result)
{
  JSValue argument = JS_NewNumber(ctx, n);
  JSValue v = checked(JS_Call(ctx, current, JS_UNDEFINED, 1, &argument));
  int none = JS_IsUndefined(v);
  if (!none) JS_ToFloat64(ctx, result, v);
  JS_FreeValue(ctx, v);
  return none;
}
#else
#include "lauxlib.h"
#include "lua.h"
#include "lualib.h"
static lua_State *L;

static int add_case(lua_State *l) /* CASE(name, f, steps) */
{
  lua_getfield(l, LUA_REGISTRYINDEX, "list");
  lua_createtable(l, 3, 0);
  for (int i = 1; i <= 3; i++) { lua_pushvalue(l, i); lua_rawseti(l, -2, i); }
  lua_rawseti(l, -2, lua_rawlen(l, -2) + 1);
  return 0;
}

static int open_file(const char *path)
{
  L = luaL_newstate();
  luaL_openlibs(L);
  lua_newtable(L); lua_setfield(L, LUA_REGISTRYINDEX, "list");
  lua_register(L, "CASE", add_case);
  if (luaL_dofile(L, path)) fail(lua_tostring(L, -1));
  lua_settop(L, 0);
  lua_getfield(L, LUA_REGISTRYINDEX, "list");
  return (int)lua_rawlen(L, 1);
}

static const char *pick(int i, double *steps)
{
  lua_settop(L, 1);
  lua_rawgeti(L, 1, i + 1);
  lua_rawgeti(L, 2, 1); lua_rawgeti(L, 2, 3); lua_rawgeti(L, 2, 2);
  *steps = lua_tonumber(L, 4);
  return lua_tostring(L, 3);
}

static int run(double n, double *result)
{
  int none;
  lua_pushvalue(L, 5);
  lua_pushinteger(L, (lua_Integer)n);
  if (lua_pcall(L, 1, 1, 0)) fail(lua_tostring(L, -1));
  none = lua_isnil(L, -1);
  *result = lua_tonumber(L, -1);
  lua_pop(L, 1);
  return none;
}
#endif

int main(int argc, char **argv)
{
  int check, repetitions = 1, count;
  double scale = 0.05;
  if (argc < 3) return 0;
  check = !strcmp(argv[1], "check");
  if (!check) { repetitions = atoi(argv[3]); scale = atof(argv[4]); }
  count = open_file(argv[2]);
  for (int i = 0; i < count; i++) {
    double n, result = 0, *times = malloc(repetitions * sizeof(double));
    const char *name = pick(i, &n);
    n = fmax(1, floor(n * scale));
    if (check) { int none = run(n, &result); show(name, none, result); continue; }
    run(n, &result);
    for (int r = 0; r < repetitions; r++) { double start = now(); run(n, &result); times[r] = (now() - start) / n; }
    qsort(times, repetitions, sizeof(double), ascending);
    printf("%s\t%.1f\t%.1f\n", name, times[0], times[repetitions / 2]);
    fflush(stdout);
  }
  return 0;
}
