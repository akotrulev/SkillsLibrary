# Clock, race gate and CronJob runner for `time-and-concurrency-testing`

Copy into `src/test/java/support/time/`; each performs I/O or holds test state, so its `throws` clauses are the contract.

## CronJobRunner

```java
public final class CronJobRunner {

    private CronJobRunner() {}

    public static String runNow(String cronJob, String namespace) throws IOException, InterruptedException {
        String job = cronJob + "-test-" + UUID.randomUUID().toString().substring(0, 8);
        kubectl("create", "job", job, "--from=cronjob/" + cronJob, "-n", namespace);
        kubectl("wait", "--for=condition=complete", "job/" + job, "--timeout=120s", "-n", namespace);
        return job;
    }

    private static void kubectl(String... arguments) throws IOException, InterruptedException {
        List<String> command = new ArrayList<>(List.of("kubectl"));
        command.addAll(List.of(arguments));
        Process process = new ProcessBuilder(command).redirectErrorStream(true).start();
        String output = new String(process.getInputStream().readAllBytes(), StandardCharsets.UTF_8);
        Assert.assertEquals(process.waitFor(), 0, "exit code of " + String.join(" ", command) + " -> " + output);
    }
}
```

## MutableClock and its test configuration

```java
public final class MutableClock extends Clock {

    private final AtomicReference<Instant> instant;
    private final ZoneId zone;

    public MutableClock(Instant start, ZoneId zone) {
        this(new AtomicReference<>(start), zone);
    }

    private MutableClock(AtomicReference<Instant> instant, ZoneId zone) {
        this.instant = instant;
        this.zone = zone;
    }

    public void set(Instant moment) { instant.set(moment); }

    @Override public Instant instant() { return instant.get(); }
    @Override public ZoneId getZone() { return zone; }
    @Override public Clock withZone(ZoneId other) { return new MutableClock(instant, other); }
}

@TestConfiguration(proxyBeanMethods = false)
public class ControlledClockConfig {

    @Bean
    @Primary
    MutableClock controlledClock() {
        return new MutableClock(Instant.parse("2026-03-01T00:00:00Z"), ZoneId.of("Europe/London"));
    }
}
```

## Race

```java
public final class Race {

    private Race() {}

    public static <T> List<T> startTogether(int count, IntFunction<T> action) throws Exception {
        CountDownLatch ready = new CountDownLatch(count);
        CountDownLatch gate = new CountDownLatch(1);
        try (ExecutorService pool = Executors.newFixedThreadPool(count)) {
            List<Future<T>> calls = IntStream.range(0, count)
                .mapToObj(index -> pool.submit(() -> {
                    ready.countDown();
                    gate.await();
                    return action.apply(index);
                }))
                .toList();
            ready.await();
            gate.countDown();
            List<T> results = new ArrayList<>();
            for (Future<T> call : calls) {
                results.add(call.get());
            }
            return results;
        }
    }
}
```

Keep `count` small (2–10): every call holds a thread until the gate opens.

```java
@Test(invocationCount = 20, groups = {"booking", "critical"})
public void Should_ConfirmExactlyOneBooking_When_TwoMembersTakeTheLastSeat() throws Exception {
    SessionDto session = sessionSeeder.seed(new SessionBuilder().withCapacity(1).build());
    cleanup.register("session " + session.id(), () -> sessionSeeder.delete(session.id()));

    List<Integer> statuses = Race.startTogether(2, index -> memberBookingClients.get(index).book(session.id()).statusCode());

    int accepted = Collections.frequency(statuses, HttpStatus.SC_CREATED);
    SessionDto afterTheRace = sessionClient.get(session.id(), HttpStatus.SC_OK);
    SoftAssert softly = new SoftAssert();
    softly.assertEquals(accepted, 1, "accepted requests, of " + statuses);
    softly.assertEquals(afterTheRace.confirmed(), 1, "confirmed bookings of session " + session.id());
    softly.assertAll();
}
```

`cleanup` is the `TeardownRegistry` of the project's `BaseApiTest` (`test-shapes`).
