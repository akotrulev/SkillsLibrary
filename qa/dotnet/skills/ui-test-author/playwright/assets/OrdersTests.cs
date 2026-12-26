using Allure.NUnit.Attributes;
using Example.UiTests.Clients;
using Example.UiTests.Pages;
using Example.UiTests.Support;
using Microsoft.Playwright;
using NUnit.Framework;

namespace Example.UiTests.Tests;

[AllureFeature("Orders")]
[Category("orders")]
public class OrdersTests : BaseTest
{
    private static readonly DateOnly PlacedOn = new(2026, 11, 2);

    private readonly TeardownRegistry _cleanup = new();
    private OrdersClient _ordersClient = null!;
    private OrdersPage _ordersPage = null!;
    private string _orderTitle = null!;

    public override BrowserNewContextOptions ContextOptions()
    {
        BrowserNewContextOptions options = base.ContextOptions();
        options.StorageStatePath = AuthSetup.UserState;
        return options;
    }

    [SetUp]
    public async Task SeedOrderAndOpenOrders()
    {
        _ordersClient = new OrdersClient(Page.APIRequest);
        _orderTitle = $"Order {Guid.NewGuid():N}";
        string orderLocation = await _ordersClient.CreateAsync(new NewOrder(_orderTitle, PlacedOn));
        _cleanup.Register(() => _ordersClient.DeleteAsync(orderLocation));

        _ordersPage = new OrdersPage(Page);
        await _ordersPage.GoToAsync();
    }

    [TearDown]
    public Task DeleteOrder() => _cleanup.RunAsync();

    [Test]
    [Category("smoke")]
    public async Task Should_ListTheOrder_When_FilteredByItsDateAndStatus()
    {
        await _ordersPage.FilterAsync(PlacedOn, "Pending");

        ILocator status = await _ordersPage.Orders.Row(_orderTitle).CellAsync("Status");
        await Expect(status, $"status of {_orderTitle}").ToHaveTextAsync("Pending");
    }

    [Test]
    [Category("regression")]
    public async Task Should_ListOnlyPendingOrders_When_FilteredByPendingStatus()
    {
        await _ordersPage.FilterAsync(PlacedOn, "Pending");

        await Expect(_ordersPage.Orders.DataRows, "orders listed").Not.ToHaveCountAsync(0);
        IReadOnlyList<string> statuses = await _ordersPage.Orders.ColumnValuesAsync("Status");
        Assert.That(statuses, Is.All.EqualTo("Pending"), "status of every listed order");
    }

    [Test]
    [Category("regression")]
    public async Task Should_ShowTheOrderAsCancelled_When_CancelledFromItsRow()
    {
        await _ordersPage.Orders.Row(_orderTitle).ChooseActionAsync("Cancel");

        ILocator status = await _ordersPage.Orders.Row(_orderTitle).CellAsync("Status");
        await Expect(status, $"status of {_orderTitle}").ToHaveTextAsync("Cancelled");
    }
}
