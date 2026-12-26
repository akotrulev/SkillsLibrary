using System.Text.Json;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Samples.Api;

namespace Samples.Tests.Api;

public sealed class ProblemRegistrationTests
{
    private ServiceProvider _provider = null!;
    private DefaultHttpContext _http = null!;

    [SetUp]
    public void SetUp()
    {
        _provider = new ServiceCollection().AddFakeLogging().AddProblems().BuildServiceProvider();
        _http = new DefaultHttpContext
        {
            RequestServices = _provider,
            TraceIdentifier = "trace-1",
            Response = { Body = new MemoryStream() },
        };
    }

    [TearDown]
    public void TearDown() => _provider.Dispose();

    [Test]
    public async Task Should_HideTheReasonAndLogIt_When_AnUnexpectedErrorIsHandled()
    {
        var error = new InvalidOperationException("Host=db;Password=secret");

        await _provider.GetRequiredService<IExceptionHandler>().TryHandleAsync(_http, error, CancellationToken.None);

        var problem = await WrittenAsync();
        Assert.That((problem.Status, problem.Code, problem.TraceId), Is.EqualTo((500, "internal-error", "trace-1")));
        Assert.That(problem.Text, Does.Not.Contain("secret"));
        var line = _provider.GetFakeLogCollector().LatestRecord;
        Assert.That((line.Level, line.Exception), Is.EqualTo((LogLevel.Error, (Exception)error)));
    }

    [Test]
    public async Task Should_KeepTheStatus_When_TheBodyCouldNotBeRead()
    {
        var error = new BadHttpRequestException("Request body too large.", StatusCodes.Status413PayloadTooLarge);

        await _provider.GetRequiredService<IExceptionHandler>().TryHandleAsync(_http, error, CancellationToken.None);

        var problem = await WrittenAsync();
        Assert.That((problem.Status, problem.Code), Is.EqualTo((413, "too-large")));
        Assert.That(_provider.GetFakeLogCollector().Count, Is.Zero);
    }

    [TestCase(400, "malformed-request")]
    [TestCase(401, "not-signed-in")]
    [TestCase(403, "not-allowed")]
    [TestCase(404, "not-found")]
    [TestCase(405, "request-refused")]
    [TestCase(429, "too-many-requests")]
    [TestCase(504, "timed-out")]
    public async Task Should_CarryACode_When_OnlyAStatusIsSet(int status, string code)
    {
        _http.Response.StatusCode = status;

        await _provider.GetRequiredService<IProblemDetailsService>().WriteAsync(new ProblemDetailsContext { HttpContext = _http });

        var problem = await WrittenAsync();
        Assert.That((problem.Status, problem.Code), Is.EqualTo((status, code)));
    }

    [Test]
    public async Task Should_UseTheSameShape_When_AnEndpointReturnsAValidationProblem()
    {
        await TypedResults.ValidationProblem(new Dictionary<string, string[]> { ["Lines"] = ["A product has no price."] })
            .ExecuteAsync(_http);

        var problem = await WrittenAsync();
        Assert.That(
            (problem.Status, problem.Code, problem.TraceId), Is.EqualTo((400, "validation-failed", "trace-1")));
    }

    [Test]
    public async Task Should_KeepTheCode_When_AnEndpointStatesItsOwn()
    {
        await TypedResults.Problem(statusCode: 409, extensions: new Dictionary<string, object?> { ["code"] = "order-not-pending" })
            .ExecuteAsync(_http);

        Assert.That((await WrittenAsync()).Code, Is.EqualTo("order-not-pending"));
    }

    private async Task<WrittenProblem> WrittenAsync()
    {
        _http.Response.Body.Position = 0;
        var text = await new StreamReader(_http.Response.Body).ReadToEndAsync();
        var json = JsonSerializer.Deserialize<JsonElement>(text);
        return new WrittenProblem(
            text, json.GetProperty("status").GetInt32(), json.GetProperty("code").GetString(), json.GetProperty("traceId").GetString());
    }

    private sealed record WrittenProblem(string Text, int Status, string? Code, string? TraceId);
}
