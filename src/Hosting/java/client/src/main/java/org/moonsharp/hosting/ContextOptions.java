package org.moonsharp.hosting;

/**
 * Options for {@link MoonSharpHost#create(String, ContextOptions)} (docs/hosting.md, "Limits").
 *
 * @param int64            adds the int64 and uint64 modules (docs/int64.md); only with {@code lua52}, a Lua 5.5 context with it is refused
 * @param luau             lets scripts use Luau's syntax (docs/lua-differences.md)
 * @param allowBytecode    validate, load and run take a dump as text ({@code moonsharp-host compile}) in place of source.
 *                         Off by default: nothing checks the code of a dump and a changed one can end the process,
 *                         so never set it for text that other people wrote
 * @param instructionLimit instructions one call may run before it stops with error kind {@code interrupted}; 0 for no limit
 * @param timeLimitMs      milliseconds one call may run before it stops with error kind {@code interrupted}; 0 for no limit
 * @param memoryLimit      bytes the values of the context's scripts may take; a script that needs more gets the error
 *                         "not enough memory" (kind {@code runtime}); 0 for no limit
 * @param lua52            the context runs Lua 5.2 instead of Lua 5.5, the default
 */
public record ContextOptions(boolean int64, boolean luau, boolean allowBytecode, long instructionLimit, int timeLimitMs, long memoryLimit, boolean lua52) {
    public static final ContextOptions DEFAULT = new ContextOptions(false, false, false, 0, 0, 0);

    /** A Lua 5.5 context. */
    public ContextOptions(boolean int64, boolean luau, boolean allowBytecode, long instructionLimit, int timeLimitMs, long memoryLimit) {
        this(int64, luau, allowBytecode, instructionLimit, timeLimitMs, memoryLimit, false);
    }

    public ContextOptions {
        if (instructionLimit < 0 || timeLimitMs < 0 || memoryLimit < 0) throw new IllegalArgumentException("limits must be 0 (none) or positive");
    }

    /** The options without {@code allowBytecode}, as before it existed. */
    public ContextOptions(boolean int64, boolean luau, long instructionLimit, int timeLimitMs, long memoryLimit) {
        this(int64, luau, false, instructionLimit, timeLimitMs, memoryLimit);
    }

    public ContextOptions withLuau(boolean luau) {
        return new ContextOptions(int64, luau, allowBytecode, instructionLimit, timeLimitMs, memoryLimit, lua52);
    }

    public ContextOptions withAllowBytecode(boolean allowBytecode) {
        return new ContextOptions(int64, luau, allowBytecode, instructionLimit, timeLimitMs, memoryLimit, lua52);
    }

    public ContextOptions withInt64(boolean int64) {
        return new ContextOptions(int64, luau, allowBytecode, instructionLimit, timeLimitMs, memoryLimit, lua52);
    }

    public ContextOptions withInstructionLimit(long instructionLimit) {
        return new ContextOptions(int64, luau, allowBytecode, instructionLimit, timeLimitMs, memoryLimit, lua52);
    }

    public ContextOptions withTimeLimitMs(int timeLimitMs) {
        return new ContextOptions(int64, luau, allowBytecode, instructionLimit, timeLimitMs, memoryLimit, lua52);
    }

    public ContextOptions withMemoryLimit(long memoryLimit) {
        return new ContextOptions(int64, luau, allowBytecode, instructionLimit, timeLimitMs, memoryLimit, lua52);
    }

    public ContextOptions withLua52(boolean lua52) {
        return new ContextOptions(int64, luau, allowBytecode, instructionLimit, timeLimitMs, memoryLimit, lua52);
    }
}
