# File-Storage Testing — Azure Blob Storage (.NET 8 / NUnit)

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

This **closes the `qa/dotnet/skills/file-storage-testing/` family** (s3 → azure-blob). It is the **sibling ported
from the canonical `s3` stack** (`references/s3.md`, `s3`) — **same two assertion shapes, same
eventual-consistency condition-wait discipline**; only the store SDK and its primitives change. Where S3 has
buckets/keys, presigned URLs, multipart upload, and LocalStack, Azure Blob has containers/blobs, SAS tokens,
block-blob staging, and Azurite. It reuses the same verification-inside-tests lineage: the
standard Testcontainers fixture discipline and the **eventual-consistency
condition-wait** (`WaitFor.Async`) from `qa-dotnet:db-connection`.

**.NET leads this node by the user's choice.** The Azure SDK is first-class across all three stacks (no single
"native" runtime), so the house default would have been TypeScript; .NET was picked — and it is an especially
natural canonical for an **Azure-native** store (the "lead where the tool is most authentic" reasoning `service-bus`
service-bus used), keeping the recent Step-3 nodes .NET-led. This file is the **canonical** `azure-blob`
stack; the `java` (`com.azure:azure-storage-blob`) and `typescript` (`@azure/storage-blob`) siblings are
**ported** from it — all three SDKs mirror the same upload / download / exists / get-properties / list /
delete + SAS + block-staging model, so this is a true translate-the-concepts port, not a redesign.

File-storage tests assert one of two things about a blob flow:

- **Upload-assert** — the SUT, when exercised, **uploaded** blob X (it now exists in the container at the
  expected name, with the expected content, content-type, and metadata).
- **Process-assert** — the SUT **consumed/processed** a blob and produced an observable **side-effect Y**
  (a row written, a *derived* blob — a thumbnail, a transcoded file — or a notification sent).

> **The boundary that shapes this skill — eventual consistency.** Azure Blob is strongly read-after-write
> consistent for a single upload/download of a blob, but the things tests usually assert are *not* synchronous:
> a worker that processes an uploaded blob runs on its own schedule, a **Blob → Event Grid → Storage Queue**
> notification lands "soon", a derived blob appears after the worker finishes. So the core discipline matches
> `db-testing/connection` / `s3`: **wait on a condition** for the effect to appear, with a bounded timeout — **never `Task.Delay` /
> `Thread.Sleep`**. Reuse `qa-dotnet:db-connection`'s `WaitFor.Async` poll. (Listing is the one place to
> stay alert to lag — `GetBlobs` can momentarily lag a just-written blob on some backends; assert the blob via
> `ExistsAsync`/`GetPropertiesAsync` rather than scanning a list when you can.)

## Stack

- .NET 8, C# (nullable reference types on), NUnit 4.x — **async all the way** (`UploadAsync`,
  `DownloadContentAsync`, `GetPropertiesAsync`, `ExistsAsync`, `DeleteAsync`; never `.Result` / `.Wait()`)
- `Azure.Storage.Blobs` — `BlobServiceClient` (account-level: list/create containers), `BlobContainerClient`
  (container-level: list/delete blobs), `BlobClient` (per-blob CRUD + properties + SAS + snapshots + tier),
  `BlockBlobClient` (block staging for large blobs). `Azure.Storage.Sas` `BlobSasBuilder` for SAS.
  `Azure.Storage.Queues` only for the Event-Grid → Storage-Queue notification bridge (cross-link `service-bus`).
- `Testcontainers.Azurite` (`AzuriteBuilder`) — boots **Azurite** (the local Azure Storage emulator) and
  surfaces the **well-known `devstoreaccount1` connection string** the `BlobServiceClient` is built from
- The SUT's storage gateway is **constructor-injected** with the `BlobServiceClient` (or a `BlobContainerClient`
  / typed wrapper) and the container name — never a static client or a connection string read inside a `[Test]`

```
IntegrationTests/
├── Fixtures/
│   └── BlobFixture.cs           ← boots Azurite, creates the container(s), exposes the container client
├── Storage/
│   ├── BlobSeeder.cs            ← puts the input blob of a worker test in place
│   ├── BlobProbe.cs             ← test-side reader: properties, content, snapshots
│   ├── DownloadClient.cs        ← opens a signed URL without credentials
│   └── WaitFor.cs               ← bounded condition-wait for processing side-effects (reused from qa-db-testing)
└── InvoiceUploadTests.cs
```

## The Azure Blob model — containers/blobs, staging, SAS, tiers, snapshots, lifecycle, events

- **Container + blob** — blobs live in a flat keyspace inside a container; the `/`-delimited "folders" are a
  listing convention (a `prefix`), not real directories. `BlobClient.UploadAsync` writes; `DownloadContentAsync`
  reads the body; **`GetPropertiesAsync` is the HEAD analogue** (existence + metadata + content-type + size +
  content-MD5 + access-tier + ETag, no body — the cheap "does it exist with the right shape" probe);
  **`ExistsAsync`** is the bare existence check; `BlobContainerClient.GetBlobsAsync(prefix:)` lists by prefix;
  `BlobClient.DeleteAsync` / `DeleteIfExistsAsync` removes.
- **Content-type + metadata** — set `ContentType` via `BlobHttpHeaders` on the upload (Azure does *not* infer it
  from the blob name extension — a common bug to assert against); user metadata goes in the `Metadata`
  dictionary (round-tripped verbatim, no prefix mangling). The **`ContentHash`** is the blob's **content-MD5** —
  Azure exposes it more directly than S3's opaque ETag. **It is auto-computed for a single-shot `UploadAsync`**,
  but **not** for a **block-staged** (large) blob unless you set it explicitly — so don't assert `ContentHash`
  on a staged blob (assert size instead), the Azure analogue of "multipart ETags ≠ MD5".
- **Large-blob upload (block staging)** — `BlobClient.UploadAsync(stream)` chunks automatically for large
  streams via `StorageTransferOptions`. The explicit **block-blob staging** API is the multipart analogue:
  `BlockBlobClient.StageBlockAsync(base64BlockId, stream)` uploads each block, then
  `CommitBlockListAsync(blockIds)` assembles them server-side into one blob. The assertion is the same: the
  assembled blob exists with the expected size/content.
- **SAS tokens (the presigned-URL analogue)** — `BlobSasBuilder` + `BlobClient.GenerateSasUri(...)` mints a
  time-limited, signed URL that embeds the auth, so a client with **no Azure credentials** can `GET`/`PUT`
  directly. The SUT mints one (permissions, `ExpiresOn`); the test opens it with a client that holds no credentials to
  prove it works — and asserts an *expired* one is rejected (403). `GenerateSasUri` needs the client's shared
  key, which it has when built from the Azurite connection string.
- **Access tiers (the tiering control)** — `BlobClient.SetAccessTierAsync(AccessTier.Hot/Cool/Cold/Archive)`
  moves a blob between storage tiers; assert via `GetPropertiesAsync().Value.AccessTier`. This is the
  **data-plane**, test-fast tier control (works in Azurite). Lifecycle-management *policies* (auto-tier/expire
  after N days) are a separate **management-plane** config — see the lifecycle section.
- **Versioning / snapshots** — a **snapshot** (`CreateSnapshotAsync`) captures a read-only point-in-time copy of
  a blob, addressed by its snapshot timestamp (`BlobClient.WithSnapshot(snapshot)`); overwrite the base blob and
  the snapshot still serves the older content. (Account-level *blob versioning* — automatic versions on every
  write — is the management-plane analogue; snapshots are the data-plane, Azurite-supported one this skill uses.)
- **Lifecycle policies** — auto-tiering/expiration rules are a **management-plane** config
  (`Azure.ResourceManager.Storage`), **not** a data-plane blob operation, and **Azurite does not implement
  them**. As with `s3`'s lifecycle: **execution runs on a ~daily cadence — far too slow to assert in a test** —
  so you assert the **policy config round-trips** (against a real test account) and never wait for a blob to
  expire. The data-plane, test-fast equivalent is the **access tier** above.
- **Event Grid → Storage Queue notifications** — a blob write fires a `Microsoft.Storage.BlobCreated` Event
  Grid event; routed to a **Storage Queue**, an upload produces a downstream queue message the test asserts (the
  bridge — the Azure parallel to `s3`'s S3 → SQS, cross-link `qa-dotnet:messaging-testing` `service-bus`).
  **The headline `azure-blob` divergence: Azurite does NOT emit Event Grid events** — so this test runs against a real
  Azure test account, and locally the SUT's own effect is asserted instead. Flagged honestly below.

## Local store for tests — Azurite (well-known connection string)

There is no in-memory Azure Blob. For deterministic local + CI tests, run **Azurite**
(`mcr.microsoft.com/azure-storage/azurite`) — the Azure Storage emulator (the **LocalStack analogue**) — which
serves Blob (and Queue/Table) storage. Build the `BlobServiceClient` from the **well-known Azurite
`devstoreaccount1` connection string** the Testcontainers module surfaces (account name + dev key + the
container-mapped blob endpoint). Unlike S3 against LocalStack there is **no force-path-style gotcha** — the
emulator's endpoint is already path-style; the connection string carries it. The `Testcontainers.Azurite`
module boots the container, owns the readiness wait, and surfaces the connection string. Reuse the fixture
discipline (boot once per fixture; **never `Task.Delay` for readiness** — the
module owns the wait). **Create the container in fixture setup** through the SDK.

Four things in the fixture carry a reason:

- **The image tag is pinned, never `latest`**, and the module owns the readiness wait.
- **`--skipApiVersionCheck`**: the SDK sends the newest API version it knows, and an Azurite released before it refuses
  every call (`The API version … is not supported by Azurite`). With the flag, a package update does not break the suite.
- **The container name is unique per fixture**, so parallel suites never see each other's blobs.
- **The connection string holds the dev account's key.** It is public, and it is still never logged: the habit is what
  protects the real one.

```csharp
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using IntegrationTests.Storage;
using NUnit.Framework;
using Testcontainers.Azurite;

namespace IntegrationTests.Fixtures;

public abstract class BlobFixture
{
    private AzuriteContainer _azurite = null!;

    protected BlobContainerClient Container { get; private set; } = null!;
    protected BlobSeeder Seeder { get; private set; } = null!;
    protected BlobProbe Blobs { get; private set; } = null!;

    [OneTimeSetUp]
    public async Task StartStoreAsync()
    {
        _azurite = new AzuriteBuilder("mcr.microsoft.com/azure-storage/azurite:3.31.0")
            .WithCommand("--skipApiVersionCheck")
            .Build();
        await _azurite.StartAsync();

        BlobServiceClient service = new(_azurite.GetConnectionString());
        Container = service.GetBlobContainerClient($"orders-{Guid.NewGuid():N}");
        await Container.CreateIfNotExistsAsync();
        Seeder = new BlobSeeder(Container);
        Blobs = new BlobProbe(Container);
    }

    [OneTimeTearDown]
    public async Task StopStoreAsync() => await _azurite.DisposeAsync();

    protected async Task EmptyContainerAsync()
    {
        await foreach (BlobItem blob in Container.GetBlobsAsync())
        {
            await Container.DeleteBlobIfExistsAsync(blob.Name, DeleteSnapshotsOption.IncludeSnapshots);
        }
    }
}
```

> **Cloud test account alternative.** If your org runs against a real **test** Azure storage account instead of
> Azurite, drop the connection string and build the client from the account endpoint + **`DefaultAzureCredential`**
> (`new BlobServiceClient(new Uri("https://<acct>.blob.core.windows.net"), new DefaultAzureCredential())`);
> read the account name/endpoint from env, never hard-code a key, never log it (cross-link
> `qa-dotnet:test-login-tokens` for the secrets-from-env discipline). Azurite is the default for CI determinism;
> a shared cloud account makes tests order-dependent unless each uses a **uniquely named container** (as above)
> or empties it in `[SetUp]`. (Note: `GenerateSasUri` with a shared key needs the connection-string client; with
> `DefaultAzureCredential` mint a **user-delegation SAS** via `GetUserDelegationKeyAsync` instead.)

The seeder puts an input blob in place; the probe reads what the system under test wrote:

```csharp
using System.Net;
using Azure;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;

namespace IntegrationTests.Storage;

public sealed class BlobSeeder(BlobContainerClient container)
{
    public Task UploadAsync(string name, byte[] content, string contentType) =>
        container.GetBlobClient(name).UploadAsync(
            BinaryData.FromBytes(content),
            new BlobUploadOptions { HttpHeaders = new BlobHttpHeaders { ContentType = contentType } });
}

public sealed class BlobProbe(BlobContainerClient container)
{
    public async Task<BlobProperties> GetPropertiesAsync(string name) =>
        await container.GetBlobClient(name).GetPropertiesAsync();

    public async Task<BlobProperties?> TryGetPropertiesAsync(string name, CancellationToken ct)
    {
        try
        {
            return await container.GetBlobClient(name).GetPropertiesAsync(cancellationToken: ct);
        }
        catch (RequestFailedException e) when (e.Status == (int)HttpStatusCode.NotFound)
        {
            return null;
        }
    }

    public async Task<byte[]> ReadBytesAsync(string name)
    {
        BlobDownloadResult stored = await container.GetBlobClient(name).DownloadContentAsync();
        return stored.Content.ToArray();
    }

    public async Task<string> ReadSnapshotAsync(string name)
    {
        List<string> snapshots = [];
        await foreach (BlobItem blob in container.GetBlobsAsync(
            new GetBlobsOptions { Prefix = name, States = BlobStates.Snapshots }))
        {
            if (blob.Snapshot is not null) snapshots.Add(blob.Snapshot);
        }
        BlobDownloadResult older = await container.GetBlobClient(name).WithSnapshot(snapshots.Single()).DownloadContentAsync();
        return older.Content.ToString();
    }
}
```

## Core pattern 1 — upload-assert (the SUT uploaded blob X)

The SUT uploads; the test asserts the blob **exists** at the expected name with the right content-type and
metadata (HEAD via `GetPropertiesAsync`, no body), then reads the body to assert content. `GetPropertiesAsync` throws
`RequestFailedException` with `Status == 404` when the blob is absent — so a clean "does it exist" check is
either `ExistsAsync` or a `GetPropertiesAsync` that doesn't throw. Azure does **not** infer the content-type from the
`.pdf` suffix, which is why it is asserted.

`InvoiceStore` is production code, constructor-injected with the container client, and the invoice comes from the builder
of `qa-dotnet:test-data-builder`:

```csharp
public class InvoiceUploadTests : BlobFixture
{
    private InvoiceStore _sut = null!;

    [SetUp]
    public async Task SetUp()
    {
        await EmptyContainerAsync();
        _sut = new InvoiceStore(Container);
    }

    [Test]
    public async Task Should_StoreTheInvoiceAsPdf_When_AnInvoiceIsFinalised()
    {
        Invoice invoice = Invoices.Finalised().WithNumber("INV-1001").Build();

        await _sut.SaveAsync(invoice);

        BlobProperties stored = await Blobs.GetPropertiesAsync("invoices/INV-1001.pdf");
        Assert.Multiple(() =>
        {
            Assert.That(stored.ContentType, Is.EqualTo("application/pdf"), "content type");
            Assert.That(stored.Metadata["invoiceNumber"], Is.EqualTo("INV-1001"), "invoice number in the metadata");
        });
    }

    [Test]
    public async Task Should_StoreTheRenderedPdf_When_AnInvoiceIsFinalised()
    {
        Invoice invoice = Invoices.Finalised().WithNumber("INV-1002").Build();

        await _sut.SaveAsync(invoice);

        byte[] stored = await Blobs.ReadBytesAsync("invoices/INV-1002.pdf");
        Assert.That(stored, Is.EqualTo(invoice.RenderedPdf), "stored bytes of INV-1002");
    }
}
```

## Core pattern 2 — process-assert (the SUT processed a blob → side-effect Y)

Here the SUT is a **worker**: it watches a container (or is driven by a blob event), processes an uploaded blob,
and produces an observable side-effect — a DB row, a *derived* blob (a thumbnail), or a notification. The
side-effect is eventually consistent, so **seed the input blob, then poll a probe on a condition**: the properties of the
derived blob, which `TryGetPropertiesAsync` answers with `null` until the blob is there. The worker is already running
when the test starts.

```csharp
[Test]
public async Task Should_WriteAThumbnail_When_AnImageIsUploaded()
{
    await Seeder.UploadAsync("uploads/cat.png", SampleImages.Png1024, "image/png");

    BlobProperties thumbnail = await WaitFor.Async(
        probe:     ct => Blobs.TryGetPropertiesAsync("thumbnails/cat.png", ct),
        predicate: p  => p.ContentLength > 0,
        timeout:   TimeSpan.FromSeconds(10),
        interval:  TimeSpan.FromMilliseconds(200));
    Assert.That(thumbnail.ContentType, Is.EqualTo("image/png"), "content type of the thumbnail");
}
```

The `WaitFor.Async` wait condition is the same bounded poll as `qa-dotnet:db-connection`, the pages of
`qa-dotnet:messaging-testing` and the S3 page — included so the node is self-contained:

```csharp
public static class WaitFor
{
    public static async Task<T> Async<T>(
        Func<CancellationToken, Task<T?>> probe,
        Func<T, bool>                     predicate,
        TimeSpan                          timeout,
        TimeSpan                          interval,
        CancellationToken                 ct = default) where T : class
    {
        T? last = null;
        DateTime deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            last = await probe(ct);
            if (last is not null && predicate(last)) return last;
            await Task.Delay(interval, ct);
        }
        throw new TimeoutException($"No {typeof(T).Name} met the condition within {timeout}. Last seen: {last}");
    }
}
```

> `Task.Delay` appears **only** as the poll cadence *inside* the bounded wait condition — never as a bare
> `await Task.Delay(5000)` standing in for "the worker probably finished by now". The wait condition returns the
> instant the condition holds and *fails* if it never does; a bare sleep races the worker.

## Large-blob upload (block staging) — `BlockBlobClient`

For large blobs, `BlobClient.UploadAsync(stream, ...)` already chunks automatically via `StorageTransferOptions`.
The explicit **block-staging** API (the multipart analogue) stages numbered blocks then commits them into one
blob, which a SUT needs when it assembles a blob from parts. Block ids are base64 and all of equal length. The gateway,
shown for the calls it makes:

```csharp
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using Azure.Storage.Blobs.Specialized;

public sealed class ExportStore(BlobContainerClient container)
{
    private const int BlockSize = 4 * 1024 * 1024;

    public async Task SaveAsync(string name, byte[] content)
    {
        BlockBlobClient blob = container.GetBlockBlobClient(name);
        List<string> blockIds = [];
        for (int offset = 0; offset < content.Length; offset += BlockSize)
        {
            string id = Convert.ToBase64String(Guid.NewGuid().ToByteArray());
            using MemoryStream block = new(content, offset, Math.Min(BlockSize, content.Length - offset));
            await blob.StageBlockAsync(id, block);
            blockIds.Add(id);
        }
        await blob.CommitBlockListAsync(blockIds, new CommitBlockListOptions
        {
            HttpHeaders = new BlobHttpHeaders { ContentType = "application/octet-stream" },
        });
    }
}
```

The rule is that nothing is lost between the blocks. The payload is no multiple of the block size, so a store that drops
the last, short block fails:

```csharp
[Test]
public async Task Should_StoreTheWholeExport_When_ItIsUploadedInBlocks()
{
    byte[] export = LargePayloads.OfSize(12_000_000);

    await new ExportStore(Container).SaveAsync("backups/db-2026-06.dump", export);

    BlobProperties stored = await Blobs.GetPropertiesAsync("backups/db-2026-06.dump");
    Assert.That(stored.ContentLength, Is.EqualTo(12_000_000), "size of the stored export");
}
```

Never assert `ContentHash == MD5(bytes)` here: it isn't auto-computed for block commits.

> For the common "just upload a big stream" case, prefer `Container.GetBlobClient(name).UploadAsync(stream, new
> BlobUploadOptions { TransferOptions = new StorageTransferOptions { MaximumTransferSize = 4*1024*1024 } })` —
> the SDK stages + commits for you. Hand-drive `StageBlock`/`CommitBlockList` only when the SUT itself does.

## SAS tokens — prove a credential-less client can use one

`BlobSasBuilder` + `GenerateSasUri` build a time-limited, signed URL. The SUT mints it, and its lifetime is configuration:

```csharp
using Azure.Storage.Blobs;
using Azure.Storage.Sas;

public sealed class ReportLinks(BlobContainerClient container, TimeSpan lifetime)
{
    public Uri Create(string name) => container.GetBlobClient(name)
        .GenerateSasUri(BlobSasPermissions.Read, DateTimeOffset.UtcNow.Add(lifetime));
}
```

The test opens the link the way a customer does, with a client that holds **no Azure credentials**:

```csharp
using System.Net;

namespace IntegrationTests.Storage;

public sealed record Download(HttpStatusCode Status, string Body);

public sealed class DownloadClient : IDisposable
{
    private readonly HttpClient _http = new();

    public async Task<Download> GetAsync(Uri link, CancellationToken ct = default)
    {
        using HttpResponseMessage response = await _http.GetAsync(link, ct);
        return new Download(response.StatusCode, await response.Content.ReadAsStringAsync(ct));
    }

    public void Dispose() => _http.Dispose();
}
```

Two rules rest on it: the link opens the report, and it stops working. The second is staged with a lifetime of one
second, and the test waits until the answer is no longer `200`. A link signed with an expiry in the past is no
substitute: production never mints one.

```csharp
public class ReportLinkTests : BlobFixture
{
    private DownloadClient _customer = null!;

    [SetUp]
    public async Task SetUp()
    {
        await EmptyContainerAsync();
        await Seeder.UploadAsync("reports/q2.csv", "id,total\n1,1999"u8.ToArray(), "text/csv");
        _customer = new DownloadClient();
    }

    [TearDown]
    public void TearDown() => _customer.Dispose();

    [Test]
    public async Task Should_DownloadTheReport_When_TheLinkIsOpened()
    {
        Uri link = new ReportLinks(Container, lifetime: TimeSpan.FromMinutes(5)).Create("reports/q2.csv");

        Download report = await _customer.GetAsync(link);

        Assert.Multiple(() =>
        {
            Assert.That(report.Status, Is.EqualTo(HttpStatusCode.OK), "status of the download");
            Assert.That(report.Body, Is.EqualTo("id,total\n1,1999"), "downloaded report");
        });
    }

    [Test]
    public async Task Should_RefuseTheDownload_When_TheLinkHasExpired()
    {
        Uri link = new ReportLinks(Container, lifetime: TimeSpan.FromSeconds(1)).Create("reports/q2.csv");

        Download refused = await WaitFor.Async(
            probe:     async ct => await _customer.GetAsync(link, ct),
            predicate: d => d.Status != HttpStatusCode.OK,
            timeout:   TimeSpan.FromSeconds(10),
            interval:  TimeSpan.FromMilliseconds(250));
        Assert.That(refused.Status, Is.EqualTo(HttpStatusCode.Forbidden), "status of the expired link");
    }
}
```

## Snapshots — assert the older content survives an overwrite

A snapshot is a point-in-time copy that outlives an overwrite of its base blob (the data-plane analogue of S3 versioning
that Azurite supports). The rule that rests on it: an amended contract does not wipe the one that was signed.
`ContractStore` calls `CreateSnapshotAsync` before it overwrites; the test finds the snapshot by listing
`BlobStates.Snapshots` and reads it with `WithSnapshot`, both inside the probe.

```csharp
[Test]
public async Task Should_KeepTheSignedContract_When_ItIsAmended()
{
    ContractStore contracts = new(Container);
    await contracts.SaveAsync("C-1001", "signed terms");

    await contracts.SaveAsync("C-1001", "amended terms");

    string kept = await Blobs.ReadSnapshotAsync("contracts/C-1001.txt");
    Assert.That(kept, Is.EqualTo("signed terms"), "content of the snapshot of C-1001");
}
```

## Access tiers — set and assert (the data-plane tier control)

`SetAccessTierAsync` moves a blob between Hot/Cool/Cold/Archive; assert via `GetPropertiesAsync().AccessTier`, a string.
This is the **test-fast** tier control. Lifecycle-management *policies* (auto-tier/expire after N days) are a
**management-plane** config Azurite doesn't implement and whose execution runs ~daily — too slow to assert; if
you need to test the policy, assert its **config round-trips** against a real account (the `s3` lifecycle
discipline), never wait for a blob to transition.

```csharp
[Test]
public async Task Should_MoveTheReportToTheCoolTier_When_ItIsArchived()
{
    await Seeder.UploadAsync("reports/2025.csv", "id,total\n1,1999"u8.ToArray(), "text/csv");

    await new ReportArchive(Container).ArchiveAsync("reports/2025.csv");

    BlobProperties archived = await Blobs.GetPropertiesAsync("reports/2025.csv");
    Assert.That(archived.AccessTier, Is.EqualTo("Cool"), "tier of the archived report");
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
> Cross-link the s3 sibling's S3 → SQS section as the conceptual parallel, and `qa-dotnet:messaging-testing`
> for the Azure-native messaging downstream.

The queue probe deletes what it reads and returns a typed event. **Event Grid puts its events on a Storage Queue
base64-encoded**, and `QueueClient` decodes nothing by default, so the client that is handed to the probe sets
`MessageEncoding`:

```csharp
using System.Text.Json;
using Azure.Storage.Queues;
using Azure.Storage.Queues.Models;

namespace IntegrationTests.Storage;

public sealed record BlobEvent(string EventType, string Subject);

public sealed class BlobEventProbe(QueueClient queue)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<BlobEvent?> TryReceiveAsync(CancellationToken ct)
    {
        QueueMessage? message = await queue.ReceiveMessageAsync(cancellationToken: ct);
        if (message is null) return null;

        await queue.DeleteMessageAsync(message.MessageId, message.PopReceipt, ct);
        return JsonSerializer.Deserialize<BlobEvent>(message.Body, Json);
    }
}
```

The fixture points at the real account, whose endpoints come from the environment, and the subscription is provisioned
out-of-band (IaC). The category keeps the class out of the Azurite-only CI run. Event Grid delivery is eventual, so the
wait is a condition on the queue, and it looks for **this** test's blob: other runs write to the same account.

```csharp
[Category("RealAzureAccount")]
public class OrderFileTests
{
    private readonly string _orderId = $"ORD-{Guid.NewGuid():N}";
    private BlobContainerClient _container = null!;
    private BlobEventProbe _events = null!;

    [OneTimeSetUp]
    public void ConnectToTheTestAccount()
    {
        _container = new BlobContainerClient(TestAccount.OrdersContainer, new DefaultAzureCredential());
        _events = new BlobEventProbe(new QueueClient(
            TestAccount.BlobEventsQueue,
            new DefaultAzureCredential(),
            new QueueClientOptions { MessageEncoding = QueueMessageEncoding.Base64 }));
    }

    [TearDown]
    public Task TearDown() => _container.DeleteBlobIfExistsAsync($"incoming/{_orderId}.json");

    [Test]
    public async Task Should_AnnounceTheOrderFile_When_ItIsAccepted()
    {
        await new OrderFileStore(_container).SaveAsync(_orderId, "{}");

        BlobEvent announced = await WaitFor.Async(
            probe:     _events.TryReceiveAsync,
            predicate: e => e.Subject.EndsWith($"/blobs/incoming/{_orderId}.json", StringComparison.Ordinal),
            timeout:   TimeSpan.FromSeconds(30),
            interval:  TimeSpan.FromSeconds(1));
        Assert.That(announced.EventType, Is.EqualTo("Microsoft.Storage.BlobCreated"), $"event for {_orderId}");
    }
}
```

## Anti-patterns

- **`await Task.Delay(5000)` before asserting a processed/derived blob or a blob event.** Races the worker and
  the event delivery; slow and flaky. *Fix:* `WaitFor.Async` polling the HEAD/probe for the side-effect; poll
  the queue for the blob event. Never a bare sleep.
- **Asserting content-type without setting it.** Azure stores whatever `BlobHttpHeaders.ContentType` you sent
  and does **not** infer it from the `.pdf`/`.png` blob name. A missing one defaults to
  `application/octet-stream`. *Fix:* set `ContentType` on the upload, assert it on `GetPropertiesAsync`.
- **Asserting `ContentHash == MD5(bytes)` on a block-staged blob.** Like S3 multipart ETags, a committed
  block-blob's content-MD5 is **not** auto-computed. *Fix:* assert `ContentLength` and/or download-and-compare
  bytes; only a single-shot `UploadAsync` auto-sets `ContentHash`.
- **Expecting Azurite to fire Event Grid events.** Azurite has **no Event Grid** — the blob-event → queue test
  won't trigger locally. *Fix:* run that test against a real test account (`[Category("RealAzureAccount")]`,
  excluded from the Azurite CI run), or assert the SUT effect directly.
- **Trying to assert lifecycle-policy *execution*.** Auto-tier/expire runs on a ~daily management-plane cadence;
  a test can't wait for it (and Azurite doesn't implement it). *Fix:* assert the **access tier** directly
  (`SetAccessTierAsync` → `GetPropertiesAsync`) for the data-plane control; round-trip the **policy config**
  against a real account if you must test it.
- **Sharing one container across parallel test classes.** Cross-talk: one suite's blobs/deletes leak into
  another's listings and asserts. *Fix:* a **uniquely named container per fixture** (as in `BlobFixture`) or
  `EmptyContainerAsync` in `[SetUp]`; `[Parallelizable(ParallelScope.None)]` on the storage fixtures unless
  verified isolated.
- **Deleting a container/blob without including snapshots.** `DeleteAsync` on a blob that has snapshots fails
  unless you pass `DeleteSnapshotsOption.IncludeSnapshots`. *Fix:* `EmptyContainerAsync` deletes with
  `IncludeSnapshots`.
- **Scanning `GetBlobs` to check a single blob exists.** A list can momentarily lag a just-written blob and it's
  O(container). *Fix:* `ExistsAsync` / `GetPropertiesAsync` — strongly consistent for the blob, cheap, and 404s
  cleanly when absent.
- **Hard-coding the connection string / an account key in a `[Test]`.** *Fix:* surface the Azurite connection
  string from the fixture; for a cloud test account use `DefaultAzureCredential` + endpoint from env; never log
  secrets.
- **Reaching for Azure Blob when the store is AWS S3.** *Fix:* `references/s3.md` — LocalStack,
  buckets/keys, presigned URLs, multipart, force-path-style; not Azurite/containers/SAS.

## Examples

**End-to-end: an upload that the worker refuses, with the whole life of the test in one class.** The worker of pattern 2
moves a file that is not an image to `quarantine/`.

```csharp
public class ImageProcessingTests : BlobFixture
{
    [SetUp]
    public Task SetUp() => EmptyContainerAsync();

    [Test]
    public async Task Should_QuarantineTheUpload_When_ItIsNotAnImage()
    {
        await Seeder.UploadAsync("uploads/photo.png", "not an image"u8.ToArray(), "image/png");

        await WaitFor.Async(
            probe:     ct => Blobs.TryGetPropertiesAsync("quarantine/photo.png", ct),
            predicate: p  => p.ContentLength > 0,
            timeout:   TimeSpan.FromSeconds(15),
            interval:  TimeSpan.FromMilliseconds(250));
        byte[] quarantined = await Blobs.ReadBytesAsync("quarantine/photo.png");
        Assert.That(quarantined, Is.EqualTo("not an image"u8.ToArray()), "content of the quarantined file");
    }
}
```

Lifecycle for this test:
1. `[OneTimeSetUp]` (in `BlobFixture`) boots Azurite once and creates a **uniquely named container**; the
   container client is surfaced.
2. `[SetUp]` empties the container so the test starts clean — tests stay independent and order-free.
3. The test seeds an input blob; the running SUT worker moves it; the test **polls the properties of the new blob** (the
   condition-wait) and asserts its content.
4. `[OneTimeTearDown]` disposes the container.

**Test-data builder for blob payloads (4+ fields → builder, per the global rules).** `InvoiceBuilder` has `WithNumber`,
`WithTotal`, `WithCustomer`, `WithRenderedPdf` and `Build`; `qa-dotnet:test-data-builder` shows how it is written.

```csharp
public static class Invoices
{
    public static InvoiceBuilder Finalised() => new InvoiceBuilder().WithStatus("Finalised");
}
```

## Rules (hard constraints)

- **Eventual consistency = wait on a condition, never a sleep.** `WaitFor.Async` polling a HEAD/DB probe for
  processed/derived blobs; poll the queue for blob events. **No bare `Task.Delay` / `Thread.Sleep`** as an
  assertion wait — `Task.Delay` only as the poll cadence inside the bounded wait condition.
- The SUT's storage gateway is **constructor-injected** with the `BlobServiceClient` / `BlobContainerClient` +
  container name — never a static client or a connection string read inside a `[Test]`.
- **Azurite is built from the well-known connection string** the module surfaces (no force-path-style gotcha —
  unlike S3). A cloud test account uses **`DefaultAzureCredential` + endpoint from env**, read lazily, never
  logged; mint a **user-delegation SAS** there (shared-key `GenerateSasUri` needs the connection-string client).
- **Set `ContentType` explicitly** on uploads (Azure doesn't infer it); assert it on `GetPropertiesAsync`. Don't
  assert `ContentHash == MD5` on block-staged blobs.
- **Independent tests:** a **uniquely named container per fixture** (or `EmptyContainerAsync` in `[SetUp]`);
  delete blobs **with `IncludeSnapshots`**; integration fixtures `[Parallelizable(ParallelScope.None)]` unless
  verified isolated.
- **Assert the access tier directly; assert lifecycle-policy *config* (not execution)** and only against a real
  account — Azurite doesn't implement lifecycle policies.
- **Azurite emits no Event Grid events** — run the blob-event → queue test against a real account
  (`[Category("RealAzureAccount")]`), or assert the SUT effect locally.
- Prefer `ExistsAsync` / `GetPropertiesAsync` over scanning `GetBlobs` for single-blob existence.
- **Async all the way** — `await` every blob/queue call; never `.Result` / `.Wait()`.
- Test names `Should_X_When_Y`, 70 characters at most; one logical assertion per test; builders for 4+-field payloads; structured
  logging; no secrets in code.

## Cross-references

- `references/s3.md` — **the canonical stack this node is ported from** AND the
  **`s3`-vs-`azure-blob` boundary**: buckets/keys + presigned URLs + multipart (`TransferUtility`) + LocalStack +
  `ForcePathStyle` vs containers/blobs + SAS tokens + block-staging + Azurite + Event Grid→Storage Queue. Read
  it for the two assertion shapes and the eventual-consistency condition-wait this node mirrors.
- `qa-java:file-storage-testing` — same skill, Java 21 / TestNG (`com.azure:azure-storage-blob`:
  `BlobServiceClient`/`BlobContainerClient`/`BlobClient`, `upload`/`downloadContent`/`exists`/`getProperties`/
  `listBlobs`/`delete`, `BlockBlobClient.stageBlock`/`commitBlockList`, `generateSas` + `BlobServiceSasSignatureValues`,
  Awaitility for the side-effect wait, `org.testcontainers:azure` `AzuriteContainer`). Structure ported, not code.
- `qa-typescript:file-storage-testing` — same skill, Node 24 + TS (`@azure/storage-blob`:
  `BlobServiceClient.fromConnectionString`, `BlockBlobClient.uploadData`/`download`/`exists`/`getProperties`,
  `stageBlock`/`commitBlockList`, `generateSasUrl`, `expect.poll` for the side-effect wait,
  `@testcontainers/azurite`).
- `qa-dotnet:db-connection` — the `WaitFor.Async` wait condition and the seeder/probe split reused for the
  processed-blob side-effect assertions; the **eventual-consistency lineage** this skill leans on.
- `qa-dotnet:messaging-testing` — Azure-native messaging, the natural downstream for the Event
  Grid → Storage Queue bridge (the Azure parallel to `s3`'s S3 → SQS).
- `qa-dotnet:test-login-tokens` — when running against a cloud test account; the `DefaultAzureCredential`
  / secrets-from-env discipline.
- `qa-dotnet:test-reports` — attach the uploaded/derived blob's name + metadata (or the queue-message body)
  to the Allure result.
- `qa-dotnet:test-data-builder` — builders/ObjectMother for blob payloads with 4+ fields.
