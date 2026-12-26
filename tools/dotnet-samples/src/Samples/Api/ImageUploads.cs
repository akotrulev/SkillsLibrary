using System.Security.Cryptography;
using Microsoft.AspNetCore.Http;

namespace Samples.Api;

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
