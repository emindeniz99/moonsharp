// QuickJS-ng for the bench (QuickJs.cs): one realm at a time in a thread, with the $262 that QuickJS-ng's own run-test262.c makes. That
// file is compiled into this one, so agents, realms, imports and detached buffers are its own. What is a test, how it runs and whether
// it passed is the bench's.
#define main run_test262_main
#include "run-test262.c"
#undef main

typedef struct {
    ThreadLocalStorage tls; // first: the runtime's opaque pointer, for the functions of run-test262.c
    JSRuntime *rt;
    JSContext *ctx;
    char *filename;
    char *printed;
    size_t length;
    int loads; // imports that were asked for
} Realm;

static JSModuleDef *bench_load(JSContext *ctx, const char *name, void *opaque, JSValueConst attributes)
{
    Realm *r = opaque;
    r->loads++;
    return js_module_loader_test(ctx, name, r->filename, attributes);
}

static JSValue bench_print(JSContext *ctx, JSValueConst this_val, int argc, JSValueConst *argv)
{
    Realm *r = JS_GetRuntimeOpaque(JS_GetRuntime(ctx));
    size_t len;
    const char *s = JS_ToCStringLen(ctx, &len, argc > 0 ? argv[0] : JS_UNDEFINED);

    if (!s)
        return JS_EXCEPTION;

    r->printed = realloc(r->printed, r->length + len + 2);
    memcpy(r->printed + r->length, s, len);
    r->length += len;
    r->printed[r->length++] = '\n';
    r->printed[r->length] = 0;
    JS_FreeCString(ctx, s);
    return JS_UNDEFINED;
}

Realm *bench_open(const char *filename, int can_block, int raw)
{
    Realm *r = calloc(1, sizeof(*r));
    init_thread_local_storage(&r->tls);
    r->filename = strdup(filename);
    r->rt = new_runtime();
    JS_SetRuntimeOpaque(r->rt, r);
    js_std_init_handlers(r->rt);
    r->ctx = JS_NewCustomContext(r->rt);
    JS_SetCanBlock(r->rt, can_block);
    JS_SetModuleLoaderFunc2(r->rt, NULL, bench_load, NULL, r);

    if (!raw)
        add_helpers(r->ctx);

    JSValue global = JS_GetGlobalObject(r->ctx);
    JS_SetPropertyStr(r->ctx, global, "print", JS_NewCFunction(r->ctx, bench_print, "print", 1));
    JS_FreeValue(r->ctx, global);
    return r;
}

// "phase|name|message" of the pending exception; for a value that is no object the name is empty.
static char *bench_error(JSContext *ctx, char phase)
{
    JSValue e = JS_GetException(ctx), c = JS_UNDEFINED, n = JS_UNDEFINED;
    const char *name = NULL, *message;
    char *result;

    if (JS_IsObject(e)) {
        c = JS_GetPropertyStr(ctx, e, "constructor");

        if (JS_IsObject(c))
            n = JS_GetPropertyStr(ctx, c, "name");

        if (JS_IsString(n))
            name = JS_ToCString(ctx, n);
    }

    message = JS_ToCString(ctx, e);
    size_t size = strlen(name ? name : "") + strlen(message ? message : "") + 4;
    result = malloc(size);
    snprintf(result, size, "%c|%s|%s", phase, name ? name : "", message ? message : "");
    JS_FreeCString(ctx, name);
    JS_FreeCString(ctx, message);
    JS_FreeValue(ctx, JS_GetException(ctx));
    JS_FreeValue(ctx, n);
    JS_FreeValue(ctx, c);
    JS_FreeValue(ctx, e);
    return result;
}

// Null, or the error.
char *bench_jobs(Realm *r)
{
    JSContext *ctx;
    int ret;

    while ((ret = JS_ExecutePendingJob(r->rt, &ctx)) > 0)
        ;

    return ret < 0 ? bench_error(r->ctx, 'R') : NULL;
}

char *bench_run(Realm *r, const char *source, size_t length, const char *filename, int module)
{
    JSContext *ctx = r->ctx;
    r->loads = 0;
    JSValue code = JS_Eval(ctx, source, length, filename, (module ? JS_EVAL_TYPE_MODULE : JS_EVAL_TYPE_GLOBAL) | JS_EVAL_FLAG_COMPILE_ONLY);

    if (JS_IsException(code))
        return bench_error(ctx, r->loads ? 'S' : 'P'); // the text was read to its end before the first import

    if (module && JS_ResolveModule(ctx, code) < 0) {
        JS_FreeValue(ctx, code);
        return bench_error(ctx, 'S');
    }

    JSValue result = JS_EvalFunction(ctx, code);
    char *error = NULL;

    if (JS_IsException(result))
        return bench_error(ctx, module ? 'A' : 'R'); // a module is linked in JS_EvalFunction

    if (module) {
        error = bench_jobs(r);
        JSPromiseStateEnum state = JS_PromiseState(ctx, result);

        if (!error && state == JS_PROMISE_REJECTED) {
            JS_Throw(ctx, JS_PromiseResult(ctx, result));
            error = bench_error(ctx, 'A');
        } else if (!error && state == JS_PROMISE_PENDING) {
            error = strdup("R||the promise of the module is pending");
        }
    }

    JS_FreeValue(ctx, result);
    return error;
}

const char *bench_printed(Realm *r) { return r->printed ? r->printed : ""; }
void bench_forget(Realm *r) { r->length = 0; free(r->printed); r->printed = NULL; }
void bench_free(char *p) { free(p); }

void bench_close(Realm *r)
{
    js_agent_free(r->ctx);
    JS_FreeContext(r->ctx);
    js_std_free_handlers(r->rt);
    JS_FreeRuntime(r->rt);
    free(r->filename);
    free(r->printed);
    free(r);
}
