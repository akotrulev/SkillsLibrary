using System.Net;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Samples.Api;

namespace Samples.Tests.Api;

public sealed class CallbackSenderTests
{
    private static readonly PlacedOrder Order = new(Guid.Parse("0198c0de-0000-7000-8000-000000000001"));

    private ServiceProvider _provider = null!;

    [SetUp]
    public void SetUp() => _provider = new ServiceCollection()
        .AddLogging()
        .AddSingleton<IConfiguration>(new ConfigurationManager
        {
            ["Callbacks:AllowedHosts:0"] = "hooks.partner.example",
            ["Callbacks:AllowedHosts:1"] = "localhost",
        })
        .AddCallbacks()
        .BuildServiceProvider();

    [TearDown]
    public void TearDown() => _provider.Dispose();

    [TestCase("https://hooks.partner.example/orders", true)]
    [TestCase("http://hooks.partner.example/orders", false)]
    [TestCase("https://hooks.partner.example:8443/orders", false)]
    [TestCase("https://hooks.partner.example@evil.example/orders", false)]
    [TestCase("https://hooks.partner.example.evil.example/orders", false)]
    [TestCase("https://169.254.169.254/latest/meta-data", false)]
    [TestCase("file:///etc/passwd", false)]
    public void Should_FollowTheList_When_ATargetIsChecked(string target, bool accepted) =>
        Assert.That(Sender().Accepts(new Uri(target)), Is.EqualTo(accepted));

    [Test]
    public async Task Should_NotSend_When_TheHostIsNotOnTheList()
    {
        var error = await Assert.ThrowsAsync<InvalidOperationException>(
            () => Sender().SendAsync(new Uri("https://evil.example/"), Order, CancellationToken.None));

        Assert.That(error.Message, Is.EqualTo("evil.example is not an allowed callback host."));
    }

    [Test]
    public async Task Should_NotConnect_When_AnAllowedHostResolvesToAPrivateAddress()
    {
        var error = await Assert.ThrowsAsync<HttpRequestException>(
            () => Sender().SendAsync(new Uri("https://localhost/"), Order, CancellationToken.None));

        Assert.That(error.Message, Does.StartWith("localhost resolves to an address that is not public."));
    }

    [Test]
    public void Should_FollowNoRedirectAndNoProxy_When_TheHandlerIsMade()
    {
        using var handler = PublicConnection.NewHandler();

        Assert.That((handler.AllowAutoRedirect, handler.UseProxy), Is.EqualTo((false, false)));
    }

    [TestCase("93.184.215.14", true)]
    [TestCase("2606:2800:21f:cb07:6820:80da:af6b:8b2c", true)]
    [TestCase("127.0.0.1", false)]
    [TestCase("10.1.2.3", false)]
    [TestCase("172.31.255.255", false)]
    [TestCase("192.168.1.1", false)]
    [TestCase("169.254.169.254", false)]
    [TestCase("100.64.0.1", false)]
    [TestCase("0.0.0.0", false)]
    [TestCase("224.0.0.1", false)]
    [TestCase("255.255.255.255", false)]
    [TestCase("::1", false)]
    [TestCase("::", false)]
    [TestCase("::ffff:10.1.2.3", false)]
    [TestCase("::10.1.2.3", false)]
    [TestCase("64:ff9b::a01:203", false)]
    [TestCase("2002:a01:203::1", false)]
    [TestCase("fd00::1", false)]
    [TestCase("fe80::1", false)]
    [TestCase("ff02::1", false)]
    public void Should_KnowThePublicInternet_When_AnAddressIsChecked(string address, bool isPublic) =>
        Assert.That(PublicAddresses.Contains(IPAddress.Parse(address)), Is.EqualTo(isPublic));

    private CallbackSender Sender() => _provider.GetRequiredService<CallbackSender>();
}
