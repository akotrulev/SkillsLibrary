# Tests for the connection loop and its hooks

*Deep dive for [`fe-react:realtime`](../SKILL.md). Read it when you add `useSSE` or `useWebSocket`, or change the retry.*

Vitest with jsdom. The fakes stand in for the browser's classes, which jsdom does not have or opens for real.

```ts
// src/lib/keep-connected.test.ts
import { afterEach, beforeEach, expect, test, vi } from 'vitest';
import { keepConnected, retryDelay, type ConnectionStatus } from './keep-connected';

type Open = Parameters<typeof keepConnected>[0]['open'];
type Link = Parameters<Open>[0];

const LONGEST_DELAY_MS = 30_000;

function start() {
  const links: Link[] = [];
  const statuses: ConnectionStatus[] = [];
  const close = vi.fn();
  const open = vi.fn((link: Link) => {
    links.push(link);
    return close;
  });
  const stop = keepConnected({ open, onStatus: (status) => statuses.push(status) });
  const loseInARow = (times: number) =>
    Array.from({ length: times }).forEach(() => {
      links.at(-1)?.lost();
      vi.advanceTimersByTime(LONGEST_DELAY_MS);
    });
  return { links, statuses, close, open, stop, loseInARow };
}

beforeEach(() => { vi.useFakeTimers(); });
afterEach(() => { vi.useRealTimers(); });

test('Should_OpenAgain_When_TheChannelIsLost', () => {
  const { open, statuses, loseInARow } = start();

  loseInARow(1);

  expect(open).toHaveBeenCalledTimes(2);
  expect(statuses).toEqual(['reconnecting']);
});

test('Should_NotOpenAgain_When_StoppedWithARetryPending', () => {
  const { links, open, stop } = start();
  links[0]?.lost();

  stop();
  vi.advanceTimersByTime(LONGEST_DELAY_MS);

  expect(open).toHaveBeenCalledTimes(1);
  expect(vi.getTimerCount()).toBe(0);
});

test('Should_NotRetry_When_AConnectingChannelIsLostAfterTheStop', () => {
  const { links, open, stop, close } = start();

  stop();
  links[0]?.lost();
  vi.advanceTimersByTime(LONGEST_DELAY_MS);

  expect(close).toHaveBeenCalledTimes(1);
  expect(open).toHaveBeenCalledTimes(1);
});

test('Should_GiveUp_When_NineOpensInARowFail', () => {
  const { open, statuses, loseInARow } = start();

  loseInARow(12);

  expect(open).toHaveBeenCalledTimes(9);
  expect(statuses.at(-1)).toBe('closed');
});

test('Should_CountFromZero_When_TheChannelOpenedInBetween', () => {
  const { links, open, loseInARow } = start();
  loseInARow(8);
  links.at(-1)?.opened();

  loseInARow(1);

  expect(open).toHaveBeenCalledTimes(10);
});

test('Should_CloseWithoutARetry_When_TheServerRefuses', () => {
  const { links, open, statuses, close } = start();

  links[0]?.refused();
  vi.advanceTimersByTime(LONGEST_DELAY_MS);

  expect(close).toHaveBeenCalledTimes(1);
  expect(open).toHaveBeenCalledTimes(1);
  expect(statuses).toEqual(['closed']);
});

test('Should_StaySilent_When_RefusedAfterTheStop', () => {
  const { links, statuses, stop } = start();

  stop();
  links[0]?.refused();

  expect(statuses).toEqual([]);
});

test('Should_WaitForTheBrowser_When_TheChannelIsOnlyInterrupted', () => {
  const { links, open, statuses } = start();

  links[0]?.interrupted();
  vi.advanceTimersByTime(LONGEST_DELAY_MS);

  expect(open).toHaveBeenCalledTimes(1);
  expect(statuses).toEqual(['reconnecting']);
});

test.each([
  { attempt: 0, random: 0, expected: 500 },
  { attempt: 0, random: 1, expected: 1_000 },
  { attempt: 3, random: 0.5, expected: 6_000 },
  { attempt: 9, random: 1, expected: 30_000 },
])('Should_Wait$expected_When_Attempt$attemptDraws$random', ({ attempt, random, expected }) => {
  expect(retryDelay(attempt, () => random)).toBe(expected);
});
```

```ts
// src/lib/parse-message.test.ts
import { expect, test, vi } from 'vitest';
import { z } from 'zod';
import { parseMessage } from './parse-message';

vi.mock('@/lib/logger', () => ({ logger: { warn: vi.fn() } }));

const TickSchema = z.object({ value: z.number() });

test('Should_ReturnTheMessage_When_ItMatchesTheSchema', () => {
  expect(parseMessage(TickSchema, '{"value":10.5}')).toEqual({ value: 10.5 });
});

test.each(['{"value":"10.5"}', 'not json', '', null])('Should_ReturnUndefined_When_TheMessageIs%j', (raw) => {
  expect(parseMessage(TickSchema, raw)).toBeUndefined();
});
```

```tsx
// src/features/prices/useSSE.test.ts
import { act, renderHook } from '@testing-library/react';
import { afterEach, beforeEach, expect, test, vi } from 'vitest';
import { z } from 'zod';
import { useSSE } from './useSSE';

vi.mock('@/lib/logger', () => ({ logger: { warn: vi.fn() } }));

class FakeEventSource {
  static readonly CONNECTING = 0;
  static readonly OPEN = 1;
  static readonly CLOSED = 2;
  static readonly opened: FakeEventSource[] = [];
  readyState = FakeEventSource.CONNECTING;
  onopen = () => {};
  onerror = () => {};
  onmessage: (event: { data: string }) => void = () => {};
  readonly close = vi.fn(() => { this.readyState = FakeEventSource.CLOSED; });
  readonly url: string;

  constructor(url: string) {
    this.url = url;
    FakeEventSource.opened.push(this);
  }

  fail(readyState: number) {
    this.readyState = readyState;
    this.onerror();
  }
}

const TickSchema = z.object({ value: z.number() });
type Tick = z.infer<typeof TickSchema>;

function renderChannel() {
  const onOpen = vi.fn();
  const first = vi.fn<(tick: Tick) => void>();
  const view = renderHook(
    ({ onMessage }) => useSSE('/api/prices', { schema: TickSchema, onMessage, onOpen }),
    { initialProps: { onMessage: first } },
  );
  return { ...view, onOpen, first };
}

const source = (index: number) => FakeEventSource.opened[index] ?? expect.fail(`No EventSource number ${index} was opened`);

beforeEach(() => {
  vi.useFakeTimers();
  vi.stubGlobal('EventSource', FakeEventSource);
  FakeEventSource.opened.length = 0;
});
afterEach(() => {
  vi.useRealTimers();
  vi.unstubAllGlobals();
});

test('Should_Resync_When_TheChannelOpens', () => {
  const { result, onOpen } = renderChannel();

  act(() => source(0).onopen());

  expect(result.current.status).toBe('open');
  expect(onOpen).toHaveBeenCalledTimes(1);
});

test('Should_ReportReconnecting_When_TheBrowserRetriesByItself', () => {
  const { result } = renderChannel();

  act(() => source(0).fail(FakeEventSource.CONNECTING));

  expect(result.current.status).toBe('reconnecting');
  expect(FakeEventSource.opened).toHaveLength(1);
});

test('Should_OpenANewSource_When_TheBrowserGaveUp', () => {
  const { result } = renderChannel();

  act(() => source(0).fail(FakeEventSource.CLOSED));
  act(() => { vi.advanceTimersByTime(1_000); });

  expect(result.current.status).toBe('reconnecting');
  expect(FakeEventSource.opened).toHaveLength(2);
});

test('Should_CallTheLatestHandler_When_ItChangedAfterTheOpen', () => {
  const { rerender, first } = renderChannel();
  const second = vi.fn<(tick: Tick) => void>();
  rerender({ onMessage: second });

  act(() => source(0).onmessage({ data: '{"value":10.5}' }));

  expect(second).toHaveBeenCalledWith({ value: 10.5 });
  expect(first).not.toHaveBeenCalled();
  expect(FakeEventSource.opened).toHaveLength(1);
});

test('Should_CloseTheChannel_When_AMessageDoesNotMatchTheSchema', () => {
  const { result, first } = renderChannel();

  act(() => source(0).onmessage({ data: '{"value":"10.5"}' }));

  expect(result.current.status).toBe('closed');
  expect(source(0).close).toHaveBeenCalled();
  expect(first).not.toHaveBeenCalled();
});

test('Should_StartOver_When_TheUserReconnects', () => {
  const { result } = renderChannel();
  act(() => source(0).onmessage({ data: 'not json' }));

  act(() => result.current.reconnect());

  expect(result.current.status).toBe('connecting');
  expect(FakeEventSource.opened).toHaveLength(2);
});

test('Should_CloseAndNotComeBack_When_UnmountedDuringARetry', () => {
  const { unmount } = renderChannel();
  act(() => source(0).fail(FakeEventSource.CLOSED));

  unmount();
  vi.advanceTimersByTime(30_000);

  expect(FakeEventSource.opened).toHaveLength(1);
});
```

`useWebSocket`, through a fake socket whose `onclose` receives the close code:

```tsx
// src/features/chat/useWebSocket.test.ts
import { act, renderHook } from '@testing-library/react';
import { afterEach, beforeEach, expect, test, vi } from 'vitest';
import { z } from 'zod';
import { useWebSocket } from './useWebSocket';

vi.mock('@/lib/logger', () => ({ logger: { warn: vi.fn() } }));

class FakeWebSocket {
  static readonly CONNECTING = 0;
  static readonly OPEN = 1;
  static readonly opened: FakeWebSocket[] = [];
  readyState = FakeWebSocket.CONNECTING;
  onopen = () => {};
  onmessage: (event: { data: string }) => void = () => {};
  onclose: (event: { code: number }) => void = () => {};
  readonly send = vi.fn();
  readonly close = vi.fn();

  constructor() {
    FakeWebSocket.opened.push(this);
  }
}

const MessageSchema = z.object({ text: z.string() });

function renderChat() {
  const onMessage = vi.fn();
  const onOpen = vi.fn();
  const view = renderHook(() => useWebSocket('wss://app.example/chat', { schema: MessageSchema, onMessage, onOpen }));
  return { ...view, onMessage, onOpen };
}

const socket = (index: number) => FakeWebSocket.opened[index] ?? expect.fail(`No WebSocket number ${index} was opened`);

beforeEach(() => {
  vi.useFakeTimers();
  vi.stubGlobal('WebSocket', FakeWebSocket);
  FakeWebSocket.opened.length = 0;
});
afterEach(() => {
  vi.useRealTimers();
  vi.unstubAllGlobals();
});

test('Should_StopForGood_When_TheServerSaysNotAllowed', () => {
  const { result } = renderChat();

  act(() => socket(0).onclose({ code: 1008 }));
  act(() => { vi.advanceTimersByTime(30_000); });

  expect(result.current.status).toBe('closed');
  expect(FakeWebSocket.opened).toHaveLength(1);
});

test('Should_ReturnFalse_When_TheSocketIsNotOpen', () => {
  const { result } = renderChat();

  expect(result.current.send({ text: 'hello' })).toBe(false);
  expect(socket(0).send).not.toHaveBeenCalled();
});

test('Should_SendJson_When_TheSocketIsOpen', () => {
  const { result } = renderChat();
  socket(0).readyState = FakeWebSocket.OPEN;

  expect(result.current.send({ text: 'hello' })).toBe(true);
  expect(socket(0).send).toHaveBeenCalledWith('{"text":"hello"}');
});

test('Should_ReconnectAndResync_When_TheConnectionDrops', () => {
  const { result, onOpen } = renderChat();
  act(() => socket(0).onopen());

  act(() => socket(0).onclose({ code: 1006 }));
  act(() => { vi.advanceTimersByTime(1_000); });
  act(() => socket(1).onopen());

  expect(result.current.status).toBe('open');
  expect(onOpen).toHaveBeenCalledTimes(2);
});

test('Should_PassTheMessageOn_When_ItMatchesTheSchema', () => {
  const { onMessage } = renderChat();

  act(() => socket(0).onmessage({ data: '{"text":"hi"}' }));

  expect(onMessage).toHaveBeenCalledWith({ text: 'hi' });
});

test('Should_CloseTheSocket_When_AMessageDoesNotMatchTheSchema', () => {
  const { result } = renderChat();

  act(() => socket(0).onmessage({ data: '{"body":"hi"}' }));

  expect(result.current.status).toBe('closed');
  expect(socket(0).close).toHaveBeenCalled();
});

test('Should_NotOpenAgain_When_ClosedAfterTheUnmount', () => {
  const { unmount } = renderChat();

  unmount();
  socket(0).onclose({ code: 1006 });
  vi.advanceTimersByTime(30_000);

  expect(FakeWebSocket.opened).toHaveLength(1);
});
```
