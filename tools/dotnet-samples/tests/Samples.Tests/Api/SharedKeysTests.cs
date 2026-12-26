using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;
using Samples.Api;

namespace Samples.Tests.Api;

public sealed class SharedKeysTests
{
    private DirectoryInfo _folder = null!;
    private X509Certificate2 _certificate = null!;

    [SetUp]
    public void SetUp()
    {
        _folder = Directory.CreateTempSubdirectory("shared-keys-");
        using var key = RSA.Create(2048);
        var now = TimeProvider.System.GetUtcNow();
        _certificate = new CertificateRequest("CN=orders-api", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1)
            .CreateSelfSigned(now.AddDays(-1), now.AddDays(1));
    }

    [TearDown]
    public void TearDown()
    {
        _certificate.Dispose();
        _folder.Delete(recursive: true);
    }

    [Test]
    public void Should_ReadTheValue_When_AnotherReplicaProtectedIt()
    {
        using var first = Replica("keys");
        using var second = Replica("keys");

        var sent = Protector(first).Protect("order-1");

        Assert.That(Protector(second).Unprotect(sent), Is.EqualTo("order-1"));
    }

    [Test]
    public void Should_RefuseTheValue_When_AReplicaHasItsOwnKeys()
    {
        using var first = Replica("keys");
        using var alone = Replica("own-keys");

        var sent = Protector(first).Protect("order-1");

        Assert.Throws<CryptographicException>(() => Protector(alone).Unprotect(sent));
    }

    [Test]
    public void Should_EncryptTheKeyFile_When_AKeyIsStored()
    {
        using var replica = Replica("keys");
        Protector(replica).Protect("order-1");

        var file = _folder.CreateSubdirectory("keys").GetFiles("key-*.xml").Single();

        Assert.That(File.ReadAllText(file.FullName), Does.Contain("EncryptedData").And.Not.Contain("masterKey"));
    }

    private ServiceProvider Replica(string folder) =>
        new ServiceCollection().AddLogging().AddSharedKeys(_folder.CreateSubdirectory(folder), _certificate).BuildServiceProvider();

    private static IDataProtector Protector(ServiceProvider replica) =>
        replica.GetRequiredService<IDataProtectionProvider>().CreateProtector("invites");
}
