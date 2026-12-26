# Browser security headers, and content that is not yours

Read when you set up an app, change its CSP, render stored or model HTML, or turn data into a link.

**Contents:**

- Choose one CSP form for the app
- The headers
- The nonce form
- Content that is not yours
- Server Actions behind a reverse proxy
- Checks

## Choose one CSP form for the app

| | Header policy (default) | Nonce policy |
|---|---|---|
| Set in | `next.config.ts` | `proxy.ts`, a new nonce per request |
| `script-src` | `'self' 'unsafe-inline'` | `'self' 'nonce-…' 'strict-dynamic'` |
| Stops | scripts from other origins, framing, a hijacked `<base>` or form | the same, and an injected inline script |
| Costs | an injected inline script runs, so sanitising is the only barrier | **every page renders per request**: no static page, no static shell, no CDN copy, a slower first byte |
| With `cacheComponents` | nothing changes | works only when the root layout blocks, below; `'use cache'` still caches data |

Take the nonce when a security requirement forbids `'unsafe-inline'`. Record the choice with the rendering decisions, because it overrides them: under a nonce no route is `ssg` or `isr`.

**There is no stricter policy for static pages yet.** A static page of Next 16.5.3 carries inline scripts with no hash, so `script-src 'self'` alone blocks them and the page never hydrates. `experimental.sri` adds hashes to the script files only, not to those inline scripts.

`style-src` keeps `'unsafe-inline'` in both forms: a nonce does not cover `style="…"` attributes, which `next/image` and positioned popovers write.

## The headers

```ts
// src/lib/security-headers.ts
const isDev = process.env.NODE_ENV === 'development';

export function contentSecurityPolicy(inlineScripts: string): string {
  return [
    `default-src 'self'`,
    `script-src 'self' ${inlineScripts}${isDev ? ` 'unsafe-eval'` : ''}`,
    `style-src 'self' 'unsafe-inline'`,
    `img-src 'self' blob: data:`,
    `font-src 'self'`,
    `connect-src 'self'`,
    `object-src 'none'`,
    `base-uri 'self'`,
    `form-action 'self'`,
    `frame-ancestors 'none'`,
    ...(isDev ? [] : ['upgrade-insecure-requests']),
  ].join('; ');
}

export const securityHeaders = [
  { key: 'Strict-Transport-Security', value: 'max-age=63072000; includeSubDomains' },
  { key: 'Referrer-Policy', value: 'strict-origin-when-cross-origin' },
  { key: 'Permissions-Policy', value: 'camera=(), microphone=(), geolocation=()' },
  { key: 'X-Content-Type-Options', value: 'nosniff' },
];
```

```ts
// next.config.ts
import type { NextConfig } from 'next';
import { contentSecurityPolicy, securityHeaders } from './src/lib/security-headers';

const nextConfig: NextConfig = {
  cacheComponents: true,
  partialPrefetching: true,
  reactCompiler: true,
  headers: async () => [
    {
      source: '/(.*)',
      headers: [
        ...securityHeaders,
        { key: 'Content-Security-Policy', value: contentSecurityPolicy(`'unsafe-inline'`) },
      ],
    },
  ],
};

export default nextConfig;
```

- Merge this into the generated file and keep its `turbopack` block, which compiles Tailwind.
- Add each outside origin to the one directive that needs it: the API to `connect-src`, a CDN to `img-src`. Never add `*` or `https:`.
- `includeSubDomains` forces HTTPS on every subdomain for two years. Drop it when one of them still serves HTTP.
- `eval` is allowed in development only: React uses it there for error stacks.

## The nonce form

Leave the `Content-Security-Policy` line out of `next.config.ts`. The proxy writes the policy twice: on the request, where Next reads the nonce, and on the response.

```ts
// src/lib/nonce.ts
import type { NextRequest } from 'next/server';
import { contentSecurityPolicy } from './security-headers';

/** Puts a new nonce and its policy on the request, where Next reads them. Returns the policy for the response. */
export function addNonce(request: NextRequest): string {
  const nonce = btoa(crypto.randomUUID());
  const policy = contentSecurityPolicy(`'nonce-${nonce}' 'strict-dynamic'`);
  request.headers.set('x-nonce', nonce);
  request.headers.set('Content-Security-Policy', policy);
  return policy;
}
```

In the composed `proxy.ts` ([`routing`](../../routing/SKILL.md)), `addNonce` runs first, so the locale library forwards the changed request headers:

```ts
export function proxy(request: NextRequest): NextResponse {
  const policy = addNonce(request);
  const response = gate(request, request.cookies.has('session'));
  response.headers.set('Content-Security-Policy', policy);
  return response;
}
```

The root layout then makes every page render per request:

```tsx
// src/app/layout.tsx
import { connection } from 'next/server';

export const instant = false;

export default async function RootLayout({ children }: LayoutProps<'/'>) {
  await connection();
  return (
    <html lang="en">
      <body>{children}</body>
    </html>
  );
}
```

`instant` exists only with `cacheComponents`; leave the line out without it. **Check the build**: no page is marked `○`, and `.next/server/app/<route>.html` is empty for each one. HTML in that file was rendered before the nonce existed, so its scripts are blocked. A dynamic segment without `generateStaticParams` shows `◐` with an empty file, which is fine. Next puts the nonce on its own scripts; a `<Script>` you add takes `nonce={(await headers()).get('x-nonce') ?? undefined}`.

## Content that is not yours

**HTML from a database, a CMS or a model** is sanitised on the server, in the one component that renders it:

```tsx
// src/components/RichText.tsx
import 'server-only';
import sanitizeHtml from 'sanitize-html';

export function RichText({ html }: { html: string }) {
  return <div dangerouslySetInnerHTML={{ __html: sanitizeHtml(html) }} />;
}
```

**A link from data** passes `safeHref`, because `javascript:` in an `href` runs code:

```ts
// src/lib/safe-href.ts
import { safeReturnPath } from './return-path';

/** Returns the link when it is safe to render, otherwise undefined. */
export function safeHref(value: string): string | undefined {
  if (value.startsWith('/')) return safeReturnPath(value, '') || undefined;
  if (!URL.canParse(value)) return undefined;

  const url = new URL(value);
  return url.protocol === 'https:' || url.protocol === 'mailto:' ? url.href : undefined;
}
```

`safeReturnPath` is in the [`routing`](../../routing/SKILL.md) skill's proxy reference. Render an outside link as `<a>`, never as `<Link>`: `<Link>` prefetches its target, and that has been a cross-site scripting hole (GHSA-v7pf-f7p7-pj9g, fixed in 16.5.2).

```ts
// src/lib/safe-href.test.ts
import { expect, test } from 'vitest';
import { safeHref } from './safe-href';

test.each(['https://supplier.example/a?b=1', 'mailto:help@shop.example', '/orders/7'])('Should_KeepTheLink_When_%jIsSafe', (value) => {
  expect(safeHref(value)).toBe(value);
});

test.each(['javascript:alert(1)', ' javascript:alert(1)', 'data:text/html,x', 'http://plain.example', '//evil.example', 'orders'])(
  'Should_DropTheLink_When_%jIsNotAllowed',
  (value) => {
    expect(safeHref(value)).toBeUndefined();
  },
);
```

## Server Actions behind a reverse proxy

Next compares the browser's `Origin` with `x-forwarded-host`, or with `host` when that is missing. When the reverse proxy forwards the public host, nothing is needed. When it sends its own, every action is rejected: list the host the user sees.

```ts
experimental: { serverActions: { allowedOrigins: ['shop.example', '*.shop.example'] } },
```

`*` stands for exactly one label, and a port is written out.

## Checks

- `.next/routes-manifest.json` lists each header after `next build`.
- `safeHref` and `safeReturnPath` have the tests above.
- That the browser reports no CSP violation is **unverified** until a journey test asserts an empty violation list.

Checked on 2026-12-26 with Next.js 16.5.3 by building both forms. No server was started, so the nonce on the rendered scripts was not seen.
