---
name: product-analytics
description: Use when a frontend must record what users do (clicks, funnels, time on page) in PostHog, GA4, Amplitude or Plausible. Triggers "add analytics", "track this button". Not for speed (performance).
disable-model-invocation: true
---

# Frontend — Product Analytics (one-of-N family)

Instruments a frontend so you can answer *what did users do* — clicks, funnels, drop-off, engagement time — not whether the service is healthy. This SKILL.md is the **decision matrix + the doctrine that holds regardless of vendor**; per-tool SDK wiring, SPA pageview handling, replay/heatmap config, and consent APIs live in `references/<tool>.md` — read exactly one, after you've chosen.

Analytics projects fail on **event names that rot and data nobody trusts**, not on SDK integration. So the plan comes before the code, and TypeScript enforces it.

**Version rule:** detect the framework lane first (React/Next major from `package.json`, or the .NET TFM + render mode for Blazor). The client-navigation model is what breaks analytics, and it is framework-version-bound: **a client-side route change is not a page load**, so every SDK's default "capture pageview on init" fires once and then goes silent. Next.js App Router, React Router, and Blazor's `NavigationManager` each need an explicit route-change subscription. Pin the SDK major to the framework line and read the reference's version notes.

## The decision

```
Is a cookie banner a hard "no" (marketing site, EU-first, privacy as a feature)?
  YES → Plausible      (cookieless, no consent banner, pageview-level only)   → references/plausible.md
  NO  ↓
Is the primary question ACQUISITION (ad spend, channel attribution, SEO)?
  YES → GA4            (free, ads/Search Console integration; weak on product) → references/ga4.md
  NO  ↓
Do you need deep cohort / retention / behavioural-path analysis at enterprise scale?
  YES → Amplitude      (strongest analysis engine; paid, event-volume priced)  → references/amplitude.md
  NO  → PostHog        (DEFAULT — analytics + replay + heatmaps + flags in one) → references/posthog.md
```

| Tool | Cost | Answers "where they click" | Answers "how long they stay" | Session replay / heatmaps | Consent reality | Reference |
|---|---|---|---|---|---|---|
| **PostHog** | **Free tier** (1M events/mo) + **MIT self-host** | ✅ autocapture + explicit events | ✅ engagement time, `$pageleave` | ✅ both, built in; **masks inputs by default** | Cookie-based → banner needed; EU cloud + DPA available | [`posthog`](references/posthog.md) |
| **GA4** | Free (360 is paid) | ⚠️ enhanced measurement is shallow; custom events are second-class | ⚠️ `engagement_time_msec` is opaque and hard to trust | ❌ neither | Consent Mode v2 **mandatory** in the EEA | [`ga4`](references/ga4.md) |
| **Amplitude** | Paid; capped free tier | ✅ explicit events; autocapture on by default | ✅ strongest session/duration analysis | ⚠️ replay is a plugin/add-on; no heatmaps | Cookie-based → banner needed; EU `serverZone` | [`amplitude`](references/amplitude.md) |
| **Plausible** | Paid cloud; **AGPL self-host free** | ❌ pageviews + tagged goals only | ❌ page-level dwell only, no element detail | ❌ neither | **Cookieless — no banner required** | [`plausible`](references/plausible.md) |

**Default = PostHog** unless a row above clearly fits better. It is the only one that answers the click question *and* the dwell question *and* ships replay and heatmaps without a second vendor. Take **Plausible** only when "where they click" may stay unanswered.

**The default is also the free answer.** PostHog's cloud free tier covers most products before they scale ([pricing](https://posthog.com/pricing); read the current limits before you promise them). Self-host for data residency, not to save money: the open-source deploy is a small Docker Compose install with no vendor support.

**Two tools is a legitimate configuration** — and the only one worth running: **GA4 for acquisition + one product tool**. Two *product* tools are the same events paid for twice, drifting apart.

## Cross-cutting rules (every tool)

### 1. The tracking plan is the deliverable; the code is downstream

Write `docs/analytics/tracking-plan.md` **before any SDK call**. One row per event:

| Event | Fires when | Properties | Metric / decision it serves | Owner |
|---|---|---|---|---|
| `checkout_payment_submitted` | User submits the payment step | `plan_tier`, `amount_cents`, `currency`, `is_retry` | Checkout conversion (step 4→5) | Growth |

**The hard gate: no event ships without a named metric or decision in that column.** "Might be useful later" is how a namespace rots into 400 events nobody trusts. An event you cannot name a consumer for is not instrumentation, it is exhaust.

The metrics in that column should trace to the system's measurable success metrics — the system plan's §2 `### Success` (written by `product/skills/ba-scoping-writeup`) is exactly that list, and is the correct upstream source when one exists.

### 2. Naming: `object_action`, snake_case, fixed strings

The industry-converged convention, and the one every tool's docs land on ([PostHog](https://posthog.com/docs/product-analytics/best-practices), [Segment](https://segment.com/academy/collecting-data/naming-conventions-for-clean-data/), [Amplitude](https://www.optizent.com/blog/a-practical-guide-to-designing-your-amplitude-event-taxonomy/)):

- **`object_action`**, past-tense-as-fact, lowercase `snake_case` — `signup_completed`, `invite_sent`, `export_failed`. Snake_case survives warehouse export and dodges case-sensitivity fragmentation (Amplitude treats `Song Played` and `song played` as two events — casing drift alone splits a metric in half).
- **Namespace with a prefix** on anything non-trivial: `checkout_payment_submitted`, `onboarding_profile_skipped`.
- **A curated verb list**, written into the plan: `viewed · clicked · submitted · created · updated · deleted · started · completed · cancelled · failed · sent · invited`. New verb = a plan change, not an ad-hoc call.
- **Events are the *what*; properties are the who/where/why/how.** One `page_viewed` with a `page_name` property, never `page_viewed_pricing` / `page_viewed_docs`.
- **Never build a name dynamically.** `` track(`${section}_clicked`) `` is the single most destructive line in analytics code — it defeats autocomplete, the plan, the CI gate, and every schema tool. Names are string literals. Always.
- **Properties are `object_adjective`**: `item_price`, `is_subscribed`, `has_seen_upsell`, `member_count`.

### 3. One typed emitter — the vendor SDK never appears at a call site

This is the rule that turns the plan from a document into a constraint. Define the event map once and let the compiler enforce the taxonomy:

```ts
// src/analytics/events.ts: the tracking plan, in code
export type AnalyticsEvents = {
  checkout_payment_submitted: { plan_tier: 'free' | 'pro'; amount_cents: number; currency: string; is_retry: boolean };
  onboarding_profile_skipped: { step_index: number };
};
```

```ts
// src/analytics/track.ts: the only module that knows the vendor
import type { AnalyticsEvents } from './events';
import { hasAnalyticsConsent } from './consent';
import { withoutPersonalData } from './scrub';
import { sendToVendor } from './vendor';

export function track<Name extends keyof AnalyticsEvents>(name: Name, props: AnalyticsEvents[Name]): void {
  if (!hasAnalyticsConsent()) return;
  sendToVendor(name, withoutPersonalData(props));
}
```

The event name selects its own properties. A union of `{ name, props }` with two separate parameters does not: it accepts one event's name with another's properties.

Four things fall out of one wrapper, and none of them are available without it:

1. **The compiler rejects an off-plan event or a missing property** — the taxonomy is enforced at build time, not in review, not in a quarterly cleanup.
2. **One place to gate consent** (Rule 7) — so consent cannot be missed at a call site.
3. **One place to scrub PII** before anything leaves the browser.
4. **The vendor is swappable** — a migration edits one file instead of 300 call sites. Treat this as the default expectation, not a hypothetical: analytics vendors get switched.

Blazor: the same shape as a `IAnalytics` service injected per the constructor-injection rule, with a single collocated `.razor.js` module doing the interop hop (per the stack's `javascript-calls` rules — this is one of the few genuine "no C# equivalent" cases).

### 4. Autocapture explores; explicit events decide

Autocapture (PostHog, Amplitude) records every click/DOM interaction with no code. It is genuinely valuable — for **retrospective exploration**, answering questions you did not know to ask, and for finding the dead zones on a page.

But **anything a dashboard, alert, funnel, or decision depends on is an explicit event in the plan.** Autocapture keys on DOM structure and CSS selectors, so a refactor that changes markup silently breaks the metric — no error, no failed build, just a line that flattens. Use autocapture as a discovery layer; promote anything that matters into an explicit event.

### 5. Engagement time is measured, not assumed

"How long do users spend here" is where naive instrumentation produces confidently wrong numbers. The failure is standard: timestamp on mount, timestamp on unmount, subtract. That counts a backgrounded tab, so a laptop left open overnight reports eight hours of rapt engagement, and your mean time-on-page becomes fiction.

The rules:

- **Accumulate only while visible.** Use the Page Visibility API — sum the intervals where `document.visibilityState === 'visible'`, pausing on `visibilitychange`. Never one wall-clock subtraction.
- **Distinguish *active* from *visible*.** Active time resets an idle timer (~30s) on input/scroll/keypress; visible time does not. Both are legitimate; the plan must say **which one the metric means**, because they differ by multiples on long pages.
- **Flush with `navigator.sendBeacon()` on `visibilitychange`→hidden and on `pagehide`.** Do **not** rely on `unload`/`beforeunload` — they are unreliable on mobile and are skipped entirely by the bfcache, which is precisely the population you are trying to measure.
- **A route change is not an unload.** In an SPA the emitter closes the current interval itself on navigation (the same subscription that fixes pageviews — Version rule). Otherwise time-on-page silently accrues to whichever page happened to be last.
- **Report percentiles, never the mean.** Dwell time is long-tailed and the mean is dominated by abandoned tabs. p50/p75/p90, and cap the recorded value at a sane ceiling.

### 6. One element, one canonical name — reuse the `data-testid` identity

The app already has a stable, refactor-surviving name for every interactive element: its `data-testid` (`test-ids` / `testability`, PascalCase dot-separated). Do not invent a second, drifting scheme for analytics.

**Derive, don't duplicate:** `Operations.ScheduledJobs.AddButton` → `scheduled_jobs_add_clicked`. When one is renamed the other follows, and QA's suites and the dashboard name the same element with the same word.

### 7. Consent and PII are blocker-class, not a later ticket

Getting this wrong is a regulatory finding and a rip-out, not a bug:

- **No cookie-setting SDK initialises before consent** in an ePrivacy jurisdiction. Consent-gate the emitter (Rule 3), don't scatter checks. Genuinely cookieless tools (Plausible) are the exception — that is most of what you buy from them.
- **Honour Global Privacy Control (`navigator.globalPrivacyControl`) and DNT**, and **stop recording on withdrawal** — many deployments never wire the revoke path, which is exactly the one an audit tests.
- **No PII in event names or property *keys*.** Emails, names, and free-text go in neither. Identify users by an opaque stable id; `identify()` links the pre-auth anonymous id to it once, at login.
- **Session replay masks all inputs by default — masking is opt-out per field, never opt-in.** PostHog masks inputs by default; several tools do not. An allow-list posture means the one field nobody thought about is the one that leaks a card number to a vendor's servers.
- **Masking is proved on staging with synthetic PII, by `qa-security`**, before production and after any form refactor. Report it as unverified until then.
- **Data residency**: EU cloud region + a signed DPA, or self-host. Decide this *before* instrumenting — it is not a config flip afterwards.

### 8. Analytics never blocks the UI, and never breaks it

- Load the SDK **after hydration** (`next/script` `afterInteractive`/`lazyOnload`, or a deferred import) — never render-blocking. This is the same rule the stack's `performance` skill states for all third-party scripts.
- **Never `await` a track call** in an event handler, and never put one in a render path. Fire and forget.
- **A failing analytics call never reaches the user.** The emitter catches it and logs once. An SDK outage is not an application outage.
- Expect the SDK to be **blocked outright** for a meaningful share of users. Which leads to:

### 9. Anything money- or security-relevant is emitted server-side

Ad blockers and tracking protection eat a large, *non-random* fraction of client-side events — technical and privacy-conscious users are over-represented, so the bias is systematic, not noise. Client-side numbers are directionally useful and quantitatively unreliable.

So: **revenue, signup completion, subscription state, and anything reported to the business or used for billing is emitted server-side** (or reconciled against the database), while UI interaction detail stays client-side. Route client events through a first-party reverse proxy (every tool supports it) to reduce, *not* eliminate, blocking — and never report a blocked-client number as the truth.

## The fence: this skill vs server telemetry

This skill answers *what did users do*, from the browser, per user and session. OpenTelemetry answers *is the service healthy*, from the server, per request. They meet in one place: a `*_failed` product event carries the `trace_id` when one is available. Product events never go into the OTel pipeline: `user_id` as a metric label breaks its cardinality limits.

## Workflow

1. **Write the tracking plan first** — `docs/analytics/tracking-plan.md`, one row per event, each with a named metric/decision. Source the metrics from the system plan's §2 `### Success` (the `product` plugin) when one exists. **Do not open an SDK doc yet.**
2. **Choose the tool** via the decision tree; record the reason in one line. Settle **data residency + consent posture now** — both are architectural.
3. **Read the one `references/<tool>.md`** — packages, provider wiring, the route-change subscription, identify/alias, replay + masking config, proxy setup.
4. **Build the typed emitter** (`analytics/events.ts` + `analytics/track.ts`): the event union, the consent gate, the PII scrub, the single vendor import.
5. **Wire consent** — banner/preference centre → emitter gate → SDK init, plus the revoke path and GPC check.
6. **Instrument** against the plan, deriving names from `data-testid` identities. Explicit events for everything the plan names; leave autocapture for exploration.
7. **Instrument engagement time** via the visibility accumulator, declaring active-vs-visible in the plan.
8. **Move money/auth-critical events server-side.**
9. **Validate** (below). A dashboard on this data is `design/charts`' work.

## Validation

- **Type check:** an unplanned event name and a missing property are both rejected, each in a `@ts-expect-error` test.
- **Test:** a route change sends exactly one pageview, back and forward included.
- **Test:** `track` sends nothing before consent, nothing after withdrawal, and nothing with Global Privacy Control set.
- **Test:** with fake timers, ten hidden minutes add no engagement time.
- **Test:** a vendor call that throws reaches no caller.
- **By reading:** every shipped event has a row in the tracking plan, and every row names a metric or decision.
- **Reported as unverified:** masking in a real replay, the app behind an ad blocker, and revenue events against the database.
