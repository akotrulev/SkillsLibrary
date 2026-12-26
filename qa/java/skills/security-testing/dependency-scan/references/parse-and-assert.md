# Parse-and-assert test

SCA is primarily a **build/CI gate** (`./gradlew dependencyCheckAnalyze`). When you want a test-level
assertion independent of the Gradle gate — e.g. a custom threshold, or to surface the findings in your test
report — read the JSON report (TestNG + Jackson, mirroring `passive-scan`'s parsed-report gate):

```java
// src/test/java/security/DependencyCheckFindings.java
package security;

import com.fasterxml.jackson.databind.JsonNode;
import com.fasterxml.jackson.databind.ObjectMapper;

import java.io.IOException;
import java.nio.file.Files;
import java.nio.file.Path;
import java.util.ArrayList;
import java.util.List;
import java.util.stream.DoubleStream;

public record DependencyCheckFindings(JsonNode report) {
    public static DependencyCheckFindings read(Path path) throws IOException {
        return new DependencyCheckFindings(new ObjectMapper().readTree(Files.readString(path)));
    }

    public List<String> atOrAbove(double minimumCvss) {
        List<String> findings = new ArrayList<>();
        for (JsonNode dependency : report.required("dependencies")) {
            for (JsonNode vulnerability : dependency.path("vulnerabilities")) {
                if (highestScoreOf(vulnerability) >= minimumCvss) {
                    findings.add(vulnerability.path("name").asText() + " in " + dependency.path("fileName").asText());
                }
            }
        }
        return findings;
    }

    private static double highestScoreOf(JsonNode vulnerability) {
        return DoubleStream.of(
                vulnerability.path("cvssv4").path("baseScore").asDouble(),
                vulnerability.path("cvssv3").path("baseScore").asDouble(),
                vulnerability.path("cvssv2").path("score").asDouble()).max().orElseThrow();
    }
}
```

```java
// src/test/java/security/DependencyVulnerabilityTest.java
package security;

import org.testng.Assert;
import org.testng.annotations.Test;

import java.io.IOException;
import java.nio.file.Path;
import java.util.List;

public class DependencyVulnerabilityTest {
    private static final Path REPORT = Path.of("build", "reports", "dependency-check-report.json");

    @Test(groups = {"security", "regression"})
    public void Should_HaveNoHighSeverityCve_When_TheDependencyTreeIsScanned() throws IOException {
        List<String> highSeverityCves = DependencyCheckFindings.read(REPORT).atOrAbove(7.0);

        Assert.assertEquals(highSeverityCves, List.of(), "CVEs with a CVSS of 7.0 or more: " + highSeverityCves);
    }
}
```

- A CVE carries a CVSS v2, v3 or v4 score, or several; the highest one counts. A reader of v3 alone scores a CVE rated only
  in v4 as `0.0` and lets it through.
- Run the scan first (`./gradlew dependencyCheckAnalyze test`): a missing report fails the test, which is right.

The `.NET`/TS siblings parse their own tool's JSON (`dotnet list package --vulnerable --format json` /
`npm audit --json`) the same way.
