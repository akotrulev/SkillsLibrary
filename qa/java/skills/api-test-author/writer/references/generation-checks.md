# Generation checks — oracles before code, a hallucination gate before review

Two checks bracket every generated API or UI test. The first decides what each test proves before any code
exists; the second proves, mechanically, that the code only touches things that exist. Both are written to the
response (or the PR description, or the plan task's `As built`), never as comments in the test code.

## 1. Design the oracles first

An oracle is the expected outcome a test checks, taken from the requirement, the story's acceptance criteria,
the OpenAPI contract or the test-case document — **never from running the code or reading its
implementation**: an expected value copied from what the code returns passes whatever the code does.

The table has **one row per rule or access decision** of the list written first (`api-test-author/writer`, "First step"; for the
UI, the card or the cases), never one per endpoint, field or status code. A rule's variants are values in its row, and
later rows of one test. The route walk has no row: its oracle is `route-access.json`. Before writing code, fill:

| Rule | Response / UI-state oracle | Data oracle | Negative oracle | Side-effect oracle |
|---|---|---|---|---|
| An order holds at most 20 units: 21 is refused | `422`, reason `quantity-cap` · the form names the cap and stays open | `GET /orders/{id}` still returns 5 | no second order; the stock is not reserved | no `OrderChanged` event |
| 5 units get 5% off, 10 get 10%, at 20.00 a unit | `total`: 4 → 80.00, 5 → 95.00, 9 → 171.00, 10 → 180.00 | n/a: `total` is computed on read | n/a: the edges of each tier are rows | none |
| A shipped order keeps its quantity | `409`, reason `order-shipped` · the quantity is read-only | `GET /orders/{id}` returns the old quantity | the status stays `Shipped` | none |
| A customer never sees another customer's order | `404` · not in the list | the owner still reads it | no field of the order in the answer | none |
| A deleted order is gone | `204` · the row leaves the list | `GET /orders/{id}` returns `404` | the customer's other order is still there | one `OrderDeleted` event |
| The status filter finds the orders of that status (reference data) | not empty, then every item has the status | n/a: read-only | no record modified | none |

- **Response / UI-state** — the status and the fields (API), or what the user sees: text, enabled state, URL,
  focus (UI).
- **Data** — what was persisted, read back through the API or the database, not through the response just
  received.
- **Negative** — what must not happen: a duplicate, another user's data in the response, a field changed that
  the operation does not own, a charge on a failed submit.
- **Side effect** — events, emails, audit rows, downstream calls; checked through the project's harness
  (`messaging-testing`, `email-testing`) or recorded as out of scope with the reason.

A cell is `n/a` only with a reason. **No test code before the scenario × oracle table exists**, and each test
then asserts its row: the response oracle in the assertion, the others as the read-back, negative and
side-effect checks the row names. A rule with no credible oracle is raised with the user, not guessed. A row whose
only oracle is "the value I sent comes back" or "the field is required" is not a rule: move it to what was left out.

**An oracle is a value, not a function.** A figure the system computes (a fee, a spread tier, a balance, a
due date) gets the number from the case's worked example in its cell, one row per tier, branch and boundary, on
inputs the test stages (a pinned price, a seeded rule). Never derive it with test code that copies the formula,
rate table or calendar (a calculator class): the copy shares any misreading with the code under test, so both
agree and the test passes on the bug. An input the test cannot pin is raised with the user, not modelled.

## 2. The hallucination gate

After generating and before review or the first run, list every test id and every endpoint the new code uses
and look each one up in the source of truth. Anything not found is reported as `MISSING` — never replaced with
a guessed id, path or field.

```bash
grep -rhoE 'getByTestId\("[^"]+"' src/test/java | sed -E 's/.*\("//; s/"$//' | sort -u > /tmp/used-testids.txt
while read -r id; do grep -rqF -- "$id" "$APP_SRC" || echo "MISSING testid $id"; done < /tmp/used-testids.txt

jq -r '.paths | keys[]' "$OPENAPI_JSON" | sed -E 's/\{[^}]+\}/{}/g' | sort -u > /tmp/spec-paths.txt
grep -rhoE 'PATH = "/[^"]*"' --include='*Client.java' src/test/java | grep -oE '"/[^"]*"' | tr -d '"' | sed -E 's/\{[^}]+\}|%s/{}/g' | sort -u > /tmp/used-paths.txt
comm -23 /tmp/used-paths.txt /tmp/spec-paths.txt | sed 's/^/MISSING endpoint /'
```

`APP_SRC` is the front end's source folder (the tree that renders `data-testid`); `OPENAPI_JSON` the stored
spec (a YAML spec goes through `yq -o=json` first). Path parameters are normalised to `{}` on both sides, so
`{id}` and `{orderId}` match. Where the spec's paths omit a prefix the server URL carries (`/api`), strip it
from the client paths before `comm`. The HTTP method of each matched path is checked by reading the spec
entry.

- **A `MISSING` test id** means the element has none, or the generator invented it. Read the component: if the
  element exists without a test id, use the next locator rung and add a `missing-testids.md` row
  (`ui-test-author/playwright`, `references/locators.md` §1); if the element does not exist, the scenario is
  wrong — raise it.
- **A `MISSING` endpoint** stops that test: no test is written against a path the contract does not have.
  Check the stored spec is current (`qa/_shared/api-spec-assets`), then raise the gap with the user.
- An id composed at runtime (`` `${row}.Title` ``) cannot be grepped literally and is reported `MISSING` for a
  human to confirm — a false alarm is cheaper than a guessed locator.
- The gate's output goes in the report even when it is empty: `hallucination gate: 0 MISSING (14 test ids, 6
  endpoints checked)`.
