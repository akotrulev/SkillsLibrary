# Object property level (API3) — `qa-java:permission-testing`

Two rules: a caller cannot **set** a field that is not his to set, and does not **see** one he may not see. The class signs in
as in `SKILL.md` section 2: Ana is a customer, the clerk is staff.

```java
@Test(groups = {"invoices", "critical"})
public void Should_KeepTheCallerAsOwner_When_TheBodyNamesAnotherOwner() {
    InvoiceDto created = customerClient.createForOwner(
            new InvoiceWithOwnerDto(new BigDecimal("50.00"), "EUR", TokenProvider.BORIS), HttpStatus.SC_CREATED);
    cleanup.register("invoice " + created.id(), () -> customerClient.remove(created.id(), HttpStatus.SC_NO_CONTENT));

    InvoiceDto readBack = customerClient.getById(created.id(), HttpStatus.SC_OK);

    Assert.assertEquals(readBack.ownerId(), TokenProvider.ANA, "owner of invoice " + created.id());
}

@Test(groups = {"invoices", "critical"})
public void Should_HideTheInternalNotes_When_ACustomerReadsTheInvoice() {
    InvoiceDto invoice = customerClient.create(new NewInvoiceDto(new BigDecimal("50.00"), "EUR"), HttpStatus.SC_CREATED);
    cleanup.register("invoice " + invoice.id(), () -> customerClient.remove(invoice.id(), HttpStatus.SC_NO_CONTENT));
    clerkClient.addInternalNote(invoice.id(), "disputed", HttpStatus.SC_NO_CONTENT);

    String seenByCustomer = customerClient.getById(invoice.id()).asString();
    String seenByClerk = clerkClient.getById(invoice.id()).asString();

    SoftAssert softly = new SoftAssert();
    softly.assertTrue(seenByClerk.contains("internalNotes"), "the clerk gets the notes: " + seenByClerk);
    softly.assertFalse(seenByCustomer.contains("internalNotes"), "the customer gets the notes: " + seenByCustomer);
    softly.assertAll();
}
```

- **Mass-assignment.** `InvoiceWithOwnerDto` exists for this test only: `NewInvoiceDto` plus the `ownerId` that the contract
  leaves out on purpose. `createForOwner` is the client method that sends it, named for what the caller tries, so no client
  needs an overload that takes a `Map`.
- A service that **refuses** the extra field instead of dropping it is as safe: then the test calls the raw overload and
  asserts the one status its contract names.
- **Over-read** is asserted on the raw body, because that is what leaves the service: a field the DTO does not list is on the
  wire all the same. The clerk's body is the control: without it, a renamed field would pass.
- The same pattern fits a role, a price, an approval flag, or any "who last touched it" field.
