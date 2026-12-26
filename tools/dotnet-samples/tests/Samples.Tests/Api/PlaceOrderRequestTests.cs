using System.ComponentModel.DataAnnotations;
using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Validation;
using Samples.Api;

namespace Samples.Tests.Api;

[Experimental("ASP0029")]
public sealed class PlaceOrderRequestTests
{
    private static readonly PlaceOrderLine Line = new(Guid.Parse("0198c0de-0000-7000-8000-000000000001"), 2);

    private static readonly TestCaseData<PlaceOrderRequest, string[]>[] Requests =
    [
        new(new PlaceOrderRequest("SEK", [Line]), []) { TestName = "Accepts a valid order" },
        new(new PlaceOrderRequest("sek", [Line]), ["Currency"]) { TestName = "Refuses a currency in lower case" },
        new(new PlaceOrderRequest(null!, [Line]), ["Currency"]) { TestName = "Refuses a missing currency" },
        new(new PlaceOrderRequest("SEK", []), ["Lines"]) { TestName = "Refuses an order without lines" },
        new(new PlaceOrderRequest("SEK", null!), ["Lines"]) { TestName = "Refuses missing lines" },
        new(new PlaceOrderRequest("SEK", [Line, Line with { Quantity = 0 }]), ["Lines[1].Quantity"]) { TestName = "Refuses a quantity of zero" },
        new(new PlaceOrderRequest("SEK", [.. Enumerable.Repeat(Line, 101)]), ["Lines"]) { TestName = "Refuses 101 lines" },
    ];

    [TestCaseSource(nameof(Requests))]
    public async Task Should_NameTheFields_When_ARequestIsValidated(PlaceOrderRequest request, string[] fields)
    {
        await using var app = OrdersApi.Build(
        [
            "--ConnectionStrings:Orders=Host=unused", "--Auth0:Domain=yourco-dev.eu.auth0.com",
            "--Auth0:Audience=https://api.yourco.com", "--Quotes:BaseUrl=https://quotes.test/",
        ]);
        var options = app.Services.GetRequiredService<IOptions<ValidationOptions>>().Value;
        options.TryGetValidatableTypeInfo(typeof(PlaceOrderRequest), out var rules);
        var context = new ValidateContext
        {
            ValidationOptions = options,
            ValidationContext = new ValidationContext(request, app.Services, items: null),
        };

        await rules!.ValidateAsync(request, context, CancellationToken.None);

        Assert.That((context.ValidationErrors ?? []).Keys, Is.EquivalentTo(fields));
    }
}
