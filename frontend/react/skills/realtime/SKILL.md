---
name: realtime
description: Use when a React surface needs live server-pushed data (SSE, WebSocket with reconnect) or a streamed AI chat. Triggers "push updates to the UI". Not for request/response fetching (data-fetching).
disable-model-invocation: true
---

# React — Realtime (live / push lane)

Owns the **live/push transport lane**: data arrives at the component *without it asking*. The **request/response lane** — the component asks, the server answers once — is [`data-fetching`](../data-fetching/SKILL.md)'s.

## Transport routing — which lane am I in?

| Signal | Lane | Skill |
|---|---|---|
| Dashboard tile updates itself; ticker; chat; presence; progress; notifications | live/push | **realtime** (here) |
| Load a list/detail; submit a form; paginate; search | request/response | [`data-fetching`](../data-fetching/SKILL.md) |
| Slow query streamed below a shell (`<Suspense>`) | request/response | [`data-fetching`](../data-fetching/SKILL.md) |
| Third-party feed over WebSocket/SSE | live/push | **realtime** (here) |

Most live surfaces do **both**: the server reads a snapshot, then the live channel takes over ("The snapshot, then the live channel" below).

## Live data is always a Client Component

There is no server-push equivalent of Blazor's circuit here: a **Server Component renders once and is done** — it holds no open channel. Every live surface is a **`'use client'` island** that opens the channel (`EventSource` / `WebSocket`) in an effect and tears it down on unmount. The RSC parent fetches the initial snapshot and passes it as a prop; the client island subscribes for updates. Keep the island small: only the live-updating subtree is client.

**Choose the channel:**

| Need | Channel |
|---|---|
| Server → client only (dashboards, tickers, notifications, progress) | **SSE**: plain HTTP, no extra infrastructure, and the browser retries a dropped connection |
| Bidirectional (chat between people, collaborative editing, games, client→server signalling) | **WebSocket** |
| An answer that a model streams (AI chat) | neither: one request with a streamed response. **Read [`references/ai-chat.md`](references/ai-chat.md)**; the rest of this skill does not apply |
| A managed realtime backend already in play (Pusher, Ably, Supabase Realtime, socket.io) | its SDK — same client-island + cleanup rules apply |

Default to **SSE** for one-directional push — it's the lightest thing that works and survives proxies. Reach for WebSocket only when the client must send too.

## One connection loop for both channels

Neither channel reconnects well enough alone, so one plain function owns the retry, the give-up and the teardown. A hook only says how to open its channel.

```ts
// src/lib/keep-connected.ts
export type ConnectionStatus = 'connecting' | 'open' | 'reconnecting' | 'closed';

type Link = { opened: () => void; interrupted: () => void; lost: () => void; refused: () => void };
type Connection = {
  open: (link: Link) => () => void;
  onStatus: (status: ConnectionStatus) => void;
};

const BASE_DELAY_MS = 1_000;
const MAX_DELAY_MS = 30_000;
const MAX_ATTEMPTS = 8;

/** Half fixed, half random, so clients dropped by one restart do not all come back at once. */
export function retryDelay(attempt: number, random: () => number = Math.random): number {
  const ceiling = Math.min(BASE_DELAY_MS * 2 ** attempt, MAX_DELAY_MS);
  return ceiling / 2 + random() * (ceiling / 2);
}

/** Keeps a channel open until the returned function is called. Calling it also cancels a pending retry. */
export function keepConnected({ open, onStatus }: Connection): () => void {
  let isStopped = false;
  let attempt = 0;
  let timer: ReturnType<typeof setTimeout> | undefined;
  let close = () => {};

  const stop = () => {
    isStopped = true;
    clearTimeout(timer);
    close();
  };

  const giveUp = () => {
    if (isStopped) return;
    stop();
    onStatus('closed');
  };

  const retry = () => {
    if (isStopped) return;
    if (attempt === MAX_ATTEMPTS) return giveUp();
    onStatus('reconnecting');
    timer = setTimeout(connect, retryDelay(attempt));
    attempt += 1;
  };

  const connect = () => {
    if (isStopped) return;
    close = open({
      opened: () => {
        attempt = 0;
        onStatus('open');
      },
      interrupted: () => onStatus('reconnecting'),
      lost: retry,
      refused: giveUp,
    });
  };

  connect();
  return stop;
}
```

`stop` clears the timer **and** sets the flag that `connect` and `retry` read. A socket closed while it is still connecting reports `lost` after the unmount, and without the flag that schedules a new one.

```ts
// src/lib/parse-message.ts
import type { z } from 'zod';
import { logger } from '@/lib/logger';

/** Returns undefined for a message that is not JSON or does not match the schema. */
export function parseMessage<T>(schema: z.ZodType<T>, raw: unknown): T | undefined {
  try {
    return schema.parse(JSON.parse(String(raw)));
  } catch (error) {
    logger.warn({ error }, 'live message does not match its schema');
    return undefined;
  }
}
```

## SSE — server → client push

### The server (App Router route handler)

```ts
// src/app/api/prices/route.ts
import { z } from 'zod';
import { getCurrentUser } from '@/features/auth/server';
import { subscribeToPrices } from '@/features/prices/server';

const SymbolSchema = z.string().regex(/^[A-Z]{1,6}$/);
const HEARTBEAT_MS = 15_000;

export async function GET(request: Request) {
  const user = await getCurrentUser();
  if (!user) return Response.json({ title: 'Sign in to continue', status: 401 }, { status: 401 });

  const symbol = SymbolSchema.safeParse(new URL(request.url).searchParams.get('symbol'));
  if (!symbol.success) return Response.json({ title: 'Unknown symbol', status: 400 }, { status: 400 });

  const encoder = new TextEncoder();
  const stream = new ReadableStream<Uint8Array>({
    start(controller) {
      const write = (text: string) => controller.enqueue(encoder.encode(text));
      const unsubscribe = subscribeToPrices(symbol.data, (tick) => write(`data: ${JSON.stringify(tick)}\n\n`));
      const heartbeat = setInterval(() => write(': keep-alive\n\n'), HEARTBEAT_MS);
      const end = () => {
        clearInterval(heartbeat);
        unsubscribe();
        controller.close();
      };
      request.signal.addEventListener('abort', end, { once: true });
    },
  });

  return new Response(stream, { headers: { 'content-type': 'text/event-stream', 'cache-control': 'no-store' } });
}
```

Reading the session makes the handler run per request, so it needs no `dynamic` export, which `cacheComponents` rejects. The heartbeat keeps a proxy from closing a quiet stream.

### What `EventSource` retries, and what it does not

| What happened | `readyState` in `onerror` | The browser |
|---|---|---|
| The network dropped, or the server ended the stream | `CONNECTING` | retries by itself after a few seconds. `retry:` in the stream sets the delay; a growing one is allowed, not promised |
| Any status but 200 (a 502 during a deploy, a 401), or a wrong content type | `CLOSED` | **never retries**, and does not tell you the status |

So the hook reports the first as `interrupted` and reopens after the second. Messages sent in between are lost either way: the browser sends `Last-Event-ID` only on its own retry, only if the server sent `id:` lines, and the server must keep a history to replay from.

### The client hook

```ts
// src/features/prices/useSSE.ts
import { useEffect, useEffectEvent, useState } from 'react';
import type { z } from 'zod';
import { keepConnected, type ConnectionStatus } from '@/lib/keep-connected';
import { parseMessage } from '@/lib/parse-message';

type Handlers<T> = { schema: z.ZodType<T>; onMessage: (message: T) => void; onOpen: () => void };

export function useSSE<T>(url: string, { schema, onMessage, onOpen }: Handlers<T>) {
  const [status, setStatus] = useState<ConnectionStatus>('connecting');
  const [round, setRound] = useState(0);

  const handleOpen = useEffectEvent(() => onOpen());
  const accepts = useEffectEvent((raw: unknown) => {
    const message = parseMessage(schema, raw);
    if (message === undefined) return false;
    onMessage(message);
    return true;
  });

  useEffect(
    () =>
      keepConnected({
        onStatus: setStatus,
        open: (link) => {
          const source = new EventSource(url);
          source.onopen = () => {
            link.opened();
            handleOpen();
          };
          source.onmessage = (event) => {
            if (!accepts(event.data)) link.refused();
          };
          source.onerror = () => (source.readyState === EventSource.CLOSED ? link.lost() : link.interrupted());
          return () => source.close();
        },
      }),
    [url, round],
  );

  const reconnect = () => {
    setStatus('connecting');
    setRound((current) => current + 1);
  };

  return { status, reconnect };
}
```

- **`onOpen` runs on every open, the first included**, and refetches the snapshot. What was sent while no channel was open is gone: between the server's snapshot and the first open, during a drop, and while `cacheComponents` kept the route hidden.
- **A message that does not match the schema closes the channel.** An old tab after a deploy cannot read the new format, and dropping messages in silence shows a wrong number as live.
- **`useEffectEvent` reads the latest handlers without reopening the channel** (React 19.2). On React 18 keep them in a ref that an effect writes, never the render: `const latest = useRef(handlers); useLayoutEffect(() => { latest.current = handlers; });`
- **A new `url` is a new channel.** Give the island `key={symbol}`, so its status starts again too.
- **Auth:** the browser sends a same-origin cookie by itself. `EventSource` cannot set a header, so a stream that needs a bearer token goes through a route handler that adds it on the server.

## The snapshot, then the live channel

The server renders the current value, the island keeps it current. TanStack Query holds the one copy: a message patches the cache, a new connection invalidates it.

```tsx
// src/features/prices/PriceTicker.tsx
'use client';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { ConnectionBadge } from '@/components/ConnectionBadge';
import { PriceSchema, pricesQueries } from './prices.queries';
import { useSSE } from './useSSE';

export function PriceTicker({ symbol }: { symbol: string }) {
  const queryClient = useQueryClient();
  const latest = pricesQueries.latest(symbol);
  const { data: price, isError } = useQuery(latest);

  const { status, reconnect } = useSSE(`/api/prices?${new URLSearchParams({ symbol })}`, {
    schema: PriceSchema,
    onMessage: (tick) =>
      queryClient.setQueryData(latest.queryKey, (held) => (held && held.version >= tick.version ? held : tick)),
    onOpen: () => void queryClient.invalidateQueries({ queryKey: latest.queryKey }),
  });

  if (!price && isError) return <p data-testid="Ticker.Error">The price could not be loaded.</p>;
  if (!price) return <p data-testid="Ticker.Loading">Loading the price…</p>;

  return (
    <div>
      <span data-testid="Ticker.Price">{price.value}</span>
      <ConnectionBadge status={status} onReconnect={reconnect} />
    </div>
  );
}
```

```tsx
// src/components/ConnectionBadge.tsx
import type { ConnectionStatus } from '@/lib/keep-connected';

const MESSAGES: Record<ConnectionStatus, string> = {
  connecting: 'Connecting…',
  open: 'Live',
  reconnecting: 'Reconnecting. Values may be out of date.',
  closed: 'Live updates stopped. Values may be out of date.',
};

export function ConnectionBadge({ status, onReconnect }: { status: ConnectionStatus; onReconnect: () => void }) {
  return (
    <div>
      <span role="status" data-testid="Connection.Status">{MESSAGES[status]}</span>
      {status === 'closed' && (
        <button type="button" onClick={onReconnect} data-testid="Connection.ReconnectButton">Reconnect</button>
      )}
    </div>
  );
}
```

- The page prefetches `pricesQueries.latest(symbol)` and hydrates it, so the first paint has the price ([`data-fetching`](../data-fetching/SKILL.md) has the recipe).
- **`version` settles a repeated or late message**: the newer value wins. A list feed drops repeats by message id.
- **A signal instead of a value** ("order 42 changed") only invalidates: no `setQueryData`.
- **Without TanStack Query** keep nothing in the client: on a message call `router.refresh()`, at most once a second, and let the Server Component read again.
- **On a hot feed** hold the last message and write it once per animation frame, not once per message.

## WebSocket — bidirectional

`useWebSocket` is the same hook over the same loop, plus a `send` that says whether anything was sent. **Read [`references/websocket.md`](references/websocket.md) when the client must send too**: the hook, what its server checks, and what to do with a message that was not sent.

- **A `WebSocket` never reconnects by itself.** Every close is `lost`, except the code the server uses for "not allowed": retrying that asks the same question again.
- **`send` can fail.** Show the message as not sent and keep the text.

The tests of the loop and both hooks are in [`references/connection-tests.md`](references/connection-tests.md). Read it when you add one of the hooks or change the retry.

## Scale-out

SSE and WebSocket connections are **stateful and pinned to one server instance**, so behind a load balancer you need **sticky sessions** *and* a **pub/sub backplane** (Redis, NATS, a managed realtime service) so an event produced on instance A reaches a client connected to instance B. On serverless/edge hosts, long-lived connections may be time-boxed or unsupported — use a managed realtime provider (Pusher/Ably/Supabase) there rather than a raw route-handler stream.

## Rules

The general standards (cleanup, server data owned by the query cache, test ids) are the fe-react rule files `react.md` and `react-data.md`. Read the project's copies in `.claude/rules/fe-react/`, or the plugin's in `frontend/react/skills/rules/` when the project has not installed them (`/fe-react:rules` does). These are the live-data ones:

- **Open every live feature with the transport routing decision**: push → here; pull → [`data-fetching`](../data-fetching/SKILL.md).
- **Default to SSE** for one-directional push; WebSocket only when the client must send.
- **Live data is a small `'use client'` island.** The channel opens in an effect, and its cleanup closes it, clears the retry timer and stops the loop. *blocker*
- **Resync on every open.** A channel that comes back without a refetch shows old data as live. *major*
- **Parse every message with a schema.** *major*
- **No ref is written during render**: `useEffectEvent`, or an effect on React 18. *major*
- **The status is always visible**, and `closed` offers a way back ([`error-handling`](../error-handling/SKILL.md) owns how the region looks meanwhile). *major*
- **The query cache holds the one copy**; the channel patches or invalidates it. *major*
- **A serverless or edge host that limits connection time** needs a managed provider, not a route-handler stream.
- **Every live element carries a `data-testid`** per [`test-ids`](../test-ids/SKILL.md), the connection status included.

## Validation

Done when every line holds. What a test cannot reach is reported as unverified, not looked at in a browser.

- The project's build and typecheck pass.
- The loop's tests: a pending retry dies with the unmount, a socket closed while connecting does not come back, the delay grows and is capped, the loop gives up and can be restarted.
- The hook's tests: every open refetches, a drifted message closes the channel, a new handler does not reopen it, unmounting closes it.
- The route handler's tests: 401 without a session, 400 for a bad parameter, and an aborted request unsubscribes.
- Reported as unverified unless an environment covers it: an event produced on one instance reaching a client of another, and the proxy's idle timeout.
