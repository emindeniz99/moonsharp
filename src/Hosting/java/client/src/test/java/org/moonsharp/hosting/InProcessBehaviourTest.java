package org.moonsharp.hosting;

import org.junit.jupiter.api.AfterAll;
import org.junit.jupiter.api.BeforeEach;
import org.junit.jupiter.api.Test;
import org.junit.jupiter.api.TestInstance;

import java.math.BigInteger;
import java.util.ArrayList;
import java.util.List;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;
import java.util.concurrent.Future;

import static org.junit.jupiter.api.Assertions.*;

/**
 * What the in-process transports must guarantee beyond the fixtures: the same behaviour as the worker
 * (reload, isolation, exact numbers), plus what only matters in process: strings cross the JNI boundary
 * intact, .NET exceptions never reach the JVM, and concurrent calls on one context do not corrupt it.
 */
@TestInstance(TestInstance.Lifecycle.PER_CLASS)
abstract class InProcessBehaviourTest {
    InProcessMoonSharp host;

    abstract InProcessMoonSharp open();

    // Opened before the first test rather than in @BeforeAll, so that a missing native build marks the
    // tests as skipped in the report instead of hiding the class.
    @BeforeEach
    void start() {
        if (host == null) host = open();
    }

    @AfterAll
    void stop() {
        if (host != null) host.close();
    }

    @Test
    void reloadingAModuleReplacesItsFunctions() {
        host.create("reload", ContextOptions.DEFAULT);
        assertTrue(host.load("reload", "rules", "return { limit = function() return 5 end }").ok());
        assertEquals(5, host.invoke("reload", "rules", "limit").valueOrThrow().asInt());
        assertTrue(host.load("reload", "rules", "return { limit = function() return 7 end }").ok());
        assertEquals(7, host.invoke("reload", "rules", "limit").valueOrThrow().asInt());
    }

    @Test
    void contextsDoNotShareGlobals() {
        host.create("a", ContextOptions.DEFAULT);
        host.load("a", "m", "counter = 41; return { get = function() return counter end }");
        host.create("b", ContextOptions.DEFAULT);
        host.load("b", "m", "return { get = function() return counter end }");
        assertEquals(41, host.invoke("a", "m", "get").valueOrThrow().asInt());
        assertTrue(host.invoke("b", "m", "get").valueOrThrow().isNull());
    }

    @Test
    void bigIntegerBeyond2pow53IsRejectedNotRounded() {
        // In a Lua 5.2 context, where every number is a double.
        host.create("big", ContextOptions.DEFAULT.withLua52(true));
        host.load("big", "m", "return { echo = function(x) return x end }");
        HostResult r = host.invoke("big", "m", "echo", new BigInteger("9007199254740993"));
        assertFalse(r.ok());
        assertEquals("input", r.error().kind());

        // The default context runs Lua 5.5 and keeps the integer.
        host.create("exact", ContextOptions.DEFAULT);
        host.load("exact", "m", "return { echo = function(x) return x end }");
        assertEquals(new BigInteger("9007199254740993"),
            host.invoke("exact", "m", "echo", new BigInteger("9007199254740993")).valueOrThrow().bigIntegerValue());
    }

    // JNI's own string functions use modified UTF-8, which encodes characters outside the BMP differently
    // from real UTF-8. The bridge passes byte arrays; this catches a regression to GetStringUTFChars.
    @Test
    void textOutsideTheBmpCrossesTheBoundaryIntact() {
        String text = "Grüße, İstanbul 😀 \u0000 end";
        host.create("utf", ContextOptions.DEFAULT);
        host.load("utf", "m", "return { echo = function(s) return s, #s end, len = function(s) return #s end }");
        assertEquals(text, host.invoke("utf", "m", "echo", text).valueOrThrow().asText());
        // MoonSharp strings are UTF-16: the emoji counts as two code units (docs/hosting.md, "Strings").
        assertEquals(text.length(), host.invoke("utf", "m", "len", text).valueOrThrow().asInt());
        assertEquals("😀", host.run("utf", "lit", "return '😀'", null).valueOrThrow().asText());
    }

    // A .NET exception that is not a Lua error would end the JVM if it crossed the native boundary.
    // string.rep past the CLR string limit threw ArgumentOutOfRangeException until the library
    // checked it; it is now a Lua error, as in Lua 5.2, and the context keeps working.
    @Test
    void oversizedResultsAreLuaErrors() {
        host.create("exc", ContextOptions.DEFAULT);
        HostResult r = host.run("exc", "rep", "return string.rep('x', 2^31)", null);
        assertFalse(r.ok());
        assertEquals("runtime", r.error().kind());
        assertTrue(r.error().message().endsWith("resulting string too large"), r.error().message());
        assertEquals(2, host.run("exc", "after", "return 1 + 1", null).valueOrThrow().asInt());
    }

    @Test
    void scriptErrorsAndUnknownFunctionsAreEnvelopes() {
        host.create("err", ContextOptions.DEFAULT);
        host.load("err", "m", "return { fail = function() error('nope') end }");
        for (int i = 0; i < 100; i++) assertEquals("runtime", host.invoke("err", "m", "fail").error().kind());
        assertEquals("host", host.invoke("err", "m", "missing").error().kind());
        assertEquals("host", host.invoke("err", "nomodule", "f").error().kind());
        assertEquals("syntax", host.validate("broken.lua", "return (").error().kind());
    }

    // A disposed context is gone: a call that still names it is refused, and does not run in a new context
    // without the limits of the old one. The same name, created again, is a fresh Lua state without the old modules.
    @Test
    void disposeDropsTheContext() {
        host.create("gone", ContextOptions.DEFAULT.withInstructionLimit(100_000));
        host.load("gone", "m", "return { f = function() return 1 end }");
        assertTrue(host.dispose("gone"));
        assertFalse(host.dispose("gone"));
        for (HostResult r : List.of(host.invoke("gone", "m", "f"), host.run("gone", "t", "for i = 1, 1e6 do end return 1", null),
            host.load("gone", "m", "return {}"), host.validate("gone", "t", "return 1"), host.run("never made", "t", "return 1", null))) {
            assertEquals("host", r.error().kind());
            assertTrue(r.error().message().contains("does not exist"), r.error().message());
        }
        assertTrue(host.invoke("gone", "m", "f").error().message().contains("script context 'gone'"));
        assertFalse(host.unload("gone", "m"));
        host.create("gone", ContextOptions.DEFAULT);
        HostResult r = host.invoke("gone", "m", "f");
        assertEquals("host", r.error().kind());
        assertTrue(r.error().message().contains("not loaded"), r.error().message());
    }

    // The name null is the default context: there from its first use, and with limits only when create made it.
    @Test
    void theDefaultContextHasNoName() {
        host.dispose(null);
        assertEquals(3, host.run(null, "t", "x = 3 return x", null).valueOrThrow().asInt());
        assertEquals(3, host.run(null, "t", "return x", null).valueOrThrow().asInt());
        assertEquals("host", host.run("default", "t", "return x", null).error().kind());
        host.create(null, ContextOptions.DEFAULT.withInstructionLimit(100_000));
        assertEquals("interrupted", host.run(null, "t", "while true do end", null).error().kind());
        assertTrue(host.dispose(null));
        assertFalse(host.dispose(null));
        assertTrue(host.run(null, "t", "return x", null).valueOrThrow().isNull());
    }

    // The library makes no context from what it cannot read: a negative limit would be no limit, and an option
    // bit that it does not know an option that is not set.
    @Test
    void aNegativeLimitOrAnUnknownOptionMakesNoContext() {
        assertEquals(0, NativeBridge.contextCreate(0, -1, 0, 0));
        assertEquals(0, NativeBridge.contextCreate(0, 0, -1, 0));
        assertEquals(0, NativeBridge.contextCreate(0, 0, 0, -1));
        assertEquals(0, NativeBridge.contextCreate(16, 0, 0, 0));
        assertEquals(0, NativeBridge.contextCreate(-1, 0, 0, 0));
        assertEquals(0, NativeBridge.contextCreate(NativeBridge.CONTEXT_INT64, 0, 0, 0));
        long id = NativeBridge.contextCreate(NativeBridge.CONTEXT_INT64 | NativeBridge.CONTEXT_LUA52 | NativeBridge.CONTEXT_LUAU | NativeBridge.CONTEXT_ALLOW_BYTECODE, 1, 1, 1);
        assertTrue(id != 0);
        assertTrue(NativeBridge.contextDispose(id));
    }

    // Luau's syntax is a choice of the context, for validate too; without a context it is Lua 5.2.
    @Test
    void luauSyntaxIsAChoiceOfTheContext() {
        String source = "local n = 7 n //= 2 return `{n}`";
        host.create("luau", ContextOptions.DEFAULT.withLuau(true));
        assertTrue(host.validate("luau", "l", source).ok());
        assertEquals("3", host.run("luau", "l", source, null).valueOrThrow().asText());
        assertEquals("syntax", host.validate("l", source).error().kind());
        host.create("plain", ContextOptions.DEFAULT);
        assertEquals("syntax", host.run("plain", "l", source, null).error().kind());
    }

    // create() replaces a context of the same name, and only a context created with int64 has the module.
    @Test
    void createReplacesTheContextWithTheChosenModules() {
        host.create("opts", ContextOptions.DEFAULT);
        host.load("opts", "m", "return { f = function() return 1 end }");
        host.create("opts", true); // a Lua 5.2 context
        assertEquals("host", host.invoke("opts", "m", "f").error().kind());
        assertEquals("9223372036854775807", host.run("opts", "max", "return tostring(int64.max)", null).valueOrThrow().asText());
        host.create("opts", false);
        assertEquals("runtime", host.run("opts", "max", "return tostring(int64.max)", null).error().kind());
    }

    // The modules are for Lua 5.2. Without the refusal the context had none, and the first script that used them failed.
    @Test
    void int64IsRefusedInALua55Context() {
        var error = assertThrows(IllegalArgumentException.class, () -> host.create("int64", ContextOptions.DEFAULT.withInt64(true)));
        assertTrue(error.getMessage().startsWith("int64 is for lua: '5.2'"), error.getMessage());
    }

    // In process, a script that never returns would hold the Java thread forever: Thread.interrupt() does not
    // reach .NET code. The limits stop it with an error envelope, and the context stays usable.
    @Test
    void limitsStopAScriptThatNeverReturns() {
        host.create("limit", ContextOptions.DEFAULT.withInstructionLimit(100_000));
        HostResult r = host.run("limit", "loop.lua", "while true do end", null);
        assertEquals("interrupted", r.error().kind());
        assertEquals("instruction limit of 100000 exceeded", r.error().message());
        assertEquals(2, host.run("limit", "after", "return 1 + 1", null).valueOrThrow().asInt());

        host.create("time", ContextOptions.DEFAULT.withTimeLimitMs(50));
        long t0 = System.nanoTime();
        r = host.run("time", "loop.lua", "local ok = pcall(function() while true do end end)", null);
        assertEquals("interrupted", r.error().kind());
        assertEquals("time limit of 50 ms exceeded", r.error().message());
        assertTrue(System.nanoTime() - t0 < 5_000_000_000L, "stopped within 5 s");
    }

    // A script that fills its context stops itself: the other contexts of the process go on, and create gives it a
    // new one.
    @Test
    void aContextOverItsMemoryLimitDoesNotTouchTheOthers() {
        ContextOptions options = ContextOptions.DEFAULT.withMemoryLimit(4L << 20).withInstructionLimit(10_000_000);
        host.create("full", options);
        host.create("other", options);
        for (int i = 0; i < 2; i++) {
            HostResult r = host.run("full", "fill.lua", "held = held or {} while true do held[#held + 1] = {} end", null);
            assertEquals("runtime", r.error().kind());
            assertTrue(r.error().message().endsWith("not enough memory"), r.error().message());
            assertEquals(1000, host.run("other", "small.lua", "local t = {} for i = 1, 1000 do t[i] = {} end return #t", null).valueOrThrow().asInt());
        }
        host.create("full", options);
        assertEquals(2, host.run("full", "after", "return 1 + 1", null).valueOrThrow().asInt());
    }

    // Recursion through a CLR callback used to overflow the .NET stack, which ended the JVM. The stack guard
    // must turn it into a Lua error even on a Java thread with a small stack (in-process calls run on the
    // caller's stack; the default is 1 MB).
    @Test
    void recursionThroughACallbackIsAnErrorOnASmallJavaStack() throws Exception {
        HostResult[] r = new HostResult[2];
        Thread t = new Thread(null, () -> {
            host.create("guard", ContextOptions.DEFAULT);
            r[0] = host.run("guard", "gsub.lua", "local function f(s) return (string.gsub(s, '.', f)) end return f('x')", null);
            r[1] = host.run("guard", "after", "return 1 + 1", null);
        }, "small-stack", 256 * 1024);
        t.start();
        t.join();
        assertEquals("runtime", r[0].error().kind());
        assertTrue(r[0].error().message().endsWith("C stack overflow"), r[0].error().message());
        assertEquals(2, r[1].valueOrThrow().asInt());
    }

    // One context per thread runs in parallel and stays isolated.
    @Test
    void threadsWithTheirOwnContextsRunInParallel() throws Exception {
        ExecutorService exec = Executors.newFixedThreadPool(8);
        List<Future<Integer>> results = new ArrayList<>();
        for (int t = 0; t < 8; t++) {
            String ctx = "par" + t;
            host.create(ctx, ContextOptions.DEFAULT);
            int base = t * 1000;
            results.add(exec.submit(() -> {
                host.load(ctx, "sum", "return { add = function(a, b) return a + b end }").valueOrThrow();
                int last = 0;
                for (int i = 0; i < 1000; i++) last = host.invoke(ctx, "sum", "add", base, i).valueOrThrow().asInt();
                return last;
            }));
        }
        for (int t = 0; t < 8; t++) assertEquals(t * 1000 + 999, results.get(t).get());
        exec.shutdown();
    }

    // A ScriptHost is not thread-safe; the per-context lock must serialize calls on a shared context.
    // Without it MoonSharp rejects the second caller ("Cannot enter the same MoonSharp processor from two
    // different threads") and calls fail at random.
    @Test
    void callsOnOneContextFromManyThreadsAreSerialized() throws Exception {
        host.create("shared", ContextOptions.DEFAULT);
        host.load("shared", "counter", "local n = 0; return { inc = function() n = n + 1; return n end, get = function() return n end }");
        ExecutorService exec = Executors.newFixedThreadPool(8);
        List<Future<?>> fs = new ArrayList<>();
        for (int t = 0; t < 8; t++)
            fs.add(exec.submit(() -> {
                for (int i = 0; i < 2000; i++) host.invoke("shared", "counter", "inc").valueOrThrow();
                return null;
            }));
        for (Future<?> f : fs) f.get();
        exec.shutdown();
        assertEquals(16000, host.invoke("shared", "counter", "get").valueOrThrow().asInt());
    }
}
