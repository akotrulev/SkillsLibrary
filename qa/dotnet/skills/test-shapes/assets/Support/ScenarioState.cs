using Example.ApiTests.Clients;
using Example.ApiTests.Flows;
using RestSharp;

namespace Example.ApiTests.Support;

public sealed class ScenarioState : IDisposable
{
    private AdminOrderClient? _adminOrders;

    public OrderClient Orders { get; private set; } = null!;

    public ShippingFlow Shipping { get; private set; } = null!;

    public TeardownRegistry Cleanup { get; } = new();

    public Guid OrderId { get; set; }

    public RestResponse LastChange { get; set; } = null!;

    public void SignIn(string customerToken, string operatorToken)
    {
        Orders = new OrderClient(customerToken);
        _adminOrders = new AdminOrderClient(operatorToken);
        Shipping = new ShippingFlow(_adminOrders);
    }

    public void Dispose()
    {
        Orders?.Dispose();
        _adminOrders?.Dispose();
    }
}
