package org.moonsharp.hosting;

import com.fasterxml.jackson.databind.JsonNode;

import java.util.ArrayList;
import java.util.List;

/**
 * The result envelope every MoonSharp host returns (see docs/hosting.md). Numbers in {@link #value()} keep
 * their exact JSON text: integers are BigInteger-backed and decimals BigDecimal-backed.
 */
public record HostResult(boolean ok, JsonNode value, HostError error, String output, JsonNode timing) {

    /**
     * A Lua syntax or runtime error, or a host-side problem with input or output values. Lines and columns count
     * from 1, and the end is behind the last character; null for what is not known. The text of the message and
     * of {@code stack} may change in any version, the other components may not.
     */
    public record HostError(String kind, String message, String chunk, Integer line, Integer column, Integer endLine,
                            Integer endColumn, Variable variable, List<String> stack, List<Frame> frames) { }

    /** The variable an error blames: "global", "local", "upvalue", "field", "method" or "constant", and its name or null. */
    public record Variable(String kind, String name) { }

    /**
     * A call of the script. {@code function} is null for the main chunk, {@code chunk} for a function of C#. Of more
     * than 100 calls the first and the last 50 are there; {@code omitted} is the number of the others in the frame
     * between them, which has nothing else, and 0 in every other.
     */
    public record Frame(String function, String chunk, Integer line, Integer column, Integer endLine, Integer endColumn, int omitted) { }

    static HostResult from(JsonNode envelope) {
        JsonNode e = envelope.get("error");
        HostError error = null;

        if (e != null && !e.isNull()) {
            List<String> stack = new ArrayList<>();
            e.path("stack").forEach(s -> stack.add(s.asText()));
            List<Frame> frames = new ArrayList<>();
            e.path("frames").forEach(f -> frames.add(new Frame(text(f, "function"), text(f, "chunk"), number(f, "line"),
                number(f, "column"), number(f, "endLine"), number(f, "endColumn"), f.path("omitted").asInt())));
            JsonNode v = e.path("variable");
            error = new HostError(
                e.path("kind").asText(),
                e.path("message").asText(),
                text(e, "chunk"),
                number(e, "line"),
                number(e, "column"),
                number(e, "endLine"),
                number(e, "endColumn"),
                v.isObject() ? new Variable(text(v, "kind"), text(v, "name")) : null,
                stack,
                frames);
        }

        return new HostResult(envelope.path("ok").asBoolean(), envelope.get("value"), error,
            envelope.path("output").asText(""), envelope.get("timing"));
    }

    private static String text(JsonNode node, String name) {
        return node.path(name).isTextual() ? node.path(name).asText() : null;
    }

    private static Integer number(JsonNode node, String name) {
        return node.path(name).isNumber() ? node.path(name).asInt() : null;
    }

    /** Returns the value, or throws {@link ScriptException} for an error result. */
    public JsonNode valueOrThrow() {
        if (!ok) throw new ScriptException(error);
        return value;
    }
}
