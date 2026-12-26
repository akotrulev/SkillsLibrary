using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;

namespace Samples.Auth.Auth0;

public static class StockApi
{
    public static WebApplication Build(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);
        builder.Services.AddHealthChecks();
        builder.Services.AddAuth0Api();
        builder.Services.AddInventory();

        var app = builder.Build();
        app.UseAuthentication();
        app.UseAuthorization();

        app.MapHealthChecks("/health/live").AllowAnonymous();
        app.MapGet("/me", CurrentUser.From);
        app.MapGet("/stock/{sku}", (string sku, IInventoryClient inventory, CancellationToken ct) =>
            inventory.CountInStockAsync(sku, ct)).RequireAuthorization("stock:read");
        return app;
    }
}
