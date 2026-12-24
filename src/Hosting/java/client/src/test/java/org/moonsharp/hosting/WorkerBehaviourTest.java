package org.moonsharp.hosting;

import org.junit.jupiter.api.Test;
import org.junit.jupiter.api.Timeout;

import java.io.BufferedReader;
import java.io.Writer;
import java.math.BigInteger;
import java.nio.charset.StandardCharsets;
import java.util.List;
import java.util.concurrent.TimeUnit;
import java.util.Map;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;
import java.util.concurrent.Future;
import java.util.ArrayList;

import static org.junit.jupiter.api.Assertions.*;

class WorkerBehaviourTest {

    // A script update must take effect on the next call, without restarting the worker.
    @Test
    void reloadingAModuleReplacesItsFunctions() {
        try (MoonSharpWorker w = MoonSharpWorker.startDll(Fixtures.hostDll())) {
            w.create("c", ContextOptions.DEFAULT);
            assertTrue(w.load("c", "rules", "return { limit = function() return 5 end }").ok());
            assertEquals(5, w.invoke("c", "rules", "limit").valueOrThrow().asInt());

            assertTrue(w.load("c", "rules", "return { limit = function() return 7 end }").ok());
            assertEquals(7, w.invoke("c", "rules", "limit").valueOrThrow().asInt());
        }
    }

    // A call that names a context nobody created, or one that was disposed, is refused: it would run in a new
    // context without the limits that the caller gave the one it meant. Without a name it is the default context.
    @Test
    void aNamedContextMustHaveBeenCreated() {
        try (MoonSharpWorker w = MoonSharpWorker.startDll(Fixtures.hostDll())) {
            w.create("gone", ContextOptions.DEFAULT.withInstructionLimit(100_000));
            assertEquals("interrupted", w.run("gone", "t", "while true do end", null).error().kind());
            assertTrue(w.dispose("gone"));
            assertFalse(w.dispose("gone"));
            for (HostResult r : List.of(w.invoke("gone", "m", "f"), w.run("gone", "t", "for i = 1, 1e6 do end return 1", null),
                w.load("gone", "m", "return {}"), w.validate("gone", "t", "return 1"), w.run("never made", "t", "return 1", null))) {
                assertEquals("host", r.error().kind());
                assertTrue(r.error().message().contains("does not exist"), r.error().message());
            }
            assertTrue(w.invoke("gone", "m", "f").error().message().contains("script context 'gone'"));
            assertFalse(w.unload("gone", "m"));

            assertEquals(3, w.run(null, "t", "x = 3 return x", null).valueOrThrow().asInt());
            assertEquals(3, w.run(null, "t", "return x", null).valueOrThrow().asInt());
            assertEquals("host", w.run("default", "t", "return x", null).error().kind());
            w.create(null, ContextOptions.DEFAULT.withInstructionLimit(100_000));
            assertEquals("interrupted", w.run(null, "t", "while true do end", null).error().kind());
            assertTrue(w.dispose(null));
            assertFalse(w.dispose(null));
            assertTrue(w.run(null, "t", "return x", null).valueOrThrow().isNull());
        }
    }

    // Contexts are independent Lua states: globals set in one are invisible in another.
    @Test
    void contextsDoNotShareGlobals() {
        try (MoonSharpWorker w = MoonSharpWorker.startDll(Fixtures.hostDll())) {
            w.create("a", ContextOptions.DEFAULT);
            w.load("a", "m", "counter = 41; return { get = function() return counter end }");
            w.create("b", ContextOptions.DEFAULT);
            w.load("b", "m", "return { get = function() return counter end }");
            assertEquals(41, w.invoke("a", "m", "get").valueOrThrow().asInt());
            assertTrue(w.invoke("b", "m", "get").valueOrThrow().isNull());
        }
    }

    // The host remembers the functions it has found: "b\nc" of module a is not c of module "a\nb".
    @Test
    void moduleAndFunctionNamesStaySeparate() {
        try (MoonSharpWorker w = MoonSharpWorker.startDll(Fixtures.hostDll())) {
            w.create("c", ContextOptions.DEFAULT);
            w.load("c", "a\nb", "return { c = function() return 'first' end }");
            w.load("c", "a", "return { ['b\\nc'] = function() return 'second' end }");
            assertEquals("first", w.invoke("c", "a\nb", "c").valueOrThrow().asText());
            assertEquals("second", w.invoke("c", "a", "b\nc").valueOrThrow().asText());
        }
    }

    // Reading a request took time that grew with the square of the nesting: 7 s at 80,000 levels, outside every limit.
    @Test
    @Timeout(value = 20, threadMode = Timeout.ThreadMode.SEPARATE_THREAD)
    void deeplyNestedArgumentsAreAnsweredAtOnceWithTheirId() throws Exception {
        Process p = new ProcessBuilder("dotnet", Fixtures.hostDll(), "worker").start();
        try (Writer in = p.outputWriter(StandardCharsets.UTF_8); BufferedReader out = p.inputReader(StandardCharsets.UTF_8)) {
            in.write("{\"op\":\"load\",\"module\":\"m\",\"source\":\"return { f = print }\",\"id\":1}\n");
            in.write("{\"op\":\"invoke\",\"module\":\"m\",\"function\":\"f\",\"args\":" + "[".repeat(1_000_000) + "]".repeat(1_000_000) + ",\"id\":2}\n");
            in.flush();
            assertTrue(out.readLine().startsWith("{\"id\":1,\"result\":{\"ok\":true"));
            String reply = out.readLine();
            assertTrue(reply.startsWith("{\"id\":2,\"result\":{\"ok\":false,\"error\":{\"kind\":\"input\""), reply);
        } finally {
            p.destroyForcibly();
        }
    }

    // Every endless recursion was a reply of 2 MB, with the same frame 65,000 times.
    @Test
    void theStackOfAnEndlessRecursionIsCut() {
        try (MoonSharpWorker w = MoonSharpWorker.startDll(Fixtures.hostDll())) {
            w.create("c", ContextOptions.DEFAULT);
            HostResult r = w.run("c", "t", "local function f(n) return 1 + f(n) end\nlocal function g() return 1 + f(1) end\nreturn g()", null);
            assertTrue(r.error().message().endsWith("stack overflow"), r.error().message());
            List<String> stack = r.error().stack();
            assertEquals(101, stack.size());
            assertTrue(stack.get(0).startsWith("f "), stack.get(0));
            assertEquals("...", stack.get(50));
            assertTrue(stack.get(99).startsWith("g "), stack.get(99));
        }
    }

    // Java BigInteger arguments travel as exact JSON integers, so the host can reject what a double would round.
    @Test
    void bigIntegerBeyond2pow53IsRejectedNotRounded() {
        try (MoonSharpWorker w = MoonSharpWorker.startDll(Fixtures.hostDll())) {
            // In a Lua 5.2 context, where every number is a double.
            w.create("c", ContextOptions.DEFAULT.withLua52(true));
            w.load("c", "m", "return { echo = function(x) return x end }");
            assertEquals(new BigInteger("9007199254740992"),
                w.invoke("c", "m", "echo", new BigInteger("9007199254740992")).valueOrThrow().bigIntegerValue());

            HostResult r = w.invoke("c", "m", "echo", new BigInteger("9007199254740993"));
            assertFalse(r.ok());
            assertEquals("input", r.error().kind());

            // The default context runs Lua 5.5 and keeps the integer.
            w.create("d", ContextOptions.DEFAULT);
            w.load("d", "m", "return { echo = function(x) return x end }");
            assertEquals(new BigInteger("9007199254740993"),
                w.invoke("d", "m", "echo", new BigInteger("9007199254740993")).valueOrThrow().bigIntegerValue());
        }
    }

    // A misspelled option was ignored: the context had no limit, and nothing said so.
    @Test
    void aFieldThatTheWorkerDoesNotKnowIsAnError() throws Exception {
        Process p = new ProcessBuilder("dotnet", Fixtures.hostDll(), "worker").start();
        try (Writer in = p.outputWriter(StandardCharsets.UTF_8); BufferedReader out = p.inputReader(StandardCharsets.UTF_8)) {
            in.write("{\"id\":1,\"op\":\"create\",\"context\":\"c\",\"memorylimit\":1000000}\n");
            in.write("{\"id\":2,\"op\":\"load\",\"context\":\"c\",\"source\":\"return {}\"}\n");
            in.write("{\"id\":3,\"op\":\"create\",\"context\":\"c\",\"memoryLimit\":1000000}\n");
            in.flush();
            String misspelled = out.readLine();
            assertTrue(misspelled.contains("'create' has no field 'memorylimit'"), misspelled);
            String missing = out.readLine();
            assertTrue(missing.contains("'load' needs the field 'module'"), missing);
            assertTrue(out.readLine().contains("\"ok\":true"));
        } finally {
            p.destroyForcibly();
        }
    }

    // The input ends when a JVM is killed. The worker saw that after the call that ran, so an endless script kept a
    // processor busy until somebody stopped the process by hand.
    @Test
    void anEndlessScriptDoesNotOutliveTheInput() throws Exception {
        Process p = new ProcessBuilder("dotnet", Fixtures.hostDll(), "worker").start();
        try (BufferedReader out = p.inputReader(StandardCharsets.UTF_8)) {
            try (Writer in = p.outputWriter(StandardCharsets.UTF_8)) {
                in.write("{\"id\":1,\"op\":\"run\",\"source\":\"return 1\"}\n");
                in.write("{\"id\":2,\"op\":\"run\",\"source\":\"while true do end\"}\n");
            }
            assertTrue(out.readLine().startsWith("{\"id\":1,\"result\":{\"ok\":true"));
            assertTrue(p.waitFor(30, TimeUnit.SECONDS), "the worker runs on");
            assertEquals(1, p.exitValue());
        } finally {
            p.destroyForcibly();
        }
    }

    @Test
    void aWrongPathOfTheHostIsNamed() {
        WorkerException e = assertThrows(WorkerException.class, () -> MoonSharpWorker.startDll("/no/such/moonsharp-host.dll"));
        assertTrue(e.getMessage().contains("/no/such/moonsharp-host.dll"), e.getMessage());
    }

    // Luau's syntax is a choice of the context, for validate too; without a context it is Lua 5.2.
    @Test
    void luauSyntaxIsAChoiceOfTheContext() {
        try (MoonSharpWorker w = MoonSharpWorker.startDll(Fixtures.hostDll())) {
        String source = "local n = 7 n //= 2 return `{n}`";
        w.create("luau", ContextOptions.DEFAULT.withLuau(true));
        assertTrue(w.validate("luau", "l", source).ok());
        assertEquals("3", w.run("luau", "l", source, null).valueOrThrow().asText());
        assertEquals("syntax", w.validate("l", source).error().kind());
        w.create("plain", ContextOptions.DEFAULT);
        assertEquals("syntax", w.run("plain", "l", source, null).error().kind());
        }
    }

    // create() replaces a context of the same name, and only a context created with int64 has the module.
    @Test
    void createReplacesTheContextWithTheChosenModules() {
        try (MoonSharpWorker w = MoonSharpWorker.startDll(Fixtures.hostDll())) {
            w.create("c", ContextOptions.DEFAULT);
            w.load("c", "m", "return { f = function() return 1 end }");
            w.create("c", true); // a Lua 5.2 context
            assertEquals("host", w.invoke("c", "m", "f").error().kind());
            assertEquals("9223372036854775807", w.run("c", "max", "return tostring(int64.max)", null).valueOrThrow().asText());
            w.create("c", false);
            assertEquals("runtime", w.run("c", "max", "return tostring(int64.max)", null).error().kind());
        }
    }

    // The modules are for Lua 5.2. Without the refusal the context had none, and the first script that used them failed.
    @Test
    void int64IsRefusedInALua55Context() {
        try (MoonSharpWorker w = MoonSharpWorker.startDll(Fixtures.hostDll())) {
            var error = assertThrows(WorkerException.class, () -> w.create("c", ContextOptions.DEFAULT.withInt64(true)));
            assertTrue(error.getMessage().contains("int64 is for lua: '5.2'"), error.getMessage());
            w.create("c", ContextOptions.DEFAULT);
            assertEquals("1", w.run("c", "r", "return 1", null).valueOrThrow().asText());
        }
    }

    @Test
    void scriptErrorsDoNotKillTheWorker() {
        try (MoonSharpWorker w = MoonSharpWorker.startDll(Fixtures.hostDll())) {
            w.create("c", ContextOptions.DEFAULT);
            w.load("c", "m", "return { fail = function() error('nope') end, ok = function() return true end }");
            for (int i = 0; i < 100; i++)
                assertEquals("runtime", w.invoke("c", "m", "fail").error().kind());
            assertTrue(w.invoke("c", "m", "ok").valueOrThrow().asBoolean());
            assertTrue(w.isAlive());
        }
    }

    @Test
    void poolRunsCallsInParallelAndLoadsModulesEverywhere() throws Exception {
        try (MoonSharpPool pool = new MoonSharpPool(3, () -> MoonSharpWorker.startDll(Fixtures.hostDll()))) {
            assertTrue(pool.load("sum", "return { add = function(a, b) return a + b end }").ok());
            ExecutorService exec = Executors.newFixedThreadPool(6);
            List<Future<Integer>> results = new ArrayList<>();

            for (int i = 0; i < 300; i++) {
                int n = i;
                results.add(exec.submit(() -> pool.invoke("sum", "add", n, 1).valueOrThrow().asInt()));
            }

            for (int i = 0; i < results.size(); i++)
                assertEquals(i + 1, results.get(i).get());

            exec.shutdown();
        }
    }

    // The pool creates every worker's context with its options, including workers that replace dead ones.
    @Test
    void poolContextsGetTheLimits() {
        ContextOptions limit = ContextOptions.DEFAULT.withInstructionLimit(100_000);
        try (MoonSharpPool pool = new MoonSharpPool(2, () -> MoonSharpWorker.startDll(Fixtures.hostDll()), limit)) {
            assertTrue(pool.load("loop", "return { spin = function() while true do end end, ok = function() return 1 end }").ok());
            for (int i = 0; i < 4; i++) {
                HostResult r = pool.invoke("loop", "spin");
                assertEquals("interrupted", r.error().kind());
                assertEquals("instruction limit of 100000 exceeded", r.error().message());
                assertEquals(1, pool.invoke("loop", "ok").valueOrThrow().asInt());
            }
        }
    }

    // A script that fills its context stops itself: the other contexts of the process go on, and create gives it a
    // new one.
    @Test
    void aContextOverItsMemoryLimitDoesNotTouchTheOthers() {
        try (MoonSharpWorker host = MoonSharpWorker.startDll(Fixtures.hostDll())) {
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
    }

    @Test
    void mapsAndListsConvertToLuaTables() {
        try (MoonSharpWorker w = MoonSharpWorker.startDll(Fixtures.hostDll())) {
            w.create("c", ContextOptions.DEFAULT);
            w.load("c", "m", "return { count = function(t) return #t.items + t.extra end }");
            assertEquals(5, w.invoke("c", "m", "count", Map.of("items", List.of(1, 2, 3), "extra", 2)).valueOrThrow().asInt());
        }
    }
}
