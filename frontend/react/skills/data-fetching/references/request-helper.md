# The request helper

*Deep dive for [`fe-react:data-fetching`](../SKILL.md). Read it when the project has no single place that adds a deadline, reads `ProblemDetails`, parses the body and throws a typed error. A project that has one keeps it; check it against the list at the end.*

Three small modules, used by server and client code alike. `budget()` is [`error-handling`](../../error-handling/SKILL.md)'s (Timeouts), and `logger` is the project's own.

```ts
// src/lib/app-error.ts
import { z } from 'zod';

type AppErrorCode = 'http' | 'timeout' | 'network' | 'contract';
type AppErrorDetails = {
  code: AppErrorCode;
  status?: number;
  correlationId?: string;
  retryAfterMs?: number;
  fieldErrors?: Record<string, string[]>;
  cause?: unknown;
};

export class AppError extends Error {
  readonly details: AppErrorDetails;

  constructor(message: string, details: AppErrorDetails) {
    super(message, { cause: details.cause });
    this.name = 'AppError';
    this.details = details;
  }
}

export function toAppError(error: unknown): AppError {
  if (error instanceof AppError) return error;
  if (error instanceof Error && error.name === 'TimeoutError')
    return new AppError('This is taking longer than expected.', { code: 'timeout', cause: error });
  if (error instanceof z.ZodError || error instanceof SyntaxError)
    return new AppError('The server sent data this page cannot read.', { code: 'contract', cause: error });
  return new AppError('Could not reach the server.', { code: 'network', cause: error });
}

export function isTransient(error: unknown): boolean {
  const { code, status = 0 } = toAppError(error).details;
  return code === 'network' || code === 'timeout' || status === 429 || status >= 500;
}
```

```ts
// src/lib/request-json.ts
import { z } from 'zod';
import { AppError, toAppError } from '@/lib/app-error';
import { budget } from '@/lib/budget';
import { logger } from '@/lib/logger';

const ProblemDetailsSchema = z.object({
  title: z.string().optional(),
  detail: z.string().optional(),
  errors: z.record(z.string(), z.array(z.string())).optional(),
});

export async function problemError(res: Response): Promise<AppError> {
  const body: unknown = await res.json().catch(() => null);
  const problem = ProblemDetailsSchema.safeParse(body).data;
  const correlationId = res.headers.get('x-correlation-id') ?? undefined;
  const retryAfterSeconds = Number(res.headers.get('retry-after'));
  logger.warn({ status: res.status, url: res.url, correlationId, detail: problem?.detail }, 'api error');
  return new AppError(problem?.title ?? 'Something went wrong.', {
    code: 'http',
    status: res.status,
    correlationId,
    retryAfterMs: retryAfterSeconds > 0 ? retryAfterSeconds * 1000 : undefined,
    fieldErrors: problem?.errors,
  });
}

type RequestOptions = RequestInit & { timeoutMs?: number };

export async function requestJson<T>(
  url: string,
  schema: z.ZodType<T>,
  { timeoutMs = 10_000, signal, ...init }: RequestOptions = {},
): Promise<T> {
  try {
    const res = await fetch(url, { ...init, signal: budget(timeoutMs, signal) });
    if (!res.ok) throw await problemError(res);
    return schema.parse(await res.json());
  } catch (error) {
    if (signal?.aborted) throw error;
    throw toAppError(error);
  }
}
```

What it guarantees, and what each guarantee prevents:

- **A deadline on every call**, joined with the caller's `signal`, on the server as well: a slow upstream otherwise holds the streamed response open.
- **A caller's abort leaves unchanged.** It is not a failure, so it is not turned into one. A missed deadline is a failure with its own message.
- **The error name is compared, not its class.** `DOMException` differs between jsdom and Node, so an `instanceof` check passes in the browser and fails in tests.
- **A drifted body is a `contract` error**, whether the JSON or the shape is wrong, and lands in the failed state.
- **The message is safe to show.** `title` and the correlation id reach the user; `detail` reaches the log only.
- **`fieldErrors`** carries the `errors` map of a 400 or 422 to the form ([`forms`](../../forms/SKILL.md)).
- **`retryAfterMs`** reads `Retry-After` in seconds. The date form is ignored, and the backoff applies.

A 401 also passes through here: [`error-handling`](../../error-handling/SKILL.md) owns the refresh, the one replay and the sign-in in place.

## Tests it needs

One per row, with a stubbed `fetch`: a parsed body; `ProblemDetails` with a correlation id and `Retry-After`; an error body that is not JSON; valid JSON of the wrong shape; a missed deadline (`timeoutMs: 5` on a request that never answers); a caller's abort; a network failure.
