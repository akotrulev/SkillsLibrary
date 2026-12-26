# Secure coding: six inputs that bite

One sample for each, compiled on .NET 10 and tested with the bad input. Tokens and policies are in `../../auth0/SKILL.md`; SQL with parameters is in `../../database-code/SKILL.md`. A threat model of the whole service is `devops/threat-modeling`.

| When the code | Read |
|---|---|
| calls a URL that came from a user, a partner or a table | An outgoing URL |
| opens a file by a name it was given | A path |
| stores a file someone sent | An upload |
| receives a call from another company's system | A webhook |
| holds an email, a name, a phone number, an identity number | Personal data |
| issues a cookie, an invitation link or another protected value | Data Protection keys |

**Refuse, and say little.** The caller learns that the input was refused, not which address, folder or signature was expected. The log holds the reason.

## An outgoing URL

A server that fetches any URL it is given reads what only it can reach: the cloud's credentials at `169.254.169.254`, a database console, its own admin port.

```csharp
public sealed class CallbackSender(HttpClient http, IOptions<CallbackOptions> options)
{
    public bool Accepts(Uri target) =>
        target is { IsAbsoluteUri: true, Scheme: "https", IsDefaultPort: true, UserInfo: "" }
        && options.Value.AllowedHosts.Contains(target.IdnHost, StringComparer.OrdinalIgnoreCase);

    public async Task SendAsync(Uri target, PlacedOrder order, CancellationToken ct)
    {
        if (!Accepts(target))
            throw new InvalidOperationException($"{target.Host} is not an allowed callback host.");

        using var response = await http.PostAsJsonAsync(target, order, ct);
        response.EnsureSuccessStatusCode();
    }
}
```

```csharp
public static class PublicAddresses
{
    private static readonly IPNetwork InternetV6 = IPNetwork.Parse("2000::/3");

    private static readonly IPNetwork[] NotPublic =
    [
        .. new[]
        {
            "0.0.0.0/8", "10.0.0.0/8", "100.64.0.0/10", "127.0.0.0/8", "169.254.0.0/16", "172.16.0.0/12",
            "192.0.0.0/24", "192.0.2.0/24", "192.88.99.0/24", "192.168.0.0/16", "198.18.0.0/15",
            "198.51.100.0/24", "203.0.113.0/24", "224.0.0.0/4", "240.0.0.0/4",
            "2001::/23", "2001:db8::/32", "2002::/16", "3fff::/20",
        }.Select(IPNetwork.Parse),
    ];

    public static bool Contains(IPAddress address) =>
        (address.AddressFamily == AddressFamily.InterNetwork || InternetV6.Contains(address))
        && !NotPublic.Any(network => network.Contains(address));
}
```

```csharp
public static class PublicConnection
{
    public static SocketsHttpHandler NewHandler() => new()
    {
        AllowAutoRedirect = false,
        UseProxy = false,
        ConnectCallback = OpenAsync,
    };

    private static async ValueTask<Stream> OpenAsync(SocketsHttpConnectionContext context, CancellationToken ct)
    {
        var addresses = await Dns.GetHostAddressesAsync(context.DnsEndPoint.Host, ct);
        if (!addresses.All(PublicAddresses.Contains))
            throw new HttpRequestException($"{context.DnsEndPoint.Host} resolves to an address that is not public.");

        var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        try
        {
            await socket.ConnectAsync(addresses, context.DnsEndPoint.Port, ct);
            return new NetworkStream(socket, ownsSocket: true);
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }
}
```

```csharp
services.AddHttpClient<CallbackSender>(client => client.Timeout = TimeSpan.FromSeconds(5))
    .ConfigurePrimaryHttpMessageHandler(PublicConnection.NewHandler);
```

- **The list of hosts alone is not enough.** Its owner, or whoever took over the domain, can point the name at `10.0.0.5`. So the address is checked too
- **The check is made where the connection is opened**, on the addresses that are then used. Checking first and calling afterwards looks the name up twice, and the second answer can be another one. TLS still checks the certificate against the name
- **No redirects:** an allowed host may answer `302` to a private address. A redirect is an error here
- **No proxy:** with one, the callback sees the proxy's address and never the target's. Where all traffic must leave through a proxy, the list of allowed targets belongs in the proxy
- Compare whole host names. `EndsWith("partner.example")` also accepts `evilpartner.example`
- The list of ranges follows IANA's registries of special addresses. For IPv6 it is the other way round: only `2000::/3` is public, so everything else is refused, mapped IPv4 addresses included
- **Customers enter their own URLs, and no list is possible?** Keep everything else, and send from a network that reaches nothing internal
- Do not return the answer's body to whoever gave the URL
- A service you call at an address from the settings needs none of this

## A path

```csharp
public sealed class DocumentFolder(string root)
{
    private readonly string _root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root)) + Path.DirectorySeparatorChar;

    /// <summary>Returns null for a name that leaves the folder.</summary>
    public string? PathOf(string name)
    {
        if (name.Contains('\0')) return null;

        var path = Path.GetFullPath(name, _root);
        return path.StartsWith(_root, StringComparison.Ordinal) && path.Length > _root.Length ? path : null;
    }
}
```

- **Resolve first, then compare.** Looking for `..` in the text misses an absolute path, and refuses `2026/../invoice.pdf`, which is harmless
- **Compare with the separator at the end.** `/srv/documents` is also the start of `/srv/documents-old`
- `Path.Combine(root, name)` protects nothing: an absolute `name` replaces the root
- `GetFullPath` does not follow links. Where others can create links in the folder, look at `File.ResolveLinkTarget` too
- **Better: no name from outside at all.** The caller sends an id, the row holds the name the service made up, and the query checks who may read it

## An upload

```csharp
public sealed class ImageUploads(string folder)
{
    public const long MaxBytes = 5 * 1024 * 1024;

    /// <summary>Stores a PNG or JPEG under a new name and returns that name, or null when the file is refused.</summary>
    public async Task<string?> SaveAsync(IFormFile file, CancellationToken ct)
    {
        if (file.Length is 0 or > MaxBytes) return null;

        await using var content = file.OpenReadStream();
        var start = new byte[8];
        var read = await content.ReadAtLeastAsync(start, start.Length, throwOnEndOfStream: false, ct);
        if (ExtensionOf(start.AsSpan(0, read)) is not { } extension) return null;

        var name = RandomNumberGenerator.GetHexString(32, lowercase: true) + extension;
        await using var stored = new FileStream(Path.Combine(folder, name), FileMode.CreateNew, FileAccess.Write);
        content.Position = 0;
        await content.CopyToAsync(stored, ct);
        return name;
    }

    private static string? ExtensionOf(ReadOnlySpan<byte> start)
    {
        if (start.StartsWith((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A])) return ".png";
        return start.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8, 0xFF]) ? ".jpg" : null;
    }
}
```

- **The caller's file name and `Content-Type` are not used**, neither to decide nor to store. Keep the name in a column if people want to see it, and encode it when it is shown
- **The content decides**, by its first bytes. That proves how a file starts, not that it is harmless: an image with a script behind it passes. Decode and write it again where others will open it, and run a malware scan before anyone can download it
- The size is checked here and before it, by the server: `.WithMetadata(new RequestSizeLimitAttribute(…))` on the endpoint, a little above `MaxBytes`. The server's 1 MB would refuse a larger upload before this code runs
- **Store outside the folder the application is served from**, better in object storage. Serve with the type you found, `X-Content-Type-Options: nosniff`, and `Content-Disposition: attachment` unless it must be shown
- `IFormFile` in a minimal API asks for an antiforgery token. Call `.DisableAntiforgery()` only where the caller sends a bearer token; with a cookie, keep it
- An archive is an upload of many files: limit the number and the unpacked size, and send each name through `DocumentFolder`

## A webhook

```csharp
/// <summary>Checks an HMAC-SHA256 of "timestamp.body", sent as lowercase hex.</summary>
public sealed class WebhookSignature(IOptions<WebhookOptions> options, TimeProvider clock)
{
    private const int WindowSeconds = 300;

    public bool IsValid(string? timestamp, string? signature, ReadOnlySpan<byte> body)
    {
        if (signature is null || !long.TryParse(timestamp, NumberStyles.None, CultureInfo.InvariantCulture, out var sentAt))
            return false;

        var now = clock.GetUtcNow().ToUnixTimeSeconds();
        if (sentAt < now - WindowSeconds || sentAt > now + WindowSeconds) return false;

        using var hmac = IncrementalHash.CreateHMAC(HashAlgorithmName.SHA256, Encoding.UTF8.GetBytes(options.Value.Secret));
        hmac.AppendData(Encoding.UTF8.GetBytes($"{timestamp}."));
        hmac.AppendData(body);
        var expected = Convert.ToHexStringLower(hmac.GetHashAndReset());
        return CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(expected), Encoding.UTF8.GetBytes(signature));
    }
}
```

- **Read the body as bytes, check, then deserialize.** Take a `Stream` in the endpoint and copy it; the server's body limit applies. A body that was parsed and written again has other bytes, and the signature no longer fits
- **Compare with `FixedTimeEquals`.** `==` stops at the first different character, and the time it takes tells how many were right
- **The timestamp is inside the signature and at most 5 minutes old**, in either direction. Without it, a recorded message works for ever
- **Within the 5 minutes it can still come twice**, and senders repeat on purpose. Store the message id under a unique constraint, together with the change it causes: `../../concurrency/references/outbox-and-messaging.md`, "The consumer"
- Each sender has its own format: other headers, `id.timestamp.body`, Base64. Follow the sender's page and keep the four rules. If the sender has a maintained library, use that
- The secret comes from the secret store, one for each sender. While it is being changed, accept the old and the new one
- The endpoint is `AllowAnonymous()`, and answers `401` to a bad signature. Answer `2xx` once the message is stored and work on it afterwards, or the sender gives up and repeats

## Personal data

```csharp
public sealed record EmailAddress
{
    private readonly string _value;

    public EmailAddress(string value) => _value = value;

    public string Reveal() => _value;

    public override string ToString() => "[email]";
}
```

- **The type keeps the value out, not the author of each log line.** `{Email}`, `{@Email}`, an interpolated string, an exception message and a serialized object all give `[email]` or nothing. Where the value is really needed, someone writes `Reveal()`, and a search finds every place
- In EF Core it takes a conversion: `HasConversion(email => email.Reveal(), text => new EmailAddress(text))`. A response has a `string` property, filled on purpose
- A class with several such fields that is logged as a whole gets a transform in the logger: `structured-logging-dotnet`, "Personal and secret data"
- **Nothing personal in a URL.** The path and the query stand in the logs of every proxy on the way. Search by email with a `POST`
- Log ids. An id leads to the person only for someone who may read the database
- A test puts the value into a log line and asserts that the written line does not hold it

## Data Protection keys

```csharp
services.AddDataProtection()
    .SetApplicationName("orders-api")
    .PersistKeysToFileSystem(folder)
    .ProtectKeysWithCertificate(certificate);
```

ASP.NET Core encrypts cookies, antiforgery tokens and everything from `IDataProtector` with these keys.

- **In a container they are gone at each restart** unless they are stored, and every replica makes its own. Users are signed out at each deployment, and a value from one replica is refused by the next: `CryptographicException`, now and then, never on a developer's machine
- **Stored keys are not encrypted unless you say so.** Choosing a place switches the default protection off. Whoever reads the folder can sign in as anyone
- The folder is a volume that all replicas mount. Other places: `PersistKeysToDbContext`, `PersistKeysToStackExchangeRedis` (only a Redis that keeps its data on disk, never the cache), or the cloud's key vault
- The application name is the same in all replicas and different for each service
- The certificate comes from the secret store. Before it runs out, give the old one to `UnprotectKeysWithAnyCertificate`, or the stored keys cannot be read
- **An API that takes only bearer tokens needs none of this.** Do not add it there
- For a value that must live for years, such as an encrypted column, use the database's or the vault's encryption: these keys change every 90 days and are not made for it

Read 2026-12-26: OWASP's page on server-side request forgery; IANA's IPv4 and IPv6 special-purpose address registries; Microsoft's pages on file uploads, antiforgery, Data Protection and `FixedTimeEquals`; the Standard Webhooks specification.
