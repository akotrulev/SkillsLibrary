using Microsoft.AspNetCore.Http;
using Samples.Api;

namespace Samples.Tests.Api;

public sealed class ImageUploadsTests
{
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x01, 0x02];
    private static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0];

    private DirectoryInfo _folder = null!;

    [SetUp]
    public void SetUp() => _folder = Directory.CreateTempSubdirectory("image-uploads-");

    [TearDown]
    public void TearDown() => _folder.Delete(recursive: true);

    [Test]
    public async Task Should_StoreTheWholeFileUnderANewName_When_ItIsAPng()
    {
        var name = await SaveAsync(Png, "../../photo.html");

        Assert.That(name, Does.Match("^[0-9a-f]{32}\\.png$"));
        Assert.That(await File.ReadAllBytesAsync(Path.Combine(_folder.FullName, name!)), Is.EqualTo(Png));
    }

    [Test]
    public async Task Should_NameItByItsContent_When_AJpegIsCalledPng() =>
        Assert.That(await SaveAsync(Jpeg, "photo.png"), Does.EndWith(".jpg"));

    [Test]
    public async Task Should_StoreNothing_When_TheContentIsNotAnImage() =>
        await AssertRefusedAsync("<script>alert(1)</script>"u8.ToArray());

    [Test]
    public async Task Should_StoreNothing_When_TheFileIsEmpty() => await AssertRefusedAsync([]);

    [Test]
    public async Task Should_StoreNothing_When_TheFileIsOneByteTooLarge() =>
        await AssertRefusedAsync([.. Png, .. new byte[ImageUploads.MaxBytes - Png.Length + 1]]);

    private async Task AssertRefusedAsync(byte[] content)
    {
        Assert.That(await SaveAsync(content, "photo.png"), Is.Null);
        Assert.That(_folder.GetFiles(), Is.Empty);
    }

    private async Task<string?> SaveAsync(byte[] content, string fileName)
    {
        using var body = new MemoryStream(content);
        var file = new FormFile(body, 0, content.Length, "file", fileName)
        {
            Headers = new HeaderDictionary(),
            ContentType = "image/png",
        };
        return await new ImageUploads(_folder.FullName).SaveAsync(file, CancellationToken.None);
    }
}
