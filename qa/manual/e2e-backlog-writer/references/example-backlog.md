# Worked example — the e2e backlog of a class-booking product

The request was "cover Studio with e2e tests". The application repo holds a React front end and a .NET API; the test repo holds one `UiTests` project with a sign-in test, the project's runbooks, a sitemap and its feature pages. What follows is the saved `docs/test-plans/e2e-backlog.md`.

```markdown
# E2E automation backlog — Studio

**Updated:** 2026-12-22 · **Repos:** `studio-app`, `studio-qa` · **Build observed:** 4.12.0 on staging
**Harness:** `UiTests` (NUnit 4.6.1, Microsoft.Playwright.NUnit 1.63.0) detected `studio-qa/UiTests/UiTests.csproj`; no API test project found (`**/*ApiTests*.csproj`)
**Documents:** runbooks `studio-qa/docs/runbooks/` (booking, cancellation, sign-in) · sitemap `studio-qa/docs/app-map/sitemap.md` · feature pages `studio-app/docs/features/` (004 booking, 005 cancellation, 007 billing) · bug register `studio-qa/docs/known-bugs/register.md`
**Must never break (Maya, product owner, 2026-12-22):** booking a session · the month-end charge · signing in

## 1. Journeys
| J | Actor | Goal: start → business outcome | Surfaces | Documents | Impact | Reach | Exposure | Cost | Score | Source |
|---|---|---|---|---|---|---|---|---|---|---|
| J-2 | Member | Book a session: session list → booking Confirmed, a seat taken, credits used | `/sessions`, `/bookings`, `POST /api/bookings` | runbook 003 cases RB-BOOK-01…06, feature 004 | 3 named by the owner | 3 every member, most visits (`booking_created` is the top event) | 3 14 commits in 90 days, 2 register rows, crosses billing | 1 seed endpoints and test ids exist | 27 | documented |
| J-3 | Member | Cancel a booking: My bookings → booking Cancelled, credits returned by the notice rule | `/bookings`, `DELETE /api/bookings/{id}` | runbook 004 cases RB-CANC-01…04, feature 005 | 3 an entitlement returned | 2 members, a regular task | 2 changed in 90 days | 1 | 12 | documented |
| J-1 | Member | Sign in: sign-in page → the session list as herself | `/login`, `POST /api/token` | runbook 001 | 3 everyone passes through it | 3 | 1 settled | 1 | 9 | documented |
| J-4 | Member | Pay for overage: a month of bookings → one charge at month end | `MonthlyPostingJob`, `GET /api/account` | feature 007 | 3 money, named by the owner | 2 members over their credits | 2 changed in 90 days | 3 the job runs only on its schedule | 4 | documented |
| J-5 | Staff | Publish a session: the staff console → members can see and book it | `/staff/sessions`, `POST /api/sessions` | none | 2 | 2 staff, weekly | 1 | 2 no page objects | 2 | `#observed` sitemap |

## 2. Queue
| # | ID | Row | Journey · flow | P | Tier | Level | Executor | Status |
|---|---|---|---|---|---|---|---|---|
| 1 | E2E-001 | A member books a session and it shows under her bookings | J-2 · main | P1 | smoke | ui | qa-ui-dotnet | queued (walking skeleton) |
| 2 | E2E-003 | A member who cancels with a day's notice gets her credits back | J-3 · main | P1 | smoke | ui | qa-ui-dotnet | queued |
| 3 | E2E-004 | A member over her credits is charged the overage once at month end | J-4 · main | P1 | smoke | api, several calls | qa-api-dotnet | blocked: no way to run `MonthlyPostingJob` on demand |
| 4 | E2E-012 | No route answers a caller who may not use it: signed out, member, staff | the API · route walk | P1 | critical | api | qa-api-dotnet | queued |
| 5 | E2E-005 | A member who books the last seat after someone else took it is refused and loses no credits | J-2 · exception | P1 | critical | ui | qa-ui-dotnet | queued |
| 6 | E2E-006 | The credit cost and overage of a booking, per plan and session type | J-2 · rule set | P1 | critical | api | qa-api-dotnet | needs-cases |
| 7 | E2E-007 | Credits returned on cancellation, by notice and booking state | J-3 · rule set | P1 | critical | api | qa-api-dotnet | needs-cases |
| 8 | E2E-008 | A member who cancels inside a day gets no credits back | J-3 · alternate | P1 | critical | ui | qa-ui-dotnet | needs-oracle |
| 9 | E2E-009 | A session staff publish can be booked by a member | J-5 · main | P1 | critical | ui | qa-ui-dotnet | blocked: no test ids on the staff session form |
| 10 | E2E-010 | An account is locked after five wrong passwords | J-1 · exception | P2 | regression | api | qa-api-dotnet | queued |
| 11 | E2E-011 | A wrong password is refused and opens no session | J-1 · exception | P2 | regression | ui | qa-ui-dotnet | queued, partial: `UiTests/Tests/LoginTests.cs:36` asserts the message, not that no session was opened |

## 3. Already covered
| ID | Row | Journey · flow | P | Tier | Test (`file:line`) |
|---|---|---|---|---|---|
| E2E-002 | A member signs in and lands on the session list | J-1 · main | P1 | smoke | `UiTests/Tests/LoginTests.cs:24` |

## 4. Journey cards

### E2E-001 — A member books a session and it shows under her bookings
J-2 · main flow · P1 · smoke · ui · qa-ui-dotnet
- **Actor and start:** Ana, a member on the Basic plan, signed in, on the session list
- **Setup, through the API:** member Ana on Basic, credits used 3 of 8; session *Sculpture masterclass*, 3 credits, 4 of 6 seats taken
- **Steps:** 1. Opens *Sculpture masterclass* → 2 seats left are shown 2. Books it 3. Opens *My bookings*
- **Business effect:** *Sculpture masterclass* is under *My bookings* as Confirmed; `GET /api/sessions/{id}` returns `seatsTaken` 5; `GET /api/account` returns `creditsUsed` 6
- **Must not happen:** a second booking of the session for Ana
- **Oracle:** documented, runbook 003 case RB-BOOK-01 (passed on 4.12.0, run of 2026-12-18) and feature 004 "Credits"
- **Cleanup:** delete the booking, the session and the member
- **Needs:** ids `Sessions.Card`, `Session.Book`, `Bookings.Grid` found in the sitemap; `POST /api/sessions` and `POST /api/members` found in the OpenAPI document; sign-in state found `UiTests/AuthSetup.cs`

### E2E-003 — A member who cancels with a day's notice gets her credits back
J-3 · main flow · P1 · smoke · ui · qa-ui-dotnet
- **Actor and start:** Ana, signed in, on *My bookings*
- **Setup, through the API:** Ana on Basic, credits used 6 of 8; her Confirmed booking of a 3-credit session starting in 3 days
- **Steps:** 1. Opens the booking 2. Cancels it and confirms
- **Business effect:** the booking is under *My bookings* as Cancelled; `GET /api/account` returns `creditsUsed` 3; `GET /api/sessions/{id}` returns `seatsTaken` one lower than seeded
- **Must not happen:** a cancellation fee on the account
- **Oracle:** documented, runbook 004 case RB-CANC-01 and feature 005 "Notice"
- **Cleanup:** delete the session and the member
- **Needs:** ids found in the sitemap; `POST /api/bookings` found

### E2E-005 — A member who books the last seat after someone else took it is refused and loses no credits
J-2 · exception flow · P1 · critical · ui · qa-ui-dotnet
- **Actor and start:** Ana, signed in, viewing a session with one seat left
- **Setup, through the API:** session with 5 of 6 seats taken; Ana with credits used 3 of 8; after Ana opens the session, a booking by a second member through `POST /api/bookings`
- **Steps:** 1. Opens the session → 1 seat left is shown 2. (the second member's booking is made through the API) 3. Books it
- **Business effect:** the session shows as full and Ana has no booking of it under *My bookings*; `GET /api/account` returns `creditsUsed` 3
- **Must not happen:** `seatsTaken` 7; a booking for Ana
- **Oracle:** confirmed Maya 2026-12-22 (`#observed` on staging: the refusal reads "This session is now full"; the docs do not cover it)
- **Cleanup:** delete both bookings, the session and both members
- **Needs:** all found

## 5. Blockers
| Row | Missing | Owner | Unblocks |
|---|---|---|---|
| E2E-004 | An endpoint or command that runs `MonthlyPostingJob` for one account on demand | be-dotnet | The only test of the month-end charge, a smoke row |
| E2E-009 | Test ids on the staff session form (`missing-testids.md` rows 12–19) | fe-react | J-5's main flow |

## 6. Pushed down · Later · Not journeys
- **Pushed down:** rounding of a half-credit overage is `OverageCalculator`'s, and the required and length checks of the session form are the API's: unit tests, be-dotnet.
- **Later:** J-5 edit and unpublish a session; J-1 password reset.
- **Not journeys:** `/settings/theme`, `/about`, `/staff/audit-log` (read-only views with no business outcome).

## 7. Open questions
| # | Question | Who can answer |
|---|---|---|
| 1 | E2E-008: staging returns no credits for a cancellation 6 hours before the start. Feature 005 names only "a day's notice". Is zero the intended figure? | Maya |
| 2 | Runbook 003 case RB-BOOK-04 expects a waiting list; no route or endpoint for one exists in 4.12.0. Removed, or not built yet? | Maya |
```

## What the example shows

- **The documents did most of step 1.** Three runbooks and three feature pages named four of the five journeys; the sitemap gave J-5 and every test id, so the code was read only for the write endpoints and the job.
- **The queue is not the score order.** J-4 scores below J-1, but it is a smoke row by impact and sits third. It is blocked, so the build takes E2E-005 after E2E-003 while the backend agent adds the trigger.
- **Two rows are not built from cards.** E2E-006 and E2E-007 are rule sets: they wait for `qa-test-case-designer`'s suites and their worked numbers.
- **One row covers access for every route** (E2E-012), so no journey carries a `401` or `403` row of its own.
- **One row waits for an answer.** E2E-008's only evidence is what staging does, and its figure was not confirmed.
- **Smoke holds four tests**: E2E-001, 002, 003 and 004, inside the budget of ten.
