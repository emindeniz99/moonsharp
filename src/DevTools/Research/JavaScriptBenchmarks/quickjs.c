// QuickJS-ng for the programs: quickjs LIST. The same output as Programs.cs of our host and Jint.cs.
#include <malloc.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <sys/resource.h>
#include <time.h>
#include "quickjs.h"

static double now(void) { struct timespec t; clock_gettime(CLOCK_MONOTONIC, &t); return t.tv_sec * 1e3 + t.tv_nsec / 1e6; }

static char *read_file(const char *path, size_t *length)
{
    FILE *f = fopen(path, "rb");
    if (!f) { fprintf(stderr, "no file %s\n", path); exit(2); }
    fseek(f, 0, SEEK_END); *length = ftell(f); rewind(f);
    char *text = malloc(*length + 1);
    if (fread(text, 1, *length, f) != *length) exit(2);
    text[*length] = 0; fclose(f);
    return text;
}

static JSValue js_print(JSContext *c, JSValueConst self, int n, JSValueConst *a) { const char *s = JS_ToCString(c, a[0]); if (!s) return JS_EXCEPTION; puts(s); JS_FreeCString(c, s); return JS_UNDEFINED; }
static JSValue js_clock(JSContext *c, JSValueConst self, int n, JSValueConst *a) { return JS_NewFloat64(c, now()); }
static JSValue js_allocated(JSContext *c, JSValueConst self, int n, JSValueConst *a) { return JS_NewFloat64(c, 0); } // it counts references
static JSValue js_used(JSContext *c, JSValueConst self, int n, JSValueConst *a) { JS_RunGC(JS_GetRuntime(c)); struct mallinfo2 m = mallinfo2(); return JS_NewFloat64(c, m.uordblks + m.hblkhd); }
static JSValue js_read(JSContext *c, JSValueConst self, int n, JSValueConst *a)
{
    size_t length; const char *path = JS_ToCString(c, a[0]); char *text = read_file(path, &length);
    JSValue v = JS_NewStringLen(c, text, length); free(text); JS_FreeCString(c, path); return v;
}

static int failed(JSContext *c)
{
    JSValue e = JS_GetException(c), stack = JS_GetPropertyStr(c, e, "stack"); const char *s = JS_ToCString(c, e), *t = JS_ToCString(c, stack);
    printf("FAILED %s\n%s\n", s ? s : "?", t ? t : ""); return 1;
}

int main(int argc, char **argv)
{
    JSRuntime *r = JS_NewRuntime(); JS_SetMaxStackSize(r, 200 << 20);
    JSContext *c = JS_NewContext(r), *of; JSValue global = JS_GetGlobalObject(c);
    JS_SetPropertyStr(c, global, "print", JS_NewCFunction(c, js_print, "print", 1));
    JS_SetPropertyStr(c, global, "clock", JS_NewCFunction(c, js_clock, "clock", 0));
    JS_SetPropertyStr(c, global, "allocated", JS_NewCFunction(c, js_allocated, "allocated", 0));
    JS_SetPropertyStr(c, global, "used", JS_NewCFunction(c, js_used, "used", 0));
    JS_SetPropertyStr(c, global, "readText", JS_NewCFunction(c, js_read, "readText", 1));
    size_t length; double began = now(); char *list = read_file(argv[1], &length), *next = list, *path; int ret;

    while ((path = strsep(&next, "\n")) && *path) {
        char *text = read_file(path, &length);
        if (!*next) printf("LOAD %.3f\n", now() - began); // the last: the rounds
        JSValue v = JS_Eval(c, text, length, path, JS_EVAL_TYPE_GLOBAL);
        if (JS_IsException(v)) return failed(c);
        JS_FreeValue(c, v); free(text);
    }

    while ((ret = JS_ExecutePendingJob(r, &of)) > 0) ;
    if (ret < 0) return failed(of);
    struct rusage u; getrusage(RUSAGE_SELF, &u); printf("PEAK %ld\n", u.ru_maxrss / 1024);
    return 0;
}
