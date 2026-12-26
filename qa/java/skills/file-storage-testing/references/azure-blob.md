# File-Storage Testing — Azure Blob Storage (Java 21 / TestNG)

**Contents:**

- Stack
- The Azure Blob model — containers/blobs, staging, SAS, tiers, snapshots, lifecycle, events
- Local store for tests — Azurite (well-known connection string)
- Core pattern 1 — upload-assert (the SUT uploaded blob X)
- Core pattern 2 — process-assert (the SUT processed a blob → side-effect Y)
- Large-blob upload (block staging) — BlockBlobClient
- SAS tokens — prove a credential-less client can use one
- Snapshots — assert the older content survives an overwrite
- Access tiers — set and assert (the data-plane tier control)
- Event Grid → Storage Queue notifications (the bridge to service-bus) — and the Azurite limitation
- Anti-patterns
- Examples
- Rules (hard constraints)
- Cross-references

This is the **Java sibling** of the `qa/java/skills/file-storage-testing/` node, **ported** from the canonical
.NET stack (`qa-dotnet:file-storage-testing`, **.NET-led by the user's choice** — Azure Blob is
Azure-native, the most authentic lead). It **closes the `qa/java/skills/file-storage-testing/` family** (s3 → `azure-blob`
azure-blob) in this stack. It is the sibling **ported from the `s3` node's structure** onto Azure Blob —
**same two assertion shapes, same eventual-consistency condition-wait discipline**; only the store SDK and its
primitives change. Where S3 has buckets/keys, presigned URLs, multipart upload, and LocalStack, Azure Blob has
containers/blobs, SAS tokens, block-blob staging, and Azurite. It reuses the same verification-inside-tests
lineage: the standard Testcontainers fixture discipline and the
**eventual-consistency condition-wait** (Awaitility) from `qa-java:db-connection`. All three Azure SDKs
mirror the same upload / download / exists / get-properties / list / delete + SAS + block-staging model, so this
is a true translate-the-concepts port, not a redesign.

File-storage tests assert one of two things about a blob flow:

- **Upload-assert** — the SUT, when exercised, **uploaded** blob X (it now exists in the container at the
  expected name, with the expected content, content-type, and metadata).
- **Process-assert** — the SUT **consumed/processed** a blob and produced an observable **side-effect Y**
  (a row written, a *derived* blob — a thumbnail, a transcoded file — or a notification sent).

> **The boundary that shapes this skill — eventual consistency.** Azure Blob is strongly read-after-write
> consistent for a single upload/download, but the things tests usually assert are *not* synchronous: a worker
> that processes an uploaded blob runs on its own schedule, a **Blob → Event Grid → Storage Queue** notification
> lands "soon", a derived blob appears after the worker finishes. So the core discipline matches `db-testing/connection` / `s3`:
> **wait on a condition** for the effect to appear, with a bounded timeout — **never `Thread.sleep`**. Use
> **Awaitility**. (Listing is the one place to stay alert to lag — `listBlobs` can momentarily lag a
> just-written blob; assert the blob via `exists`/`getProperties` rather than scanning a list when you can.)

## Stack

- Java 21, TestNG (its own `Assert` and `SoftAssert`) — async work joined to a result; no busy-waiting beyond Awaitility
- `com.azure:azure-storage-blob` — `BlobServiceClient` (account-level), `BlobContainerClient` (container-level),
  `BlobClient` (per-blob CRUD + properties + SAS + snapshots + tier), `BlockBlobClient` (block staging for large
  blobs). `com.azure:azure-storage-queue` only for the Event-Grid → Storage-Queue notification bridge
  (cross-link `service-bus`).
- `org.testcontainers:testcontainers-azure` (`org.testcontainers.azure.AzuriteContainer`) — boots **Azurite** (the local
  Azure Storage emulator) and surfaces the **well-known `devstoreaccount1` connection string** the `BlobServiceClient` is
  built from. On Testcontainers 1.x the artifact is `org.testcontainers:azure`; the class is the same
- `org.awaitility:awaitility` — the bounded condition-wait for processing side-effects
- The SUT's storage gateway is **constructor-injected** with the `BlobServiceClient` (or a `BlobContainerClient`
  / typed wrapper) and the container name — never a static client or a connection string read inside a `@Test`

```
src/test/java/integration/
├── fixtures/
│   └── BlobFixture.java         ← boots Azurite, creates the container, exposes the container client, seeder and probe
├── storage/
│   ├── BlobSeeder.java          ← puts the input blob of a worker test in place
│   ├── BlobProbe.java           ← test-side reader: properties, content, snapshots
│   ├── BlobEventProbe.java      ← reads Event Grid events off a Storage Queue
│   └── DownloadClient.java      ← opens a SAS URL without credentials
└── InvoiceUploadTest.java
```

## The Azure Blob model — containers/blobs, staging, SAS, tiers, snapshots, lifecycle, events

- **Container + blob** — blobs live in a flat keyspace inside a container; the `/`-delimited "folders" are a
  listing convention (a `prefix`), not real directories. `BlobClient.upload` writes; `downloadContent` reads the
  body; **`getProperties` is the HEAD analogue** (existence + metadata + content-type + size + content-MD5 +
  access-tier + ETag, no body — the cheap "does it exist with the right shape" probe); **`exists`** is the bare
  existence check; `BlobContainerClient.listBlobs(new ListBlobsOptions().setPrefix(...), null)` lists by prefix;
  `BlobClient.delete` / `deleteIfExists` removes.
- **Content-type + metadata** — set the content-type via `BlobHttpHeaders.setContentType(...)` on the upload
  (Azure does *not* infer it from the blob name extension — a common bug to assert against); user metadata goes
  in a `Map<String,String>` via `setMetadata(...)` (round-tripped verbatim, no prefix mangling). The
  **`getContentMd5()`** is the blob's **content-MD5** — Azure exposes it more directly than S3's opaque ETag.
  **It is auto-computed for a single-shot `upload`**, but **not** for a **block-staged** (large) blob unless you
  set it explicitly — so don't assert content-MD5 on a staged blob (assert size instead), the Azure analogue of
  "multipart ETags ≠ MD5".
- **Large-blob upload (block staging)** — `BlobClient.upload(...)` chunks automatically for large data via
  `ParallelTransferOptions`. The explicit **block-blob staging** API is the multipart analogue:
  `BlockBlobClient.stageBlock(base64BlockId, data, length)` uploads each block, then
  `commitBlockList(blockIds)` assembles them server-side into one blob. The assertion is the same: the assembled
  blob exists with the expected size/content.
- **SAS tokens (the presigned-URL analogue)** — `BlobServiceSasSignatureValues` + `BlobClient.generateSas(...)`
  produce a time-limited, signed query string; append it to `getBlobUrl()` for a URL a client with **no Azure
  credentials** can `GET`/`PUT` directly. The SUT mints one (permissions, `expiryTime`); the test opens it with a client
  that holds no credentials to prove it works — and asserts an *expired* one is rejected (403). `generateSas`
  needs the client's shared key, which it has when built from the Azurite connection string.
- **Access tiers (the tiering control)** — `BlobClient.setAccessTier(AccessTier.HOT/COOL/COLD/ARCHIVE)` moves a
  blob between storage tiers; assert via `getProperties().getAccessTier()`. This is the **data-plane**,
  test-fast tier control (works in Azurite). Lifecycle-management *policies* are a separate **management-plane**
  config — see the lifecycle section.
- **Versioning / snapshots** — a **snapshot** (`createSnapshot`) captures a read-only point-in-time copy of a
  blob, addressed by its snapshot timestamp (`getSnapshotClient(snapshot)`); overwrite the base and the snapshot
  still serves the older content. (Account-level *blob versioning* is the management-plane analogue; snapshots
  are the data-plane, Azurite-supported one this skill uses.)
- **Lifecycle policies** — auto-tiering/expiration rules are a **management-plane** config
  (`azure-resourcemanager-storage`), **not** a data-plane blob operation, and **Azurite does not implement
  them**. As with `s3`'s lifecycle: **execution runs on a ~daily cadence — far too slow to assert in a test** —
  so you assert the **policy config round-trips** (against a real account) and never wait for a blob to expire.
  The data-plane, test-fast equivalent is the **access tier** above.
- **Event Grid → Storage Queue notifications** — a blob write fires a `Microsoft.Storage.BlobCreated` Event
  Grid event; routed to a **Storage Queue**, an upload produces a downstream queue message the test asserts (the
  bridge — the Azure parallel to `s3`'s S3 → SQS, cross-link `qa-java:messaging-testing` `service-bus`).
  **The headline `azure-blob` divergence: Azurite does NOT emit Event Grid events** — so this test runs against a real
  Azure test account, and locally the SUT's own effect is asserted instead. Flagged honestly below.

## Local store for tests — Azurite (well-known connection string)

There is no in-memory Azure Blob. For deterministic local + CI tests, run **Azurite**
(`mcr.microsoft.com/azure-storage/azurite`) — the Azure Storage emulator (the **LocalStack analogue**) — which
serves Blob (and Queue/Table) storage. Build the `BlobServiceClient` from the **well-known Azurite
`devstoreaccount1` connection string** the Testcontainers module surfaces. Unlike S3 against LocalStack there is
**no force-path-style gotcha** — the connection string already carries the path-style emulator endpoint. The
`testcontainers-azure` module's `AzuriteContainer` boots the container, owns the readiness wait, and
surfaces the connection string. Reuse the standard Testcontainers fixture discipline (boot once per
fixture; **never `Thread.sleep` for readiness**). **Create the container in fixture setup** through the SDK.

Four things in the fixture carry a reason:

- **The image tag is pinned, never `latest`**, and the module owns the readiness wait.
- **`--skipApiVersionCheck`**: the SDK sends the newest API version it knows, and an Azurite released before it refuses
  every call (`The API version … is not supported by Azurite`). With the flag, a package update does not break the suite.
  `AzuriteContainer` writes its own command when it starts, so `withCommand` is lost; the create-command modifier runs
  after that and gives the whole command, hosts included.
- **The container name is unique per fixture**, so parallel suites never see each other's blobs.
- **The connection string holds the dev account's key.** It is public, and it is still never logged: the habit is what
  protects the real one.

```java
package integration.fixtures;

import com.azure.storage.blob.BlobContainerClient;
import com.azure.storage.blob.BlobServiceClientBuilder;
import com.azure.storage.blob.models.BlobItem;
import com.azure.storage.blob.models.DeleteSnapshotsOptionType;
import integration.storage.BlobProbe;
import integration.storage.BlobSeeder;
import org.testcontainers.azure.AzuriteContainer;
import org.testcontainers.utility.DockerImageName;
import org.testng.annotations.AfterClass;
import org.testng.annotations.BeforeClass;

import java.util.UUID;

public abstract class BlobFixture {
    private final AzuriteContainer azurite =
            new AzuriteContainer(DockerImageName.parse("mcr.microsoft.com/azure-storage/azurite:3.31.0"))
                    .withCreateContainerCmdModifier(command -> command.withCmd("azurite", "--skipApiVersionCheck",
                            "--blobHost", "0.0.0.0", "--queueHost", "0.0.0.0", "--tableHost", "0.0.0.0"));

    protected BlobContainerClient container;
    protected BlobSeeder seeder;
    protected BlobProbe blobs;

    @BeforeClass(alwaysRun = true)
    public void startStore() {
        azurite.start();
        container = new BlobServiceClientBuilder()
                .connectionString(azurite.getConnectionString())
                .buildClient()
                .getBlobContainerClient("orders-" + UUID.randomUUID());
        container.createIfNotExists();
        seeder = new BlobSeeder(container);
        blobs = new BlobProbe(container);
    }

    @AfterClass(alwaysRun = true)
    public void stopStore() {
        azurite.stop();
    }

    protected void emptyContainer() {
        for (BlobItem item : container.listBlobs()) {
            container.getBlobClient(item.getName())
                    .deleteIfExistsWithResponse(DeleteSnapshotsOptionType.INCLUDE, null, null, null);
        }
    }
}
```

> **Cloud test account alternative.** If your org runs against a real **test** Azure storage account instead of
> Azurite, drop the connection string and build the client from the account endpoint +
> **`DefaultAzureCredential`** (`new BlobServiceClientBuilder().endpoint("https://<acct>.blob.core.windows.net")
> .credential(new DefaultAzureCredentialBuilder().build()).buildClient()`); read the account name/endpoint from
> env, never hard-code a key, never log it (cross-link `qa-java:test-login-tokens`). Azurite is the default for
> CI determinism; a shared cloud account makes tests order-dependent unless each uses a **uniquely named
> container** or empties it in `@BeforeMethod`. (Note: `generateSas` with a shared key needs the
> connection-string client; with `DefaultAzureCredential` mint a **user-delegation SAS** via
> `getUserDelegationKey` instead.)

The seeder puts an input blob in place; the probe reads what the system under test wrote:

```java
package integration.storage;

import com.azure.core.util.BinaryData;
import com.azure.storage.blob.BlobContainerClient;
import com.azure.storage.blob.models.BlobHttpHeaders;
import com.azure.storage.blob.options.BlobParallelUploadOptions;

public final class BlobSeeder {
    private final BlobContainerClient container;

    public BlobSeeder(BlobContainerClient container) {
        this.container = container;
    }

    public void upload(String name, byte[] content, String contentType) {
        BlobParallelUploadOptions options = new BlobParallelUploadOptions(BinaryData.fromBytes(content))
                .setHeaders(new BlobHttpHeaders().setContentType(contentType));
        container.getBlobClient(name).uploadWithResponse(options, null, null);
    }
}
```

```java
package integration.storage;

import com.azure.storage.blob.BlobContainerClient;
import com.azure.storage.blob.models.BlobItem;
import com.azure.storage.blob.models.BlobListDetails;
import com.azure.storage.blob.models.BlobProperties;
import com.azure.storage.blob.models.ListBlobsOptions;

import java.util.List;
import java.util.Objects;

public final class BlobProbe {
    private final BlobContainerClient container;

    public BlobProbe(BlobContainerClient container) {
        this.container = container;
    }

    public BlobProperties properties(String name) {
        return container.getBlobClient(name).getProperties();
    }

    public boolean exists(String name) {
        return container.getBlobClient(name).exists();
    }

    public byte[] readBytes(String name) {
        return container.getBlobClient(name).downloadContent().toBytes();
    }

    public List<String> readSnapshots(String name) {
        ListBlobsOptions withSnapshots = new ListBlobsOptions()
                .setPrefix(name)
                .setDetails(new BlobListDetails().setRetrieveSnapshots(true));
        return container.listBlobs(withSnapshots, null).stream()
                .map(BlobItem::getSnapshot)
                .filter(Objects::nonNull)
                .map(snapshot -> container.getBlobClient(name).getSnapshotClient(snapshot).downloadContent().toString())
                .toList();
    }
}
```

## Core pattern 1 — upload-assert (the SUT uploaded blob X)

The SUT uploads; the test asserts the blob **exists** at the expected name with the right content-type and
metadata (HEAD via `getProperties`, no body), then reads the body to assert content. `getProperties` throws
`BlobStorageException` with `getStatusCode() == 404` when the blob is absent — so a clean "does it exist" check
is `exists()` or a `getProperties` that doesn't throw. Azure does **not** infer the content-type from the `.pdf` suffix,
which is why it is asserted.

`InvoiceStore` is production code, constructor-injected with the container client, and the invoice comes from the builder
of `qa-java:test-data-builder`:

```java
public class InvoiceUploadTest extends BlobFixture {
    private InvoiceStore sut;

    @BeforeMethod(alwaysRun = true)
    public void startFromEmpty() {
        emptyContainer();
        sut = new InvoiceStore(container);
    }

    @Test
    public void Should_StoreTheInvoiceAsPdf_When_AnInvoiceIsFinalised() {
        Invoice invoice = Invoices.finalised().withNumber("INV-1001").build();

        sut.save(invoice);

        BlobProperties stored = blobs.properties("invoices/INV-1001.pdf");
        SoftAssert softly = new SoftAssert();
        softly.assertEquals(stored.getContentType(), "application/pdf", "content type");
        softly.assertEquals(stored.getMetadata().get("invoiceNumber"), "INV-1001", "invoice number in the metadata");
        softly.assertAll();
    }

    @Test
    public void Should_StoreTheRenderedPdf_When_AnInvoiceIsFinalised() {
        Invoice invoice = Invoices.finalised().withNumber("INV-1002").build();

        sut.save(invoice);

        byte[] stored = blobs.readBytes("invoices/INV-1002.pdf");
        Assert.assertEquals(stored, invoice.renderedPdf(), "stored bytes of INV-1002");
    }
}
```

## Core pattern 2 — process-assert (the SUT processed a blob → side-effect Y)

Here the SUT is a **worker**: it watches a container (or is driven by a blob event), processes an uploaded blob,
and produces an observable side-effect — a DB row, a *derived* blob (a thumbnail), or a notification. The
side-effect is eventually consistent, so **seed the input blob, then wait on a condition with Awaitility**: the derived
blob, for which `blobs.exists` answers `false` until it is there. The worker is already running when the test starts.
This reuses `qa-java:db-connection`'s discipline.

```java
@Test
public void Should_WriteAThumbnail_When_AnImageIsUploaded() {
    seeder.upload("uploads/cat.png", SampleImages.png1024(), "image/png");

    await("thumbnail of cat.png").atMost(Duration.ofSeconds(10)).pollInterval(Duration.ofMillis(200))
            .until(() -> blobs.exists("thumbnails/cat.png"));
    BlobProperties thumbnail = blobs.properties("thumbnails/cat.png");
    Assert.assertEquals(thumbnail.getContentType(), "image/png", "content type of the thumbnail");
}
```

> `await()` is `org.awaitility.Awaitility.await`. It polls *until the condition holds*, then returns; it **fails** with
> the alias if the condition never holds inside the timeout. That is the difference from a bare `Thread.sleep(5000)`,
> which races the worker and is slow even when the work finished early. **No `Thread.sleep` as an assertion wait — ever.**

## Large-blob upload (block staging) — `BlockBlobClient`

For large blobs, `BlobClient.upload(...)` already chunks automatically via `ParallelTransferOptions`. The
explicit **block-staging** API (the multipart analogue) stages numbered blocks then commits them into one blob, which a
SUT needs when it assembles a blob from parts. Block ids are base64 and all of equal length. The gateway, shown for the
calls it makes:

```java
import com.azure.storage.blob.BlobContainerClient;
import com.azure.storage.blob.models.BlobHttpHeaders;
import com.azure.storage.blob.options.BlockBlobCommitBlockListOptions;
import com.azure.storage.blob.specialized.BlockBlobClient;

import java.io.ByteArrayInputStream;
import java.nio.charset.StandardCharsets;
import java.util.ArrayList;
import java.util.Base64;
import java.util.List;
import java.util.UUID;

public final class ExportStore {
    private static final int BLOCK_SIZE = 4 * 1024 * 1024;

    private final BlobContainerClient container;

    public ExportStore(BlobContainerClient container) {
        this.container = container;
    }

    public void save(String name, byte[] content) {
        BlockBlobClient blob = container.getBlobClient(name).getBlockBlobClient();
        List<String> blockIds = new ArrayList<>();
        for (int offset = 0; offset < content.length; offset += BLOCK_SIZE) {
            String id = Base64.getEncoder().encodeToString(UUID.randomUUID().toString().getBytes(StandardCharsets.UTF_8));
            int length = Math.min(BLOCK_SIZE, content.length - offset);
            blob.stageBlock(id, new ByteArrayInputStream(content, offset, length), length);
            blockIds.add(id);
        }
        blob.commitBlockListWithResponse(new BlockBlobCommitBlockListOptions(blockIds)
                .setHeaders(new BlobHttpHeaders().setContentType("application/octet-stream")), null, null);
    }
}
```

The rule is that nothing is lost between the blocks. The payload is no multiple of the block size, so a store that drops
the last, short block fails:

```java
@Test
public void Should_StoreTheWholeExport_When_ItIsUploadedInBlocks() {
    byte[] export = LargePayloads.ofSize(12_000_000);

    new ExportStore(container).save("backups/db-2026-06.dump", export);

    BlobProperties stored = blobs.properties("backups/db-2026-06.dump");
    Assert.assertEquals(stored.getBlobSize(), 12_000_000L, "size of the stored export");
}
```

Never assert `getContentMd5() == MD5(bytes)` here: it isn't auto-computed for block commits.

> For the common "just upload a big stream" case, prefer `container.getBlobClient(name).upload(BinaryData, true)`
> with `ParallelTransferOptions` — the SDK stages + commits for you. Hand-drive `stageBlock`/`commitBlockList`
> only when the SUT itself does.

## SAS tokens — prove a credential-less client can use one

`BlobServiceSasSignatureValues` + `generateSas` build a time-limited, signed query string, which goes behind the blob's
URL. The SUT mints it, and its lifetime is configuration:

```java
import com.azure.storage.blob.BlobClient;
import com.azure.storage.blob.BlobContainerClient;
import com.azure.storage.blob.sas.BlobSasPermission;
import com.azure.storage.blob.sas.BlobServiceSasSignatureValues;

import java.net.URI;
import java.time.Duration;
import java.time.OffsetDateTime;

public final class ReportLinks {
    private final BlobContainerClient container;
    private final Duration lifetime;

    public ReportLinks(BlobContainerClient container, Duration lifetime) {
        this.container = container;
        this.lifetime = lifetime;
    }

    public URI create(String name) {
        BlobClient blob = container.getBlobClient(name);
        String sas = blob.generateSas(new BlobServiceSasSignatureValues(
                OffsetDateTime.now().plus(lifetime), new BlobSasPermission().setReadPermission(true)));
        return URI.create(blob.getBlobUrl() + "?" + sas);
    }
}
```

The test opens the link the way a customer does, with a client that holds **no Azure credentials**:

```java
package integration.storage;

import java.io.IOException;
import java.net.URI;
import java.net.http.HttpClient;
import java.net.http.HttpRequest;
import java.net.http.HttpResponse;

public final class DownloadClient {
    private final HttpClient http = HttpClient.newHttpClient();

    public Download get(URI link) throws IOException, InterruptedException {
        HttpResponse<String> response =
                http.send(HttpRequest.newBuilder(link).GET().build(), HttpResponse.BodyHandlers.ofString());
        return new Download(response.statusCode(), response.body());
    }

    public record Download(int status, String body) {
    }
}
```

Two rules rest on it: the link opens the report, and it stops working. The second is staged with a lifetime of one
second, and the test waits until the link is refused. A link signed with an expiry in the past is no substitute:
production never mints one.

```java
public class ReportLinkTest extends BlobFixture {
    private final DownloadClient customer = new DownloadClient();

    @BeforeMethod(alwaysRun = true)
    public void stageReport() {
        emptyContainer();
        seeder.upload("reports/q2.csv", "id,total\n1,1999".getBytes(StandardCharsets.UTF_8), "text/csv");
    }

    @Test
    public void Should_DownloadTheReport_When_TheLinkIsOpened() throws Exception {
        URI link = new ReportLinks(container, Duration.ofMinutes(5)).create("reports/q2.csv");

        DownloadClient.Download report = customer.get(link);

        SoftAssert softly = new SoftAssert();
        softly.assertEquals(report.status(), HttpURLConnection.HTTP_OK, "status of the download");
        softly.assertEquals(report.body(), "id,total\n1,1999", "downloaded report");
        softly.assertAll();
    }

    @Test
    public void Should_RefuseTheDownload_When_TheLinkHasExpired() {
        URI link = new ReportLinks(container, Duration.ofSeconds(1)).create("reports/q2.csv");

        await().atMost(Duration.ofSeconds(10)).pollInterval(Duration.ofMillis(250)).untilAsserted(() ->
                Assert.assertEquals(customer.get(link).status(), HttpURLConnection.HTTP_FORBIDDEN, "status of the expired link"));
    }
}
```

## Snapshots — assert the older content survives an overwrite

A snapshot is a point-in-time copy that outlives an overwrite of its base blob (the data-plane analogue of S3 versioning
that Azurite supports). The rule that rests on it: an amended contract does not wipe the one that was signed.
`ContractStore` calls `createSnapshot` before it overwrites; the probe lists the snapshots of the blob with
`BlobListDetails.setRetrieveSnapshots(true)` and reads each with `getSnapshotClient`.

```java
@Test
public void Should_KeepTheSignedContract_When_ItIsAmended() {
    ContractStore contracts = new ContractStore(container);
    contracts.save("C-1001", "signed terms");

    contracts.save("C-1001", "amended terms");

    List<String> kept = blobs.readSnapshots("contracts/C-1001.txt");
    Assert.assertEquals(kept, List.of("signed terms"), "snapshots of C-1001: " + kept);
}
```

## Access tiers — set and assert (the data-plane tier control)

`setAccessTier` moves a blob between HOT/COOL/COLD/ARCHIVE; assert via `getProperties().getAccessTier()`. This
is the **test-fast** tier control. Lifecycle-management *policies* are a **management-plane** config Azurite
doesn't implement and whose execution runs ~daily — too slow to assert; if you need to test the policy, assert
its **config round-trips** against a real account (the `s3` lifecycle discipline), never wait for a blob to
transition.

```java
@Test
public void Should_MoveTheReportToTheCoolTier_When_ItIsArchived() {
    seeder.upload("reports/2025.csv", "id,total\n1,1999".getBytes(StandardCharsets.UTF_8), "text/csv");

    new ReportArchive(container).archive("reports/2025.csv");

    BlobProperties archived = blobs.properties("reports/2025.csv");
    Assert.assertEquals(archived.getAccessTier(), AccessTier.COOL, "tier of the archived report");
}
```

## Event Grid → Storage Queue notifications (the bridge to `service-bus`) — and the Azurite limitation

A blob write fires a `Microsoft.Storage.BlobCreated` Event Grid event; routed to a **Storage Queue**, the test
asserts the downstream queue message — the Azure parallel to `s3`'s S3 → SQS bridge.

> **⚠️ The headline `azure-blob` divergence — Azurite does NOT emit Event Grid events.** There is no local Event Grid in
> the emulator, so this end-to-end test **cannot run against Azurite**. Two honest options:
> 1. **Run it against a real Azure test account** with a blob event subscription routing to a Storage Queue
>    (the code below) — receive the queue message and assert it names the blob.
> 2. **Locally, assert the SUT's downstream effect directly** via the process-assert pattern above, and leave the
>    event-subscription / queue binding to the infrastructure code's own checks.
>
> Cross-link the s3 sibling's S3 → SQS section as the conceptual parallel, and `qa-java:messaging-testing`
> for the Azure-native messaging downstream.

The queue probe deletes what it reads and returns typed events. **Event Grid puts its events on a Storage Queue
base64-encoded**, and `QueueClient` decodes nothing by default, so the client that is handed to the probe sets
`messageEncoding`. An event has more fields than the test reads, so the record ignores the rest:

```java
package integration.storage;

import com.azure.storage.queue.QueueClient;
import com.azure.storage.queue.models.QueueMessageItem;
import com.fasterxml.jackson.annotation.JsonIgnoreProperties;
import com.fasterxml.jackson.databind.ObjectMapper;

import java.io.IOException;
import java.time.Duration;
import java.util.Optional;

import static org.awaitility.Awaitility.await;

public final class BlobEventProbe {
    private static final ObjectMapper MAPPER = new ObjectMapper();

    private final QueueClient queue;

    public BlobEventProbe(QueueClient queue) {
        this.queue = queue;
    }

    public BlobEvent receive(String blobName, Duration timeout) {
        return await("event for " + blobName).atMost(timeout).pollInterval(Duration.ofSeconds(1))
                .until(this::next, event -> event.filter(e -> e.subject().endsWith("/blobs/" + blobName)).isPresent())
                .orElseThrow();
    }

    private Optional<BlobEvent> next() throws IOException {
        QueueMessageItem message = queue.receiveMessage();
        if (message == null) {
            return Optional.empty();
        }
        queue.deleteMessage(message.getMessageId(), message.getPopReceipt());
        return Optional.of(MAPPER.readValue(message.getBody().toBytes(), BlobEvent.class));
    }

    @JsonIgnoreProperties(ignoreUnknown = true)
    public record BlobEvent(String eventType, String subject) {
    }
}
```

The fixture points at the real account, whose endpoints come from the environment (`TestAccount`), and the subscription is
provisioned out-of-band (IaC). The group keeps the class out of the Azurite-only CI run. Event Grid delivery is eventual,
so the wait is a condition on the queue, and it looks for **this** test's blob: other runs write to the same account.

```java
@Test(groups = "realAzureAccount")
public class OrderFileTest {
    private final String orderId = "ORD-" + UUID.randomUUID();
    private BlobContainerClient container;
    private BlobEventProbe events;

    @BeforeClass(alwaysRun = true)
    public void connectToTheTestAccount() {
        DefaultAzureCredential credential = new DefaultAzureCredentialBuilder().build();
        container = new BlobContainerClientBuilder()
                .endpoint(TestAccount.ordersContainerUrl()).credential(credential).buildClient();
        events = new BlobEventProbe(new QueueClientBuilder()
                .endpoint(TestAccount.blobEventsQueueUrl()).credential(credential)
                .messageEncoding(QueueMessageEncoding.BASE64).buildClient());
    }

    @AfterMethod(alwaysRun = true)
    public void deleteOrderFile() {
        container.getBlobClient("incoming/" + orderId + ".json").deleteIfExists();
    }

    @Test
    public void Should_AnnounceTheOrderFile_When_ItIsAccepted() {
        new OrderFileStore(container).save(orderId, "{}");

        BlobEventProbe.BlobEvent announced = events.receive("incoming/" + orderId + ".json", Duration.ofSeconds(30));
        Assert.assertEquals(announced.eventType(), "Microsoft.Storage.BlobCreated", "event for " + orderId);
    }
}
```

## Anti-patterns

- **`Thread.sleep(5000)` before asserting a processed/derived blob or a blob event.** Races the worker and the
  event delivery; slow and flaky. *Fix:* Awaitility polling the HEAD/probe for the side-effect; poll the queue
  for the blob event. Never a bare sleep.
- **Asserting content-type without setting it.** Azure stores whatever `BlobHttpHeaders` content-type you sent
  and does **not** infer it from the `.pdf`/`.png` blob name; a missing one defaults to
  `application/octet-stream`. *Fix:* set the content-type on the upload, assert it on `getProperties`.
- **Asserting `getContentMd5() == MD5(bytes)` on a block-staged blob.** Like S3 multipart ETags, a committed
  block-blob's content-MD5 is **not** auto-computed. *Fix:* assert `getBlobSize()` and/or download-and-compare
  bytes; only a single-shot `upload` auto-sets content-MD5.
- **Expecting Azurite to fire Event Grid events.** Azurite has **no Event Grid** — the blob-event → queue test
  won't trigger locally. *Fix:* run that test against a real test account (`groups = "realAzureAccount"`,
  excluded from the Azurite CI run), or assert the SUT effect directly.
- **Trying to assert lifecycle-policy *execution*.** Auto-tier/expire runs on a ~daily management-plane cadence;
  a test can't wait for it (and Azurite doesn't implement it). *Fix:* assert the **access tier** directly
  (`setAccessTier` → `getProperties`) for the data-plane control; round-trip the **policy config** against a
  real account if you must test it.
- **Sharing one container across parallel test classes.** Cross-talk: one suite's blobs/deletes leak into
  another's listings and asserts. *Fix:* a **uniquely named container per fixture** (as in `BlobFixture`) or
  `emptyContainer()` in `@BeforeMethod`; keep the storage fixtures single-threaded unless verified isolated.
- **Deleting a blob without including snapshots.** `delete` on a blob that has snapshots fails unless you pass
  `DeleteSnapshotsOptionType.INCLUDE`. *Fix:* `emptyContainer()` deletes with `INCLUDE`.
- **Scanning `listBlobs` to check a single blob exists.** A list can momentarily lag a just-written blob and
  it's O(container). *Fix:* `exists()` / `getProperties()` — strongly consistent for the blob, cheap, throws
  `BlobStorageException` (404) cleanly when absent.
- **Hard-coding the connection string / an account key in a `@Test`.** *Fix:* surface the Azurite connection
  string from the fixture; for a cloud test account use `DefaultAzureCredential` + endpoint from env; never log
  secrets.
- **Reaching for Azure Blob when the store is AWS S3.** *Fix:* `references/s3.md` — LocalStack,
  buckets/keys, presigned URLs, multipart, force-path-style; not Azurite/containers/SAS.

## Examples

**End-to-end: an upload that the worker refuses, with the whole life of the test in one class.** The worker of pattern 2
moves a file that is not an image to `quarantine/`.

```java
public class ImageProcessingTest extends BlobFixture {
    @BeforeMethod(alwaysRun = true)
    public void startFromEmpty() {
        emptyContainer();
    }

    @Test
    public void Should_QuarantineTheUpload_When_ItIsNotAnImage() {
        byte[] notAnImage = "not an image".getBytes(StandardCharsets.UTF_8);
        seeder.upload("uploads/photo.png", notAnImage, "image/png");

        await("quarantined photo.png").atMost(Duration.ofSeconds(15)).pollInterval(Duration.ofMillis(250))
                .until(() -> blobs.exists("quarantine/photo.png"));
        byte[] quarantined = blobs.readBytes("quarantine/photo.png");
        Assert.assertEquals(quarantined, notAnImage, "content of the quarantined file");
    }
}
```

Lifecycle for this test:
1. `@BeforeClass` (in `BlobFixture`) boots Azurite once and creates a **uniquely named container**; the
   container client is surfaced.
2. `@BeforeMethod` empties the container so the test starts clean — tests stay independent and order-free.
3. The test seeds an input blob; the running SUT worker moves it; the test **polls for the new blob with Awaitility** and
   asserts its content.
4. `@AfterClass` stops the container.

**Test-data builder for blob payloads (4+ fields → builder, per the global rules).** `InvoiceBuilder` has `withNumber`,
`withTotal`, `withCustomer`, `withRenderedPdf` and `build`; `qa-java:test-data-builder` shows how it is written.

```java
public final class Invoices {
    private Invoices() {
    }

    public static InvoiceBuilder finalised() {
        return new InvoiceBuilder().withStatus("Finalised");
    }
}
```

## Rules (hard constraints)

- **Eventual consistency = wait on a condition, never a sleep.** Awaitility polling a HEAD/DB probe for
  processed/derived blobs; poll the queue for blob events. **No `Thread.sleep`** as an assertion wait.
- The SUT's storage gateway is **constructor-injected** with the `BlobServiceClient` / `BlobContainerClient` +
  container name — never a static client or a connection string read inside a `@Test`.
- **Azurite is built from the well-known connection string** the module surfaces (no force-path-style gotcha —
  unlike S3). A cloud test account uses **`DefaultAzureCredential` + endpoint from env**, read lazily, never
  logged; mint a **user-delegation SAS** there (shared-key `generateSas` needs the connection-string client).
- **Set the content-type explicitly** on uploads (Azure doesn't infer it); assert it on `getProperties`. Don't
  assert `getContentMd5() == MD5` on block-staged blobs.
- **Independent tests:** a **uniquely named container per fixture** (or `emptyContainer()` in `@BeforeMethod`);
  delete blobs **with `DeleteSnapshotsOptionType.INCLUDE`**; keep storage fixtures single-threaded unless
  verified isolated.
- **Assert the access tier directly; assert lifecycle-policy *config* (not execution)** and only against a real
  account — Azurite doesn't implement lifecycle policies.
- **Azurite emits no Event Grid events** — run the blob-event → queue test against a real account
  (`groups = "realAzureAccount"`), or assert the SUT effect locally.
- Prefer `exists()` / `getProperties()` over scanning `listBlobs` for single-blob existence.
- Join async work to a result; `close()` what needs closing; no busy-waiting.
- Test names `Should_X_When_Y`, 70 characters at most; one logical assertion per test; builders for 4+-field payloads; structured
  logging; no secrets in code.

## Cross-references

- `qa-dotnet:file-storage-testing` — the **canonical** stack this is ported from (.NET 8 / NUnit,
  `Azure.Storage.Blobs` `BlobServiceClient`/`BlobClient`/`BlockBlobClient`, `BlobSasBuilder` + `GenerateSasUri`,
  `Testcontainers.Azurite` `AzuriteBuilder`, `WaitFor.Async`). Structure ported, not code.
- `qa-typescript:file-storage-testing` — same skill, Node 24 + TS (`@azure/storage-blob`:
  `BlobServiceClient.fromConnectionString`, `BlockBlobClient.uploadData`/`download`/`exists`/`getProperties`,
  `stageBlock`/`commitBlockList`, `generateSasUrl`, `expect.poll`, `@testcontainers/azurite`).
- `references/s3.md` — **the node whose structure this is ported from** AND the
  **`s3`-vs-`azure-blob` boundary**: buckets/keys + presigned URLs + multipart (`S3TransferManager`) + LocalStack +
  `forcePathStyle` vs containers/blobs + SAS tokens + block-staging + Azurite + Event Grid→Storage Queue.
- `qa-java:db-connection` — the Awaitility wait and the seeder/probe split reused for the
  processed-blob side-effect assertions; the **eventual-consistency lineage** this skill leans on.
- `qa-java:messaging-testing` — Azure-native messaging, the natural downstream for the Event
  Grid → Storage Queue bridge (the Azure parallel to `s3`'s S3 → SQS).
- `qa-java:test-login-tokens` — when running against a cloud test account; the `DefaultAzureCredential` /
  secrets-from-env discipline.
- `qa-java:test-reports` — attach the uploaded/derived blob's name + metadata (or the queue-message body) to
  the Allure result.
- `qa-java:test-data-builder` — builders/ObjectMother for blob payloads with 4+ fields.
