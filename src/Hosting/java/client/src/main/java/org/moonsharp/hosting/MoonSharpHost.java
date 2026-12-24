package org.moonsharp.hosting;

/**
 * The script operations every Java transport offers (see docs/hosting.md, "The contract").
 * {@link MoonSharpWorker} runs them in a separate .NET process; {@link InProcessMoonSharp} runs them
 * inside the JVM. A context is one Lua state, which {@link #create} makes under a name. A call that names a
 * context that was not created, or was disposed, gets an error of the kind {@code host}. The name null is the
 * default context, which is there from its first use and has no limits unless {@code create(null, options)}
 * made it.
 */
public interface MoonSharpHost extends AutoCloseable {
    String version();

    /**
     * Creates the named context, replacing any context of that name, with options: the int64 and uint64 modules (docs/int64.md),
     * Luau's syntax (docs/lua-differences.md) and
     * limits that stop a call running too long with error kind {@code interrupted} (docs/hosting.md, "Limits").
     */
    void create(String context, ContextOptions options);

    /** {@link #create(String, ContextOptions)} with only the int64 choice: with it a Lua 5.2 context, which alone has those modules, else a Lua 5.5 one. */
    default void create(String context, boolean int64) {
        create(context, ContextOptions.DEFAULT.withInt64(int64).withLua52(int64));
    }

    HostResult load(String context, String moduleId, String source);

    /** Whether the module was loaded. False also when the context does not exist. */
    boolean unload(String context, String moduleId);

    /** Calls a module function. Arguments are serialized with {@link Json#MAPPER}; BigInteger and BigDecimal stay exact. */
    HostResult invoke(String context, String moduleId, String function, Object... args);

    /** Calls a module function with arguments given as JSON array text. */
    HostResult invokeJson(String context, String moduleId, String function, String argsJson);

    HostResult run(String context, String chunk, String source, String inputJson);

    /** Compiles source without running it, as the named context does: in its version of the language, and with Luau's
     *  syntax if it was created with that. */
    HostResult validate(String context, String chunk, String source);

    /** {@link #validate(String, String, String)} in the default context. */
    default HostResult validate(String chunk, String source) {
        return validate(null, chunk, source);
    }

    boolean dispose(String context);

    @Override
    void close();
}
