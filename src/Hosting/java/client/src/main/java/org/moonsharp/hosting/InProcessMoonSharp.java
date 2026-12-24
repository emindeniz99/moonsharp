package org.moonsharp.hosting;

import com.fasterxml.jackson.core.JsonProcessingException;
import com.fasterxml.jackson.databind.node.ObjectNode;

import java.io.IOException;
import java.nio.charset.StandardCharsets;
import java.nio.file.Path;
import java.util.concurrent.ConcurrentHashMap;

/**
 * Runs MoonSharp inside the JVM: CoreCLR loaded through hostfxr ({@link #coreClr}) or a NativeAOT
 * library ({@link #nativeAot}), both reached through JNI (src/Hosting/native). Linux x64 only.
 *
 * <p>Thread safety: any thread may call any method. Each context has a lock on the .NET side, so calls
 * on one context run one at a time; for parallel calls give each thread its own context.
 *
 * <p>What the process boundary of {@link MoonSharpWorker} protected against now reaches the JVM. Recursion
 * through CLR callbacks is a Lua error ("C stack overflow"), but a fatal .NET error ends the JVM, and a
 * script that never returns holds its thread (interrupting the Java thread has no effect while it runs
 * .NET code) unless its context has a limit: create contexts with {@link ContextOptions} limits, and cap
 * the .NET heap with DOTNET_GCHeapHardLimit. See docs/hosting.md, "Java: in process".
 *
 * <p>The .NET runtime cannot be unloaded: {@link #close()} drops this instance's contexts, and the
 * runtime stays loaded until the JVM exits. Only one backend can be loaded per process.
 */
public final class InProcessMoonSharp implements MoonSharpHost {
    private final ConcurrentHashMap<String, Long> contexts = new ConcurrentHashMap<>();
    private long defaultContext; // of the calls with the name null; 0 before the first one

    private InProcessMoonSharp() { }

    /**
     * Starts CoreCLR in this process (once) and loads MoonSharp.Hosting.Native.dll.
     *
     * @param jniLibrary path of libmoonsharp_jni.so
     * @param assembly path of MoonSharp.Hosting.Native.dll; its .runtimeconfig.json and the MoonSharp
     *                 assemblies must sit next to it
     * @param dotnetRoot .NET install directory, or null to use DOTNET_ROOT or the default locations
     */
    public static InProcessMoonSharp coreClr(Path jniLibrary, Path assembly, String dotnetRoot) {
        String dll = assembly.toAbsolutePath().toString();
        String config = dll.replaceFirst("\\.dll$", "") + ".runtimeconfig.json";
        NativeBridge.open(jniLibrary, "coreclr", () -> NativeBridge.openCoreClr(config, dll, dotnetRoot));
        return new InProcessMoonSharp();
    }

    /**
     * Loads the NativeAOT build of MoonSharp (once). No .NET installation is needed.
     *
     * @param jniLibrary path of libmoonsharp_jni.so
     * @param aotLibrary path of MoonSharp.Hosting.Native.so from {@code dotnet publish -r linux-x64 -p:NativeAot=true}
     */
    public static InProcessMoonSharp nativeAot(Path jniLibrary, Path aotLibrary) {
        String lib = aotLibrary.toAbsolutePath().toString();
        NativeBridge.open(jniLibrary, "nativeaot", () -> NativeBridge.openAot(lib));
        return new InProcessMoonSharp();
    }

    @Override
    public String version() {
        return call(0, NativeBridge.OP_VERSION, null, null, null).value().asText();
    }

    @Override
    public void create(String context, ContextOptions options) {
        if (context == null) {
            synchronized (this) {
                if (defaultContext != 0) NativeBridge.contextDispose(defaultContext);
                defaultContext = newContext(options);
            }
            return;
        }
        contexts.compute(context, (n, old) -> {
            if (old != null) NativeBridge.contextDispose(old);
            return newContext(options);
        });
    }

    @Override
    public HostResult load(String context, String moduleId, String source) {
        return on(context, NativeBridge.OP_LOAD, utf8(moduleId), utf8(source), null);
    }

    @Override
    public boolean unload(String context, String moduleId) {
        HostResult r = on(context, NativeBridge.OP_UNLOAD, utf8(moduleId), null, null);
        return r.ok() && r.value().asBoolean();
    }

    @Override
    public HostResult invoke(String context, String moduleId, String function, Object... args) {
        byte[] argsJson;
        try {
            argsJson = Json.MAPPER.writeValueAsBytes(args);
        } catch (JsonProcessingException e) {
            throw new IllegalArgumentException("arguments cannot be written as JSON", e);
        }
        return on(context, NativeBridge.OP_INVOKE, utf8(moduleId), utf8(function), argsJson);
    }

    @Override
    public HostResult invokeJson(String context, String moduleId, String function, String argsJson) {
        return on(context, NativeBridge.OP_INVOKE, utf8(moduleId), utf8(function), utf8(argsJson));
    }

    @Override
    public HostResult run(String context, String chunk, String source, String inputJson) {
        return on(context, NativeBridge.OP_RUN, utf8(chunk), utf8(source), utf8(inputJson));
    }

    @Override
    public HostResult validate(String context, String chunk, String source) {
        return on(context, NativeBridge.OP_VALIDATE, utf8(chunk), utf8(source), null);
    }

    @Override
    public boolean dispose(String context) {
        Long id;
        if (context == null) {
            synchronized (this) {
                id = defaultContext == 0 ? null : defaultContext;
                defaultContext = 0;
            }
        } else {
            id = contexts.remove(context);
        }
        return id != null && NativeBridge.contextDispose(id);
    }

    @Override
    public void close() {
        dispose(null);
        for (String name : contexts.keySet())
            dispose(name);
    }

    /**
     * The native id of a context: for null the default context, made at its first use, else the one that
     * {@link #create} made under the name, or 0. Package-private for the benchmark.
     */
    long context(String name) {
        if (name == null) {
            synchronized (this) {
                if (defaultContext == 0) defaultContext = newContext(ContextOptions.DEFAULT);
                return defaultContext;
            }
        }
        return contexts.getOrDefault(name, 0L);
    }

    private static long newContext(ContextOptions options) {
        // The native call only says that it could not; the worker's host gives this text itself.
        if (options.int64() && !options.lua52())
            throw new IllegalArgumentException("int64 is for lua: '5.2'; Lua 5.5 has 64-bit integers of its own, leave the option out");
        long id = NativeBridge.contextCreate((options.int64() ? NativeBridge.CONTEXT_INT64 : 0) | (options.luau() ? NativeBridge.CONTEXT_LUAU : 0)
            | (options.allowBytecode() ? NativeBridge.CONTEXT_ALLOW_BYTECODE : 0) | (options.lua52() ? NativeBridge.CONTEXT_LUA52 : 0),
            options.instructionLimit(), options.timeLimitMs(), options.memoryLimit());
        if (id == 0) throw new IllegalStateException("MoonSharp could not create a script context");
        return id;
    }

    // A call on a named context. A name that no create made is a mistake or a call after dispose: a context
    // made for it here would have none of the limits that the caller gave the one it meant.
    private HostResult on(String name, int op, byte[] a, byte[] b, byte[] c) {
        long id = context(name);
        if (id != 0) return call(id, op, a, b, c);
        ObjectNode envelope = Json.MAPPER.createObjectNode().put("ok", false).put("output", "");
        envelope.putObject("error").put("kind", "host").put("message", "script context '" + name + "' does not exist: create makes it")
            .putNull("chunk").putNull("line").putArray("stack");
        return HostResult.from(envelope);
    }

    private static HostResult call(long context, int op, byte[] a, byte[] b, byte[] c) {
        byte[] reply = NativeBridge.call(context, op, a, b, c);
        try {
            return HostResult.from(Json.MAPPER.readTree(reply));
        } catch (IOException e) {
            throw new IllegalStateException("MoonSharp returned invalid JSON: " + new String(reply, StandardCharsets.UTF_8), e);
        }
    }

    private static byte[] utf8(String s) {
        return s == null ? null : s.getBytes(StandardCharsets.UTF_8);
    }
}
