# Object property level (API3) — `qa-dotnet:permission-testing`

Two rules: a caller cannot **set** a field that is not his to set, and does not **see** one he may not see. The class signs in
as in `SKILL.md` section 2: Ana is a customer, the clerk is staff.

```csharp
[Test]
[Category("critical")]
public async Task Should_KeepTheCallerAsOwner_When_TheBodyNamesAnotherOwner()
{
    InvoiceDto created = await _customerClient.CreateForOwnerAsync(
        new InvoiceWithOwnerDto { Amount = 50m, Currency = "EUR", OwnerId = TokenProvider.Boris },
        HttpStatusCode.Created);
    Cleanup.Register(() => _customerClient.DeleteAsync(created.Id, HttpStatusCode.NoContent));

    InvoiceDto readBack = await _customerClient.GetAsync(created.Id, HttpStatusCode.OK);

    Assert.That(readBack.OwnerId, Is.EqualTo(TokenProvider.Ana), $"owner of invoice {created.Id}");
}

[Test]
[Category("critical")]
public async Task Should_HideTheInternalNotes_When_ACustomerReadsTheInvoice()
{
    InvoiceDto invoice = await _customerClient.CreateAsync(new NewInvoiceDto { Amount = 50m, Currency = "EUR" }, HttpStatusCode.Created);
    Cleanup.Register(() => _customerClient.DeleteAsync(invoice.Id, HttpStatusCode.NoContent));
    await _clerkClient.AddInternalNoteAsync(invoice.Id, "disputed", HttpStatusCode.NoContent);

    RestResponse seenByCustomer = await _customerClient.GetAsync(invoice.Id);

    RestResponse seenByClerk = await _clerkClient.GetAsync(invoice.Id);
    Assert.Multiple(() =>
    {
        Assert.That(seenByClerk.Content, Does.Contain("internalNotes"), "body the clerk gets");
        Assert.That(seenByCustomer.Content, Does.Not.Contain("internalNotes"), "body the customer gets");
    });
}
```

- **Mass-assignment.** `InvoiceWithOwnerDto` exists for this test only: `NewInvoiceDto` plus the `OwnerId` that the contract
  leaves out on purpose. `CreateForOwnerAsync` is the client method that sends it, named for what the caller tries, so no
  client needs an overload that takes any object.
- A service that **refuses** the extra field instead of dropping it is as safe: then the test calls the raw overload and
  asserts the one status its contract names.
- **Over-read** is asserted on the raw body, because that is what leaves the service: a field the DTO does not list is on the
  wire all the same. The clerk's body is the control: without it, a renamed field would pass.
- The same pattern fits a role, a price, an approval flag, or any "who last touched it" field.
