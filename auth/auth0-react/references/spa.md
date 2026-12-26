# The Vite SPA lane: `@auth0/auth0-react`

*Deep dive for [`fe-react:auth0`](../SKILL.md). Read it for an app without a server render. The Next.js lane is [`app-router.md`](app-router.md).*

**Contents:**

- Setup
- The provider
- Private routes
- Sign in and out
- Calling the API
- Signing in again, in place
- Claims and organizations
- Tests

## Setup

`pnpm add @auth0/auth0-react`. The three values are public by design (a SPA has no secret; PKCE replaces it):

```ini
# .env.local, never committed
VITE_AUTH0_DOMAIN=yourco-dev.eu.auth0.com
VITE_AUTH0_CLIENT_ID=
VITE_AUTH0_AUDIENCE=https://api.yourco.com
```

`src/lib/env.ts` parses them at startup ([`fe-react:project-setup`](../../../frontend/react/skills/project-setup/SKILL.md)). The CSP allows the tenant in `connect-src` and `frame-src`.

## The provider

Imports come from `react-router`, and the same code runs on **8** (a new app) and **7**. A React 18 app stays on 7, because 8 needs React 19.2.

```tsx
// src/features/auth/AuthProvider.tsx
import type { ReactNode } from 'react';
import { Auth0Provider, type AppState } from '@auth0/auth0-react';
import { env } from '@/lib/env';
import { safeReturnPath } from '@/lib/return-path';
import { Auth0SignInAgain } from './Auth0SignInAgain';

type AuthProviderProps = { onSignedIn: (path: string) => void; children: ReactNode };

export function AuthProvider({ onSignedIn, children }: AuthProviderProps) {
  return (
    <Auth0Provider
      domain={env.AUTH0_DOMAIN}
      clientId={env.AUTH0_CLIENT_ID}
      authorizationParams={{
        redirect_uri: `${window.location.origin}/callback`,
        audience: env.AUTH0_AUDIENCE,
        scope: 'openid profile email offline_access',
      }}
      cacheLocation="memory"
      useRefreshTokens
      onRedirectCallback={(appState?: AppState) => onSignedIn(safeReturnPath(appState?.returnTo))}
    >
      <Auth0SignInAgain>{children}</Auth0SignInAgain>
    </Auth0Provider>
  );
}
```

```tsx
// src/main.tsx
import { StrictMode } from 'react';
import { createRoot } from 'react-dom/client';
import { RouterProvider } from 'react-router/dom';
import { AuthProvider } from '@/features/auth';
import { router } from './routes';

const root = document.getElementById('root');
if (!root) throw new Error('index.html has no #root');

createRoot(root).render(
  <StrictMode>
    <AuthProvider onSignedIn={(path) => void router.navigate(path, { replace: true })}>
      <RouterProvider router={router} />
    </AuthProvider>
  </StrictMode>,
);
```

- **`cacheLocation="memory"`**: a script injected into the page finds no stored token. A reload asks Auth0 for a new one through a hidden frame, which needs a custom domain on the app's own site; without one, browsers that block third-party cookies show the login at every reload. `localstorage` avoids that and leaves the refresh token readable by any script: choose it only with the reason written down.
- **No `if (isLoading) return <Spinner />` around the app.** `isLoading` is also true while the login window is open, so that line would unmount the page whose work the dialog protects. Only `RequireAuth` reads it, before the first entry.

## Private routes

```tsx
// src/features/auth/RequireAuth.tsx
import { useEffect, useState } from 'react';
import { useAuth0 } from '@auth0/auth0-react';
import { Outlet, useLocation } from 'react-router';
import { SignInStatus } from './SignInStatus';

/** Redirects at the first entry only. Once inside, a session that ends is the dialog's business and the page stays. */
export function RequireAuth() {
  const { isAuthenticated, isLoading, error, loginWithRedirect } = useAuth0();
  const { pathname, search } = useLocation();
  const [hasEntered, setHasEntered] = useState(false);
  if (isAuthenticated && !hasEntered) setHasEntered(true);

  const mustSignIn = !hasEntered && !isAuthenticated && !isLoading && !error;
  useEffect(() => {
    if (mustSignIn) void loginWithRedirect({ appState: { returnTo: `${pathname}${search}` } });
  }, [mustSignIn, loginWithRedirect, pathname, search]);

  return hasEntered ? <Outlet /> : <SignInStatus />;
}
```

```tsx
// src/features/auth/SignInStatus.tsx
import { useAuth0 } from '@auth0/auth0-react';

export function SignInStatus() {
  const { error, loginWithRedirect } = useAuth0();
  if (!error) return <p data-testid="SignIn.Waiting">Signing you in…</p>;

  return (
    <div role="alert">
      <p>We could not sign you in.</p>
      <button type="button" data-testid="SignIn.Retry" onClick={() => void loginWithRedirect()}>Try again</button>
    </div>
  );
}
```

In `routes.tsx`, private pages are children of `{ Component: RequireAuth, children: […] }`, and `{ path: 'callback', Component: SignInStatus }` is public.

**Not `withAuthenticationRequired`.** When a silent refresh fails, the SDK sets `isAuthenticated` to `false`. That wrapper then unmounts the page and redirects, with the unsaved form in it.

This route hides pages; it protects nothing. The API checks every call.

## Sign in and out

```tsx
// src/features/auth/AuthControls.tsx
import { useAuth0 } from '@auth0/auth0-react';
import { useLocation } from 'react-router';
import { clearUserData } from '@/lib/clear-user-data';
import { clearWorkerCaches } from '@/lib/clear-worker-caches';

export function AuthControls() {
  const { isAuthenticated, user, loginWithRedirect, logout } = useAuth0();
  const { pathname, search } = useLocation();

  const signIn = () => loginWithRedirect({ appState: { returnTo: `${pathname}${search}` } });
  const signOut = async () => {
    clearUserData();
    await clearWorkerCaches();
    await logout({ logoutParams: { returnTo: window.location.origin } });
  };

  if (!isAuthenticated) {
    return <button type="button" data-testid="Auth.SignIn" onClick={() => void signIn()}>Sign in</button>;
  }
  return (
    <>
      <span>{user?.name}</span>
      <button type="button" data-testid="Auth.SignOut" onClick={() => void signOut()}>Sign out</button>
    </>
  );
}
```

`logout` leaves the app for Auth0's `/v2/logout`, which ends the single sign-on session too. `clearWorkerCaches` exists only in an app with a service worker ([`fe-react:pwa`](../../../frontend/react/skills/installable-offline-app/SKILL.md)).

## Calling the API

```ts
// src/features/auth/use-api.ts
import { useCallback } from 'react';
import { OAuthError, useAuth0, type GetTokenSilentlyOptions } from '@auth0/auth0-react';
import type { z } from 'zod';
import { AppError, toAppError } from '@/lib/app-error';
import { env } from '@/lib/env';
import { requestJson } from '@/lib/request-json';
import { useSignInAgain } from './SignInAgain';
import { isSignedOut, withSession } from './with-session';

const SESSION_OVER = ['login_required', 'consent_required', 'invalid_grant', 'missing_refresh_token'];

function sessionError(cause?: unknown): AppError {
  return new AppError('Sign in to continue.', { code: 'http', status: 401, cause });
}

function toSessionError(error: unknown): AppError {
  return error instanceof OAuthError && SESSION_OVER.includes(error.error) ? sessionError(error) : toAppError(error);
}

type RequestOptions = RequestInit & { timeoutMs?: number };

/** Calls the app's own API with the access token, and recovers from a session that ended. */
export function useApi() {
  const { getAccessTokenSilently } = useAuth0();
  const signInAgain = useSignInAgain();

  return useCallback(
    <T,>(path: `/${string}`, schema: z.ZodType<T>, init: RequestOptions = {}): Promise<T> => {
      const getToken = async (options?: GetTokenSilentlyOptions) => {
        const token = await getAccessTokenSilently(options).catch((error: unknown) => {
          throw toSessionError(error);
        });
        if (!token) throw sessionError();
        return token;
      };

      const send = async () => {
        const headers = new Headers(init.headers);
        headers.set('Authorization', `Bearer ${await getToken()}`);
        return requestJson(`${env.API_URL}${path}`, schema, { ...init, headers });
      };

      const refresh = async () => {
        try {
          await getToken({ cacheMode: 'off' });
          return true;
        } catch (error) {
          if (isSignedOut(error)) return false;
          throw error;
        }
      };

      return withSession(send, { refresh, signInAgain });
    },
    [getAccessTokenSilently, signInAgain],
  );
}
```

```ts
const api = useApi();
const orders = useQuery({
  queryKey: ['orders'],
  queryFn: ({ signal }) => api('/orders', OrdersSchema, { signal }),
});
```

- **The time limit and the parse are in `requestJson`.** A cast (`as T`) would let a changed answer reach the page as data.
- **Many calls, one refresh.** The SDK shares one token request between callers. Do not add a second lock or store the token yourself.
- **A lost connection during the refresh is not the end of a session.** It reaches the region as a failure with a retry, and no login appears.
- **The path starts with `/`.** The token goes to the app's own API and nowhere else.

## Signing in again, in place

```tsx
// src/features/auth/Auth0SignInAgain.tsx
import { useState, type ReactNode } from 'react';
import { useAuth0 } from '@auth0/auth0-react';
import { clearUserData } from '@/lib/clear-user-data';
import { SignInAgainProvider, type SignInOutcome } from './SignInAgain';

export function Auth0SignInAgain({ children }: { children: ReactNode }) {
  const { user, loginWithPopup, loginWithRedirect, getIdTokenClaims } = useAuth0();
  const [lastUser, setLastUser] = useState(user);
  if (user && user.sub !== lastUser?.sub) setLastUser(user);

  const openSignIn = async (): Promise<SignInOutcome> => {
    const reading = getIdTokenClaims();
    await loginWithPopup({ authorizationParams: { login_hint: lastUser?.email } });

    const before = await reading;
    const now = await getIdTokenClaims();
    if (!now || now.__raw === before?.__raw) return 'not-signed-in';
    return now.sub === lastUser?.sub ? 'same-user' : 'other-user';
  };

  const startOver = () => {
    clearUserData();
    window.location.assign('/');
  };

  const goToSignInPage = () =>
    void loginWithRedirect({ appState: { returnTo: `${window.location.pathname}${window.location.search}` } });

  return (
    <SignInAgainProvider openSignIn={openSignIn} onOtherUser={startOver} onGoToSignInPage={goToSignInPage}>
      {children}
    </SignInAgainProvider>
  );
}
```

- **`loginWithPopup` does not reject.** A closed or blocked window only sets `error`, so a `try/catch` around it takes every failure for a success. The ID token before and after says what happened.
- **`lastUser` is kept**, because the SDK has already forgotten `user` when the refresh failed.

## Claims and organizations

- A custom claim is read by its full name: `user?.['https://yourco.com/tenant_id']`. An Auth0 Action adds it.
- Read permissions to hide a button, never to allow an action.
- For organizations, pass `authorizationParams: { organization: orgId }`, and `invitation` in the invitation flow, to `loginWithRedirect`. A user with several picks one first.

## Tests

`Auth0Context` is exported, so a test provides a session without mocking the SDK.

```tsx
// src/features/auth/spa.test.tsx
import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { Auth0Context, OAuthError, type Auth0ContextInterface } from '@auth0/auth0-react';
import { createMemoryRouter, RouterProvider } from 'react-router';
import { beforeEach, expect, test, vi } from 'vitest';
import { z } from 'zod';
import { Auth0SignInAgain } from './Auth0SignInAgain';
import { RequireAuth } from './RequireAuth';
import { useApi } from './use-api';

const ANA = { sub: 'auth0|ana', email: 'ana@example.com' };
const sdk = {
  loginWithRedirect: vi.fn(),
  loginWithPopup: vi.fn(),
  getIdTokenClaims: vi.fn(),
  getAccessTokenSilently: vi.fn(),
};
const SIGNED_IN = { ...sdk, user: ANA, isAuthenticated: true, isLoading: false };
const SIGNED_OUT = { ...sdk, user: undefined, isAuthenticated: false, isLoading: false };

const send = vi.fn<typeof fetch>();
const answer = vi.fn();
const unauthorized = () => Response.json({ title: 'Sign in' }, { status: 401 });

function OrdersPage() {
  const api = useApi();
  const load = () => {
    api('/orders', z.object({ count: z.number() })).then(answer, answer);
  };
  return (
    <>
      <input aria-label="Note" />
      <button type="button" onClick={load}>Load</button>
    </>
  );
}

function renderApp(first: object) {
  const router = createMemoryRouter(
    [{ Component: RequireAuth, children: [{ path: '/orders', Component: OrdersPage }] }],
    { initialEntries: ['/orders?page=2'] },
  );
  const withAuth = (auth: object) => (
    <Auth0Context.Provider value={auth as Auth0ContextInterface}>
      <Auth0SignInAgain>
        <RouterProvider router={router} />
      </Auth0SignInAgain>
    </Auth0Context.Provider>
  );
  const view = render(withAuth(first));
  return { change: (auth: object) => view.rerender(withAuth(auth)) };
}

beforeEach(() => {
  vi.resetAllMocks();
  vi.stubGlobal('fetch', send);
  sdk.getAccessTokenSilently.mockResolvedValue('token-1');
  HTMLDialogElement.prototype.showModal = function showModal() {
    this.open = true;
  };
});

test('Should_RedirectWithTheReturnPath_When_AVisitorOpensAPrivatePage', () => {
  renderApp(SIGNED_OUT);

  expect(sdk.loginWithRedirect).toHaveBeenCalledExactlyOnceWith({ appState: { returnTo: '/orders?page=2' } });
});

test('Should_NotRedirectAgain_When_TheLoginFailed', () => {
  renderApp({ ...SIGNED_OUT, error: new Error('access_denied') });

  expect(screen.getByRole('alert')).toBeInTheDocument();
  expect(sdk.loginWithRedirect).not.toHaveBeenCalled();
});

test('Should_KeepThePage_When_TheSessionEndsLater', async () => {
  const app = renderApp(SIGNED_IN);
  await userEvent.type(screen.getByLabelText('Note'), 'half a sentence');

  app.change({ ...SIGNED_OUT, isLoading: true });

  expect(screen.getByLabelText('Note')).toHaveValue('half a sentence');
  expect(sdk.loginWithRedirect).not.toHaveBeenCalled();
});

test('Should_ForceOneRefresh_When_TheApiRefusesTheToken', async () => {
  sdk.getAccessTokenSilently.mockResolvedValueOnce('token-1').mockResolvedValue('token-2');
  send.mockResolvedValueOnce(unauthorized()).mockResolvedValue(Response.json({ count: 3 }));
  renderApp(SIGNED_IN);

  await userEvent.click(screen.getByRole('button', { name: 'Load' }));

  await vi.waitFor(() => expect(answer).toHaveBeenCalledWith({ count: 3 }));
  expect(sdk.getAccessTokenSilently).toHaveBeenNthCalledWith(2, { cacheMode: 'off' });
  expect(new Headers(send.mock.lastCall?.[1]?.headers).get('authorization')).toBe('Bearer token-2');
});

test('Should_AskInPlace_When_TheSessionIsOver', async () => {
  sdk.getAccessTokenSilently.mockRejectedValueOnce(new OAuthError('login_required'));
  sdk.getAccessTokenSilently.mockRejectedValueOnce(new OAuthError('login_required'));
  sdk.getIdTokenClaims.mockResolvedValueOnce(undefined).mockResolvedValue({ __raw: 'new', sub: ANA.sub });
  send.mockResolvedValue(Response.json({ count: 3 }));
  const app = renderApp(SIGNED_IN);

  await userEvent.click(screen.getByRole('button', { name: 'Load' }));
  app.change(SIGNED_OUT);
  await userEvent.click(await screen.findByRole('button', { name: 'Sign in' }));

  await vi.waitFor(() => expect(answer).toHaveBeenCalledWith({ count: 3 }));
  expect(sdk.loginWithPopup).toHaveBeenCalledWith({ authorizationParams: { login_hint: ANA.email } });
  expect(sdk.loginWithRedirect).not.toHaveBeenCalled();
});

test('Should_SayItDidNotFinish_When_TheWindowWasClosed', async () => {
  sdk.getIdTokenClaims.mockResolvedValue({ __raw: 'old', sub: ANA.sub });
  send.mockImplementation(() => Promise.resolve(unauthorized()));
  renderApp(SIGNED_IN);

  await userEvent.click(screen.getByRole('button', { name: 'Load' }));
  await userEvent.click(await screen.findByRole('button', { name: 'Sign in' }));

  expect(await screen.findByRole('alert')).toHaveTextContent('The sign-in did not finish');
});

test('Should_ShowAFailureAndNoLogin_When_TheConnectionDrops', async () => {
  sdk.getAccessTokenSilently.mockRejectedValue(new TypeError('Failed to fetch'));
  renderApp(SIGNED_IN);

  await userEvent.click(screen.getByRole('button', { name: 'Load' }));

  await vi.waitFor(() => expect(answer.mock.lastCall?.[0]).toMatchObject({ details: { code: 'network' } }));
  expect(screen.queryByTestId('SignInAgain.Dialog')).not.toBeInTheDocument();
});
```

Checked on 2026-12-26 with `@auth0/auth0-react` 2.32 on React 19.3 with React Router 8.5, and on React 18.3 with React Router 7. The SDK's calls were stubbed; no tenant was used.
