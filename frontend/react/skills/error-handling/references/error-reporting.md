# Error reporting from the browser

*Deep dive for [`fe-react:error-handling`](../SKILL.md). Read it when `src/lib/report.ts` is missing, when errors or `web-vitals` from the browser have to reach the server, or when a stack trace is unreadable.*

**Contents:**

- What reaches the server by itself
- What a report holds
- Personal data goes first
- `report`
- Errors nobody caught
- Web Vitals
- The endpoint
- Source maps
- With an error tool
- Tests

## What reaches the server by itself

Next logs a failed server render in `onRequestError` ([`project-setup`](../../project-setup/SKILL.md), telemetry). An error in the browser reaches nobody unless the app sends it.

| Error | Caught by | Sent by |
|---|---|---|
| in render, below a boundary | `error.tsx`, `global-error.tsx`, `RegionBoundary` | the boundary calls `report(error)` |
| in an event handler, a timer or a forgotten promise | nobody | the two window listeners below |
| a hydration mismatch | React repairs it and calls `reportError` | the same listeners |
| an API call that shows a failed region | the query | nobody: the server logged it. A `contract` error is the exception, below |

## What a report holds

| Field | Finds |
|---|---|
| `release` | the build, and with it the source map |
| `digest` | the full server error: `onRequestError` logs the same value |
| `correlationId` | the trace of the API call that failed, when the API answers `x-correlation-id` with its trace id |
| `path` | the page, with ids taken out: `/orders/:id` |
| `name`, `message`, `stack`, `cause` | the defect |

It holds no user id, form value, query string or header.

```ts
// src/lib/client-report.schema.ts
import { z } from 'zod';

const Page = { release: z.string().max(100), path: z.string().max(300) };

const ErrorReportSchema = z.object({
  ...Page,
  kind: z.literal('error'),
  name: z.string().max(100),
  message: z.string().max(500),
  stack: z.string().max(4_000),
  cause: z.string().max(500).optional(),
  digest: z.string().max(100).optional(),
  correlationId: z.string().max(100).optional(),
});

const VitalReportSchema = z.object({
  ...Page,
  kind: z.literal('vital'),
  name: z.enum(['CLS', 'FCP', 'INP', 'LCP', 'TTFB']),
  value: z.number(),
  rating: z.enum(['good', 'needs-improvement', 'poor']),
});

export const ClientReportSchema = z.discriminatedUnion('kind', [ErrorReportSchema, VitalReportSchema]);
export type ErrorReport = z.infer<typeof ErrorReportSchema>;
export type VitalReport = z.infer<typeof VitalReportSchema>;
```

The browser imports only the types, so Zod is not added to the page for this.

## Personal data goes first

It is removed in the browser, before anything is sent.

```ts
// src/lib/without-personal-data.ts
const EMAIL = /[\w.+-]+@[\w-]+(\.[\w-]+)+/g;
const TOKEN = /\beyJ[\w-]+\.[\w-]+(\.[\w-]+)?/g;
const LONG_NUMBER = /\+?\d(?:[ -]?\d){8,}/g;
const QUERY = /\?\S+?(?=(?::\d+:\d+)?(?:[\s)'"]|$))/g;

/** Takes emails, tokens, phone, card and account numbers, and URL queries out of a text. It cannot recognise a name. */
export function withoutPersonalData(text: string): string {
  return text.replace(EMAIL, '[email]').replace(TOKEN, '[token]').replace(QUERY, '').replace(LONG_NUMBER, '[number]');
}

/** `/orders/42/edit` becomes `/orders/:id/edit`. */
export function pathPattern(pathname: string): string {
  return pathname
    .split('/')
    .map((segment) => (/[\d%@]/.test(segment) ? ':id' : segment))
    .join('/');
}
```

- **A name or an address passes through**, so an error's message never holds what a user typed. Write the id's type and the rule that failed: "order total is negative".
- **A path that carries a name** (`/users/ana`) needs its own rule in `pathPattern`.
- Session recording and "breadcrumb" features of error tools copy the page's text. They stay off until someone has decided what they may record.

## `report`

```ts
// src/lib/report.ts
import { AppError } from '@/lib/app-error';
import type { ErrorReport, VitalReport } from '@/lib/client-report.schema';
import { pathPattern, withoutPersonalData } from '@/lib/without-personal-data';

const MAX_ERRORS_PER_PAGE = 20;
const sentErrors = new Set<string>();

type Unaddressed<T> = Omit<T, 'release' | 'path'>;

function send(report: Unaddressed<ErrorReport> | Unaddressed<VitalReport>, pathname: string): void {
  const release = process.env.NEXT_DEPLOYMENT_ID || 'unknown';
  navigator.sendBeacon('/api/client-reports', JSON.stringify({ ...report, release, path: pathPattern(pathname) }));
}

function isAborted(error: unknown): boolean {
  return typeof error === 'object' && error !== null && 'name' in error && error.name === 'AbortError';
}

/** Sends an error to the server, each one once per page load. An aborted request is not an error. */
export function report(error: unknown): void {
  const { name, message, stack = '', cause } = error instanceof Error ? error : new Error(String(error));
  if (isAborted(error) || stack.includes('-extension://')) return;

  const errorReport: Unaddressed<ErrorReport> = {
    kind: 'error',
    name,
    message: withoutPersonalData(message).slice(0, 500),
    stack: withoutPersonalData(stack).slice(0, 4_000),
    cause: cause === undefined ? undefined : withoutPersonalData(String(cause)).slice(0, 500),
    digest: error instanceof Error && 'digest' in error ? String(error.digest) : undefined,
    correlationId: error instanceof AppError ? error.details.correlationId : undefined,
  };

  const fingerprint = JSON.stringify(errorReport);
  if (sentErrors.has(fingerprint) || sentErrors.size === MAX_ERRORS_PER_PAGE) return;
  sentErrors.add(fingerprint);
  send(errorReport, location.pathname);
}

type Vital = Pick<VitalReport, 'name' | 'value' | 'rating'> & { navigationURL?: string };

export function reportVital({ name, value, rating, navigationURL = location.href }: Vital): void {
  send({ kind: 'vital', name, value, rating }, new URL(navigationURL, location.href).pathname);
}
```

- **`sendBeacon` survives the page being closed**, which is when INP, CLS and LCP get their final value. It answers nothing, so a failed report cannot cause another.
- **The release** is `NEXT_DEPLOYMENT_ID`, set to the commit id in the CI build. Next gives the browser the id of the build the tab runs, so an old tab reports its own release. In a Vite SPA use `import.meta.env.VITE_RELEASE`.
- **Each error once, twenty at most.** An error in a render loop would otherwise send thousands.
- **Browser extensions** throw inside your page; their stack gives them away.
- **A `contract` error is worth a report**: the API answered 200, so its log shows nothing. Call `report` in the `QueryCache`'s `onError` when `details.code === 'contract'`. Its `cause` names the field.

## Errors nobody caught

```ts
// src/instrumentation-client.ts
import { report } from '@/lib/report';

window.addEventListener('error', ({ error, message }) => report(error ?? message));
window.addEventListener('unhandledrejection', ({ reason }) => report(reason));
```

Next runs this file before hydration, so it also sees an error that stops the page from starting. In a Vite SPA put the two lines at the top of `main.tsx`. React sends an error without a boundary and a repaired hydration mismatch to the same `error` event on both lanes, so no `onRecoverableError` or `onUncaughtError` is needed.

## Web Vitals

INP and TTFB can only be measured on real visits ([`performance`](../../performance/SKILL.md) has the targets).

```tsx
// src/components/WebVitals.tsx
'use client';
import { useReportWebVitals } from 'next/web-vitals';
import { reportVital } from '@/lib/report';

export function WebVitals() {
  useReportWebVitals(reportVital);
  return null;
}
```

Render `<WebVitals />` once in the root layout. Pass the function itself: an inline arrow is a new function on each render, and every metric is sent again.

From Chromium 151 a client-side navigation gets its own metrics, reported after the address has changed; `navigationURL` is the page they belong to. Other browsers measure the first page only, so compare like with like.

In a Vite SPA install `web-vitals` and call `onCLS`, `onINP` and `onLCP` with `(reportVital, { reportSoftNavs: true })` and `onTTFB(reportVital)` in `main.tsx`.

## The endpoint

```ts
// src/app/api/client-reports/route.ts
import { ClientReportSchema } from '@/lib/client-report.schema';
import { logger } from '@/lib/logger';

const MAX_BYTES = 10_000;

export async function POST(request: Request) {
  if (request.headers.get('sec-fetch-site') !== 'same-origin') return new Response(null, { status: 403 });
  if (Number(request.headers.get('content-length')) > MAX_BYTES) return new Response(null, { status: 413 });

  const report = ClientReportSchema.safeParse(await request.json().catch(() => null));
  if (!report.success) return new Response(null, { status: 400 });

  if (report.data.kind === 'error') logger.error(report.data, 'client error');
  else logger.info(report.data, 'web vital');
  return new Response(null, { status: 204 });
}
```

- **It asks for no session**, unlike every other handler: an error on the sign-in page counts too. Add `/api/client-reports` to `PUBLIC_PATHS` in the proxy ([`routing`](../../routing/SKILL.md)).
- **Anyone can call it**, whatever `sec-fetch-site` says. Limit the rate per address at the gateway, and never use a report as a fact about a user.
- **The logs are the store.** Vitals are read at the 75th percentile per `path` and `name`; an alert on `client error` counts per `release`.
- On a busy site send every error and a share of the vitals.

## Source maps

Without a map the stack is `a.js:1:48213`. With a public map everybody can read the source. So: build the maps, give them to the error tool, and delete them before the deploy.

| Lane | Build | Before the deploy |
|---|---|---|
| Next.js, own upload | `productionBrowserSourceMaps: true`; the files land in `.next/static`, and Next serves them | upload with the release id, then delete |
| Next.js with `@sentry/nextjs` | leave `productionBrowserSourceMaps` **out** | nothing: it builds, uploads and deletes |
| Vite | `build: { sourcemap: 'hidden' }` | upload with the release id, then delete |

**Do not set `productionBrowserSourceMaps` together with Sentry.** On Turbopack the plugin deletes only maps it turned on itself, so yours stay public.

The CI step that builds the image ends with a check, because a failed deletion shows nowhere else:

```bash
find .next/static -name '*.map' -delete
test -z "$(find .next/static -name '*.map')"
```

With no error tool, keep the maps as a private build artifact named after the release.

## With an error tool

`report` stays the one function the app calls. Its body changes, and everything that calls it does not. For Sentry:

- `send` becomes `Sentry.captureException(error, …)`; the `release` is the same id, given to `Sentry.init` and to the build plugin.
- `withoutPersonalData` runs in `beforeSend`, over the message, the exception values and the URLs.
- Sentry has its own window listeners, so leave out `instrumentation-client.ts`'s two lines, or each error arrives twice.
- **CSP:** both forms in [`project-setup`](../../project-setup/SKILL.md) set `connect-src 'self'`. Add the tool's exact origin there, or send through a route of your own. The endpoint above needs no change.
- The upload token is a CI secret. It never has a `NEXT_PUBLIC_` name.

## Tests

```ts
// src/lib/without-personal-data.test.ts
import { expect, test } from 'vitest';
import { pathPattern, withoutPersonalData } from './without-personal-data';

test.each([
  ['No account for ana.p+x@mail.example.com', 'No account for [email]'],
  ['Bearer eyJhbGci.eyJzdWIi.c2ln expired', 'Bearer [token] expired'],
  ['Card 4111 1111 1111 1111 refused', 'Card [number] refused'],
  ['Call +359 88 123 4567', 'Call [number]'],
  ['GET /search?q=ana%20petrova failed', 'GET /search failed'],
  ['at f (https://a.example/_next/x.js?dpl=9f2:1:48213)', 'at f (https://a.example/_next/x.js:1:48213)'],
  ['Cannot read properties of undefined (reading 42)', 'Cannot read properties of undefined (reading 42)'],
])('Should_CleanTheText_When_ItIs_%j', (text, clean) => {
  expect(withoutPersonalData(text)).toBe(clean);
});

test.each([
  ['/orders/42/edit', '/orders/:id/edit'],
  ['/invite/ana%40mail.example', '/invite/:id'],
  ['/orders', '/orders'],
])('Should_TurnIdsIntoAPattern_When_ThePathIs_%s', (pathname, pattern) => {
  expect(pathPattern(pathname)).toBe(pattern);
});
```

```ts
// src/lib/report.test.ts
import { beforeEach, expect, test, vi } from 'vitest';

const sendBeacon = vi.fn<(url: string, body: string) => boolean>();
const reports = () => sendBeacon.mock.calls.map(([, body]) => JSON.parse(body) as unknown);

async function freshPage() {
  vi.resetModules();
  const { AppError } = await import('./app-error');
  return { AppError, ...(await import('./report')) };
}

beforeEach(() => {
  sendBeacon.mockReset();
  Object.assign(navigator, { sendBeacon });
  vi.stubEnv('NEXT_DEPLOYMENT_ID', '9f2c1ab');
  history.replaceState(null, '', '/orders/42?email=ana@mail.example');
});

test('Should_SendTheReleaseAndTheDigest_When_AServerErrorIsReported', async () => {
  const { report } = await freshPage();

  report(Object.assign(new Error('Render failed'), { digest: '31337' }));

  expect(sendBeacon.mock.lastCall?.[0]).toBe('/api/client-reports');
  expect(reports()).toMatchObject([
    { kind: 'error', message: 'Render failed', digest: '31337', release: '9f2c1ab', path: '/orders/:id' },
  ]);
});

test('Should_SendTheCorrelationIdAndTheCause_When_AnAppErrorIsReported', async () => {
  const { report, AppError } = await freshPage();

  report(new AppError('Unreadable', { code: 'contract', correlationId: 'c-9', cause: new Error('total: expected number') }));

  expect(reports()).toMatchObject([{ correlationId: 'c-9', cause: 'Error: total: expected number' }]);
});

test('Should_SendNoPersonalData_When_TheMessageHoldsSome', async () => {
  const { report } = await freshPage();

  report(new Error('No account for ana@mail.example'));

  expect(sendBeacon.mock.lastCall?.[1]).not.toContain('ana@mail.example');
});

test('Should_SendOnce_When_TheSameErrorComesBack', async () => {
  const { report } = await freshPage();
  const error = new Error('Loop');

  report(error);
  report(error);

  expect(sendBeacon).toHaveBeenCalledOnce();
});

test('Should_StopAtTwenty_When_APageKeepsFailing', async () => {
  const { report } = await freshPage();

  Array.from({ length: 25 }, (_, index) => new Error(`Failure ${index}`)).forEach(report);

  expect(sendBeacon).toHaveBeenCalledTimes(20);
});

test.each([
  ['an aborted request', new DOMException('Aborted', 'AbortError')],
  ['a browser extension', Object.assign(new Error('x'), { stack: 'at chrome-extension://abc/inject.js:1:1' })],
])('Should_SendNothing_When_TheErrorIs_%s', async (_case, error) => {
  const { report } = await freshPage();

  report(error);

  expect(sendBeacon).not.toHaveBeenCalled();
});

test('Should_ReportThePageItBelongsTo_When_AVitalArrivesLate', async () => {
  const { reportVital } = await freshPage();

  reportVital({ name: 'INP', value: 180, rating: 'good', navigationURL: 'http://localhost:3000/products/7' });

  expect(reports()).toEqual([
    { kind: 'vital', name: 'INP', value: 180, rating: 'good', release: '9f2c1ab', path: '/products/:id' },
  ]);
});
```

The endpoint gets one test per answer: 403 from another site, 413, 400 for an unknown `kind`, and 204 with the logged fields. The listeners get one each: import `instrumentation-client.ts`, dispatch the event, and expect one beacon.

Reported as **unverified**: that the reports arrive in the log store, and that the error tool shows readable stacks.
