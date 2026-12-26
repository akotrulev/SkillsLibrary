# Server telemetry from the first commit

Read when you set up an app, add a call to another service, or find a trace that stops at the Next server.

Next traces its own requests, renders and `fetch` calls. The app registers an exporter, says which services receive the trace, and reports the errors Next catches.

```bash
pnpm add @vercel/otel @opentelemetry/api @opentelemetry/api-logs @opentelemetry/sdk-logs @opentelemetry/instrumentation server-only zod
```

```ts
// src/lib/env.ts
import 'server-only';
import { z } from 'zod';

export const env = z.object({ API_URL: z.url() }).parse(process.env);
```

```ts
// src/instrumentation.ts
import { registerOTel } from '@vercel/otel';
import type { Instrumentation } from 'next';

export async function register() {
  const { env } = await import('@/lib/env');
  registerOTel({
    serviceName: 'shop-web',
    instrumentationConfig: { fetch: { propagateContextUrls: [env.API_URL] } },
  });
}

export const onRequestError: Instrumentation.onRequestError = (error, request, context) => {
  console.error(
    JSON.stringify({
      event: 'request_failed',
      route: context.routePath,
      routeType: context.routeType,
      method: request.method,
      digest: error instanceof Error && 'digest' in error ? error.digest : undefined,
      message: error instanceof Error ? error.message : String(error),
    }),
  );
};
```

- **List every service that should receive the trace.** Outside Vercel, `@vercel/otel` sends `traceparent` to `http://localhost` and to nothing else. It works on your machine and stops at the first service in production. An entry is a URL prefix or a regular expression. List your own services only: an outside one has no use for your trace ids.
- **`register` runs when the server starts, not during `next build`.** Reading `env` there stops the start on a missing variable. A module that a page imports is evaluated in the build, so an `env` read there needs the variable at build time too.
- **`onRequestError` sees the full server error**, while the browser gets only its `digest`. Log both, so the id a user reports finds the error. Log the route pattern, not `request.path` or `request.headers`: they hold query values and cookies. Use the project's logger where it has one.
- **The file sits beside `app/`**: in `src/` when the app has one.

The exporter reads the standard variables, so the code names no backend:

```bash
OTEL_EXPORTER_OTLP_ENDPOINT=http://localhost:4318
OTEL_EXPORTER_OTLP_PROTOCOL=http/protobuf
```

## A span for a business event

Next names its own spans after routes. An operation the business counts gets its own span, in code that runs during a request:

```ts
// src/features/orders/place-order.ts
import 'server-only';
import { SpanStatusCode, trace } from '@opentelemetry/api';
import { saveOrder, type NewOrder } from './save-order';

const tracer = trace.getTracer('shop-web');

export function placeOrder(order: NewOrder): Promise<string> {
  return tracer.startActiveSpan('order.place', async (span) => {
    try {
      const orderId = await saveOrder(order);
      span.setAttribute('order.id', orderId);
      return orderId;
    } catch (error) {
      span.setStatus({ code: SpanStatusCode.ERROR });
      throw error;
    } finally {
      span.end();
    }
  });
}
```

Attributes hold ids and counts, never names, emails or tokens.

## Errors in the browser

They do not reach `onRequestError`. [`error-handling`](../../error-handling/SKILL.md) owns how a client error is reported.

## Checks

- Typecheck and build pass; a missing `API_URL` stops the server's start.
- Assert propagation in a test: start a local HTTP server on `127.0.0.1` (not `localhost`, which always receives the trace), list its URL, call it inside `startActiveSpan`, and expect a `traceparent` header.
- That spans arrive in the backend is **unverified**: say so in the report.

Checked on 2026-12-26 with Next.js 16.5.3 and `@vercel/otel` 2.3: a listed URL received `traceparent` and an unlisted one did not.
