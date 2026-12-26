# The WebSocket hook

*Deep dive for [`fe-react:realtime`](../SKILL.md). Read it when the client must send as well as receive: chat, presence, shared editing.*

`keepConnected` and `parseMessage` are in `SKILL.md`; the tests are in [`connection-tests.md`](connection-tests.md).

```ts
// src/features/chat/useWebSocket.ts
import { useEffect, useEffectEvent, useRef, useState } from 'react';
import type { z } from 'zod';
import { keepConnected, type ConnectionStatus } from '@/lib/keep-connected';
import { parseMessage } from '@/lib/parse-message';

const POLICY_VIOLATION = 1008;

type Handlers<T> = { schema: z.ZodType<T>; onMessage: (message: T) => void; onOpen: () => void };

export function useWebSocket<T>(url: string, { schema, onMessage, onOpen }: Handlers<T>) {
  const [status, setStatus] = useState<ConnectionStatus>('connecting');
  const [round, setRound] = useState(0);
  const socketRef = useRef<WebSocket | null>(null);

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
          const socket = new WebSocket(url);
          socketRef.current = socket;
          socket.onopen = () => {
            link.opened();
            handleOpen();
          };
          socket.onmessage = (event) => {
            if (!accepts(event.data)) link.refused();
          };
          socket.onclose = (event) => (event.code === POLICY_VIOLATION ? link.refused() : link.lost());
          return () => socket.close();
        },
      }),
    [url, round],
  );

  const reconnect = () => {
    setStatus('connecting');
    setRound((current) => current + 1);
  };

  /** Returns false when nothing was sent, so the caller can keep the message. */
  const send = (message: unknown): boolean => {
    const socket = socketRef.current;
    if (socket?.readyState !== WebSocket.OPEN) return false;
    socket.send(JSON.stringify(message));
    return true;
  };

  return { status, reconnect, send };
}
```

- **A `WebSocket` never reconnects by itself.** Every close is `lost`, except the code the server uses for "not allowed": retrying that asks the same question again.
- **`send` can fail.** Show the message as not sent and keep the text; do not clear the input until the server has acknowledged it.
- **The server checks the session and the `Origin` header on the upgrade.** The browser sends the cookie from any site and applies no CORS to a socket.
- A socket on another host needs that host in the CSP's `connect-src` ([`project-setup`](../../project-setup/SKILL.md)).
