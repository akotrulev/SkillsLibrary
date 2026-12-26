# The Next.js lane: `@auth0/nextjs-auth0`

*Deep dive for [`fe-react:auth0`](../SKILL.md). Read it for an App Router app. The Vite lane is [`spa.md`](spa.md).*

**Contents:**

- Setup
- The client
- The proxy
- Who the user is, and the API token
- A private page
- Sign in and out
- Signing in again, in place
- Tests

## Setup

`pnpm add @auth0/nextjs-auth0` (version 4). The Auth0 application is a **Regular Web Application**: the server exchanges the code with a secret. Callback URL `<app>/auth/callback`, logout URL `<app>`.

```bash
# .env.local: no name starts with NEXT_PUBLIC_, all of these stay on the server
AUTH0_SECRET=            # openssl rand -hex 32, encrypts the session cookie
APP_BASE_URL=http://localhost:3000
AUTH0_DOMAIN=your-tenant.eu.auth0.com
AUTH0_CLIENT_ID=
AUTH0_CLIENT_SECRET=
AUTH0_AUDIENCE=          # your API's identifier; without it the API gets an opaque token
```

## The client

```ts
// src/lib/auth0.ts
import 'server-only';
import { Auth0Client, filterDefaultIdTokenClaims } from '@auth0/nextjs-auth0/server';
import { env } from '@/lib/env';

export const ROLES_CLAIM = 'https://acme.com/roles';

export const auth0 = new Auth0Client({
  authorizationParameters: { scope: 'openid profile email offline_access', audience: env.AUTH0_AUDIENCE },
  enableAccessTokenEndpoint: false,
  beforeSessionSaved: (session) =>
    Promise.resolve({
      ...session,
      user: { ...filterDefaultIdTokenClaims(session.user), [ROLES_CLAIM]: session.user[ROLES_CLAIM] as unknown },
    }),
});
```

- **`offline_access` gives the session a refresh token.** Without it the session ends with the first access token.
- **The SDK drops custom claims** from `session.user`. `beforeSessionSaved` keeps the ones you name; without it a role check always answers no.
- **`enableAccessTokenEndpoint: false`** closes `/auth/access-token`, which hands the token to any script on the page. The browser never needs it in this lane.

## The proxy

An app has one `proxy.ts`, and it is [`fe-react:routing`](../../../frontend/react/skills/routing/SKILL.md)'s: its `references/proxy.md` has the whole file and the form for Auth0. Do not export `auth0.middleware` as the proxy. That mounts the login routes and leaves every page open.

An app that calls an API with the user's token adds the **silent refresh** to that form:

```ts
// src/proxy.auth.ts
import { NextResponse, type NextRequest } from 'next/server';
import { AccessTokenError } from '@auth0/nextjs-auth0/errors';
import { auth0 } from '@/lib/auth0';
import { logger } from '@/lib/logger';

/** Renews an expired token while cookies can still be written. Answers whether the user has a working session. */
export async function hasWorkingSession(request: NextRequest, authResponse: NextResponse): Promise<boolean> {
  if (!(await auth0.getSession(request))) return false;
  try {
    await auth0.getAccessToken(request, authResponse);
    return true;
  } catch (error) {
    if (error instanceof AccessTokenError) return false;
    logger.warn({ error }, 'token refresh failed');
    return true;
  }
}
```

In the form for Auth0, `gate(request, await hasWorkingSession(request, authResponse))` replaces the two lines that read the session, and stays above the loop that copies the cookies. In `gate`, the `/api` branch becomes `NextResponse.next({ request: { headers: request.headers } })`.

- **Why here.** A Server Component cannot write cookies. A token it renews is lost, and with rotation the next request sends a refresh token that was already used, which ends the session for good.
- **Auth0 out of reach is not a signed-out user.** The page renders, and the region that needs the token shows its failure with a retry.
- **Why the headers.** The SDK puts the new session into this request's cookies too. The page or handler behind the proxy reads it only when the request is passed on with them. next-intl's response does that already.

## Who the user is, and the API token

```ts
// src/features/auth/server.ts
import 'server-only';
import { cache } from 'react';
import { AccessTokenError } from '@auth0/nextjs-auth0/errors';
import { z } from 'zod';
import { AppError, toAppError } from '@/lib/app-error';
import { auth0, ROLES_CLAIM } from '@/lib/auth0';

const UserSchema = z.object({ sub: z.string(), email: z.string().optional(), [ROLES_CLAIM]: z.array(z.string()).catch([]) });

export const getCurrentUser = cache(async () => {
  const session = await auth0.getSession();
  if (!session) return null;

  const user = UserSchema.parse(session.user);
  return { id: user.sub, email: user.email, roles: user[ROLES_CLAIM] };
});

export async function getServerToken(): Promise<string> {
  try {
    const { token } = await auth0.getAccessToken();
    return token;
  } catch (error) {
    if (error instanceof AccessTokenError) {
      throw new AppError('Sign in to continue.', { code: 'http', status: 401, cause: error });
    }
    throw toAppError(error);
  }
}
```

A data function sends the token with a time limit and parses the answer; `requestJson` does both:

```ts
// src/features/orders/server.ts
import 'server-only';
import { z } from 'zod';
import { getServerToken } from '@/features/auth/server';
import { env } from '@/lib/env';
import { requestJson } from '@/lib/request-json';
import { OrderSchema } from './order.schema';

export async function getOrders() {
  const token = await getServerToken();
  return requestJson(`${env.API_URL}/orders`, z.array(OrderSchema), { headers: { authorization: `Bearer ${token}` } });
}
```

## A private page

```tsx
// src/app/admin/page.tsx
import { Suspense } from 'react';
import { redirect } from 'next/navigation';
import { AdminPanel, NotAllowed } from '@/features/admin';
import { getCurrentUser } from '@/features/auth/server';

export default function AdminPage() {
  return (
    <main>
      <h1>Administration</h1>
      <Suspense fallback={<p data-testid="Admin.Loading">Loading…</p>}>
        <AdminGate />
      </Suspense>
    </main>
  );
}

async function AdminGate() {
  const user = await getCurrentUser();
  if (!user) redirect('/auth/login?returnTo=/admin');
  if (!user.roles.includes('admin')) return <NotAllowed />;
  return <AdminPanel />;
}
```

- **The session is read inside `<Suspense>`.** With `cacheComponents` on, reading it at the top of the page fails the build. `export const instant = false` on the segment is the other way out, and then the whole page waits.
- **The proxy is not the check.** It sees that a session exists, not what the user may do. Every page, action and handler that returns private data checks again.
- **Signed in but not allowed is a sentence on the page**, not a login.

## Sign in and out

- **Links to `/auth/login` and `/auth/logout` are plain `<a href>`.** They are server routes: `<Link>` would prefetch them.
- `/auth/login?returnTo=/orders` brings the user back. The SDK refuses another origin. A return path your own code reads goes through `safeReturnPath` from [`fe-react:routing`](../../../frontend/react/skills/routing/SKILL.md).
- **Signing out clears the browser first**, then leaves with a full document load, which drops everything still in memory:

```ts
// src/lib/load-document.ts
/** Leaves the running app. The router would keep the signed-out user's data in memory. */
export function loadDocument(path: string) {
  window.location.assign(path);
}
```

```tsx
// src/features/auth/SignOutButton.tsx
'use client';
import { clearUserData } from '@/lib/clear-user-data';
import { clearWorkerCaches } from '@/lib/clear-worker-caches';
import { loadDocument } from '@/lib/load-document';

export function SignOutButton() {
  const signOut = async () => {
    clearUserData();
    await clearWorkerCaches();
    loadDocument('/auth/logout');
  };

  return <button type="button" data-testid="Auth.SignOut" onClick={() => void signOut()}>Sign out</button>;
}
```

`clearWorkerCaches` exists only in an app with a service worker ([`fe-react:pwa`](../../../frontend/react/skills/installable-offline-app/SKILL.md)). A page passes the user's name down as a prop; `useUser()` with `<Auth0Provider>` is for a client component that has no server parent to ask.

## Signing in again, in place

The SDK has no login window of its own. Three small files make one: the opener, the page it returns to, and the announcement between them.

```tsx
// src/features/auth/AppSignInAgain.tsx
'use client';
import type { ReactNode } from 'react';
import { clearUserData } from '@/lib/clear-user-data';
import { loadDocument } from '@/lib/load-document';
import { SignInAgainProvider, type SignInOutcome } from './SignInAgain';
import { openSignInWindow } from './sign-in-window';

type AppSignInAgainProps = { user: { id: string; email?: string }; children: ReactNode };

export function AppSignInAgain({ user, children }: AppSignInAgainProps) {
  const openSignIn = async (): Promise<SignInOutcome> => {
    const userId = await openSignInWindow(user.email);
    if (!userId) return 'not-signed-in';
    return userId === user.id ? 'same-user' : 'other-user';
  };

  const startOver = () => {
    clearUserData();
    loadDocument('/');
  };

  const goToSignInPage = () => {
    const returnTo = `${window.location.pathname}${window.location.search}`;
    loadDocument(`/auth/login?${new URLSearchParams({ returnTo })}`);
  };

  return (
    <SignInAgainProvider openSignIn={openSignIn} onOtherUser={startOver} onGoToSignInPage={goToSignInPage}>
      {children}
    </SignInAgainProvider>
  );
}
```

```ts
// src/features/auth/sign-in-window.ts
const CHANNEL = 'session';

/** Opens the login in its own window. Answers the id of whoever signed in, or `null` when the window was blocked. */
export function openSignInWindow(email = ''): Promise<string | null> {
  const query = new URLSearchParams({ returnTo: '/signed-in', login_hint: email });
  const opened = window.open(`/auth/login?${query}`, 'sign-in', 'popup,width=480,height=720');
  if (!opened) return Promise.resolve(null);

  return new Promise((resolve) => {
    const channel = new BroadcastChannel(CHANNEL);
    channel.onmessage = ({ data }: MessageEvent<{ userId: string }>) => {
      channel.close();
      resolve(data.userId);
    };
  });
}

export function announceSignIn(userId: string) {
  const channel = new BroadcastChannel(CHANNEL);
  channel.postMessage({ userId });
  channel.close();
}
```

```tsx
// src/features/auth/SignedIn.tsx
'use client';
import { useEffect } from 'react';
import { announceSignIn } from './sign-in-window';

export function SignedIn({ userId }: { userId: string }) {
  useEffect(() => {
    announceSignIn(userId);
    window.close();
  }, [userId]);

  return <p>You are signed in. You can close this window.</p>;
}
```

`src/app/signed-in/page.tsx` renders `<SignedIn userId={user.id} />` behind the same gate as any private page. `AppSignInAgain` wraps the private layout, inside the `<Suspense>` that reads the user.

- **A closed window sends no message**, so the dialog stays open and its button opens the window again. `popup.closed` is not asked: a login page may cut that connection and look closed at once.
- **A message carries an id, never a token.** Any script on the origin can listen.

A client component then has both answers it can get:

```ts
// src/features/auth/use-session-request.ts
'use client';
import { useCallback } from 'react';
import { useSignInAgain } from './SignInAgain';
import { withSession } from './with-session';

/** For `/api` calls. The proxy already tried the silent refresh, so a 401 goes straight to the dialog. */
export function useSessionRequest() {
  const signInAgain = useSignInAgain();
  return useCallback(
    <T,>(send: () => Promise<T>) => withSession(send, { refresh: () => Promise.resolve(false), signInAgain }),
    [signInAgain],
  );
}
```

```ts
let result = await cancelOrder(input);
if (!result.ok && result.code === 'signed-out') {
  await signInAgain();
  result = await cancelOrder(input);
}
```

The second form is for a Server Action, which returns `signed-out` instead of throwing ([`fe-react:data-fetching`](../../../frontend/react/skills/data-fetching/SKILL.md)).

## Tests

```ts
// src/features/auth/sign-in-window.test.ts
import { afterEach, expect, test, vi } from 'vitest';
import { announceSignIn, openSignInWindow } from './sign-in-window';

afterEach(() => vi.restoreAllMocks());

test('Should_AnswerWhoSignedIn_When_TheWindowComesBack', async () => {
  const open = vi.spyOn(window, 'open').mockReturnValue(window);

  const answer = openSignInWindow('ana@example.com');
  announceSignIn('auth0|ana');

  await expect(answer).resolves.toBe('auth0|ana');
  expect(open.mock.lastCall?.[0]).toBe('/auth/login?returnTo=%2Fsigned-in&login_hint=ana%40example.com');
});

test('Should_AnswerNull_When_TheWindowIsBlocked', async () => {
  vi.spyOn(window, 'open').mockReturnValue(null);

  await expect(openSignInWindow()).resolves.toBeNull();
});
```

```ts
// src/proxy.auth.test.ts
import { NextRequest, NextResponse } from 'next/server';
import { AccessTokenError } from '@auth0/nextjs-auth0/errors';
import { beforeEach, expect, test, vi } from 'vitest';
import { hasWorkingSession } from './proxy.auth';

const auth0 = vi.hoisted(() => ({ getSession: vi.fn(), getAccessToken: vi.fn() }));
vi.mock('@/lib/auth0', () => ({ auth0 }));

const ask = () => hasWorkingSession(new NextRequest('https://app.example/orders'), NextResponse.next());

beforeEach(() => {
  auth0.getSession.mockResolvedValue({ user: { sub: 'auth0|ana' } });
});

test('Should_AnswerYes_When_TheTokenIsFreshOrRenewed', async () => {
  auth0.getAccessToken.mockResolvedValue({ token: 'abc' });

  await expect(ask()).resolves.toBe(true);
});

test('Should_AnswerNo_When_TheRefreshIsRefused', async () => {
  auth0.getAccessToken.mockRejectedValue(new AccessTokenError('failed_to_refresh_token', 'refused'));

  await expect(ask()).resolves.toBe(false);
});

test('Should_KeepTheSession_When_Auth0CannotBeReached', async () => {
  auth0.getAccessToken.mockRejectedValue(new TypeError('fetch failed'));

  await expect(ask()).resolves.toBe(true);
});

test('Should_AnswerNo_When_ThereIsNoSession', async () => {
  auth0.getSession.mockResolvedValue(null);

  await expect(ask()).resolves.toBe(false);
});
```

Checked on 2026-12-26 with Next.js 16.5.3 (`cacheComponents` on) and `@auth0/nextjs-auth0` 4.35. No tenant was used.
