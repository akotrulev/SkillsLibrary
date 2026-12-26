# The one `proxy.ts`: locale, session, redirect

The whole file, the variants for an auth SDK and for an app without locales, the return-path check, and their tests. An app has one `proxy.ts`; the locale library, the auth SDK and the CSP nonce ([`project-setup`](../../project-setup/SKILL.md)) all plug into this one.

**Contents:**

- The file
- With an auth SDK
- The return path
- Tests

## The file

It sits beside `app/`, so in `src/` when the app has one.

```ts
// src/proxy.ts
import createLocaleProxy from 'next-intl/middleware';
import { NextResponse, type NextRequest } from 'next/server';
import { routing } from '@/i18n/routing';

const PUBLIC_PATHS = ['/', '/sign-in', '/pricing', '/api/webhooks', '/api/client-reports'];

const handleLocale = createLocaleProxy(routing);

export function proxy(request: NextRequest): NextResponse {
  return gate(request, request.cookies.has('session'));
}

function gate(request: NextRequest, isSignedIn: boolean): NextResponse {
  const { pathname, search } = request.nextUrl;
  const isApi = pathname.startsWith('/api/');

  const response = isApi ? NextResponse.next({ request: { headers: request.headers } }) : handleLocale(request);
  const isLocaleRedirect = response.headers.has('location');
  if (isLocaleRedirect || isSignedIn || isPublic(pathname) || isServerAction(request)) return response;

  if (isApi) {
    return NextResponse.json({ title: 'Sign in to continue', status: 401 }, { status: 401 });
  }

  const signIn = new URL('/sign-in', request.url);
  signIn.searchParams.set('returnTo', `${pathname}${search}`);
  return NextResponse.redirect(signIn);
}

function isPublic(pathname: string): boolean {
  const [, first = ''] = pathname.split('/');
  const hasLocale = routing.locales.some((locale) => locale === first);
  const path = hasLocale ? pathname.slice(first.length + 1) || '/' : pathname;
  return PUBLIC_PATHS.some((entry) => path === entry || (entry !== '/' && path.startsWith(`${entry}/`)));
}

/** An action authenticates itself and returns a typed result; a redirect here would lose the form's values. */
function isServerAction(request: NextRequest): boolean {
  return request.method === 'POST' && request.headers.has('next-action');
}

export const config = {
  matcher: ['/((?!_next/static|_next/image|favicon.ico|robots.txt|sitemap.xml|manifest.webmanifest).*)'],
};
```

- **Everything is private unless it is listed.** A new route that nobody listed asks for a sign-in; with a list of private paths it would be open.
- **The locale answers first.** `/orders` becomes `/en/orders` before the session is read, so the return path already carries the locale.
- **`/api` skips the locale and answers 401 in JSON.** A redirect reaches `fetch` as the sign-in page with a 200.
- **`/api` passes the request's headers on**, so a handler reads what the proxy changed in them, such as a renewed session cookie. next-intl's response does that already.
- **`/api/client-reports` is public** because an error on the sign-in page must arrive too ([`error-handling`](../../error-handling/SKILL.md), its `error-reporting.md`). Drop it in an app without that endpoint.
- **The matcher is a constant.** Next reads it at build time and ignores a value computed at runtime. A path it skips skips its Server Actions too. Add the folders of `public/` that the sign-in page shows, and `sw.js` in an app with a service worker.
- **No locales:** every path gets the `/api` answer, `NextResponse.next({ request: { headers: request.headers } })`, and `isPublic` compares `pathname` itself.

## With an auth SDK

An SDK that rolls its session cookie, such as Auth0's, answers its own `/auth/*` routes first. Its new cookies are then copied onto whatever the gate answers. Only `proxy` changes:

```ts
export async function proxy(request: NextRequest): Promise<NextResponse> {
  const authResponse = await auth0.middleware(request);
  if (request.nextUrl.pathname.startsWith('/auth/')) return authResponse;

  const response = gate(request, await hasWorkingSession(request, authResponse));
  authResponse.cookies.getAll().forEach((cookie) => response.cookies.set(cookie));
  return response;
}
```

`hasWorkingSession` also renews an expired token, because a Server Component cannot write the new cookie. It is in `src/proxy.auth.ts`, with its tests, in [`fe-react:auth0`](../../../../../auth/auth0-react/SKILL.md)'s `app-router.md`. An app that sends the token to no API passes `(await auth0.getSession(request)) !== null` instead.

Copy the cookies, not every header. The SDK's response carries `x-middleware-next`, which tells Next to render the route even when the gate refused it. Copying `set-cookie` with `headers.set` keeps only the last cookie. The sign-in path becomes `/auth/login`, which reads the same `returnTo`.

## The return path

`returnTo` comes from the URL, so anyone can write it. A check on the first characters is not enough: `//evil.example` and `/\evil.example` leave the site, and so does `/<tab>/evil.example`, because browsers drop the tab. Parse it as the browser would, then compare the origin.

```ts
// src/lib/return-path.ts
const BASE = 'http://return-path.invalid';

/** Returns a same-origin path to navigate to, or the fallback. The value comes from the URL, so it is untrusted. */
export function safeReturnPath(value: unknown, fallback = '/'): string {
  if (typeof value !== 'string' || !value.startsWith('/') || !URL.canParse(value, BASE)) return fallback;

  const url = new URL(value, BASE);
  if (url.origin !== BASE || url.pathname.startsWith('//')) return fallback;

  return `${url.pathname}${url.search}${url.hash}`;
}
```

Call it where the navigation happens, after the sign-in: `redirect(safeReturnPath(formData.get('returnTo')))`. The proxy only writes the value.

## Tests

```ts
// src/lib/return-path.test.ts
import { expect, test } from 'vitest';
import { safeReturnPath } from './return-path';

test.each(['/orders', '/orders?status=open&page=2#row-7', '/'])('Should_KeepThePath_When_%jIsSameOrigin', (path) => {
  expect(safeReturnPath(path)).toBe(path);
});

test.each([
  '//evil.example',
  '/\\evil.example',
  '/\t/evil.example',
  '/..//evil.example',
  'https://evil.example',
  'javascript:alert(1)',
  'orders',
  '',
  null,
])('Should_UseTheFallback_When_%jIsNotASameOriginPath', (value) => {
  expect(safeReturnPath(value, '/home')).toBe('/home');
});
```

```ts
// src/proxy.test.ts
import { NextRequest } from 'next/server';
import { expect, test } from 'vitest';
import { proxy } from './proxy';

function send(path: string, init: { method?: string; headers?: Record<string, string> } = {}) {
  return proxy(new NextRequest(`https://app.example${path}`, init));
}

test('Should_AddTheLocale_When_ThePathHasNone', () => {
  expect(send('/orders').headers.get('location')).toBe('https://app.example/en/orders');
});

test('Should_RedirectWithTheReturnPath_When_APageHasNoSession', () => {
  expect(send('/en/orders?page=2').headers.get('location')).toBe(
    'https://app.example/sign-in?returnTo=%2Fen%2Forders%3Fpage%3D2',
  );
});

test('Should_Answer401InJson_When_AnApiCallHasNoSession', async () => {
  const response = send('/api/orders');

  expect(response.status).toBe(401);
  expect(await response.json()).toEqual({ title: 'Sign in to continue', status: 401 });
});

test.each([
  '/en',
  '/en/sign-in',
  '/en/pricing/teams',
  '/api/webhooks/stripe',
  '/api/client-reports',
])('Should_LetThrough_When_%sIsPublic', (path) => {
  expect(send(path).headers.get('x-middleware-next')).toBe('1');
});

test.each(['/en/pricing-internal', '/en/orders/sign-in'])('Should_Redirect_When_%sOnlyLooksPublic', (path) => {
  expect(send(path).status).toBe(307);
});

test.each(['/en/orders', '/api/orders'])('Should_LetThrough_When_%sHasASession', (path) => {
  expect(send(path, { headers: { cookie: 'session=abc' } }).headers.get('x-middleware-next')).toBe('1');
});

test('Should_PassTheCookiesOn_When_AnApiCallHasASession', () => {
  const response = send('/api/orders', { headers: { cookie: 'session=abc' } });

  expect(response.headers.get('x-middleware-request-cookie')).toBe('session=abc');
});

test('Should_LetTheActionAnswer_When_AServerActionHasNoSession', () => {
  const response = send('/en/orders', { method: 'POST', headers: { 'next-action': 'a1b2' } });

  expect(response.headers.get('x-middleware-next')).toBe('1');
});
```

Vitest needs two settings for them: `resolve: { tsconfigPaths: true }` for the `@/*` alias, and `test: { server: { deps: { inline: ['next-intl'] } } }`, because `next-intl` imports `next/server` without an extension.

Checked on 2026-12-26 with Next.js 16.5.3, next-intl 4.17 and `@auth0/nextjs-auth0` 4.35. The Auth0 variant ran against a mocked SDK, not a tenant.
