# Programmatic path — `qa-java:passive-scan`

To drive the scan from a TestNG test (gate on the parsed report, attach to Allure), run the image as a one-shot container and
parse the JSON report with Jackson.

```java
// support/ZapReport.java
import com.fasterxml.jackson.annotation.JsonIgnoreProperties;

import java.util.List;

@JsonIgnoreProperties(ignoreUnknown = true)
public record ZapReport(List<ZapSite> site) {

    @JsonIgnoreProperties(ignoreUnknown = true)
    public record ZapSite(List<ZapAlert> alerts) {
    }

    @JsonIgnoreProperties(ignoreUnknown = true)
    public record ZapAlert(String pluginid, String alert, String riskcode, String riskdesc, String count) {
    }
}
```

```java
// support/ZapResult.java
import java.nio.file.Path;
import java.util.List;

public record ZapResult(int exitCode, List<ZapReport.ZapAlert> alerts, Path reportHtml) {
    private static final String HIGH_RISK = "3";

    public List<String> highRiskAlerts() {
        return alerts.stream()
                .filter(alert -> HIGH_RISK.equals(alert.riskcode()))
                .map(alert -> alert.alert() + " (rule " + alert.pluginid() + ")")
                .toList();
    }
}
```

```java
// support/ZapBaseline.java
import com.fasterxml.jackson.databind.ObjectMapper;

import java.io.IOException;
import java.nio.file.Files;
import java.nio.file.Path;
import java.nio.file.attribute.PosixFilePermissions;
import java.util.List;
import java.util.concurrent.TimeUnit;

public final class ZapBaseline {
    private static final String IMAGE = "ghcr.io/zaproxy/zaproxy:stable";
    private static final ObjectMapper MAPPER = new ObjectMapper();

    private ZapBaseline() {
    }

    public static ZapResult run(String targetUrl, String network, Path rules) throws IOException, InterruptedException {
        Path work = createWorkFolder(rules);
        Path log = work.resolve("scan.log");
        Process scan = new ProcessBuilder(
                "docker", "run", "--rm", "--network", network, "-v", work + ":/zap/wrk:rw", IMAGE,
                "zap-baseline.py", "-t", targetUrl, "-c", "rules.tsv", "-J", "report.json", "-r", "report.html", "-I")
                .redirectErrorStream(true)
                .redirectOutput(log.toFile())
                .start();
        if (!scan.waitFor(10, TimeUnit.MINUTES)) {
            scan.destroyForcibly();
            throw new IllegalStateException("The ZAP scan of " + targetUrl + " ran over 10 minutes: " + Files.readString(log));
        }

        Path report = work.resolve("report.json");
        if (Files.notExists(report)) {
            throw new IllegalStateException(
                    "ZAP wrote no report for " + targetUrl + " (exit " + scan.exitValue() + "): " + Files.readString(log));
        }
        List<ZapReport.ZapAlert> alerts = MAPPER.readValue(report.toFile(), ZapReport.class).site().stream()
                .flatMap(site -> site.alerts().stream())
                .toList();
        return new ZapResult(scan.exitValue(), alerts, work.resolve("report.html"));
    }

    private static Path createWorkFolder(Path rules) throws IOException {
        Path work = Files.createTempDirectory("zap-").toRealPath();
        Files.copy(rules, work.resolve("rules.tsv"));
        if (work.getFileSystem().supportedFileAttributeViews().contains("posix")) {
            Files.setPosixFilePermissions(work, PosixFilePermissions.fromString("rwxrwxrwx"));
        }
        return work;
    }
}
```

- `-I` makes warnings exit `0`, so the gate has one passing value: `1` is a rule promoted to `FAIL`, `3` a scan that did not run.
- The folder is opened to every user because the image runs as its own user (`zap`, uid 1000), which cannot write a runner's
  private temp folder on Linux. ZAP then writes no report.
- The output goes to a file, not a pipe: nothing reads a pipe while the test waits, and a full one stops the scan.
- `riskcode` is a string in ZAP's JSON: `"0"` informational, `"3"` high. The records carry the report's own field names.

The scan runs once for the class, and the report is attached before any assertion, so a failure always carries it. App and
scanner share a Docker network: the target is the app's alias, the same on a Mac and on a Linux runner.

```java
import org.testcontainers.containers.GenericContainer;
import org.testcontainers.containers.Network;
import org.testcontainers.containers.wait.strategy.Wait;
import org.testng.Assert;
import org.testng.annotations.AfterClass;
import org.testng.annotations.BeforeClass;
import org.testng.annotations.Test;

import java.io.IOException;
import java.nio.file.Path;
import java.util.List;

public class ZapBaselineTest {
    private final Network network = Network.newNetwork();
    private final GenericContainer<?> app = new GenericContainer<>("myorg/web:latest")
            .withNetwork(network)
            .withNetworkAliases("web")
            .withExposedPorts(8080)
            .waitingFor(Wait.forHttp("/health").forPort(8080));

    private ZapResult scan;

    @BeforeClass(alwaysRun = true)
    public void scanTheApp() throws IOException, InterruptedException {
        app.start();
        scan = ZapBaseline.run("http://web:8080", network.getId(), Path.of(".zap/rules.tsv"));
        ZapReportAttachment.attach(scan);
    }

    @AfterClass(alwaysRun = true)
    public void stopTheApp() {
        app.stop();
        network.close();
    }

    @Test(groups = {"security", "regression"})
    public void Should_BreakNoBlockingRule_When_TheAppIsScanned() {
        Assert.assertEquals(scan.exitCode(), 0, "exit code of the ZAP baseline scan");
    }

    @Test(groups = {"security", "regression"})
    public void Should_HaveNoHighRiskAlerts_When_TheAppIsScanned() {
        List<String> highRiskAlerts = scan.highRiskAlerts();

        Assert.assertEquals(highRiskAlerts, List.of(), "high-risk alerts: " + highRiskAlerts);
    }
}
```

`ZapReportAttachment` is in `auth-and-reporting.md`. A relative path is read from the module's folder, where Gradle starts the tests.

Two complementary gates: the **exit-code gate** (which rules block is decided in one ticketed file) and the **parsed-report gate** (a
test-level assertion independent of the rules file). The TS canonical and the .NET sibling parse the same `site[].alerts[]` shape.
