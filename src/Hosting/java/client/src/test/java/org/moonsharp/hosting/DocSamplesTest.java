package org.moonsharp.hosting;

import org.junit.jupiter.api.Test;
import org.junit.jupiter.api.io.TempDir;

import java.io.ByteArrayOutputStream;
import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.nio.file.Path;
import java.util.regex.Matcher;
import java.util.regex.Pattern;
import javax.tools.ToolProvider;

import static org.junit.jupiter.api.Assertions.*;

/** The Java samples of docs/hosting.md compile. src/TestRunners/DocSamples checks the other languages. */
class DocSamplesTest {
    @Test
    void samplesCompile(@TempDir Path dir) throws Exception {
        String doc = Files.readString(Path.of(Fixtures.hostDll().replaceFirst("src/Hosting/.*", "docs/hosting.md")));
        Matcher m = Pattern.compile("^```java\n(.*?)^```", Pattern.MULTILINE | Pattern.DOTALL).matcher(doc);
        int count = 0;

        while (m.find()) {
            Path file = dir.resolve("Sample" + ++count + ".java");
            Files.writeString(file, "import java.nio.file.Path; import java.util.Map; import org.moonsharp.hosting.*;\nclass Sample" + count
                + " { static void run(String source) throws Exception {\n" + m.group(1) + "\n} }\n");
            ByteArrayOutputStream errors = new ByteArrayOutputStream();
            int result = ToolProvider.getSystemJavaCompiler().run(null, null, errors, "-d", dir.toString(), "-cp",
                System.getProperty("surefire.test.class.path", System.getProperty("java.class.path")), file.toString());
            assertEquals(0, result, "sample " + count + ":\n" + errors.toString(StandardCharsets.UTF_8));
        }

        assertTrue(count >= 2, "found " + count + " samples");
    }
}
