# Journey tests — one end-to-end flow as one test

Read this when the test to write is a journey: a row of the e2e backlog (`E2E-<nnn>`, its card in
`docs/test-plans/e2e-backlog.md`) or a case from the *Journeys* group of a test-case suite. A journey test
proves that a person reaches a goal across screens and that the business effect is there afterwards. The
card or case is the specification; this file is the shape its test takes.

## The shape

| Part of the card | In the test | Never |
|---|---|---|
| The actor, signed in | The storage state `AuthSetup` saved, set in `ContextOptions()` | The sign-in screen, unless signing in is the journey |
| Setup | A client built on `Page.APIRequest`, called in `[SetUp]`, with a value unique to the test in every name it creates | Creating the preconditions through the UI |
| Start | `GoToAsync()` on the one page the card names as the start | A `GoToAsync()` into the middle: every later screen is reached by the action a person takes, and that action returns the next page object |
| Steps | One line per step in the test body, in the card's order; a web-first assertion where the card has a checkpoint | A `Flow` that hides the journey's own steps |
| Business effect | A web-first assertion on the screen where the business reads it, then the same fact read back through the client | The confirmation message alone |
| Must not happen | Its own assertion: a count of exactly one, a figure that did not move | Leaving it to the positive assertion |
| Cleanup | Registered in `TeardownRegistry` at creation, run in `[TearDown]`, through the client | A `try`/`finally` in the body |

The test carries three attributes: `[Test]`, its one tier category (`qa/manual/suite-tiers`: `smoke`,
`critical` or `regression`) and `[AllureTms]` with the row or case id. Its area category, `[AllureFeature]` and
`[AllureStory]` sit on the class. Severity is not written: it follows the tier.

## Rules of the shape

- **One flow, one test.** The main flow, an exception and an alternate are three tests, each with its own
  setup. A journey test holds no branch and no data rows: variation by data is a parameterized API test.
- **The steps stay in the body.** A reader sees the journey, and a failure names the step. A `Flow` class is
  for a multi-page sequence that other tests need in order to reach a state the API cannot seed.
- **Every expected value is a literal from the card**: the status, the count, the figure. The test stages
  the inputs that make it true (4 of 6 seats taken, so 2 are left and 5 are taken after booking).
- **A second actor acts through the client**, in the body, at the step where the card puts it (the other
  member who takes the last seat). A second browser context is only for a flow where both actors use the
  UI at once.
- **A third party, an email or a job in the flow** goes through its harness (`payment-testing`,
  `email-testing`, `time-and-concurrency-testing`): a sandbox, a mailbox probe, a job run on demand.
- **More than about fifteen steps is two goals.** Split the journey and seed the second test's start
  through the client.
- **A card field that is missing or `#observed`** stops the test at that assertion: build what is
  confirmed and report the open question, as `qa/manual/e2e-backlog-writer/references/building-from-the-backlog.md` says.

## Example — backlog row E2E-001

The card: Ana, signed in, on the session list; a session *Sculpture masterclass* of 3 credits with 4 of
6 seats taken; she opens it (2 seats left), books it and opens *My bookings*; the booking is listed as
Confirmed and the session has 5 seats taken; she has one booking of it, not two.

| File | Holds |
|---|---|
| [`../assets/SessionsClient.cs`](../assets/SessionsClient.cs), [`../assets/Session.cs`](../assets/Session.cs) | The client on `Page.APIRequest`: create, read back, delete |
| [`../assets/BaseApiClient.cs`](../assets/BaseApiClient.cs) | What every such client shares: each call asserts its exact status, and a body that does not fit names the property path |
| [`../assets/SessionsPage.cs`](../assets/SessionsPage.cs), [`../assets/SessionPage.cs`](../assets/SessionPage.cs), [`../assets/BookingsPage.cs`](../assets/BookingsPage.cs) | The three screens; `OpenAsync` and `OpenMyBookingsAsync` return the page they land on |
| [`../assets/BookingJourneyTests.cs`](../assets/BookingJourneyTests.cs) | The test: setup and cleanup through the client, the steps in the body with the card's checkpoint, the effect on the screen, the seat count read back, the single booking |
