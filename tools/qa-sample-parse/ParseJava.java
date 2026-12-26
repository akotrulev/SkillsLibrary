import com.sun.source.util.JavacTask;

import javax.tools.Diagnostic;
import javax.tools.DiagnosticCollector;
import javax.tools.JavaCompiler;
import javax.tools.JavaFileObject;
import javax.tools.SimpleJavaFileObject;
import javax.tools.ToolProvider;
import java.io.BufferedReader;
import java.io.IOException;
import java.io.InputStreamReader;
import java.io.PrintStream;
import java.net.URI;
import java.nio.charset.StandardCharsets;
import java.util.ArrayList;
import java.util.Base64;
import java.util.Comparator;
import java.util.List;
import java.util.Locale;

public final class ParseJava {
    private static final JavaCompiler COMPILER = ToolProvider.getSystemJavaCompiler();

    private ParseJava() {
    }

    public static void main(String[] args) throws IOException {
        BufferedReader in = new BufferedReader(new InputStreamReader(System.in, StandardCharsets.UTF_8));
        PrintStream out = new PrintStream(System.out, true, StandardCharsets.UTF_8);
        for (String line = in.readLine(); line != null; line = in.readLine()) {
            String[] fields = line.split("\t");
            List<Failure> failures = new ArrayList<>();
            for (int reading = 1; reading < fields.length; reading++) {
                failures.add(firstError(new String(Base64.getDecoder().decode(fields[reading]), StandardCharsets.UTF_8)));
            }
            if (failures.stream().allMatch(failure -> failure.errors() > 0)) {
                Failure closest = failures.stream().min(Comparator.comparingInt(Failure::errors)).orElseThrow();
                out.println(fields[0] + "\t" + closest.line() + "\t" + closest.message());
            }
        }
    }

    private static Failure firstError(String text) throws IOException {
        DiagnosticCollector<JavaFileObject> collector = new DiagnosticCollector<>();
        JavacTask task = (JavacTask) COMPILER.getTask(null, null, collector, List.of("-proc:none"), null, List.of(new Source(text)));
        task.parse().forEach(unit -> { });
        List<Diagnostic<? extends JavaFileObject>> errors = collector.getDiagnostics().stream()
                .filter(diagnostic -> diagnostic.getKind() == Diagnostic.Kind.ERROR)
                .toList();
        if (errors.isEmpty()) {
            return new Failure(0, 0, "");
        }
        if (errors.get(0).getCode().contains("preview")) {
            return new Failure(Integer.MAX_VALUE, errors.get(0).getLineNumber(), "members and statements in one sample");
        }
        String message = errors.get(0).getMessage(Locale.ENGLISH).lines().findFirst().orElse("");
        return new Failure(errors.size(), errors.get(0).getLineNumber(), message);
    }

    private record Failure(int errors, long line, String message) {
    }

    private static final class Source extends SimpleJavaFileObject {
        private final String text;

        private Source(String text) {
            super(URI.create("string:///Sample.java"), Kind.SOURCE);
            this.text = text;
        }

        @Override
        public CharSequence getCharContent(boolean ignoreEncodingErrors) {
            return text;
        }
    }
}
