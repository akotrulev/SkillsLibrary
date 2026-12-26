using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Samples.Patterns;
using Samples.Persistence;

namespace Samples.Api;

public static class OrderEndpoints
{
    public static void MapOrders(this IEndpointRouteBuilder routes)
    {
        var orders = routes.MapGroup("/orders").WithTags("Orders");
        orders.MapGet("/", ListAsync).RequireAuthorization(OrdersPermissions.Read);
        orders.MapGet("/{id:guid}", FindAsync).RequireAuthorization(OrdersPermissions.Read).WithName("GetOrder");
        orders.MapPost("/", PlaceAsync).RequireAuthorization(OrdersPermissions.Write);
    }

    private static async Task<Ok<OrderPage>> ListAsync(
        ClaimsPrincipal user,
        OrderQueries orders,
        CancellationToken ct,
        PageToken? after = null,
        [Range(1, OrderPages.MaxPageSize)] int take = 50)
    {
        var items = after is null
            ? await orders.FirstPageAsync(user.CustomerId(), take, ct)
            : await orders.NextPageAsync(user.CustomerId(), after.Last, take, ct);
        return TypedResults.Ok(OrderPage.Of(items, take));
    }

    private static async Task<Results<Ok<OrderListItem>, NotFound>> FindAsync(
        Guid id, ClaimsPrincipal user, GetOrderHandler orders, CancellationToken ct) =>
        await orders.HandleAsync(new GetOrder(user.CustomerId(), id), ct) is { } order
            ? TypedResults.Ok(order)
            : TypedResults.NotFound();

    private static async Task<Results<CreatedAtRoute<PlacedOrder>, ValidationProblem>> PlaceAsync(
        PlaceOrderRequest request, ClaimsPrincipal user, CheckoutHandler checkout, CancellationToken ct) =>
        await checkout.HandleAsync(user.CustomerId(), request, ct) is { } id
            ? TypedResults.CreatedAtRoute(new PlacedOrder(id), "GetOrder", new { id })
            : TypedResults.ValidationProblem(new Dictionary<string, string[]> { ["Lines"] = ["A product has no price."] });
}
