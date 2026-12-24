package org.moonsharp.hosting;

import org.junit.jupiter.api.AfterEach;
import org.junit.jupiter.api.Test;
import org.junit.jupiter.api.Timeout;

import java.util.ArrayList;
import java.util.List;
import java.util.concurrent.CompletableFuture;
import java.util.concurrent.CompletionException;
import java.util.concurrent.CopyOnWriteArrayList;
import java.util.concurrent.TimeUnit;

import static org.junit.jupiter.api.Assertions.*;

/** A pool whose workers die, whose callers are interrupted, and which is closed in the middle of a call. */
@Timeout(value = 60, threadMode = Timeout.ThreadMode.SEPARATE_THREAD)
class MoonSharpPoolTest {
    private final List<MoonSharpWorker> started = new CopyOnWriteArrayList<>();

    private MoonSharpWorker start() {
        MoonSharpWorker w = MoonSharpWorker.startDll(Fixtures.hostDll());
        started.add(w);
        return w;
    }

    private static void kill(MoonSharpWorker w) throws Exception {
        ProcessHandle p = ProcessHandle.of(w.pid()).orElseThrow();
        p.destroyForcibly();
        p.onExit().get(10, TimeUnit.SECONDS);
    }

    @AfterEach
    void endWorkers() {
        for (MoonSharpWorker w : started) ProcessHandle.of(w.pid()).ifPresent(ProcessHandle::destroyForcibly);
    }

    // The first worker's death must not leave the others on the old version of a module.
    @Test
    void loadReplacesADeadWorkerAndReachesTheOthers() throws Exception {
        try (MoonSharpPool pool = new MoonSharpPool(3, this::start)) {
            pool.load("m", "return { v = function() return 1 end }");
            kill(started.get(0));
            assertTrue(pool.load("m", "return { v = function() return 2 end }").ok());
            for (int i = 0; i < 3; i++) // the queue hands out each worker once
                assertEquals(2, pool.invoke("m", "v").valueOrThrow().asInt());
            assertEquals(4, started.size());
        }
    }

    // load waits for all workers. Interrupted, it must give back those it has.
    @Test
    void anInterruptedLoadGivesItsWorkersBack() throws Exception {
        try (MoonSharpPool pool = new MoonSharpPool(2, this::start, ContextOptions.DEFAULT.withTimeLimitMs(3000))) {
            pool.load("m", "return { spin = function() while true do end end, one = function() return 1 end }");
            CompletableFuture<HostResult> busy = CompletableFuture.supplyAsync(() -> pool.invoke("m", "spin"));
            Thread.sleep(500);
            Thread loader = new Thread(() -> assertThrows(WorkerException.class, () -> pool.load("m2", "return {}")));
            loader.start();
            Thread.sleep(500);
            loader.interrupt();
            loader.join(10_000);
            assertEquals(1, pool.invoke("m", "one").valueOrThrow().asInt());
            assertEquals("interrupted", busy.get(20, TimeUnit.SECONDS).error().kind());
            assertTrue(pool.load("m2", "return {}").ok());
        }
    }

    // The call that close() ends must not start a worker that nobody closes.
    @Test
    void closeEndsARunningCallAndStartsNoWorker() throws Exception {
        MoonSharpPool pool = new MoonSharpPool(1, this::start);
        pool.load("m", "return { spin = function() while true do end end }");
        CompletableFuture<HostResult> busy = CompletableFuture.supplyAsync(() -> pool.invoke("m", "spin"));
        Thread.sleep(500);
        pool.close();
        CompletionException e = assertThrows(CompletionException.class, busy::join);
        assertInstanceOf(WorkerException.class, e.getCause());
        assertThrows(WorkerException.class, () -> pool.invoke("m", "spin"));
        assertEquals(1, started.size());
        assertFalse(started.get(0).isAlive());
    }

    // A worker is replaced when it is lost, not for a value that is wrong or large.
    @Test
    void validateUsesTheOptionsOfThePool() {
        try (MoonSharpPool pool = new MoonSharpPool(1, this::start, ContextOptions.DEFAULT.withLuau(true))) {
            assertTrue(pool.validate("l", "local n = 7 n //= 2").ok());
        }
        try (MoonSharpPool pool = new MoonSharpPool(1, this::start)) {
            assertEquals("syntax", pool.validate("l", "local n = 7 n //= 2").error().kind());
        }
    }

    @Test
    void valuesDoNotCostAWorker() {
        try (MoonSharpPool pool = new MoonSharpPool(1, this::start)) {
            pool.load("m", "return { echo = function(x) return x end, long = function() return ('x'):rep(3e7) end }");
            assertEquals(30_000_000, pool.invoke("m", "long").valueOrThrow().asText().length());

            // Deeper than the 128 levels that the contract allows, and than Java's and .NET's JSON readers expect.
            for (int depth : new int[] { 100, 200, 900 }) {
                HostResult r = pool.invoke("m", "echo", nested(depth));
                assertEquals(depth < 128, r.ok(), depth + ": " + r.error());
                if (!r.ok()) assertEquals("input", r.error().kind());
            }

            assertThrows(IllegalArgumentException.class, () -> pool.invoke("m", "echo", nested(1500)));
            assertThrows(IllegalArgumentException.class, () -> pool.invoke("m", "echo", new Object()));
            assertEquals(1, started.size());
        }
    }

    // The protocol is UTF-8, whatever the locale of the server says.
    @Test
    void textIsUtf8UnderAnotherLocale() {
        try (MoonSharpWorker w = MoonSharpWorker.start(List.of("env", "LC_ALL=en_US.ISO-8859-1", "dotnet", Fixtures.hostDll(), "worker"))) {
            w.create("c", ContextOptions.DEFAULT);
            HostResult r = w.run("c", "t", "return function(s) return 'ş' .. s .. #s end", "\"é日👋\"");
            assertEquals("şé日👋4", r.valueOrThrow().asText());
        }
    }

    private static Object nested(int depth) {
        Object v = 1;
        for (int i = 0; i < depth; i++) {
            List<Object> l = new ArrayList<>();
            l.add(v);
            v = l;
        }
        return v;
    }
}
