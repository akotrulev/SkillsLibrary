using System.Net;
using Example.ApiTests.Clients;

namespace Example.ApiTests.Flows;

public sealed class ShippingFlow(AdminOrderClient adminOrderClient)
{
    public async Task PackAndShipAsync(Guid orderId)
    {
        await adminOrderClient.PackAsync(orderId, HttpStatusCode.OK);
        await adminOrderClient.ShipAsync(orderId, HttpStatusCode.OK);
    }
}
