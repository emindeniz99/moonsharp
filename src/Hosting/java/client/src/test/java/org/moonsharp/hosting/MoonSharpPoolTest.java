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

}
