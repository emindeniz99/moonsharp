package org.moonsharp.hosting;

/**
 * Options for {@link MoonSharpHost#create(String, ContextOptions)} (docs/hosting.md, "Limits").
 *
 * @param int64            adds the int64 and uint64 modules (docs/int64.md)
 * @param luau             lets scripts use Luau's syntax (docs/lua-differences.md)
 * @param instructionLimit instructions one call may run before it stops with error kind {@code interrupted}; 0 for no limit
 * @param timeLimitMs      milliseconds one call may run before it stops with error kind {@code interrupted}; 0 for no limit
 * @param memoryLimit      bytes the values of the context's scripts may take; a script that needs more gets the error
 *                         "not enough memory" (kind {@code runtime}); 0 for no limit
 */
public record ContextOptions(boolean int64, boolean luau, long instructionLimit, int timeLimitMs, long memoryLimit) {
    public static final ContextOptions DEFAULT = new ContextOptions(false, false, 0, 0, 0);

    public ContextOptions {
        if (instructionLimit < 0 || timeLimitMs < 0 || memoryLimit < 0) throw new IllegalArgumentException("limits must be 0 (none) or positive");
    }

    public ContextOptions withLuau(boolean luau) {
        return new ContextOptions(int64, luau, instructionLimit, timeLimitMs, memoryLimit);
    }

    public ContextOptions withInt64(boolean int64) {
        return new ContextOptions(int64, luau, instructionLimit, timeLimitMs, memoryLimit);
    }

    public ContextOptions withInstructionLimit(long instructionLimit) {
        return new ContextOptions(int64, luau, instructionLimit, timeLimitMs, memoryLimit);
    }

    public ContextOptions withTimeLimitMs(int timeLimitMs) {
        return new ContextOptions(int64, luau, instructionLimit, timeLimitMs, memoryLimit);
    }

    public ContextOptions withMemoryLimit(long memoryLimit) {
        return new ContextOptions(int64, luau, instructionLimit, timeLimitMs, memoryLimit);
    }
}
